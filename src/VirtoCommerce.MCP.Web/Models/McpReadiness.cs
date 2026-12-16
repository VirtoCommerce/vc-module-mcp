using System.Collections.Generic;
using VirtoCommerce.MCP.Core.Models;

namespace VirtoCommerce.MCP.Web.Models;

// Whether the platform is ready for agents: the endpoints to hand out, what is still missing, and the checks left out for a
// user who may not read their data in Security.
public class McpReadiness
{
    // No critical finding among the checks made
    public bool Ready { get; set; }

    public IList<McpReadinessEndpoint> Endpoints { get; set; } = [];

    // Critical first
    public IList<McpFinding> Findings { get; set; } = [];

    public IList<McpReadinessNotChecked> NotChecked { get; set; } = [];
}
