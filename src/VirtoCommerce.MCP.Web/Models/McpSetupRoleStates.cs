namespace VirtoCommerce.MCP.Web.Models;

public static class McpSetupRoleStates
{
    // A platform role holds every permission of the declared role.
    public const string Covered = "covered";

    // A platform role made for the declared role, which holds the permissions its module declares or has its name, lacks
    // some of its permissions.
    public const string Incomplete = "incomplete";

    public const string Missing = "missing";
}
