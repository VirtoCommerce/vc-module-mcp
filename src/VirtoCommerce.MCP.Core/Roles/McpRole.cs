using System.Collections.Generic;

namespace VirtoCommerce.MCP.Core.Roles;

// A role a module declares for one kind of work through an AI agent, such as the store administrator. Agent setup
// creates it as a platform role with the permissions the installed modules assemble for it (IMcpRoleAssembler).
public class McpRole
{
    // A stable key, such as "store-administrator", that the additions of other modules name. It is never shown.
    public string Id { get; set; }

    // The module that declares the role, such as "VirtoCommerce.Store".
    public string ModuleId { get; set; }

    // The name and the description of the platform role Agent setup creates, in the product's terms.
    public string Name { get; set; }

    public string Description { get; set; }

    // The scope where the people of the role connect their agents: Agent setup lists the tools the role opens there.
    public string ScopeName { get; set; } = McpScopes.Admin;

    // The declaring module's own permissions. Agent setup finds a platform role made for this one by them, or by its name.
    public IList<McpRolePermission> Permissions { get; set; } = [];
}
