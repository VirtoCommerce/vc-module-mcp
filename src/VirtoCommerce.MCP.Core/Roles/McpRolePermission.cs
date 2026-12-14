using System;

namespace VirtoCommerce.MCP.Core.Roles;

// A permission of a declared role, with the reason the role needs it.
public class McpRolePermission : ICloneable
{
    // A platform permission, such as "store:read".
    public string Name { get; set; }

    // The module that adds the permission to the role. Without it, the module of the role or of the addition; for an
    // addition without a module either, such as a part of another module's setup, the module that registered the
    // permission.
    public string ModuleId { get; set; }

    // Why the role needs the permission, in one sentence, such as "Store's tools read and change stores".
    public string Reason { get; set; }

    public virtual object Clone()
    {
        return MemberwiseClone();
    }
}
