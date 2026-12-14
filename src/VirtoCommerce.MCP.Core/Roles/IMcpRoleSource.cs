using System.Collections.Generic;

namespace VirtoCommerce.MCP.Core.Roles;

// Additions known only at run time, such as the permissions of the parts other modules plug into a module's setup.
public interface IMcpRoleSource
{
    IEnumerable<McpRoleAddition> GetAdditions();
}
