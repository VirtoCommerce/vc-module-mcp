using System.Collections.Generic;

namespace VirtoCommerce.MCP.Core.Roles;

// The permissions a module adds to a role another module declares, such as Inventory's to the catalog manager. An
// addition to a role no installed module declares is dropped.
public class McpRoleAddition
{
    public string RoleId { get; set; }

    // The module that adds the permissions; null when a source does not know it, such as for the parts of a setup.
    public string ModuleId { get; set; }

    public IList<McpRolePermission> Permissions { get; set; } = [];
}
