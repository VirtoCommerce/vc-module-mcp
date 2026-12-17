namespace VirtoCommerce.MCP.Core.Models;

// A step of How to connect: what the user does in an agent to connect it (McpAgentClientPreset.ConnectSteps).
public class McpAgentConnectStep
{
    // A translation key of the Admin Shell, whose text shows {url}, {clientId} and the names to type as code, or plain
    // text, in which Agent setup fills in {url}, {clientId} and {redirectUris}.
    public string Text { get; set; }

    // A command or a file to copy, shown under the text, in which Agent setup fills in {url}, {clientId}, {callbackPort}
    // (the port of the kind's first redirect URI) and {server} (the name of the MCP server in the agent).
    public string Code { get; set; }
}
