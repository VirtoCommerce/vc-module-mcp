using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using Moq;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Roles;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Testing;
using VirtoCommerce.MCP.Tests.Testing;
using VirtoCommerce.MCP.Web.Models;
using VirtoCommerce.MCP.Web.Services;
using VirtoCommerce.Platform.Core;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Core.Security.Search;
using VirtoCommerce.Platform.Security.OpenIddict.ClientRegistration;
using Xunit;
using PlatformPermissions = VirtoCommerce.Platform.Core.PlatformConstants.Security.Permissions;

namespace VirtoCommerce.MCP.Tests.Services;

// Agent setup over the fixture's tools: a role made of items permissions, the platform's roles and the agents' applications
// held in memory, and the platform's way of checking permissions (a permission claim per policy).
[Trait("Category", "Unit")]
public class McpSetupServiceTests
{
    private const string RoleId = "item-manager";
    private const string AccessPermission = "items:access";
    private const string UnknownPermission = "items:unknown";
    private const string Endpoint = "https://admin.example.com/admin/mcp";
    private const string OtherEndpoint = "https://admin.example.com/vendor/mcp";
    private const string ClaudeCodeRedirect = "http://localhost:65111/callback";
    private const string ChatGptRedirect = "https://chatgpt.com/connector_platform_oauth_redirect";

    private static readonly string[] _rights =
    [
        PlatformPermissions.SecurityQuery, PlatformPermissions.SecurityRolesCreate, PlatformPermissions.SecurityRolesUpdate, PlatformPermissions.SecurityRolesDelete,
        PlatformPermissions.SecurityOAuthApplicationsRead, PlatformPermissions.SecurityOAuthApplicationsCreate, PlatformPermissions.SecurityOAuthApplicationsUpdate,
        PlatformPermissions.SecurityOAuthApplicationsDelete,
    ];

