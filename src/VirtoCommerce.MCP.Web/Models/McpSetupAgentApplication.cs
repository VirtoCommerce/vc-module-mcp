using System.Collections.Generic;

namespace VirtoCommerce.MCP.Web.Models;

// An OAuth application of a kind of agent, as stored
public class McpSetupAgentApplication
{
    public string ClientId { get; set; }

    public string DisplayName { get; set; }

    // The addresses it may get tokens for (its resource permissions): MCP endpoints of this platform, or of others
    public IList<string> Resources { get; set; } = [];
}
