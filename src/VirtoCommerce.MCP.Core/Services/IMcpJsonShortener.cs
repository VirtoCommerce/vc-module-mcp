using System.Text.Json.Nodes;
using VirtoCommerce.MCP.Core.Models;

namespace VirtoCommerce.MCP.Core.Services;

// Shortens long JSON for agents, with a note on what was shortened (null when nothing was). A seam for solutions, which
// replace it in DI; what is stored is never changed.
public interface IMcpJsonShortener
{
    // isApprover: the reader may review this change in Agent approvals, where its arguments are whole.
    (JsonNode Arguments, string Note) ShortenArguments(McpPendingChange change, bool isApprover);

    (JsonNode Result, string Note) ShortenResult(McpJob job);
}