    private readonly List<string> _registered = [AccessPermission, FixtureTools.ReadPermission, FixtureTools.UpdatePermission, .. _rights];
    private readonly List<McpRole> _roles =
    [
        new McpRole
        {
            Id = RoleId,
            ModuleId = "Fixture.Items",
            Name = "Item manager",
            Description = "Manages items.",
            Permissions = [new McpRolePermission { Name = AccessPermission }, new McpRolePermission { Name = FixtureTools.ReadPermission }, new McpRolePermission { Name = UnknownPermission }],
        },
    ];
    private readonly List<McpRoleAddition> _additions = [new McpRoleAddition { RoleId = RoleId, ModuleId = "Fixture.Updates", Permissions = [new McpRolePermission { Name = FixtureTools.UpdatePermission }] }];
    private readonly List<OAuthResource> _resources =
    [
        new OAuthResource { Uri = Endpoint, Title = "Back office", Kind = McpOAuthResourceProvider.ResourceKind },
        new OAuthResource { Uri = "https://admin.example.com/api", Title = "API", Kind = "api" },
    ];
    private readonly List<Role> _platformRoles = [];
    private readonly HashSet<string> _disabledTools = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _holders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _lockedHolders = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Id, OpenIddictApplicationDescriptor Descriptor, bool SelfRegistered)> _applications = [];
    private readonly List<McpAgentClientPreset> _presets =
    [
        new McpAgentClientPreset { Id = "claude-code", Title = "Claude Code", RedirectUris = [ClaudeCodeRedirect] },
        new McpAgentClientPreset { Id = "chatgpt", Title = "ChatGPT", RedirectUris = [ChatGptRedirect] },
        new McpAgentClientPreset { Id = "vscode", Title = "VS Code", RedirectUris = ["http://127.0.0.1:33418", "https://vscode.dev/redirect"] },
    ];

    private readonly Mock<IRoleSearchService> _roleSearch = new();
    private readonly Mock<IOpenIddictApplicationManager> _applicationManager = new();
    private bool _aResourceProviderFails;

    public McpSetupServiceTests()
    {
        _roleSearch.Setup(x => x.SearchRolesAsync(It.IsAny<RoleSearchCriteria>())).ReturnsAsync((RoleSearchCriteria criteria) => new RoleSearchResult
        {
            Results = _platformRoles.Skip(criteria.Skip).Take(criteria.Take).Select(x => new Role { Id = x.Id, Name = x.Name }).ToList(),
            TotalCount = _platformRoles.Count,
        });
        _applicationManager.Setup(x => x.ListAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .Returns(() => _applications.Select(x => (object)x.Id).ToList().ToAsyncEnumerable());
        _applicationManager.Setup(x => x.GetPropertiesAsync(It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((object id, CancellationToken _) => _applications.Single(x => x.Id == (string)id).SelfRegistered
                ? ImmutableDictionary<string, JsonElement>.Empty.Add(SelfRegisteredClientConstants.RegistrationProperty, JsonSerializer.SerializeToElement(SelfRegisteredClientConstants.ClientIdMetadataDocument))
                : ImmutableDictionary<string, JsonElement>.Empty);
        _applicationManager.Setup(x => x.HasClientTypeAsync(It.IsAny<object>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((object id, string type, CancellationToken _) => _applications.Single(x => x.Id == (string)id).Descriptor.ClientType == type);
        _applicationManager.Setup(x => x.PopulateAsync(It.IsAny<OpenIddictApplicationDescriptor>(), It.IsAny<object>(), It.IsAny<CancellationToken>()))
            .Callback((OpenIddictApplicationDescriptor descriptor, object id, CancellationToken _) => Copy(_applications.Single(x => x.Id == (string)id).Descriptor, descriptor))
            .Returns(ValueTask.CompletedTask);
    }

    [Fact]
    public async Task GetSetup_Should_DescribeEachPermission_AndListTheToolsTheRoleOpens()
    {
        // Act
        var role = (await GetSetupAsync()).Roles.Single();

        // Assert
        Assert.Equal(
            [(AccessPermission, "Fixture.Items", false, true), (FixtureTools.ReadPermission, "Fixture.Items", true, true), (UnknownPermission, "Fixture.Items", false, false),
                (FixtureTools.UpdatePermission, "Fixture.Updates", false, true)],
            role.Permissions.Select(x => (x.Name, x.ModuleId, x.CanBeLimited, x.IsKnown)));
        Assert.Equal(["check_health", "delete_item", "generate_codes", "get_store_report", "pause_item", "search_items"], role.Tools);
    }

    // A new id makes the platform refuse a name another role has, instead of replacing that role's permissions.
    [Fact]
    public async Task GetSetup_Should_PrepareTheRoleToCreate_WithANewId_AndTheKnownPermissions()
    {
        // Act
        var first = (await GetSetupAsync()).Roles.Single().CreatePayload;
        var second = (await GetSetupAsync()).Roles.Single().CreatePayload;

        // Assert
        Assert.True(Guid.TryParse(first.Id, out _));
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(("Item manager", "Manages items."), (first.Name, first.Description));
        Assert.Equal([AccessPermission, FixtureTools.ReadPermission, FixtureTools.UpdatePermission], first.Permissions.Select(x => x.Name));
        Assert.All(first.Permissions, x => Assert.Empty(x.AssignedScopes));
    }

    // The platform's roles come a page at a time: a role past the first page covers the declared one all the same.
    [Fact]
    public async Task GetSetup_Should_ReadThePlatformsRoles_PastTheFirstPage()
    {
        // Arrange
        for (var i = 0; i < 150; i++)
        {
            _platformRoles.Add(PlatformRole($"other-{i}", $"Other role {i:D3}", "other:read"));
        }

        _platformRoles.Add(PlatformRole("role-1", "Everything about items", AccessPermission, FixtureTools.ReadPermission, FixtureTools.UpdatePermission));

        // Act
        var role = (await GetSetupAsync()).Roles.Single();

        // Assert
        Assert.Equal(McpSetupRoleStates.Covered, role.State);
        Assert.Equal("role-1", Assert.Single(role.PlatformRoles).Id);
    }

    [Fact]
    public async Task GetSetup_Should_FindARoleThatCoversTheDeclaredOne_ByItsPermissions_WhateverItsName()
    {
        // Arrange
        _platformRoles.Add(PlatformRole("role-1", "Everything about items", AccessPermission, Limited(FixtureTools.ReadPermission), FixtureTools.UpdatePermission, "other:read"));
        _holders["Everything about items"] = 3;

        // Act
        var role = (await GetSetupAsync()).Roles.Single();

        // Assert
        Assert.Equal(McpSetupRoleStates.Covered, role.State);
        var covering = Assert.Single(role.PlatformRoles);
        Assert.Equal(("role-1", true, 3, 1), (covering.Id, covering.Covers, covering.HolderCount, covering.OtherPermissionCount));
        Assert.Equal([FixtureTools.ReadPermission], covering.LimitedPermissions);
        Assert.Null(covering.UpdatePayload);
        Assert.Null(role.CreatePayload);
    }

    // A module installed after the role was made adds a permission: the role holds the declaring module's own permissions,
    // so it was made for the declared role, and it gets the missing ones with its own permissions and their limits kept.
    [Fact]
    public async Task GetSetup_Should_FindARoleMadeForTheDeclaredOne_AndPrepareItsMissingPermissions()
    {
        // Arrange
        var stored = PlatformRole("role-2", "Items", AccessPermission, Limited(FixtureTools.ReadPermission));
        _platformRoles.Add(stored);

        // Act
        var role = (await GetSetupAsync()).Roles.Single();

        // Assert
        Assert.Equal(McpSetupRoleStates.Incomplete, role.State);
        var incomplete = Assert.Single(role.PlatformRoles);
        Assert.False(incomplete.Covers);
        Assert.Equal([FixtureTools.UpdatePermission], incomplete.MissingPermissions);
        Assert.Equal(("role-2", "Items"), (incomplete.UpdatePayload.Id, incomplete.UpdatePayload.Name));
        Assert.Equal([AccessPermission, FixtureTools.ReadPermission, FixtureTools.UpdatePermission], incomplete.UpdatePayload.Permissions.Select(x => x.Name));
        Assert.Equal("store-1", incomplete.UpdatePayload.Permissions[1].AssignedScopes.Single().Scope);
        Assert.Equal(2, stored.Permissions.Count);
        Assert.Null(role.CreatePayload);
    }

    // A role without a permission the declaring module declares was not made for the declared role, whatever else it holds.
    [Fact]
    public async Task GetSetup_Should_NotRelateARole_ThatLacksAPermissionTheModuleDeclares()
    {
        // Arrange
        _platformRoles.Add(PlatformRole("role-3", "Item readers", FixtureTools.ReadPermission, FixtureTools.UpdatePermission));

        // Act
        var role = (await GetSetupAsync()).Roles.Single();

        // Assert
        Assert.Equal(McpSetupRoleStates.Missing, role.State);
        Assert.Empty(role.PlatformRoles);
    }

    // A role under the declared name, the one Agent setup creates it under, was made for the declared role even after one of
    // its module's own permissions was taken away in Security: it is incomplete and gets the permission back, and no second
    // role of that name is prepared (the platform refuses a name that is taken, in any case).
    [Fact]
    public async Task GetSetup_Should_FindARoleUnderTheDeclaredName_ThatLacksAPermissionTheModuleDeclares()
    {
        // Arrange
        _platformRoles.Add(PlatformRole("role-4", "item MANAGER", FixtureTools.ReadPermission, FixtureTools.UpdatePermission));

        // Act
        var role = (await GetSetupAsync()).Roles.Single();

        // Assert
        Assert.Equal(McpSetupRoleStates.Incomplete, role.State);
        var incomplete = Assert.Single(role.PlatformRoles);
        Assert.Equal(("role-4", false), (incomplete.Id, incomplete.Covers));
        Assert.Equal([AccessPermission], incomplete.MissingPermissions);
        Assert.Equal([FixtureTools.ReadPermission, FixtureTools.UpdatePermission, AccessPermission], incomplete.UpdatePayload.Permissions.Select(x => x.Name));
        Assert.Null(role.CreatePayload);
    }

    // The platform's roles and their holders, and its OAuth applications, show only to a user who may read them in Security.
    [Fact]
    public async Task GetSetup_Should_LeaveOutRolesAndApplications_WithoutTheRights()
    {
        // Arrange
        _platformRoles.Add(PlatformRole("role-1", "Everything about items", AccessPermission, FixtureTools.ReadPermission, FixtureTools.UpdatePermission));
        AddApplication("app-1", "claude-client", ClaudeCodeRedirect, Endpoint);

        // Act
        var setup = await GetSetupAsync(McpTestUser.WithPermissions("manager", ModuleConstants.Security.Permissions.Manage));

        // Assert
        Assert.Empty(HeldRights(setup.Rights));
        var role = setup.Roles.Single();
        Assert.Null(role.State);
        Assert.Empty(role.PlatformRoles);
        Assert.NotNull(role.CreatePayload);
        Assert.Empty(setup.AgentClients);
        _roleSearch.Verify(x => x.SearchRolesAsync(It.IsAny<RoleSearchCriteria>()), Times.Never);
        _applicationManager.Verify(x => x.ListAsync(It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // Each right is the platform's permission for that action, so the screen offers an action only to a user the platform
    // lets do it.
    [Theory]
    [InlineData(PlatformPermissions.SecurityQuery, nameof(McpSetupRights.CanReadRoles))]
    [InlineData(PlatformPermissions.SecurityRolesCreate, nameof(McpSetupRights.CanCreateRoles))]
    [InlineData(PlatformPermissions.SecurityRolesUpdate, nameof(McpSetupRights.CanUpdateRoles))]
    [InlineData(PlatformPermissions.SecurityRolesDelete, nameof(McpSetupRights.CanDeleteRoles))]
    [InlineData(PlatformPermissions.SecurityOAuthApplicationsRead, nameof(McpSetupRights.CanReadApplications))]
    [InlineData(PlatformPermissions.SecurityOAuthApplicationsUpdate, nameof(McpSetupRights.CanUpdateApplications))]
    [InlineData(PlatformPermissions.SecurityOAuthApplicationsDelete, nameof(McpSetupRights.CanDeleteApplications))]
    public async Task GetSetup_Should_GrantEachRight_ByItsOwnPermission(string permission, string right)
    {
        // Act
        var rights = (await GetSetupAsync(McpTestUser.WithPermissions("user", permission))).Rights;

        // Assert
        Assert.Equal([right], HeldRights(rights));
    }

    // Adding an endpoint to an application changes it, which needs only the right to change applications.
    [Fact]
    public async Task GetSetup_Should_LetAUserWhoMayChangeApplications_AddAnEndpoint_ButNotRegister()
    {
        // Act
        var rights = (await GetSetupAsync(McpTestUser.WithPermissions("app-editor", PlatformPermissions.SecurityOAuthApplicationsRead, PlatformPermissions.SecurityOAuthApplicationsUpdate))).Rights;

        // Assert
        Assert.Equal((true, false), (rights.CanUpdateApplications, rights.CanRegisterApplications));
    }

    // Registering takes both rights, to create applications and to change them, as the platform's endpoint checks both.
    [Theory]
    [InlineData(false, PlatformPermissions.SecurityOAuthApplicationsCreate)]
    [InlineData(true, PlatformPermissions.SecurityOAuthApplicationsCreate, PlatformPermissions.SecurityOAuthApplicationsUpdate)]
    public async Task GetSetup_Should_LetRegister_AUserWhoMayCreateAndChangeApplications(bool canRegister, params string[] permissions)
    {
        // Act
        var rights = (await GetSetupAsync(McpTestUser.WithPermissions("app-admin", permissions))).Rights;

        // Assert
        Assert.Equal(canRegister, rights.CanRegisterApplications);
    }

    // A role that holds its scope's approval permission is the approvers' own role; the others are not.
    [Fact]
    public async Task GetSetup_Should_SayWhichRolesApproveTheScopesChanges()
    {
        // Arrange
        _registered.Add(ModuleConstants.Security.Permissions.Approve);
        _additions.Add(new McpRoleAddition { RoleId = RoleId, ModuleId = "Fixture.Approvals", Permissions = [new McpRolePermission { Name = ModuleConstants.Security.Permissions.Approve }] });
        var approving = (await GetSetupAsync()).Roles.Single();
        _additions.RemoveAt(_additions.Count - 1);

        // Act
        var other = (await GetSetupAsync()).Roles.Single();

        // Assert
        Assert.True(approving.IsApprover);
        Assert.False(other.IsApprover);
    }

    // The roles the platform has come first, and the missing ones, which the screen creates, last; each group by name.
    [Fact]
    public async Task GetSetup_Should_ListTheMissingRolesLast_EachGroupByName()
    {
        // Arrange
        _roles.Add(DeclaredRole("zeta-manager", "Zeta manager"));
        _roles.Add(DeclaredRole("alpha-manager", "Alpha manager"));
        _platformRoles.Add(PlatformRole("role-1", "Everything about items", AccessPermission, FixtureTools.ReadPermission, FixtureTools.UpdatePermission));

        // Act
        var roles = (await GetSetupAsync()).Roles;

        // Assert
        Assert.Equal(
            [("Item manager", McpSetupRoleStates.Covered), ("Alpha manager", McpSetupRoleStates.Missing), ("Zeta manager", McpSetupRoleStates.Missing)],
            roles.Select(x => (x.Name, x.State)));
    }

    // How to connect: each row carries its kind's steps, which the screen shows, and a kind without steps none.
    [Fact]
    public async Task GetSetup_Should_GiveEachAgentRow_ItsKindsConnectSteps()
    {
        // Arrange
        _presets[0].ConnectSteps = [new McpAgentConnectStep { Text = "Run:", Code = "connect {url} {clientId}" }];

        // Act
        var setup = await GetSetupAsync();

        // Assert
        var step = Assert.Single(setup.AgentClients.First(x => x.PresetId == "claude-code").ConnectSteps);
        Assert.Equal(("Run:", "connect {url} {clientId}"), (step.Text, step.Code));
        Assert.All(setup.AgentClients.Where(x => x.PresetId != "claude-code"), x => Assert.Empty(x.ConnectSteps));
    }

    [Fact]
    public async Task GetSetup_Should_TellForEachAgentKind_WhetherItsApplicationListsTheEndpoint()
    {
        // Arrange
        AddApplication("app-1", "claude-client", ClaudeCodeRedirect, Endpoint);
        AddApplication("app-2", "chatgpt-client", ChatGptRedirect, OtherEndpoint, secret: "s3cret");

        // Act
        var clients = (await GetSetupAsync()).AgentClients.ToDictionary(x => x.PresetId);

        // Assert
        var claudeCode = clients["claude-code"];
        Assert.Equal(McpSetupAgentClientStates.Registered, claudeCode.State);
        var claudeApplication = Assert.Single(claudeCode.Applications);
        Assert.Equal(("claude-client", "claude-client"), (claudeApplication.ClientId, claudeApplication.DisplayName));
        Assert.Equal([Endpoint], claudeApplication.Resources);
        Assert.Equal("claude-client", claudeCode.ClientId);
        Assert.Null(claudeCode.Payload);

        // The application as stored: the endpoint is added only to the payload
        var chatGpt = clients["chatgpt"];
        Assert.Equal(McpSetupAgentClientStates.OtherEndpoint, chatGpt.State);
        var chatGptApplication = Assert.Single(chatGpt.Applications);
        Assert.Equal("chatgpt-client", chatGptApplication.ClientId);
        Assert.Equal([OtherEndpoint], chatGptApplication.Resources);
        Assert.Equal("chatgpt-client", chatGpt.Payload.ClientId);
        Assert.Equal("chatgpt-client", chatGpt.ClientId);
        Assert.Contains("rsrc:" + Endpoint, chatGpt.Payload.Permissions);
        Assert.Contains("rsrc:" + OtherEndpoint, chatGpt.Payload.Permissions);
        Assert.Null(chatGpt.Payload.ClientSecret);

        var vsCode = clients["vscode"];
        Assert.Equal(McpSetupAgentClientStates.NotRegistered, vsCode.State);
        Assert.Empty(vsCode.Applications);
        Assert.Null(vsCode.ClientId);
        Assert.True(Guid.TryParse(vsCode.Payload.ClientId, out _));
        Assert.Equal(("VS Code", OpenIddictConstants.ClientTypes.Public, OpenIddictConstants.ConsentTypes.Explicit),
            (vsCode.Payload.DisplayName, vsCode.Payload.ClientType, vsCode.Payload.ConsentType));
        Assert.Equal(["http://127.0.0.1:33418/", "https://vscode.dev/redirect"], vsCode.Payload.RedirectUris.Select(x => x.AbsoluteUri).Order());
        Assert.Equal(
            ["ept:authorization", "ept:end_session", "ept:token", "gt:authorization_code", "gt:refresh_token", "rsrc:" + Endpoint, "rst:code", "scp:profile"],
            vsCode.Payload.Permissions.Order(StringComparer.Ordinal));
        Assert.Equal(["ft:pkce"], vsCode.Payload.Requirements);
    }

    // The endpoint is added to a copy of the application's own: the application as read stays as stored, so the readiness
    // check still finds no application that lists the endpoint.
    [Fact]
    public async Task GetSetup_Should_AddTheEndpointToACopy_AndLeaveTheApplicationAsRead()
    {
        // Arrange
        AddApplication("app-2", "chatgpt-client", ChatGptRedirect, OtherEndpoint);

        // Act
        var setup = await GetSetupAsync();

        // Assert
        var chatGpt = setup.AgentClients.Single(x => x.PresetId == "chatgpt");
        Assert.Equal(McpSetupAgentClientStates.OtherEndpoint, chatGpt.State);
        Assert.Contains("rsrc:" + Endpoint, chatGpt.Payload.Permissions);
        Assert.Contains(setup.Readiness.Findings, x => x.Id == McpReadinessFindingIds.NoOAuthApplication && x.ObjectId == Endpoint);
    }

    // As the platform's OAuth screen lists the resources: a provider that fails is skipped, and the endpoints of the others stay.
    [Fact]
    public async Task GetSetup_Should_SkipAResourceProviderThatFails()
    {
        // Arrange
        _aResourceProviderFails = true;

        // Act
        var setup = await GetSetupAsync();

        // Assert
        Assert.Equal([Endpoint], setup.Readiness.Endpoints.Select(x => x.Url));
    }

    // Agents register public applications; a client that registered itself is not one an administrator manages here.
    [Fact]
    public async Task GetSetup_Should_IgnoreApplicationsThatRegisteredThemselves_OrAreNotPublic()
    {
        // Arrange
        AddApplication("app-1", "https://claude.ai/oauth/client", ClaudeCodeRedirect, Endpoint, selfRegistered: true);
        AddApplication("app-2", "chatgpt-client", ChatGptRedirect, Endpoint, clientType: OpenIddictConstants.ClientTypes.Confidential);

        // Act
        var clients = (await GetSetupAsync()).AgentClients.ToDictionary(x => x.PresetId);

        // Assert
        Assert.Equal(McpSetupAgentClientStates.NotRegistered, clients["claude-code"].State);
        Assert.Equal(McpSetupAgentClientStates.NotRegistered, clients["chatgpt"].State);
    }

    // One row per endpoint and kind of agent, by agent and then by endpoint, so the rows of an agent stay together.
    [Fact]
    public async Task GetSetup_Should_ListTheAgentRows_ByAgentThenEndpoint_EachWithItsEndpoint()
    {
        // Arrange
        _resources.Insert(0, new OAuthResource { Uri = OtherEndpoint, Title = "Vendor portal", Kind = McpOAuthResourceProvider.ResourceKind });

        // Act
        var clients = (await GetSetupAsync()).AgentClients;

        // Assert
        Assert.Equal(
        [
            ("ChatGPT", "Back office", Endpoint), ("ChatGPT", "Vendor portal", OtherEndpoint),
            ("Claude Code", "Back office", Endpoint), ("Claude Code", "Vendor portal", OtherEndpoint),
            ("VS Code", "Back office", Endpoint), ("VS Code", "Vendor portal", OtherEndpoint),
        ], clients.Select(x => (x.Title, x.Endpoint.Title, x.Endpoint.Url)));
    }

    // How to connect names each endpoint's server apart, so that an agent connected to several endpoints keeps them apart:
    // virto for the back office, virto-{scope} for another scope, virto-{host} for a scope's endpoint on a host of its own.
    [Fact]
    public async Task GetSetup_Should_GiveEachEndpoint_AServerNameOfItsOwn()
    {
        // Arrange
        _resources.Add(new OAuthResource { Uri = OtherEndpoint, Title = "Vendor portal", Kind = McpOAuthResourceProvider.ResourceKind });
        _resources.Add(new OAuthResource { Uri = "https://Shop.Example.com/mcp", Title = "Shop", Kind = McpOAuthResourceProvider.ResourceKind });

        // Act
        var serverNames = (await GetSetupAsync()).AgentClients
            .Select(x => x.Endpoint)
            .DistinctBy(x => x.Url)
            .ToDictionary(x => x.Title, x => x.ServerName);

        // Assert
        Assert.Equal("virto", serverNames["Back office"]);
        Assert.Equal("virto-vendor", serverNames["Vendor portal"]);
        Assert.Equal("virto-shop-example-com", serverNames["Shop"]);
    }

    // The platform's POST of an application changes the application of a client id that exists.
    [Fact]
    public async Task GetSetup_Should_GiveANewApplication_AClientIdNoApplicationHas()
    {
        // Arrange
        _applicationManager.SetupSequence(x => x.FindByClientIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("taken")
            .ReturnsAsync((object)null);
        _presets.RemoveAll(x => x.Id != "vscode");

        // Act
        var client = (await GetSetupAsync()).AgentClients.Single();

        // Assert
        Assert.NotNull(client.Payload.ClientId);
        _applicationManager.Verify(x => x.FindByClientIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task GetSetup_Should_TakeTheLastRegistrationOfAnAgentKind()
    {
        // Arrange
        _presets.Add(new McpAgentClientPreset { Id = "claude-code", Title = "Claude Code on port 65112", RedirectUris = ["http://localhost:65112/callback"] });

        // Act
        var clients = (await GetSetupAsync()).AgentClients;

        // Assert
        var claudeCode = Assert.Single(clients, x => x.PresetId == "claude-code");
        Assert.Equal("Claude Code on port 65112", claudeCode.Title);
    }

    // The tools that need a permission no declared role holds need a role made by hand.
    [Fact]
    public async Task GetSetup_Should_ListTheToolsNoDeclaredRoleOpens()
    {
        // Arrange
        _additions.Clear();

        // Act
        var setup = await GetSetupAsync();

        // Assert
        var scope = Assert.Single(setup.ToolsWithoutRole);
        Assert.Equal(McpScopes.Admin, scope.ScopeName);
        Assert.Equal(["delete_item", "generate_codes", "pause_item"], scope.Tools);
    }

    // A tool a role opens stays the role's while it is switched off: the role lists it apart, and it is no tool without role.
    [Fact]
    public async Task GetSetup_Should_KeepASwitchedOffTool_WithTheRoleThatOpensIt()
    {
        // Arrange
        _disabledTools.Add("pause_item");

        // Act
        var setup = await GetSetupAsync();

        // Assert
        var role = setup.Roles.Single();
        Assert.Equal(["pause_item"], role.SwitchedOffTools);
        Assert.DoesNotContain("pause_item", role.Tools);
        Assert.DoesNotContain("pause_item", setup.ToolsWithoutRole.SelectMany(x => x.Tools));
    }

    // A tool every signed-in user may call needs no role: with no role declared, the tools without role are the ones that
    // need a permission ([McpPermission], or [Authorize] with a policy).
    [Fact]
    public async Task GetSetup_Should_LeaveOutOfTheToolsWithoutRole_TheOnesThatNeedNoPermission()
    {
        // Arrange
        _roles.Clear();

        // Act
        var setup = await GetSetupAsync();

        // Assert
        var scope = Assert.Single(setup.ToolsWithoutRole);
        Assert.Equal(["delete_item", "generate_codes", "get_store_report", "pause_item", "search_items"], scope.Tools);
    }

    // The holders who may sign in: the locked-out ones are left out, and a user whose lockout is disabled counts.
    [Fact]
    public async Task GetSetup_Should_CountTheHoldersWhoMaySignIn()
    {
        // Arrange
        _platformRoles.Add(PlatformRole("role-1", "Everything about items", AccessPermission, FixtureTools.ReadPermission, FixtureTools.UpdatePermission));
        _holders["Everything about items"] = 3;
        _lockedHolders["Everything about items"] = 1;

        // Act
        var role = (await GetSetupAsync()).Roles.Single();

        // Assert
        Assert.Equal(2, role.PlatformRoles.Single().HolderCount);
    }

    // The readiness check gets what the setup read: the endpoints, the roles, and the addresses the agents' applications serve.
    [Fact]
    public async Task GetSetup_Should_CheckReadiness_WithWhatItRead()
    {
        // Arrange
        var withoutApplication = await GetSetupAsync();
        AddApplication("app-1", "claude-client", ClaudeCodeRedirect, Endpoint);

        // Act
        var readiness = (await GetSetupAsync()).Readiness;

        // Assert
        Assert.Equal(("Back office", Endpoint), (readiness.Endpoints.Single().Title, readiness.Endpoints.Single().Url));
        Assert.Contains(withoutApplication.Readiness.Findings, x => x.Id == McpReadinessFindingIds.NoOAuthApplication);
        Assert.Equal([McpReadinessFindingIds.EndpointNotTokenResource, McpReadinessFindingIds.RoleMissing, McpReadinessFindingIds.SelfApprovalOn],
            readiness.Findings.Select(x => x.Id));
        Assert.Equal(RoleId, readiness.Findings[1].ObjectId);
        Assert.Empty(readiness.NotChecked);
    }

    private Task<McpSetup> GetSetupAsync(ClaimsPrincipal user = null)
    {
        return CreateService().GetSetupAsync(user ?? McpTestUser.WithPermissions("security-admin", _rights), httpContext: null, TestContext.Current.CancellationToken);
    }

    private McpSetupService CreateService()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization(options =>
        {
            foreach (var permission in _rights.Concat([FixtureTools.ReadPermission, FixtureTools.UpdatePermission, AccessPermission, ModuleConstants.Security.Permissions.Approve]))
            {
                options.AddPolicy(permission, policy => policy.RequireClaim(PlatformConstants.Security.Claims.PermissionClaimType, permission));
            }
        });
        services.AddSingleton(new FixtureStore());
        services.AddMcpTools<FixtureTools>();
        services.AddMcpTools<OtherScopeTools>();
        var provider = services.BuildServiceProvider();
        var authorizationService = provider.GetRequiredService<IAuthorizationService>();

        var registrar = new Mock<IPermissionsRegistrar>();
        registrar.Setup(x => x.GetAllPermissions()).Returns(() => _registered.Select(name => Permission(name, canBeLimited: name == FixtureTools.ReadPermission)).ToList());

        var scope = McpToolHarness.DefaultScope();
        var scopeRegistry = new Mock<IMcpScopeRegistry>();
        scopeRegistry.Setup(x => x.Scopes).Returns([scope]);
        scopeRegistry.Setup(x => x.GetScope(McpScopes.Admin)).Returns(scope);

        var roleAssembler = new McpRoleAssembler(_roles, _additions, [], registrar.Object);

        var toolCatalog = new McpToolCatalog(provider.GetServices<McpServerTool>(), []);
        var availability = new Mock<IMcpToolAvailabilityService>();
        availability.Setup(x => x.GetDisabledToolNamesAsync(It.IsAny<McpToolAvailabilityContext>())).ReturnsAsync(() => _disabledTools);
        var toolList = new McpToolListService(toolCatalog, availability.Object,
            new McpToolAuthorizationService(provider.GetRequiredService<IAuthorizationPolicyProvider>(), authorizationService));

        var roleManager = new Mock<RoleManager<Role>>(Mock.Of<IRoleStore<Role>>(), Array.Empty<IRoleValidator<Role>>(), Mock.Of<ILookupNormalizer>(),
            new IdentityErrorDescriber(), Mock.Of<ILogger<RoleManager<Role>>>());
        roleManager.Setup(x => x.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => _platformRoles.SingleOrDefault(x => x.Id == id));

        // The holders of a role, and with OnlyLocked the locked-out ones among them; OnlyUnlocked is not what the setup asks
        var userSearch = new Mock<IUserSearchService>();
        userSearch.Setup(x => x.SearchUsersAsync(It.IsAny<UserSearchCriteria>()))
            .ReturnsAsync((UserSearchCriteria criteria) => new UserSearchResult
            {
                TotalCount = criteria.OnlyUnlocked ? -1
                    : criteria.OnlyLocked ? _lockedHolders.GetValueOrDefault(criteria.Roles.Single())
                    : _holders.GetValueOrDefault(criteria.Roles.Single()),
            });

        // Everything the readiness check reads besides the setup is in place, and people approve their own changes
        var environment = new Mock<IHostEnvironment>();
        environment.Setup(x => x.EnvironmentName).Returns(Environments.Development);
        var approvalService = new Mock<IMcpApprovalService>();
        approvalService.Setup(x => x.IsSelfApprovalAllowedAsync()).ReturnsAsync(true);
        var readinessCheck = new McpReadinessCheck(Options.Create(new OpenIddictServerOptions()), environment.Object, provider, scopeRegistry.Object,
            toolCatalog, availability.Object, approvalService.Object, userSearch.Object,
            new Mock<UserManager<ApplicationUser>>(Mock.Of<IUserStore<ApplicationUser>>(), null, null, null, null, null, null, null, null).Object);

        var resources = new Mock<IOAuthResourceProvider>();
        resources.Setup(x => x.GetResourcesAsync(It.IsAny<OAuthResourceContext>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => _resources.ToList());
        var failingResources = new Mock<IOAuthResourceProvider>();
        failingResources.Setup(x => x.GetResourcesAsync(It.IsAny<OAuthResourceContext>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("The provider failed."));
        IOAuthResourceProvider[] resourceProviders = _aResourceProviderFails ? [failingResources.Object, resources.Object] : [resources.Object];

        return new McpSetupService(authorizationService, roleAssembler, registrar.Object, scopeRegistry.Object, toolCatalog, toolList, _roleSearch.Object,
            roleManager.Object, userSearch.Object, _applicationManager.Object, resourceProviders, _presets, readinessCheck, NullLogger<McpSetupService>.Instance);
    }

    private void AddApplication(string id, string clientId, string redirectUri, string endpoint, string secret = null, bool selfRegistered = false,
        string clientType = OpenIddictConstants.ClientTypes.Public)
    {
        var descriptor = new OpenIddictApplicationDescriptor { ClientId = clientId, ClientSecret = secret, ClientType = clientType, DisplayName = clientId };
        descriptor.RedirectUris.Add(new Uri(redirectUri));
        descriptor.Permissions.UnionWith(["ept:authorization", "rsrc:" + endpoint]);
        _applications.Add((id, descriptor, selfRegistered));
    }

    private static void Copy(OpenIddictApplicationDescriptor source, OpenIddictApplicationDescriptor target)
    {
        target.ClientId = source.ClientId;
        target.ClientSecret = source.ClientSecret;
        target.ClientType = source.ClientType;
        target.DisplayName = source.DisplayName;
        target.RedirectUris.UnionWith(source.RedirectUris);
        target.Permissions.UnionWith(source.Permissions);
    }

    // A role of one permission no module registers: no platform role relates to it
    private static McpRole DeclaredRole(string id, string name)
    {
        return new McpRole { Id = id, ModuleId = "Fixture.Items", Name = name, Permissions = [new McpRolePermission { Name = id + ":read" }] };
    }

    private static List<string> HeldRights(McpSetupRights rights)
    {
        return typeof(McpSetupRights).GetProperties().Where(x => (bool)x.GetValue(rights)).Select(x => x.Name).ToList();
    }

    private static Role PlatformRole(string id, string name, params object[] permissions)
    {
        return new Role
        {
            Id = id,
            Name = name,
            Permissions = permissions.Select(x => x as Permission ?? new Permission { Name = (string)x }).ToList(),
        };
    }

    // A permission limited to one store
    private static Permission Limited(string name)
    {
        return new Permission { Name = name, AssignedScopes = [new PermissionScope { Type = "ItemStoreSelectedScope", Scope = "store-1" }] };
    }

    private static Permission Permission(string name, bool canBeLimited)
    {
        var result = new Permission { Name = name, ModuleId = name.StartsWith("platform:", StringComparison.Ordinal) ? null : "Fixture.Items" };
        if (canBeLimited)
        {
            result.AvailableScopes.Add(new PermissionScope { Type = "ItemStoreSelectedScope" });
        }

        return result;
    }
}
