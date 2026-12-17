using System.Collections.Generic;

namespace VirtoCommerce.MCP.Core.Models;

// A kind of agent Agent setup registers OAuth applications for, such as ChatGPT. A module or a solution adds a kind
// with AddMcpAgentClientPreset.
public class McpAgentClientPreset
{
    // A stable key, such as "chatgpt".
    public string Id { get; set; }

    // The display name of the application, such as "ChatGPT": the agent shows it on the consent page.
    public string Title { get; set; }

    // Where the agent receives the result of the sign-in.
    public IList<string> RedirectUris { get; set; } = [];

    // What the user does in the agent to connect it, in order: Agent setup's How to connect shows them with the endpoint
    // and the client id filled in, and a generic step for a kind without steps.
    public IList<McpAgentConnectStep> ConnectSteps { get; set; } = [];
}
