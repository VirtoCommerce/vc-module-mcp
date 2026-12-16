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

        var result = new McpReadiness
        {
            Endpoints = context.Endpoints
                .Select(x => new McpReadinessEndpoint { Title = x.Title, Url = x.Url, IsTokenResource = IsTokenResource(x.Url) })
                .ToList(),
        };
        var findings = new List<McpFinding>();

        findings.AddRange(GetTokenResourceFindings(result.Endpoints));
        findings.AddRange(GetPublicOriginFindings());
        findings.AddRange(GetBackgroundJobsFindings());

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

    // As OpenIddict takes a resource indicator: a registered resource's absolute URI, compared ordinally
    protected virtual bool IsTokenResource(string url)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
               serverOptions.Value.Resources.Any(x => string.Equals(x.AbsoluteUri, uri.AbsoluteUri, StringComparison.Ordinal));
    }

    // The fix gives the whole line Authorization:Resources needs: what it lists now and the endpoints it lacks.
    protected virtual IList<McpFinding> GetTokenResourceFindings(IList<McpReadinessEndpoint> endpoints)
    {
        var missing = endpoints.Where(x => !x.IsTokenResource).ToList();
        if (missing.Count == 0)
        {
            return [];
        }

        var resources = serverOptions.Value.Resources.Select(x => x.AbsoluteUri)
            .Concat(missing.Select(x => x.Url))
            .Distinct(StringComparer.Ordinal)
            .Select(x => $"\"{x}\"");
        var line = $"\"Resources\": [ {string.Join(", ", resources)} ]";

        return missing
            .Select(endpoint => new McpFinding
            {
                Id = McpReadinessFindingIds.EndpointNotTokenResource,
                Severity = McpFindingSeverities.Critical,
                Title = $"Tokens are not issued for {endpoint.Url}",
                Why = "Agents cannot sign in to the endpoint: the sign-in fails with invalid_target, or the endpoint refuses the token.",
                Evidence = "Authorization:Resources in appsettings.json does not list it.",
                Fix = $"In the Authorization section of appsettings.json, set {line}, then restart the platform.",
                Category = "configuration",
                ObjectType = "endpoint",
                ObjectId = endpoint.Url,
                ObjectName = endpoint.Title,
            })
            .ToList();
    }

    // The startup log's own rule (Module.FindScopesWithoutPublicOrigin): outside Development, such an endpoint refuses tokens.
    protected virtual IList<McpFinding> GetPublicOriginFindings()
    {
        if (environment.IsDevelopment())
        {
            return [];
        }

        return Module.FindScopesWithoutPublicOrigin(serviceProvider)
            .Select(scope => new McpFinding
            {
                Id = McpReadinessFindingIds.NoPublicOrigin,
                Severity = McpFindingSeverities.Critical,
                Title = $"{GetName(scope)} has no public origin",
                Why = "The endpoint refuses every token until it has one.",
                Evidence = $"Neither MCP:PublicOrigin nor MCP:Scopes:{scope.Name}:PublicOrigin is set.",
                Fix = $"Set MCP:PublicOrigin, or MCP:Scopes:{scope.Name}:PublicOrigin for this endpoint, to the platform's public address, then restart the platform.",
                Category = "configuration",
                ObjectType = "scope",
                ObjectId = scope.Name,
                ObjectName = GetName(scope),
            })
            .ToList();
    }

    // The job dispatcher's own test: without an IBackgroundJob service, a tool that starts a job refuses to run.
    protected virtual IList<McpFinding> GetBackgroundJobsFindings()
    {
        if (serviceProvider.GetService<IBackgroundJob>() != null)
        {
            return [];
        }

        var tools = scopeRegistry.Scopes
            .SelectMany(toolCatalog.GetSessionTools)
            .Where(x => x.Metadata.OfType<McpRequiresBackgroundJobsAttribute>().Any())
            .Select(x => x.ProtocolTool.Name)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        if (tools.Count == 0)
        {
            return [];
        }

        return
        [
            new McpFinding
            {
                Id = McpReadinessFindingIds.BackgroundJobsMissing,
                Severity = McpFindingSeverities.Critical,
                Title = "Background Jobs is not installed",
                Why = "The tools that change many objects at once answer that background jobs are not available.",
                Evidence = $"Tools that start background jobs: {string.Join(", ", tools)}.",
                Fix = "Install the Background Jobs module (VirtoCommerce.BackgroundJobs).",
                Screen = "Configuration → Modules",
                Category = "modules",
            },
        ];
    }

    protected virtual IList<McpFinding> GetRoleFindings(IList<McpSetupRole> roles)
    {
        var result = new List<McpFinding>();

        foreach (var role in roles)
        {
            if (role.State == McpSetupRoleStates.Missing)
            {
                result.Add(CreateRoleFinding(role, McpReadinessFindingIds.RoleMissing,
                    $"No platform role holds the permissions of {role.Name}",
                    "Nobody can be given this work's permissions in one step.",
                    evidence: null,
                    "Create it with Create the missing roles.",
                    "Agent setup → Roles"));
            }
            else if (role.State == McpSetupRoleStates.Incomplete)
            {
                var incomplete = role.PlatformRoles.Where(x => !x.Covers).ToList();
                result.Add(CreateRoleFinding(role, McpReadinessFindingIds.RoleIncomplete,
                    $"{string.Join(", ", incomplete.Select(x => x.Name))}, made for {role.Name}, lacks some of its permissions",
                    "Some of the toolset's tools or parts stay closed to its people.",
                    $"Missing: {string.Join(", ", incomplete.SelectMany(x => x.MissingPermissions).Distinct(StringComparer.OrdinalIgnoreCase))}.",
                    "Open the role and add the missing permissions.",
                    $"Agent setup → {role.Name}"));
            }
            else if (role.State == McpSetupRoleStates.Covered && role.PlatformRoles.Where(x => x.Covers).Sum(x => x.HolderCount) == 0)
            {
                var covering = role.PlatformRoles.Where(x => x.Covers).Select(x => x.Name).ToList();
                result.Add(CreateRoleFinding(role, McpReadinessFindingIds.RoleNotHeld,
                    $"Nobody holds {string.Join(", ", covering)}, which covers {role.Name}",
                    "Nobody does this work through an agent yet.",
                    evidence: null,
                    "Give the role to the people who do this work.",
                    "Security → Users"));
            }
        }

        return result;
    }

    protected virtual McpFinding CreateRoleFinding(McpSetupRole role, string id, string title, string why, string evidence, string fix, string screen)
    {
        return new McpFinding
        {
            Id = id,
            Severity = McpFindingSeverities.Warning,
            Title = title,
            Why = why,
            Evidence = evidence,
            Fix = fix,
            Screen = screen,
            Category = "roles",
            ObjectType = "role",
            ObjectId = role.Id,
            ObjectName = role.Name,
        };
    }

    protected virtual IList<McpFinding> GetApplicationFindings(IList<McpSetupEndpoint> endpoints, ISet<string> applicationResources)
    {
        return endpoints
            .Where(x => !applicationResources.Contains(x.Url))
            .Select(endpoint => new McpFinding
            {
                Id = McpReadinessFindingIds.NoOAuthApplication,
                Severity = McpFindingSeverities.Warning,
                Title = $"No OAuth application lists {endpoint.Url}",
                Why = "Agents cannot sign in to it, other than the ones that register themselves where the endpoint allows them.",
                Fix = "Register the agents' applications for it.",
                Screen = "Agent setup → OAuth applications",
                Category = "applications",
                ObjectType = "endpoint",
                ObjectId = endpoint.Url,
                ObjectName = endpoint.Title,
            })
            .ToList();
    }

    protected virtual McpFinding GetSelfApprovalFinding()
    {
        return new McpFinding
        {
            Id = McpReadinessFindingIds.SelfApprovalOn,
            Severity = McpFindingSeverities.Info,
            Title = "People approve their own changes",
            Why = "A change an agent makes for a person needs nobody else's look.",
            Evidence = "MCP.Approval.AllowSelfApproval is on.",
            Fix = "Turn it off, unless one administrator runs the platform or it is a demo.",
            Screen = "Settings → MCP → Approval",
            Category = "approval",
        };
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
        return new McpFinding
        {
            Id = id,
            Severity = severity,
            Title = title,
            Why = why,
            Evidence = $"People who hold {scope.ApprovalPermission} through a role, and administrators: {count}.",
            Fix = fix,
            Screen = "Security → Users",
            Category = "approval",
            ObjectType = "scope",
            ObjectId = scope.Name,
            ObjectName = GetName(scope),
        };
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

            result.Add(new McpFinding
            {
                Id = McpReadinessFindingIds.ToolsSwitchedOff,
                Severity = McpFindingSeverities.Info,
                Title = title,
                Why = "Agents do not see them.",
                Evidence = evidence,
                Fix = "Switch them on if agents should use them.",
                Screen = "Configuration → AI agents (MCP) → Agent tools",
                Category = "tools",
                ObjectType = "scope",
                ObjectId = scope.Name,
                ObjectName = GetName(scope),
            });
        }

        return result;
    }

    protected virtual McpReadinessNotChecked NotChecked(string check, string title, string permission)
    {
        return new McpReadinessNotChecked { Check = check, Title = title, Permission = permission };
    }

    // As the endpoints are titled (McpOAuthResourceProvider)
    protected static string GetName(McpScope scope)
    {
        return scope.Title ?? scope.Name;
    }
}
