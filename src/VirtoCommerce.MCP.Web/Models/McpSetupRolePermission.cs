namespace VirtoCommerce.MCP.Web.Models;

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
