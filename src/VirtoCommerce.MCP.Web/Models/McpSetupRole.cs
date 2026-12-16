using System.Collections.Generic;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.MCP.Web.Models;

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
