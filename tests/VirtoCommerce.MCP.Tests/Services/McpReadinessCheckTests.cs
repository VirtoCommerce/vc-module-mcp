using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using Moq;
using OpenIddict.Server;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Testing;
using VirtoCommerce.MCP.Tests.Testing;
using VirtoCommerce.MCP.Web.Models;
using VirtoCommerce.MCP.Web.Services;
using VirtoCommerce.Platform.Core.Jobs;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Core.Security.Search;
using Xunit;
using PlatformPermissions = VirtoCommerce.Platform.Core.PlatformConstants.Security.Permissions;

namespace VirtoCommerce.MCP.Tests.Services;

// The readiness check over a platform held in memory: by default everything is set, and each test takes one thing away.
[Trait("Category", "Unit")]
public class McpReadinessCheckTests
{
    private const string Endpoint = "https://admin.example.com/admin/mcp";
    private const string ApproversRole = "Approvers";

    private readonly HashSet<Uri> _tokenResources = [new Uri(Endpoint)];
    private readonly McpOptions _mcpOptions = new() { PublicOrigin = "https://admin.example.com" };
    private string _scopeTitle = McpToolHarness.DefaultScope().Title;
    private string _environmentName = Environments.Production;
    private bool _backgroundJobs = true;
    private bool _selfApproval;
    private readonly Dictionary<string, IReadOnlySet<string>> _disabledTools = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ApplicationUser> _users =
    [
        new ApplicationUser { Id = "admin", IsAdministrator = true, LockoutEnabled = true },
        new ApplicationUser { Id = "reviewer", LockoutEnabled = true },
    ];
    private readonly Dictionary<string, string[]> _userRoles = new() { ["reviewer"] = [ApproversRole] };
    private readonly Mock<IUserSearchService> _userSearch = new();

    private readonly McpReadinessContext _context = new()
    {
        Endpoints = [new McpSetupEndpoint { Title = "Back office", Url = Endpoint }],
        PlatformRoles =
        [
            new Role { Id = "approvers", Name = ApproversRole, Permissions = [new Permission { Name = ModuleConstants.Security.Permissions.Approve }] },
            new Role { Id = "readers", Name = "Readers", Permissions = [new Permission { Name = "items:read" }] },
        ],
        ApplicationResources = new HashSet<string>(StringComparer.Ordinal) { Endpoint },
    };

    public McpReadinessCheckTests()
    {
        // As the platform searches: holders of any of the roles; OnlyLocked keeps the ones whose lockout is on and runs
        _userSearch.Setup(x => x.SearchUsersAsync(It.IsAny<UserSearchCriteria>())).ReturnsAsync((UserSearchCriteria criteria) =>
        {
            Assert.False(criteria.OnlyUnlocked);
            var holders = _users
                .Where(user => _userRoles.TryGetValue(user.Id, out var roles) && roles.Intersect(criteria.Roles, StringComparer.OrdinalIgnoreCase).Any())
                .Where(user => !criteria.OnlyLocked || (user.LockoutEnabled && user.LockoutEnd > DateTimeOffset.UtcNow))
                .ToList();

            return new UserSearchResult { TotalCount = holders.Count, Results = holders.Take(criteria.Take).ToList() };
        });
    }

    [Fact]
    public async Task Check_Should_SayReady_AndHandOutTheEndpoint_WhenAllIsSet()
    {
        // Act
        var readiness = await CheckAsync();

        // Assert
        Assert.True(readiness.Ready);
        var endpoint = Assert.Single(readiness.Endpoints);
        Assert.Equal(("Back office", Endpoint, true), (endpoint.Title, endpoint.Url, endpoint.IsTokenResource));
        Assert.Empty(readiness.Findings);
        Assert.Empty(readiness.NotChecked);
    }

    // Every scope disabled, or no OAuth resource read: agents have no address to connect to.
    [Fact]
    public async Task Check_Should_ReportNoEndpoint_AndNotSayReady_WhenThereIsNoEndpointToHandOut()
    {
        // Arrange
        _context.Endpoints = [];

        // Act
        var readiness = await CheckAsync();

        // Assert
        var finding = Assert.Single(readiness.Findings);
        Assert.Equal((McpReadinessFindingIds.NoEndpoint, McpFindingSeverities.Critical), (finding.Id, finding.Severity));
        Assert.Empty(readiness.Endpoints);
        Assert.False(readiness.Ready);
    }

