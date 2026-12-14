using System.Collections.Generic;
using OpenIddict.Abstractions;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.MCP.Web.Models;

// What Agent setup shows: the roles the installed modules declare, the OAuth applications of the agents, and the tools no
// declared role opens. Every value comes from here; the screen only sends the payloads to the platform's own endpoints.
public class McpSetup
{
    public McpSetupRights Rights { get; set; }

    public IList<McpSetupRole> Roles { get; set; } = [];

    public IList<McpSetupEndpoint> Endpoints { get; set; } = [];

    public IList<McpSetupScopeTools> ToolsWithoutRole { get; set; } = [];
}

// What the user may do with the platform's own endpoints, as Security grants it.
public class McpSetupRights
{
    // platform:security:read: the platform's roles and who holds them
    public bool CanReadRoles { get; set; }

    // platform:security:roles:create
    public bool CanCreateRoles { get; set; }

    // platform:security:roles:update
    public bool CanUpdateRoles { get; set; }

    // platform:security:oauth_applications:read
    public bool CanReadApplications { get; set; }

    // platform:security:oauth_applications:create and :update: a new application
    public bool CanRegisterApplications { get; set; }

    // platform:security:oauth_applications:update: an endpoint added to an application
    public bool CanUpdateApplications { get; set; }
}

public static class McpSetupRoleStates
{
    // A platform role holds every permission of the declared role.
    public const string Covered = "covered";

    // A platform role made for the declared role, which holds the permissions its module declares, lacks some of the others.
    public const string Incomplete = "incomplete";

    public const string Missing = "missing";
}

public class McpSetupRole
{
    public string Id { get; set; }

    public string Name { get; set; }

    public string Description { get; set; }

    public string ModuleId { get; set; }

    public string ScopeName { get; set; }

    // covered, incomplete or missing (McpSetupRoleStates); null when the user may not read the platform's roles
    public string State { get; set; }

    // The role holds its scope's approval permission: its people approve the changes of the scope.
    public bool IsApprover { get; set; }

    public IList<McpSetupRolePermission> Permissions { get; set; } = [];

    // The tools a user who holds the role and nothing else sees in its scope, and the ones switched off
    public IList<string> Tools { get; set; } = [];

    public IList<string> SwitchedOffTools { get; set; } = [];

    // The platform's roles that cover it or were made for it
    public IList<McpSetupPlatformRole> PlatformRoles { get; set; } = [];

    // The role to send to PUT api/platform/security/roles to create it: a new id, so a name another role has is refused
    // instead of changing that role. It holds the permissions the platform knows, granted globally.
    public Role CreatePayload { get; set; }
}

public class McpSetupRolePermission
{
    public string Name { get; set; }

    // The module that adds it; null for a permission of the platform itself
    public string ModuleId { get; set; }

    public string Reason { get; set; }

    // Whether Security can limit it to some stores or catalogs
    public bool CanBeLimited { get; set; }

    // Whether an installed module registered it; one that is not is left out of the payloads
    public bool IsKnown { get; set; }
}

public class McpSetupPlatformRole
{
    public string Id { get; set; }

    public string Name { get; set; }

    // true: it holds every permission of the declared role; false: it was made for it and lacks MissingPermissions
    public bool Covers { get; set; }

    // The unlocked users who hold it
    public int HolderCount { get; set; }

    // How many permissions it holds besides the declared role's
    public int OtherPermissionCount { get; set; }

    // The declared role's permissions it holds limited to some stores or catalogs
    public IList<string> LimitedPermissions { get; set; } = [];

    public IList<string> MissingPermissions { get; set; } = [];

    // For a role that lacks permissions: the role as stored, its permissions and their limits kept, with the missing ones
    // added, for PUT api/platform/security/roles
    public Role UpdatePayload { get; set; }
}

public class McpSetupEndpoint
{
    public string Title { get; set; }

    // The address to hand out
    public string Url { get; set; }

    // Per kind of agent; empty when the user may not read the OAuth applications
    public IList<McpSetupAgentClient> AgentClients { get; set; } = [];
}

public static class McpSetupAgentClientStates
{
    // An application of the agent kind lists the endpoint as a resource.
    public const string Registered = "registered";

    // An application of the agent kind exists, for other endpoints only.
    public const string OtherEndpoint = "other-endpoint";

    public const string NotRegistered = "not-registered";
}

public class McpSetupAgentClient
{
    public string PresetId { get; set; }

    public string Title { get; set; }

    public IList<string> RedirectUris { get; set; } = [];

    // registered, other-endpoint or not-registered (McpSetupAgentClientStates)
    public string State { get; set; }

    // The client ids to hand out (registered), or of the applications the endpoint can be added to (other-endpoint)
    public IList<string> ClientIds { get; set; } = [];

    // The application to send to POST api/platform/oauthapps: a new one (not-registered), or a stored one with the
    // endpoint added (other-endpoint). It never holds a client secret.
    public OpenIddictApplicationDescriptor Payload { get; set; }
}

public class McpSetupScopeTools
{
    public string ScopeName { get; set; }

    public IList<string> Tools { get; set; } = [];
}
