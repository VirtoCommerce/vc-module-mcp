using System;
using System.Collections.Generic;
using System.Linq;

namespace VirtoCommerce.MCP.Core.Roles;

// A declared role with every permission the installed modules give it.
public class McpAssembledRole
{
    public McpRole Role { get; set; }

    // Each permission once per module that adds it: the role's own first, then the additions.
    public IList<McpRolePermission> Permissions { get; set; } = [];

    public virtual IList<string> GetPermissionNames()
    {
        return Permissions
            .Select(x => x.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
