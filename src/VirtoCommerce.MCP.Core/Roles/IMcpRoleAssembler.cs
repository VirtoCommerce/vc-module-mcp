using System.Collections.Generic;

namespace VirtoCommerce.MCP.Core.Roles;

// The roles the installed modules declare, each with the permissions the installed modules add to it.
public interface IMcpRoleAssembler
{
    IList<McpAssembledRole> GetRoles();

    // Null when no installed module declares the role.
    McpAssembledRole GetRole(string roleId);
}
