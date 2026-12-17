using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using OpenIddict.Abstractions;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Attributes;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Roles;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Web.Models;
using VirtoCommerce.Platform.Core;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;
using VirtoCommerce.Platform.Core.Security.Search;
using VirtoCommerce.Platform.Security.OpenIddict;
using VirtoCommerce.Platform.Security.OpenIddict.ClientRegistration;
using PlatformPermissions = VirtoCommerce.Platform.Core.PlatformConstants.Security.Permissions;

namespace VirtoCommerce.MCP.Web.Services;

// Agent setup: the roles the installed modules declare with the platform's roles that cover them, the agents' OAuth
// applications per endpoint, and the tools no declared role opens. It only reads: the screen sends the payloads it prepares
// to the platform's own endpoints, which check the user's rights in Security. What Security lets a user read only with a
// right of its own (roles and their holders, OAuth applications) is left out for a user without that right.
public class McpSetupService(
    IAuthorizationService authorizationService,
    IMcpRoleAssembler roleAssembler,
    IPermissionsRegistrar permissionsRegistrar,
    IMcpScopeRegistry scopeRegistry,
    McpToolCatalog toolCatalog,
    McpToolListService toolListService,
    IRoleSearchService roleSearchService,
    RoleManager<Role> roleManager,
    IUserSearchService userSearchService,
    IOpenIddictApplicationManager applicationManager,
    IEnumerable<IOAuthResourceProvider> resourceProviders,
    IEnumerable<McpAgentClientPreset> presets,
    McpReadinessCheck readinessCheck,
    ILogger<McpSetupService> logger)
{
    private const int RolePageSize = 100;
    private const string RolePrincipalAuthenticationType = "McpRole";
    private const string ServerNamePrefix = "virto";

    public virtual async Task<McpSetup> GetSetupAsync(ClaimsPrincipal user, HttpContext httpContext, CancellationToken cancellationToken = default)
    {
        var registered = GetRegisteredPermissions();
        var result = AbstractTypeFactory<McpSetup>.TryCreateInstance();
        result.Rights = await GetRightsAsync(user);
        var platformRoles = result.Rights.CanReadRoles ? await GetPlatformRolesAsync() : null;
        var holderCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var roles = new List<McpSetupRole>();

        foreach (var role in roleAssembler.GetRoles())
        {
            roles.Add(await GetRoleAsync(role, registered, platformRoles, holderCounts));
        }

        // The roles a platform role covers or was made for first, then the missing ones, which the screen creates; each by name
        result.Roles = roles
            .OrderBy(x => x.State == McpSetupRoleStates.Missing)
            .ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var endpoints = await GetEndpointsAsync(httpContext, cancellationToken);
        var applications = result.Rights.CanReadApplications ? await GetAgentApplicationsAsync(cancellationToken) : null;

        result.AgentClients = applications != null ? await GetAgentClientsAsync(endpoints, applications, cancellationToken) : [];
        result.ToolsWithoutRole = GetToolsWithoutRole(result.Roles);

        var readinessContext = AbstractTypeFactory<McpReadinessContext>.TryCreateInstance();
        readinessContext.Roles = result.Roles;
        readinessContext.Endpoints = endpoints;
        readinessContext.PlatformRoles = platformRoles;
        readinessContext.ApplicationResources = applications?.SelectMany(x => GetResources(x.Descriptor)).ToHashSet(StringComparer.Ordinal);
        result.Readiness = await readinessCheck.CheckAsync(readinessContext);

        return result;
    }

    // A signed-in user who holds exactly these permissions, granted globally: what a user who holds only the role gets. The
    // platform's permission checks read only the claims, so the user needs no id.
    public virtual ClaimsPrincipal CreateRolePrincipal(IEnumerable<string> permissions)
    {
        var claims = permissions.Select(x => new Claim(PlatformConstants.Security.Claims.PermissionClaimType, x));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, RolePrincipalAuthenticationType));
    }

    protected virtual async Task<McpSetupRights> GetRightsAsync(ClaimsPrincipal user)
    {
        var result = AbstractTypeFactory<McpSetupRights>.TryCreateInstance();
        result.CanReadRoles = await HasPermissionAsync(user, PlatformPermissions.SecurityQuery);
        result.CanCreateRoles = await HasPermissionAsync(user, PlatformPermissions.SecurityRolesCreate);
        result.CanUpdateRoles = await HasPermissionAsync(user, PlatformPermissions.SecurityRolesUpdate);
        result.CanDeleteRoles = await HasPermissionAsync(user, PlatformPermissions.SecurityRolesDelete);
        result.CanReadApplications = await HasPermissionAsync(user, PlatformPermissions.SecurityOAuthApplicationsRead);
        result.CanRegisterApplications = await HasPermissionAsync(user, PlatformPermissions.SecurityOAuthApplicationsCreate) &&
                                         await HasPermissionAsync(user, PlatformPermissions.SecurityOAuthApplicationsUpdate);
        result.CanUpdateApplications = await HasPermissionAsync(user, PlatformPermissions.SecurityOAuthApplicationsUpdate);
        result.CanDeleteApplications = await HasPermissionAsync(user, PlatformPermissions.SecurityOAuthApplicationsDelete);

        return result;
    }

    protected virtual async Task<bool> HasPermissionAsync(ClaimsPrincipal user, string permission)
    {
        return (await authorizationService.AuthorizeAsync(user, permission)).Succeeded;
    }

    protected virtual async Task<McpSetupRole> GetRoleAsync(McpAssembledRole role, IReadOnlyDictionary<string, Permission> registered,
        IList<Role> platformRoles, IDictionary<string, int> holderCounts)
    {
        var known = role.GetPermissionNames().Where(registered.ContainsKey).ToList();
        var result = AbstractTypeFactory<McpSetupRole>.TryCreateInstance();
        result.Id = role.Role.Id;
        result.Name = role.Role.Name;
        result.Description = role.Role.Description;
        result.ModuleId = role.Role.ModuleId;
        result.ScopeName = role.Role.ScopeName;
        result.Permissions = role.Permissions.Select(x => GetPermission(x, registered)).ToList();

        var scope = scopeRegistry.GetScope(role.Role.ScopeName);
        if (scope != null)
        {
            result.IsApprover = scope.SupportsApproval && known.Contains(scope.ApprovalPermission, StringComparer.OrdinalIgnoreCase);
            var tools = await toolListService.GetToolsAsync(CreateRolePrincipal(known), scope);
            result.Tools = tools.Listed.Select(x => x.ProtocolTool.Name).ToList();
            result.SwitchedOffTools = tools.SwitchedOff.Select(x => x.ProtocolTool.Name).ToList();
        }

        if (platformRoles != null)
        {
            // The declaring module's own permissions find a role made for this one, whatever its name; so does the declared name
            var declared = role.Role.Permissions.Select(x => x.Name).Where(registered.ContainsKey).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            foreach (var platformRole in platformRoles)
            {
                var match = MatchPlatformRole(platformRole, known, declared, role.Role.Name);
                if (match != null)
                {
                    match.HolderCount = await CountHoldersAsync(platformRole.Name, holderCounts);
                    result.PlatformRoles.Add(match);
                }
            }

            if (result.PlatformRoles.Any(x => x.Covers))
            {
                result.State = McpSetupRoleStates.Covered;
            }
            else if (result.PlatformRoles.Count > 0)
            {
                result.State = McpSetupRoleStates.Incomplete;
            }
            else
            {
                result.State = McpSetupRoleStates.Missing;
            }
        }

        // To create when no platform role covers it or was made for it, and when the user may not read the platform's roles:
        // the platform then refuses the name of a role that exists
        if (result.State is null or McpSetupRoleStates.Missing)
        {
            result.CreatePayload = CreateRole(role.Role, known);
        }

        return result;
    }

    protected virtual McpSetupRolePermission GetPermission(McpRolePermission permission, IReadOnlyDictionary<string, Permission> registered)
    {
        registered.TryGetValue(permission.Name, out var registeredPermission);

        var result = AbstractTypeFactory<McpSetupRolePermission>.TryCreateInstance();
        result.Name = permission.Name;
        result.ModuleId = permission.ModuleId;
        result.Reason = permission.Reason;
        result.IsKnown = registeredPermission != null;
        result.CanBeLimited = registeredPermission?.AvailableScopes.Count > 0;

        return result;
    }

    // A role covers the declared one when it holds every permission of it the platform knows, limited or not. A role that
    // lacks some of them was made for it when it holds the declaring module's own permissions, or when it has the declared
    // name, the one Agent setup creates it under: a role that lost one of its module's own permissions in Security is still
    // the one made for it. Any other role is not related to it.
    protected virtual McpSetupPlatformRole MatchPlatformRole(Role platformRole, IList<string> known, IList<string> declared, string declaredName)
    {
        if (known.Count == 0)
        {
            return null;
        }

        var held = platformRole.Permissions
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First(), StringComparer.OrdinalIgnoreCase);
        var missing = known.Where(x => !held.ContainsKey(x)).ToList();
        var covers = missing.Count == 0;
        var madeFor = (declared.Count > 0 && declared.All(held.ContainsKey)) || platformRole.Name.EqualsIgnoreCase(declaredName);

        if (!covers && !madeFor)
        {
            return null;
        }

        var result = AbstractTypeFactory<McpSetupPlatformRole>.TryCreateInstance();
        result.Id = platformRole.Id;
        result.Name = platformRole.Name;
        result.Covers = covers;
        result.OtherPermissionCount = held.Keys.Count(x => !known.Contains(x, StringComparer.OrdinalIgnoreCase));
        result.LimitedPermissions = known.Where(x => held.TryGetValue(x, out var permission) && !permission.AssignedScopes.IsNullOrEmpty()).ToList();
        result.MissingPermissions = missing;
        result.UpdatePayload = covers ? null : AddPermissions(platformRole, missing);

        return result;
    }

    // A new id: the platform's PUT of a role without an id takes the role of the same name and replaces its permissions, while
    // a new id makes it refuse a name another role has.
    protected virtual Role CreateRole(McpRole role, IList<string> permissions)
    {
        var result = AbstractTypeFactory<Role>.TryCreateInstance();
        result.Id = Guid.NewGuid().ToString();
        result.Name = role.Name;
        result.Description = role.Description;
        result.Permissions = permissions.Select(CreatePermission).ToList();

        return result;
    }

    // A copy of the stored role, its permissions and their limits copied too, with the permissions added: the role manager's
    // instance is cached and stays as it is.
    protected virtual Role AddPermissions(Role platformRole, IList<string> permissions)
    {
        var result = platformRole.CloneTyped();
        result.Permissions = [.. result.Permissions, .. permissions.Select(CreatePermission)];

        return result;
    }

    protected virtual Permission CreatePermission(string name)
    {
        var result = AbstractTypeFactory<Permission>.TryCreateInstance();
        result.Name = name;

        return result;
    }

    // The holders who may sign in: all but the locked-out ones. The platform's OnlyUnlocked also leaves out the users whose
    // lockout is disabled, who sign in all the same.
    protected virtual async Task<int> CountHoldersAsync(string roleName, IDictionary<string, int> holderCounts)
    {
        if (!holderCounts.TryGetValue(roleName, out var count))
        {
            count = await CountUsersAsync(roleName, onlyLocked: false) - await CountUsersAsync(roleName, onlyLocked: true);
            holderCounts[roleName] = count;
        }

        return count;
    }

    protected virtual async Task<int> CountUsersAsync(string roleName, bool onlyLocked)
    {
        var criteria = AbstractTypeFactory<UserSearchCriteria>.TryCreateInstance();
        criteria.Roles = [roleName];
        criteria.OnlyLocked = onlyLocked;
        criteria.Take = 0;

        return (await userSearchService.SearchUsersAsync(criteria)).TotalCount;
    }

    // Every role of the platform with its permissions: the search returns none, so each role is read by its id.
    protected virtual async Task<IList<Role>> GetPlatformRolesAsync()
    {
        var result = new List<Role>();
        var criteria = AbstractTypeFactory<RoleSearchCriteria>.TryCreateInstance();
        criteria.Take = RolePageSize;
        RoleSearchResult page;

        do
        {
            page = await roleSearchService.SearchRolesAsync(criteria);

            foreach (var found in page.Results)
            {
                var role = await roleManager.FindByIdAsync(found.Id);
                if (role != null)
                {
                    result.Add(role);
                }
            }

            criteria.Skip += criteria.Take;
        }
        while (page.Results.Count > 0 && criteria.Skip < page.TotalCount);

        return result;
    }

    protected virtual IReadOnlyDictionary<string, Permission> GetRegisteredPermissions()
    {
        var result = new Dictionary<string, Permission>(StringComparer.OrdinalIgnoreCase);

        foreach (var permission in permissionsRegistrar.GetAllPermissions())
        {
            result.TryAdd(permission.Name, permission);
        }

        return result;
    }

    // Per endpoint and kind of agent, by agent and then by endpoint, so the rows of an agent stay together.
    protected virtual async Task<IList<McpSetupAgentClient>> GetAgentClientsAsync(IList<McpSetupEndpoint> endpoints,
        IList<(object Application, OpenIddictApplicationDescriptor Descriptor)> applications, CancellationToken cancellationToken)
    {
        var result = new List<McpSetupAgentClient>();

        foreach (var endpoint in endpoints)
        {
            foreach (var preset in GetPresets())
            {
                result.Add(await GetAgentClientAsync(endpoint, preset, applications, cancellationToken));
            }
        }

        return result
            .OrderBy(x => x.Title, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Endpoint.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // The MCP endpoints among the platform's OAuth resources. A provider that fails is skipped, as the platform's OAuth
    // screen skips it.
    protected virtual async Task<IList<McpSetupEndpoint>> GetEndpointsAsync(HttpContext httpContext, CancellationToken cancellationToken)
    {
        var resources = await resourceProviders.GetAllResourcesAsync(new OAuthResourceContext { HttpContext = httpContext }, logger, cancellationToken);

        return resources
            .Where(x => x.Kind == McpOAuthResourceProvider.ResourceKind)
            .Select(GetEndpoint)
            .ToList();
    }

    protected virtual McpSetupEndpoint GetEndpoint(OAuthResource resource)
    {
        var result = AbstractTypeFactory<McpSetupEndpoint>.TryCreateInstance();
        result.Title = resource.Title;
        result.Url = resource.Uri;
        result.ServerName = GetServerName(resource);

        return result;
    }

    // The name an agent gives the endpoint's server, the one How to connect uses: virto for the back office, virto-{scope} for
    // the endpoint of another scope (/{scope}/mcp), and virto-{host} for a scope's endpoint on a host of its own (/mcp). Each
    // endpoint gets its own, so that an agent connected to several endpoints keeps them apart.
    protected virtual string GetServerName(OAuthResource resource)
    {
        var uri = new Uri(resource.Uri);
        var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Length >= 2 && segments[^1].EqualsIgnoreCase(McpScope.HostEndpointPath.TrimStart('/')))
        {
            var scopeName = segments[^2];
            return scopeName.EqualsIgnoreCase(McpScopes.Admin) ? ServerNamePrefix : $"{ServerNamePrefix}-{scopeName.ToLowerInvariant()}";
        }

        return $"{ServerNamePrefix}-{uri.Host.Replace('.', '-')}";
    }

    // The last registration of a kind of agent wins, so a solution replaces a preset by registering one with its id.
    protected virtual IList<McpAgentClientPreset> GetPresets()
    {
        return presets
            .GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Last())
            .ToList();
    }

    // The public applications an administrator registered, the agents' kind of application, each with a copy of it read
    // once. The ones that registered themselves are left out.
    protected virtual async Task<IList<(object Application, OpenIddictApplicationDescriptor Descriptor)>> GetAgentApplicationsAsync(
        CancellationToken cancellationToken)
    {
        var result = new List<(object Application, OpenIddictApplicationDescriptor Descriptor)>();

        // The list is read to the end first: the OpenIddict stores share one database connection.
        var applications = await applicationManager.ListAsync(count: null, offset: null, cancellationToken).ToListAsync(cancellationToken);

        foreach (var application in applications)
        {
            if (!await applicationManager.IsSelfRegisteredAsync(application, cancellationToken) &&
                await applicationManager.HasClientTypeAsync(application, OpenIddictConstants.ClientTypes.Public, cancellationToken))
            {
                result.Add((application, await GetDescriptorAsync(application, cancellationToken)));
            }
        }

        return result;
    }

    protected virtual async Task<McpSetupAgentClient> GetAgentClientAsync(McpSetupEndpoint endpoint, McpAgentClientPreset preset,
        IList<(object Application, OpenIddictApplicationDescriptor Descriptor)> applications, CancellationToken cancellationToken)
    {
        var resource = OpenIddictConstants.Permissions.Prefixes.Resource + endpoint.Url;
        var redirectUris = preset.RedirectUris.Select(x => new Uri(x)).ToList();
        var ofKind = applications.Where(x => x.Descriptor.RedirectUris.Any(redirectUris.Contains)).ToList();
        var registered = ofKind.Where(x => x.Descriptor.Permissions.Contains(resource)).ToList();

        var result = AbstractTypeFactory<McpSetupAgentClient>.TryCreateInstance();
        result.PresetId = preset.Id;
        result.Title = preset.Title;
        result.RedirectUris = preset.RedirectUris.ToList();
        result.ConnectSteps = preset.ConnectSteps.ToList();
        result.Endpoint = endpoint;

        if (registered.Count > 0)
        {
            result.State = McpSetupAgentClientStates.Registered;
            result.Applications = GetApplications(registered.Select(x => x.Descriptor));
            result.ClientId = result.Applications[0].ClientId;
        }
        else if (ofKind.Count > 0)
        {
            // The endpoint is added to a copy of the application's own: the copies read once stay as stored
            result.State = McpSetupAgentClientStates.OtherEndpoint;
            result.Applications = GetApplications(ofKind.Select(x => x.Descriptor));
            result.Payload = await GetDescriptorAsync(ofKind.MinBy(x => x.Descriptor.ClientId, StringComparer.Ordinal).Application, cancellationToken);
            result.Payload.Permissions.Add(resource);
            result.ClientId = result.Payload.ClientId;
        }
        else
        {
            result.State = McpSetupAgentClientStates.NotRegistered;
            result.Payload = await CreateApplicationAsync(preset, resource, cancellationToken);
        }

        return result;
    }

    // The applications by client id, each with the addresses it may get tokens for.
    protected virtual IList<McpSetupAgentApplication> GetApplications(IEnumerable<OpenIddictApplicationDescriptor> descriptors)
    {
        return descriptors
            .OrderBy(x => x.ClientId, StringComparer.Ordinal)
            .Select(GetApplication)
            .ToList();
    }

    protected virtual McpSetupAgentApplication GetApplication(OpenIddictApplicationDescriptor descriptor)
    {
        var result = AbstractTypeFactory<McpSetupAgentApplication>.TryCreateInstance();
        result.ClientId = descriptor.ClientId;
        result.DisplayName = descriptor.DisplayName;
        result.Resources = GetResources(descriptor).Order(StringComparer.Ordinal).ToList();

        return result;
    }

    // The addresses an application may get tokens for: its resource permissions.
    protected static IEnumerable<string> GetResources(OpenIddictApplicationDescriptor descriptor)
    {
        const string resourcePrefix = OpenIddictConstants.Permissions.Prefixes.Resource;

        return descriptor.Permissions
            .Where(x => x.StartsWith(resourcePrefix, StringComparison.Ordinal))
            .Select(x => x[resourcePrefix.Length..]);
    }

    // A new copy of the stored application, without its secret.
    protected virtual async Task<OpenIddictApplicationDescriptor> GetDescriptorAsync(object application, CancellationToken cancellationToken)
    {
        var result = new OpenIddictApplicationDescriptor();
        await applicationManager.PopulateAsync(result, application, cancellationToken);
        result.ClientSecret = null;

        return result;
    }

    // The application "Set up the platform for agents" describes: public, with PKCE and explicit consent, the authorization
    // code and refresh token grants, scp:profile and the endpoint. Its client id is a new one: the platform's POST changes
    // the application of a client id that exists.
    protected virtual async Task<OpenIddictApplicationDescriptor> CreateApplicationAsync(McpAgentClientPreset preset, string resource, CancellationToken cancellationToken)
    {
        string clientId;
        do
        {
            clientId = Guid.NewGuid().ToString();
        }
        while (await applicationManager.FindByClientIdAsync(clientId, cancellationToken) != null);

        var result = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            DisplayName = preset.Title,
            ClientType = OpenIddictConstants.ClientTypes.Public,
            ConsentType = OpenIddictConstants.ConsentTypes.Explicit,
        };

        result.RedirectUris.UnionWith(preset.RedirectUris.Select(x => new Uri(x)));
        result.Permissions.UnionWith(
        [
            OpenIddictConstants.Permissions.Endpoints.Authorization,
            OpenIddictConstants.Permissions.Endpoints.Token,
            OpenIddictConstants.Permissions.Endpoints.EndSession,
            OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
            OpenIddictConstants.Permissions.GrantTypes.RefreshToken,
            OpenIddictConstants.Permissions.ResponseTypes.Code,
            OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.Profile,
            resource,
        ]);
        result.Requirements.Add(OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange);

        return result;
    }

    // Per scope, the tools that need a permission and that no declared role opens, such as those of a toolset whose module
    // declares no role: they need a role made in Security → Roles.
    protected virtual IList<McpSetupScopeTools> GetToolsWithoutRole(IList<McpSetupRole> roles)
    {
        var result = new List<McpSetupScopeTools>();

        foreach (var scope in scopeRegistry.Scopes.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
        {
            var opened = roles
                .Where(x => string.Equals(x.ScopeName, scope.Name, StringComparison.OrdinalIgnoreCase))
                .SelectMany(x => x.Tools.Concat(x.SwitchedOffTools))
                .ToHashSet(StringComparer.Ordinal);

            var tools = toolCatalog.GetSessionTools(scope)
                .Where(x => NeedsPermission(x) && !opened.Contains(x.ProtocolTool.Name))
                .Select(x => x.ProtocolTool.Name)
                .Order(StringComparer.Ordinal)
                .ToList();

            if (tools.Count > 0)
            {
                var scopeTools = AbstractTypeFactory<McpSetupScopeTools>.TryCreateInstance();
                scopeTools.ScopeName = scope.Name;
                scopeTools.Tools = tools;
                result.Add(scopeTools);
            }
        }

        return result;
    }

    // A tool that needs a permission: [McpPermission], or [Authorize] with a policy.
    protected virtual bool NeedsPermission(McpServerTool tool)
    {
        return tool.Metadata.Any(x => x is McpPermissionAttribute || (x is IAuthorizeData authorizeData && !string.IsNullOrEmpty(authorizeData.Policy)));
    }
}
