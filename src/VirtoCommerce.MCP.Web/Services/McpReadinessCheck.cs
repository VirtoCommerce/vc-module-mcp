using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using OpenIddict.Server;
using VirtoCommerce.MCP.Core.Attributes;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Web.Models;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Jobs;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Core.Security.Search;
using PlatformPermissions = VirtoCommerce.Platform.Core.PlatformConstants.Security.Permissions;

namespace VirtoCommerce.MCP.Web.Services;

// Whether the platform is ready for agents (Agent setup): what a person still needs before connecting an agent and working
// with it, each as a finding with why it matters and how to fix it. It reads what Agent setup has read, and the platform's
// configuration by name only, never a secret's value. A check whose data the user may not read in Security is left out and
// named, with the permission it needs.
public class McpReadinessCheck(
    IOptions<OpenIddictServerOptions> serverOptions,
    IHostEnvironment environment,
    IServiceProvider serviceProvider,
    IMcpScopeRegistry scopeRegistry,
    McpToolCatalog toolCatalog,
    IMcpToolAvailabilityService toolAvailabilityService,
    IMcpApprovalService approvalService,
    IUserSearchService userSearchService,
    UserManager<ApplicationUser> userManager)
{
    // Two people who may approve are enough: a change waits for someone other than the person who made it
    protected const int EnoughApprovers = 2;

    public virtual async Task<McpReadiness> CheckAsync(McpReadinessContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var result = AbstractTypeFactory<McpReadiness>.TryCreateInstance();
        result.Endpoints = context.Endpoints.Select(GetEndpoint).ToList();
        var findings = new List<McpFinding>();

        findings.AddRange(GetEndpointFindings(result.Endpoints));
        findings.AddRange(GetTokenResourceFindings(result.Endpoints, context.ApplicationResources != null));
        findings.AddRange(GetPublicOriginFindings());
        findings.AddRange(await GetBackgroundJobsFindingsAsync());

        if (context.PlatformRoles != null)
        {
            findings.AddRange(GetRoleFindings(context.Roles));
        }
        else
        {
            result.NotChecked.Add(NotChecked(McpReadinessChecks.Roles, "The declared roles and who holds them", PlatformPermissions.SecurityQuery));
        }

        if (context.ApplicationResources != null)
        {
            findings.AddRange(GetApplicationFindings(context.Endpoints, context.ApplicationResources));
        }
        else
        {
            result.NotChecked.Add(NotChecked(McpReadinessChecks.OAuthApplications, "The agents' OAuth applications", PlatformPermissions.SecurityOAuthApplicationsRead));
        }

        // With self-approval on, a person approves their own changes, so nobody else is needed
        if (await approvalService.IsSelfApprovalAllowedAsync())
        {
            findings.Add(GetSelfApprovalFinding());
        }
        else if (context.PlatformRoles != null)
        {
            findings.AddRange(await GetApproverFindingsAsync(context.PlatformRoles));
        }
        else
        {
            result.NotChecked.Add(NotChecked(McpReadinessChecks.Approvers, "Who may approve the agents' changes", PlatformPermissions.SecurityQuery));
        }

        findings.AddRange(await GetSwitchedOffToolFindingsAsync());

        result.Findings = findings.OrderBySeverity();
        result.Ready = result.Findings.All(x => x.Severity != McpFindingSeverities.Critical);

        return result;
    }

    // An endpoint to hand out, with whether the platform issues tokens for it
    protected virtual McpReadinessEndpoint GetEndpoint(McpSetupEndpoint endpoint)
    {
        var result = AbstractTypeFactory<McpReadinessEndpoint>.TryCreateInstance();
        result.Title = endpoint.Title;
        result.Url = endpoint.Url;
        result.IsTokenResource = IsTokenResource(endpoint.Url);

        return result;
    }

    // As OpenIddict takes a resource indicator: a registered resource's absolute URI, compared ordinally
    protected virtual bool IsTokenResource(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               serverOptions.Value.Resources.Any(x => string.Equals(x.AbsoluteUri, uri.AbsoluteUri, StringComparison.Ordinal));
    }

    // Without an endpoint an agent has nothing to connect to: every MCP scope is disabled (the registry serves the enabled
    // ones only), or the OAuth resources of the enabled ones could not be read.
    protected virtual IList<McpFinding> GetEndpointFindings(IList<McpReadinessEndpoint> endpoints)
    {
        if (endpoints.Count > 0)
        {
            return [];
        }

        var finding = CreateFinding(McpReadinessFindingIds.NoEndpoint, McpFindingSeverities.Critical, "No MCP endpoint to hand out");
        finding.Why = "Agents have no address to connect to.";
        finding.Evidence = "No MCP scope is enabled, or the OAuth resources of the enabled ones could not be read.";
        finding.Fix = "Enable an MCP scope (MCP:Scopes:{scope}:Enabled), then restart the platform. When one is enabled, the platform log names the OAuth resource provider that failed.";
        finding.Category = "configuration";

        return [finding];
    }

    // The fix gives the whole line Authorization:Resources needs, what it lists now and the endpoints it lacks, to a user who
    // may read the OAuth applications, where Security shows that list; another user gets the endpoints it lacks.
    protected virtual IList<McpFinding> GetTokenResourceFindings(IList<McpReadinessEndpoint> endpoints, bool canReadApplications)
    {
        var missing = endpoints.Where(x => !x.IsTokenResource).ToList();
        if (missing.Count == 0)
        {
            return [];
        }

        string fix;
        if (canReadApplications)
        {
            var resources = serverOptions.Value.Resources.Select(x => x.AbsoluteUri)
                .Concat(missing.Select(x => x.Url))
                .Distinct(StringComparer.Ordinal)
                .Select(x => $"\"{x}\"");
            fix = $"In the Authorization section of appsettings.json, set \"Resources\": [ {string.Join(", ", resources)} ], then restart the platform.";
        }
        else
        {
            var endpointUrls = missing.Select(x => $"\"{x.Url}\"").Distinct(StringComparer.Ordinal);
            fix = $"In the Authorization section of appsettings.json, add {string.Join(", ", endpointUrls)} to Resources, then restart the platform.";
        }

        var result = new List<McpFinding>();

        foreach (var endpoint in missing)
        {
            var finding = CreateFinding(McpReadinessFindingIds.EndpointNotTokenResource, McpFindingSeverities.Critical, $"Tokens are not issued for {endpoint.Url}");
            finding.Why = "Agents cannot sign in to the endpoint: the sign-in fails with invalid_target, or the endpoint refuses the token.";
            finding.Evidence = "Authorization:Resources in appsettings.json does not list it.";
            finding.Fix = fix;
            finding.Category = "configuration";
            finding.ObjectType = "endpoint";
            finding.ObjectId = endpoint.Url;
            finding.ObjectName = endpoint.Title;
            result.Add(finding);
        }

        return result;
    }

    // The startup log's own rule (Module.FindScopesWithoutPublicOrigin): outside Development, such an endpoint refuses tokens.
    protected virtual IList<McpFinding> GetPublicOriginFindings()
    {
        if (environment.IsDevelopment())
        {
            return [];
        }

        var result = new List<McpFinding>();

        foreach (var scope in Module.FindScopesWithoutPublicOrigin(serviceProvider))
        {
            var finding = CreateFinding(McpReadinessFindingIds.NoPublicOrigin, McpFindingSeverities.Critical, $"{GetName(scope)} has no public origin");
            finding.Why = "The endpoint refuses every token until it has one.";
            finding.Evidence = $"Neither MCP:PublicOrigin nor MCP:Scopes:{scope.Name}:PublicOrigin is set.";
            finding.Fix = $"Set MCP:PublicOrigin, or MCP:Scopes:{scope.Name}:PublicOrigin for this endpoint, to the platform's public address, then restart the platform.";
            finding.Category = "configuration";
            finding.ObjectType = "scope";
            finding.ObjectId = scope.Name;
            finding.ObjectName = GetName(scope);
            result.Add(finding);
        }

        return result;
    }

    // The job dispatcher's own test: without an IBackgroundJob service, a tool that starts a job refuses to run. A tool
    // that is switched off reaches no agent, so it needs no background jobs.
    protected virtual async Task<IList<McpFinding>> GetBackgroundJobsFindingsAsync()
    {
        if (serviceProvider.GetService<IBackgroundJob>() != null)
        {
            return [];
        }

        var marked = new List<string>();

        foreach (var scope in scopeRegistry.Scopes)
        {
            var disabled = await toolAvailabilityService.GetDisabledToolNamesAsync(new McpToolAvailabilityContext(scope.Name));
            marked.AddRange(toolCatalog.GetSessionTools(scope)
                .Where(x => x.Metadata.OfType<McpRequiresBackgroundJobsAttribute>().Any() && !McpToolAvailabilityService.IsDisabled(disabled, x.ProtocolTool.Name))
                .Select(x => x.ProtocolTool.Name));
        }

        var tools = marked.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        if (tools.Count == 0)
        {
            return [];
        }

        var finding = CreateFinding(McpReadinessFindingIds.BackgroundJobsMissing, McpFindingSeverities.Critical, "Background Jobs is not installed");
        finding.Why = "The tools that change many objects at once answer that background jobs are not available.";
        finding.Evidence = $"Tools that start background jobs: {string.Join(", ", tools)}.";
        finding.Fix = "Install the Background Jobs module (VirtoCommerce.BackgroundJobs).";
        finding.Screen = "Configuration → Modules";
        finding.Category = "modules";

        return [finding];
    }

    protected virtual IList<McpFinding> GetRoleFindings(IList<McpSetupRole> roles)
    {
        var result = new List<McpFinding>();

        foreach (var role in roles)
        {
            if (role.State == McpSetupRoleStates.Missing)
            {
                result.Add(GetMissingRoleFinding(role));
            }
            else if (role.State == McpSetupRoleStates.Incomplete)
            {
                result.Add(GetIncompleteRoleFinding(role));
            }
            else if (role.State == McpSetupRoleStates.Covered && role.PlatformRoles.Where(x => x.Covers).Sum(x => x.HolderCount) == 0)
            {
                result.Add(GetNotHeldRoleFinding(role));
            }
        }

        return result;
    }

    // No platform role covers the declared role or was made for it
    protected virtual McpFinding GetMissingRoleFinding(McpSetupRole role)
    {
        return CreateRoleFinding(role, McpReadinessFindingIds.RoleMissing,
            $"No platform role holds the permissions of {role.Name}",
            "Nobody can be given this work's permissions in one step.",
            evidence: null,
            "Create it with Create the missing roles.",
            "Agent setup → Roles");
    }

    // The platform roles made for the declared role lack some of its permissions
    protected virtual McpFinding GetIncompleteRoleFinding(McpSetupRole role)
    {
        var incomplete = role.PlatformRoles.Where(x => !x.Covers).ToList();
        var names = incomplete.Select(x => x.Name).ToList();

        return CreateRoleFinding(role, McpReadinessFindingIds.RoleIncomplete,
            HasTheDeclaredName(names, role)
                ? $"{role.Name} lacks some of its permissions"
                : $"{string.Join(", ", names)}, made for {role.Name}, lacks some of its permissions",
            "Some of the toolset's tools or parts stay closed to its people.",
            $"Missing: {string.Join(", ", incomplete.SelectMany(x => x.MissingPermissions).Distinct(StringComparer.OrdinalIgnoreCase))}.",
            "Open the role and add the missing permissions.",
            $"Agent setup → {role.Name}");
    }

    // Nobody holds the platform roles that cover the declared role. An approver reviews the agents' changes in the back
    // office, with the toolset's role: no work through an agent.
    protected virtual McpFinding GetNotHeldRoleFinding(McpSetupRole role)
    {
        var covering = role.PlatformRoles.Where(x => x.Covers).Select(x => x.Name).ToList();

        return CreateRoleFinding(role, McpReadinessFindingIds.RoleNotHeld,
            HasTheDeclaredName(covering, role)
                ? $"Nobody holds {role.Name}"
                : $"Nobody holds {string.Join(", ", covering)}, which covers {role.Name}",
            role.IsApprover ? "Nobody approves the agents' changes with this role yet." : "Nobody does this work through an agent yet.",
            evidence: null,
            role.IsApprover
                ? "Give it, with the toolset's role, to the people who review the agents' changes."
                : "Give the role to the people who do this work.",
            "Security → Users");
    }

    // One platform role under the declared name, the one Agent setup creates it under, is named once
    private static bool HasTheDeclaredName(IList<string> platformRoleNames, McpSetupRole role)
    {
        return platformRoleNames.Count == 1 && platformRoleNames[0].EqualsIgnoreCase(role.Name);
    }

    protected virtual McpFinding CreateRoleFinding(McpSetupRole role, string id, string title, string why, string evidence, string fix, string screen)
    {
        var result = CreateFinding(id, McpFindingSeverities.Warning, title);
        result.Why = why;
        result.Evidence = evidence;
        result.Fix = fix;
        result.Screen = screen;
        result.Category = "roles";
        result.ObjectType = "role";
        result.ObjectId = role.Id;
        result.ObjectName = role.Name;

        return result;
    }

    protected virtual IList<McpFinding> GetApplicationFindings(IList<McpSetupEndpoint> endpoints, ISet<string> applicationResources)
    {
        var result = new List<McpFinding>();

        foreach (var endpoint in endpoints.Where(x => !applicationResources.Contains(x.Url)))
        {
            var finding = CreateFinding(McpReadinessFindingIds.NoOAuthApplication, McpFindingSeverities.Warning, $"No public OAuth application lists {endpoint.Url}");
            finding.Why = "Agents cannot sign in to it, other than the ones that register themselves where the endpoint allows them. " +
                "An agent's application is public, with PKCE; a confidential application does not count.";
            finding.Fix = "Register the agents' applications for it.";
            finding.Screen = "Agent setup → OAuth applications";
            finding.Category = "applications";
            finding.ObjectType = "endpoint";
            finding.ObjectId = endpoint.Url;
            finding.ObjectName = endpoint.Title;
            result.Add(finding);
        }

        return result;
    }

    protected virtual McpFinding GetSelfApprovalFinding()
    {
        var result = CreateFinding(McpReadinessFindingIds.SelfApprovalOn, McpFindingSeverities.Info, "People approve their own changes");
        result.Why = "A change an agent makes for a person needs nobody else's look.";
        result.Evidence = "MCP.Approval.AllowSelfApproval is on.";
        result.Fix = "Turn it off, unless one administrator runs the platform or it is a demo.";
        result.Screen = "Settings → MCP → Approval";
        result.Category = "approval";

        return result;
    }

    // Per scope with approval, the people who may approve its changes: the administrators, who pass every permission check,
    // and the holders of a role with the scope's approval permission, each person once. Two are enough.
    protected virtual async Task<IList<McpFinding>> GetApproverFindingsAsync(IList<Role> platformRoles)
    {
        var result = new List<McpFinding>();
        IList<string> administrators = null;

        foreach (var scope in scopeRegistry.Scopes.Where(x => x.SupportsApproval).OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            administrators ??= await GetAdministratorIdsAsync(EnoughApprovers);

            var approvers = new HashSet<string>(administrators, StringComparer.OrdinalIgnoreCase);
            var roleNames = platformRoles
                .Where(role => role.Permissions.Any(x => x.Name.EqualsIgnoreCase(scope.ApprovalPermission)))
                .Select(x => x.Name)
                .ToList();

            // Two holders are enough: with one administrator counted, the two hold at least one other person
            if (approvers.Count < EnoughApprovers && roleNames.Count > 0)
            {
                approvers.UnionWith(await GetHolderIdsAsync(roleNames, EnoughApprovers));
            }

            if (approvers.Count == 0)
            {
                result.Add(CreateApproverFinding(scope, McpReadinessFindingIds.NoApprover, McpFindingSeverities.Critical,
                    $"Nobody may approve the agents' changes in {GetName(scope)}",
                    "A change waits for a person other than the one who made it, and expires.",
                    "none",
                    "Give Agent approver, with the toolset's role, to a person who reviews the changes; on a platform one administrator runs, turn on MCP.Approval.AllowSelfApproval instead."));
            }
            else if (approvers.Count == 1)
            {
                result.Add(CreateApproverFinding(scope, McpReadinessFindingIds.OneApprover, McpFindingSeverities.Warning,
                    $"Only one person may approve the agents' changes in {GetName(scope)}",
                    "That person's own changes wait for someone else, and expire.",
                    "one",
                    "Give Agent approver, with the toolset's role, to a second person."));
            }
        }

        return result;
    }

    protected virtual McpFinding CreateApproverFinding(McpScope scope, string id, string severity, string title, string why, string count, string fix)
    {
        var result = CreateFinding(id, severity, title);
        result.Why = why;
        result.Evidence = $"People who hold {scope.ApprovalPermission} through a role, and administrators: {count}.";
        result.Fix = fix;
        result.Screen = "Security → Users";
        result.Category = "approval";
        result.ObjectType = "scope";
        result.ObjectId = scope.Name;
        result.ObjectName = GetName(scope);

        return result;
    }

    // The administrators who may sign in, up to take. A user is locked out only while lockout is enabled for them.
    protected virtual async Task<IList<string>> GetAdministratorIdsAsync(int take)
    {
        var now = DateTimeOffset.UtcNow;

        return await userManager.Users
            .Where(x => x.IsAdministrator && !(x.LockoutEnabled && x.LockoutEnd > now))
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .Take(take)
            .ToListAsync();
    }

    // The holders of the roles who may sign in, up to take. The locked-out holders are read too and dropped, so the page
    // takes as many more: the platform's OnlyUnlocked also drops users whose lockout is disabled, who sign in all the same.
    protected virtual async Task<IList<string>> GetHolderIdsAsync(IList<string> roleNames, int take)
    {
        var lockedCriteria = AbstractTypeFactory<UserSearchCriteria>.TryCreateInstance();
        lockedCriteria.Roles = roleNames.ToArray();
        lockedCriteria.OnlyLocked = true;
        lockedCriteria.Take = 0;
        var lockedCount = (await userSearchService.SearchUsersAsync(lockedCriteria)).TotalCount;

        var criteria = AbstractTypeFactory<UserSearchCriteria>.TryCreateInstance();
        criteria.Roles = roleNames.ToArray();
        criteria.Take = take + lockedCount;
        var now = DateTimeOffset.UtcNow;

        return (await userSearchService.SearchUsersAsync(criteria)).Results
            .Where(x => !(x.LockoutEnabled && x.LockoutEnd > now))
            .Select(x => x.Id)
            .Take(take)
            .ToList();
    }

    // Per scope, the tools switched off in Agent tools among those it serves, or the whole scope.
    protected virtual async Task<IList<McpFinding>> GetSwitchedOffToolFindingsAsync()
    {
        var result = new List<McpFinding>();

        foreach (var scope in scopeRegistry.Scopes.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            var disabled = await toolAvailabilityService.GetDisabledToolNamesAsync(new McpToolAvailabilityContext(scope.Name));
            string title;
            string evidence = null;

            if (disabled.Contains(McpToolAvailabilityService.AllTools))
            {
                title = $"All tools of {GetName(scope)} are switched off";
            }
            else
            {
                var tools = toolCatalog.GetSessionTools(scope)
                    .Select(x => x.ProtocolTool.Name)
                    .Where(x => McpToolAvailabilityService.IsDisabled(disabled, x))
                    .Order(StringComparer.Ordinal)
                    .ToList();
                if (tools.Count == 0)
                {
                    continue;
                }

                title = tools.Count == 1
                    ? $"1 tool of {GetName(scope)} is switched off"
                    : $"{tools.Count} tools of {GetName(scope)} are switched off";
                evidence = $"{string.Join(", ", tools)}.";
            }

            var finding = CreateFinding(McpReadinessFindingIds.ToolsSwitchedOff, McpFindingSeverities.Info, title);
            finding.Why = "Agents do not see them.";
            finding.Evidence = evidence;
            finding.Fix = "Switch them on if agents should use them.";
            finding.Screen = "Configuration → AI agents (MCP) → Agent tools";
            finding.Category = "tools";
            finding.ObjectType = "scope";
            finding.ObjectId = scope.Name;
            finding.ObjectName = GetName(scope);
            result.Add(finding);
        }

        return result;
    }

    // A finding of the check, made by AbstractTypeFactory so that a solution's own McpFinding type takes its place
    protected virtual McpFinding CreateFinding(string id, string severity, string title)
    {
        var result = AbstractTypeFactory<McpFinding>.TryCreateInstance();
        result.Id = id;
        result.Severity = severity;
        result.Title = title;

        return result;
    }

    protected virtual McpReadinessNotChecked NotChecked(string check, string title, string permission)
    {
        var result = AbstractTypeFactory<McpReadinessNotChecked>.TryCreateInstance();
        result.Check = check;
        result.Title = title;
        result.Permission = permission;

        return result;
    }

    // As the endpoints are titled (McpOAuthResourceProvider)
    protected static string GetName(McpScope scope)
    {
        return scope.Title ?? scope.Name;
    }
}
