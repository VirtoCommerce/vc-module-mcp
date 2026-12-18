using System.Collections.Generic;

namespace VirtoCommerce.MCP.Web.Models;

// What Agent setup shows: the roles the installed modules declare, the OAuth applications of the agents, and the tools no
// declared role opens. Every value comes from here; the screen only sends the payloads to the platform's own endpoints.
public class McpSetup
{
    public McpSetupRights Rights { get; set; }

    // The roles a platform role covers or was made for, then the missing ones; each by name
    public IList<McpSetupRole> Roles { get; set; } = [];

    // Per MCP endpoint and kind of agent, by agent and then by endpoint; empty when the user may not read the OAuth
    // applications
    public IList<McpSetupAgentClient> AgentClients { get; set; } = [];

    public IList<McpSetupScopeTools> ToolsWithoutRole { get; set; } = [];

    // Whether the platform is ready for agents
    public McpReadiness Readiness { get; set; }
}
