namespace VirtoCommerce.MCP.Web.Models;

// An endpoint to hand out, and whether the platform issues tokens for it
public class McpReadinessEndpoint : McpSetupEndpoint
{
    // Whether Authorization:Resources lists it, so that the platform issues tokens for it
    public bool IsTokenResource { get; set; }
}