    // OpenIddict compares the absolute URIs, in which the host is lower case; the fix gives the whole line to set.
    [Fact]
    public async Task Check_Should_ReportAnEndpointTokensAreNotIssuedFor_WithTheWholeLine()
    {
        // Arrange
        _tokenResources.Clear();
        _tokenResources.Add(new Uri("https://ADMIN.example.com/admin/mcp"));
        var registered = await CheckAsync();

        _tokenResources.Clear();
        _tokenResources.Add(new Uri("https://admin.example.com/api"));
        _context.ApplicationResources.Clear();

        // Act
        var readiness = await CheckAsync();

        // Assert
        Assert.DoesNotContain(registered.Findings, x => x.Id == McpReadinessFindingIds.EndpointNotTokenResource);
        Assert.False(readiness.Ready);
        Assert.False(readiness.Endpoints.Single().IsTokenResource);
        Assert.Equal([McpReadinessFindingIds.EndpointNotTokenResource, McpReadinessFindingIds.NoOAuthApplication], readiness.Findings.Select(x => x.Id));
        var finding = readiness.Findings[0];
        Assert.Equal((McpFindingSeverities.Critical, Endpoint), (finding.Severity, finding.ObjectId));
        Assert.Contains("\"Resources\": [ \"https://admin.example.com/api\", \"https://admin.example.com/admin/mcp\" ]", finding.Fix);
    }

    // Security shows what Authorization:Resources lists only to a user who may read the OAuth applications: another user
    // gets the endpoints to add, not the whole line.
    [Fact]
    public async Task Check_Should_GiveTheEndpointsToAdd_ToAUserWhoMayNotReadTheApplications()
    {
        // Arrange
        _tokenResources.Clear();
        _tokenResources.Add(new Uri("https://admin.example.com/api"));
        _context.ApplicationResources = null;

        // Act
        var readiness = await CheckAsync();

        // Assert
        var finding = Assert.Single(readiness.Findings, x => x.Id == McpReadinessFindingIds.EndpointNotTokenResource);
        Assert.Contains($"add \"{Endpoint}\" to Resources", finding.Fix);
        Assert.DoesNotContain("https://admin.example.com/api", finding.Fix);
    }

    [Fact]
    public async Task Check_Should_ReportAScopeWithoutPublicOrigin_OutsideDevelopment()
    {
        // Arrange
        _mcpOptions.PublicOrigin = null;
        var production = await CheckAsync();
        _environmentName = Environments.Development;

        // Act
        var development = await CheckAsync();

        // Assert
        var finding = Assert.Single(production.Findings, x => x.Id == McpReadinessFindingIds.NoPublicOrigin);
        Assert.Equal((McpFindingSeverities.Critical, McpScopes.Admin), (finding.Severity, finding.ObjectId));
        Assert.DoesNotContain(development.Findings, x => x.Id == McpReadinessFindingIds.NoPublicOrigin);
    }

    // The dispatcher's own test: no IBackgroundJob service while a tool the scope shows starts jobs.
    [Fact]
    public async Task Check_Should_ReportMissingBackgroundJobs_WhenAToolThatStartsJobsIsServed()
    {
        // Arrange
        var installed = await CheckAsync();
        _backgroundJobs = false;

        // Act
        var readiness = await CheckAsync();

        // Assert
        Assert.DoesNotContain(installed.Findings, x => x.Id == McpReadinessFindingIds.BackgroundJobsMissing);
        var finding = Assert.Single(readiness.Findings, x => x.Id == McpReadinessFindingIds.BackgroundJobsMissing);
        Assert.Equal((McpFindingSeverities.Critical, "Tools that start background jobs: export_items."), (finding.Severity, finding.Evidence));
        Assert.False(readiness.Ready);
    }

    // A tool that is switched off, by itself or with its whole scope, reaches no agent, so it needs no background jobs.
    [Fact]
    public async Task Check_Should_NotReportMissingBackgroundJobs_WhenTheToolsThatStartJobsAreSwitchedOff()
    {
        // Arrange
        _backgroundJobs = false;
        _disabledTools[McpScopes.Admin] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "EXPORT_ITEMS" };
        var toolOff = await CheckAsync();
        _disabledTools[McpScopes.Admin] = new HashSet<string> { McpToolAvailabilityService.AllTools };

        // Act
        var scopeOff = await CheckAsync();

