using System;
using System.Collections.Generic;
using System.Linq;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.MCP.Core.Roles;

// Assembles the roles from what the installed modules registered: their declarations (AddMcpRole), their additions
// (AddMcpRolePermissions) and their sources (AddMcpRoleSource). The last declaration of an id wins, which is how a
// solution replaces a role. An addition to a role no installed module declares is dropped: that module is not
// installed. The permissions registrar is optional, so that a module's tests assemble roles without the platform; it
// gives the module of a permission whose adding module is not known.
public class McpRoleAssembler(
    IEnumerable<McpRole> roles,
    IEnumerable<McpRoleAddition> additions,
    IEnumerable<IMcpRoleSource> sources,
    IPermissionsRegistrar permissionsRegistrar = null)
    : IMcpRoleAssembler
{
    public virtual IList<McpAssembledRole> GetRoles()
    {
        var allAdditions = additions.Concat(sources.SelectMany(x => x.GetAdditions())).ToList();
        var permissionModules = GetPermissionModules();

        return roles
            .GroupBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Last())
            .Select(role => Assemble(role, allAdditions.Where(x => string.Equals(x.RoleId, role.Id, StringComparison.OrdinalIgnoreCase)), permissionModules))
            .ToList();
    }

    public virtual McpAssembledRole GetRole(string roleId)
    {
        return GetRoles().FirstOrDefault(x => string.Equals(x.Role.Id, roleId, StringComparison.OrdinalIgnoreCase));
    }

    // The role's own permissions first, then the additions; a permission once per module that adds it.
    protected virtual McpAssembledRole Assemble(McpRole role, IEnumerable<McpRoleAddition> roleAdditions, IReadOnlyDictionary<string, string> permissionModules)
    {
        var result = AbstractTypeFactory<McpAssembledRole>.TryCreateInstance();
        result.Role = role;

        var permissions = role.Permissions
            .Select(x => (Permission: x, ModuleId: x.ModuleId ?? role.ModuleId))
            .Concat(roleAdditions.SelectMany(addition => addition.Permissions.Select(x => (Permission: x, ModuleId: x.ModuleId ?? addition.ModuleId))));

        foreach (var (permission, moduleId) in permissions)
        {
            var addingModuleId = moduleId ?? permissionModules.GetValueOrDefault(permission.Name);
            if (!result.Permissions.Any(x => string.Equals(x.Name, permission.Name, StringComparison.OrdinalIgnoreCase) &&
                                             string.Equals(x.ModuleId, addingModuleId, StringComparison.OrdinalIgnoreCase)))
            {
                var copy = permission.CloneTyped();
                copy.ModuleId = addingModuleId;
                result.Permissions.Add(copy);
            }
        }

        return result;
    }

    // The module that registered each permission; the platform's own permissions have none.
    protected virtual IReadOnlyDictionary<string, string> GetPermissionModules()
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var permission in permissionsRegistrar?.GetAllPermissions() ?? [])
        {
            result.TryAdd(permission.Name, permission.ModuleId);
        }

        return result;
    }
}
