namespace VirtoCommerce.MCP.Web.Models;

public class McpSetupEndpoint
{
    public string Title { get; set; }

    // The address to hand out
    public string Url { get; set; }

    // The name of the endpoint's server in an agent, the one How to connect gives: each endpoint has its own, so that an
    // agent connected to several endpoints keeps them apart
    public string ServerName { get; set; }
}