        // Assert
        Assert.DoesNotContain(toolOff.Findings, x => x.Id == McpReadinessFindingIds.BackgroundJobsMissing);
        Assert.DoesNotContain(scopeOff.Findings, x => x.Id == McpReadinessFindingIds.BackgroundJobsMissing);
    }

    [Fact]
    public async Task Check_Should_ReportEachRoleThatIsMissing_Incomplete_OrHeldByNobody()
    {
        // Arrange
        _context.Roles =
        [
            Role("missing", McpSetupRoleStates.Missing),
            Role("incomplete", McpSetupRoleStates.Incomplete, new McpSetupPlatformRole { Name = "Made for it", MissingPermissions = ["items:update"] }),
            Role("not-held", McpSetupRoleStates.Covered, new McpSetupPlatformRole { Name = "Covers", Covers = true }),
            Role("held", McpSetupRoleStates.Covered, new McpSetupPlatformRole { Name = "Covers too", Covers = true, HolderCount = 2 }),
        ];

        // Act
        var readiness = await CheckAsync();

        // Assert
        Assert.Equal(
            [("missing", McpReadinessFindingIds.RoleMissing), ("incomplete", McpReadinessFindingIds.RoleIncomplete), ("not-held", McpReadinessFindingIds.RoleNotHeld)],
            readiness.Findings.Select(x => (x.ObjectId, x.Id)));
        Assert.All(readiness.Findings, x => Assert.Equal(McpFindingSeverities.Warning, x.Severity));
        Assert.Equal("Missing: items:update.", readiness.Findings[1].Evidence);
        Assert.True(readiness.Ready);
    }

    // A finding names a platform role once when it has the declared name, the one Agent setup creates it under, and both
    // names for a role renamed in Security. An approver works in the back office, so its finding says why approvers matter.
    [Fact]
    public async Task Check_Should_NameAPlatformRoleOnce_WhenItHasTheDeclaredName_AndTellApproversTheirOwnReason()
    {
        // Arrange
        var approver = Role("Agent approver", McpSetupRoleStates.Covered, new McpSetupPlatformRole { Name = "agent APPROVER", Covers = true });
        approver.IsApprover = true;
        _context.Roles =
        [
            Role("Item manager", McpSetupRoleStates.Incomplete, new McpSetupPlatformRole { Name = "Item manager", MissingPermissions = ["items:update"] }),
            Role("Item editor", McpSetupRoleStates.Incomplete, new McpSetupPlatformRole { Name = "Editors", MissingPermissions = ["items:update"] }),
            Role("Item reader", McpSetupRoleStates.Covered, new McpSetupPlatformRole { Name = "Item reader", Covers = true }),
            Role("Item writer", McpSetupRoleStates.Covered, new McpSetupPlatformRole { Name = "Writers", Covers = true }),
            approver,
        ];

        // Act
        var findings = (await CheckAsync()).Findings.Where(x => x.Category == "roles").ToList();

        // Assert
        Assert.Equal(
        [
            "Item manager lacks some of its permissions",
            "Editors, made for Item editor, lacks some of its permissions",
            "Nobody holds Item reader",
            "Nobody holds Writers, which covers Item writer",
            "Nobody holds Agent approver",
        ], findings.Select(x => x.Title));
        Assert.Equal(("Nobody does this work through an agent yet.", "Give the role to the people who do this work."), (findings[2].Why, findings[2].Fix));
        Assert.Equal(("Nobody approves the agents' changes with this role yet.", "Give it, with the toolset's role, to the people who review the agents' changes."),
            (findings[4].Why, findings[4].Fix));
    }

    [Fact]
    public async Task Check_Should_ReportAnEndpointNoApplicationLists()
    {
        // Arrange
        _context.ApplicationResources = new HashSet<string>(StringComparer.Ordinal) { "https://admin.example.com/ucp/mcp" };

        // Act
        var readiness = await CheckAsync();

        // Assert
        var finding = Assert.Single(readiness.Findings);
        Assert.Equal((McpReadinessFindingIds.NoOAuthApplication, McpFindingSeverities.Warning, Endpoint), (finding.Id, finding.Severity, finding.ObjectId));
    }

    // What Security does not let the user read is not checked, and named with the permission that reads it.
    [Fact]
    public async Task Check_Should_NameTheChecksTheUserMayNotSee()
    {
        // Arrange
        _context.Roles = [Role("missing", state: null)];
        _context.PlatformRoles = null;
        _context.ApplicationResources = null;
        _users.Clear();

        // Act
        var readiness = await CheckAsync();

        // Assert
        Assert.Empty(readiness.Findings);
        Assert.Equal(
            [
                (McpReadinessChecks.Roles, PlatformPermissions.SecurityQuery),
                (McpReadinessChecks.OAuthApplications, PlatformPermissions.SecurityOAuthApplicationsRead),
                (McpReadinessChecks.Approvers, PlatformPermissions.SecurityQuery),
            ],
            readiness.NotChecked.Select(x => (x.Check, x.Permission)));
        _userSearch.Verify(x => x.SearchUsersAsync(It.IsAny<UserSearchCriteria>()), Times.Never);
    }

    // A locked-out administrator, a locked-out holder and a holder of a role without the approval permission approve nothing.
    [Fact]
    public async Task Check_Should_ReportNoApprover_WhenNobodyWhoMayApproveMaySignIn()
    {
        // Arrange
        _users.Clear();
        _users.Add(new ApplicationUser { Id = "admin", IsAdministrator = true, LockoutEnabled = true, LockoutEnd = DateTimeOffset.UtcNow.AddDays(1) });
        _users.Add(new ApplicationUser { Id = "reviewer", LockoutEnabled = true, LockoutEnd = DateTimeOffset.UtcNow.AddDays(1) });
        _users.Add(new ApplicationUser { Id = "reader", LockoutEnabled = true });
        _userRoles["reader"] = ["Readers"];
        _context.ApplicationResources.Clear();

        // Act
        var readiness = await CheckAsync();

        // Assert: critical first, before the warning found earlier
        Assert.Equal([McpReadinessFindingIds.NoApprover, McpReadinessFindingIds.NoOAuthApplication], readiness.Findings.Select(x => x.Id));
        var finding = readiness.Findings[0];
        Assert.Equal((McpFindingSeverities.Critical, McpScopes.Admin), (finding.Severity, finding.ObjectId));
        Assert.False(readiness.Ready);
    }

    // The locked-out holders take places on the page of holders, so it holds as many more.
    [Fact]
    public async Task Check_Should_FindAHolderWhoMaySignIn_BehindLockedOutOnes()
    {
        // Arrange
        _users.Clear();
        _users.Add(new ApplicationUser { Id = "locked-1", LockoutEnabled = true, LockoutEnd = DateTimeOffset.UtcNow.AddDays(1) });
        _users.Add(new ApplicationUser { Id = "locked-2", LockoutEnabled = true, LockoutEnd = DateTimeOffset.UtcNow.AddDays(1) });
        _users.Add(new ApplicationUser { Id = "reviewer", LockoutEnabled = true, LockoutEnd = DateTimeOffset.UtcNow.AddDays(-1) });
        _userRoles["locked-1"] = [ApproversRole];
        _userRoles["locked-2"] = [ApproversRole];

        // Act
        var readiness = await CheckAsync();

        // Assert
        Assert.Equal(McpReadinessFindingIds.OneApprover, Assert.Single(readiness.Findings).Id);
    }

    // Lockout applies only while it is enabled for the user: such an administrator signs in and approves.
    [Fact]
    public async Task Check_Should_CountAnAdministratorWhoseLockoutIsDisabled()
    {
        // Arrange
        _users.Clear();
        _users.Add(new ApplicationUser { Id = "admin", IsAdministrator = true, LockoutEnabled = false, LockoutEnd = DateTimeOffset.UtcNow.AddDays(1) });

        // Act
        var readiness = await CheckAsync();

        // Assert
        var finding = Assert.Single(readiness.Findings);
        Assert.Equal((McpReadinessFindingIds.OneApprover, McpFindingSeverities.Warning), (finding.Id, finding.Severity));
    }

    [Fact]
    public async Task Check_Should_CountAnAdministratorWhoAlsoHoldsTheRole_Once()
    {
        // Arrange
        _users.RemoveAll(x => x.Id == "reviewer");
        _userRoles["admin"] = [ApproversRole];

        // Act
        var readiness = await CheckAsync();

        // Assert
        Assert.Equal(McpReadinessFindingIds.OneApprover, Assert.Single(readiness.Findings).Id);
    }

    // The platform's OnlyUnlocked would leave out a holder whose lockout is disabled; the check counts them.
    [Fact]
    public async Task Check_Should_CountARoleHolderWhoseLockoutIsDisabled()
    {
        // Arrange
        _users.RemoveAll(x => x.IsAdministrator);
        _users.Add(new ApplicationUser { Id = "second-reviewer", LockoutEnabled = false });
        _userRoles["second-reviewer"] = [ApproversRole];

        // Act
        var readiness = await CheckAsync();

        // Assert
        Assert.Empty(readiness.Findings);
    }

    [Fact]
    public async Task Check_Should_ReportSelfApproval_AndNotLookForApprovers()
    {
        // Arrange
        _selfApproval = true;
        _users.Clear();

        // Act
        var readiness = await CheckAsync();

        // Assert
        var finding = Assert.Single(readiness.Findings);
        Assert.Equal((McpReadinessFindingIds.SelfApprovalOn, McpFindingSeverities.Info), (finding.Id, finding.Severity));
        _userSearch.Verify(x => x.SearchUsersAsync(It.IsAny<UserSearchCriteria>()), Times.Never);
    }

    // Among the tools a session of the scope holds, matched by name as the endpoint matches them; a name it does not serve,
    // or a tool it does not show, is not reported.
    [Fact]
    public async Task Check_Should_ReportTheSwitchedOffTools_OrTheWholeScope()
    {
        // Arrange
        _disabledTools[McpScopes.Admin] = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "DELETE_ITEM", "not_served", "start_scopeless_job" };
        var some = await CheckAsync();
        _disabledTools[McpScopes.Admin] = new HashSet<string> { McpToolAvailabilityService.AllTools };

        // Act
        var all = await CheckAsync();

        // Assert
        var finding = Assert.Single(some.Findings);
        Assert.Equal((McpReadinessFindingIds.ToolsSwitchedOff, McpFindingSeverities.Info, "1 tool of Test is switched off", "delete_item."),
            (finding.Id, finding.Severity, finding.Title, finding.Evidence));
        Assert.Equal("All tools of Test are switched off", Assert.Single(all.Findings).Title);
        Assert.True(all.Ready);
    }

    // As the endpoints are titled: a scope without a title by its name.
    [Fact]
    public async Task Check_Should_NameAScopeWithoutATitle_ByItsName()
    {
        // Arrange
        _scopeTitle = null;
        _disabledTools[McpScopes.Admin] = new HashSet<string> { McpToolAvailabilityService.AllTools };

        // Act
        var readiness = await CheckAsync();

        // Assert
        var finding = Assert.Single(readiness.Findings);
        Assert.Equal(($"All tools of {McpScopes.Admin} are switched off", McpScopes.Admin), (finding.Title, finding.ObjectName));
    }

    private Task<McpReadiness> CheckAsync()
    {
        return CreateCheck().CheckAsync(_context);
    }

    private McpReadinessCheck CreateCheck()
    {
        var scope = McpToolHarness.DefaultScope();
        scope.Title = _scopeTitle;
        var scopeRegistry = new Mock<IMcpScopeRegistry>();
        scopeRegistry.Setup(x => x.Scopes).Returns([scope]);
        scopeRegistry.Setup(x => x.GetScope(McpScopes.Admin)).Returns(scope);

        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(_mcpOptions));
        services.AddSingleton(scopeRegistry.Object);
        services.AddSingleton(new FixtureStore());
        services.AddMcpTools<FixtureTools>();
        services.AddMcpTools<FixtureJobTools>();
        services.AddMcpTools<ScopelessJobTools>();
        if (_backgroundJobs)
        {
            services.AddSingleton(Mock.Of<IBackgroundJob>());
        }

        var provider = services.BuildServiceProvider();

        var serverOptions = new OpenIddictServerOptions();
        serverOptions.Resources.UnionWith(_tokenResources);

        var environment = new Mock<IHostEnvironment>();
        environment.Setup(x => x.EnvironmentName).Returns(_environmentName);

        var availability = new Mock<IMcpToolAvailabilityService>();
        availability.Setup(x => x.GetDisabledToolNamesAsync(It.IsAny<McpToolAvailabilityContext>()))
            .ReturnsAsync((McpToolAvailabilityContext context) => _disabledTools.GetValueOrDefault(context.ScopeName) ?? new HashSet<string>());

        var approvalService = new Mock<IMcpApprovalService>();
        approvalService.Setup(x => x.IsSelfApprovalAllowedAsync()).ReturnsAsync(() => _selfApproval);

        var userManager = new Mock<UserManager<ApplicationUser>>(Mock.Of<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(x => x.Users).Returns(() => new TestAsyncQueryable<ApplicationUser>(_users));

        return new McpReadinessCheck(Options.Create(serverOptions), environment.Object, provider, scopeRegistry.Object,
            new McpToolCatalog(provider.GetServices<McpServerTool>(), []), availability.Object, approvalService.Object, _userSearch.Object, userManager.Object);
    }

    private static McpSetupRole Role(string id, string state, params McpSetupPlatformRole[] platformRoles)
    {
        return new McpSetupRole { Id = id, Name = id, State = state, PlatformRoles = platformRoles.ToList() };
    }
}
