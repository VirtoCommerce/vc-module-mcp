using System.Collections.Generic;
using OpenIddict.Abstractions;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.MCP.Web.Models;

// What Agent setup shows: the roles the installed modules declare, the OAuth applications of the agents, and the tools no
// declared role opens. Every value comes from here; the screen only sends the payloads to the platform's own endpoints.
public class McpSetup
{
    public McpSetupRights Rights { get; set; }

    // The roles a platform role covers or was made for, then the missing ones; each by name
    public IList<McpSetupRole> Roles { get; set; } = [];

    // Per MCP endpoint and kind of agent, by agent and then by endpoint; empty when the user may not read the OAuth
    // applications
    public IList<McpSetupAgentClient> AgentClients { get; set; } = [];

    public IList<McpSetupScopeTools> ToolsWithoutRole { get; set; } = [];

    // Whether the platform is ready for agents
    public McpReadiness Readiness { get; set; }
}

// Whether the platform is ready for agents: the endpoints to hand out, what is still missing, and the checks left out for a
// user who may not read their data in Security.
public class McpReadiness
{
    // No critical finding among the checks made
    public bool Ready { get; set; }

    public IList<McpReadinessEndpoint> Endpoints { get; set; } = [];

    // Critical first
    public IList<McpFinding> Findings { get; set; } = [];

    public IList<McpReadinessNotChecked> NotChecked { get; set; } = [];
}

public class McpReadinessEndpoint : McpSetupEndpoint
{
    // Whether Authorization:Resources lists it, so that the platform issues tokens for it
    public bool IsTokenResource { get; set; }
}

// The ids of the readiness check's findings (McpFinding.Id)
public static class McpReadinessFindingIds
{
    public const string EndpointNotTokenResource = "endpoint-not-token-resource";
    public const string NoPublicOrigin = "no-public-origin";
    public const string BackgroundJobsMissing = "background-jobs-missing";
    public const string RoleMissing = "role-missing";
    public const string RoleIncomplete = "role-incomplete";
    public const string RoleNotHeld = "role-not-held";
    public const string NoOAuthApplication = "no-oauth-application";
    public const string NoApprover = "no-approver";
    public const string OneApprover = "one-approver";
    public const string SelfApprovalOn = "self-approval-on";
    public const string ToolsSwitchedOff = "tools-switched-off";
}

// A check the user may not see, with the permission it needs
public class McpReadinessNotChecked
{
    // McpReadinessChecks: roles, approvers or oauth-applications
    public string Check { get; set; }

    public string Title { get; set; }

    public string Permission { get; set; }
}

public static class McpReadinessChecks
{
    public const string Roles = "roles";
    public const string Approvers = "approvers";
    public const string OAuthApplications = "oauth-applications";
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

    // platform:security:roles:delete
    public bool CanDeleteRoles { get; set; }

    // platform:security:oauth_applications:read
    public bool CanReadApplications { get; set; }

    // platform:security:oauth_applications:create and :update: a new application
    public bool CanRegisterApplications { get; set; }

    // platform:security:oauth_applications:update: an endpoint added to an application
    public bool CanUpdateApplications { get; set; }

    // platform:security:oauth_applications:delete
    public bool CanDeleteApplications { get; set; }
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

    // The role to send to PUT api/platform/security/roles to create it; null when a platform role covers it or was made for
    // it. A new id, so a name another role has is refused instead of changing that role. It holds the permissions the
    // platform knows, granted globally.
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

    public McpSetupEndpoint Endpoint { get; set; }

    // registered, other-endpoint or not-registered (McpSetupAgentClientStates)
    public string State { get; set; }

    // The applications that list the endpoint, with the client ids to hand out (registered), or the ones the endpoint can be
    // added to (other-endpoint)
    public IList<McpSetupAgentApplication> Applications { get; set; } = [];

    // The client id the agent enters: of the first application that lists the endpoint (registered), or of the one the
    // endpoint is added to (other-endpoint); null until the agent kind is registered
    public string ClientId { get; set; }

    // The application to send to POST api/platform/oauthapps: a new one (not-registered), or a stored one with the
    // endpoint added (other-endpoint). It never holds a client secret.
    public OpenIddictApplicationDescriptor Payload { get; set; }
}

// An OAuth application of a kind of agent, as stored
public class McpSetupAgentApplication
{
    public string ClientId { get; set; }

    public string DisplayName { get; set; }

    // The addresses it may get tokens for (its resource permissions): MCP endpoints of this platform, or of others
    public IList<string> Resources { get; set; } = [];
}

public class McpSetupScopeTools
{
    public string ScopeName { get; set; }

    public IList<string> Tools { get; set; } = [];
}
