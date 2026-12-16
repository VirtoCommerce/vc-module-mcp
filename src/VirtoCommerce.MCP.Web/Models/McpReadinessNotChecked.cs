namespace VirtoCommerce.MCP.Web.Models;

// A check the user may not see, with the permission it needs
public class McpReadinessNotChecked
{
    // McpReadinessChecks: roles, approvers or oauth-applications
    public string Check { get; set; }

    public string Title { get; set; }

    public string Permission { get; set; }
}
