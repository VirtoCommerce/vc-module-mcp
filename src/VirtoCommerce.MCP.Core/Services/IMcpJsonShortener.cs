using System.Text.Json.Nodes;
using VirtoCommerce.MCP.Core.Models;

namespace VirtoCommerce.MCP.Core.Services;

// The JSON an agent reads whole only up to a limit: the arguments of a pending change, as the approval tools show them,
// and the result of a job, as get_job_status shows it. Each comes shortened when it is long, with a note that says what
// was shortened (null when nothing was). A solution replaces it in DI to show them its own way; what is stored is never
// changed.
public interface IMcpJsonShortener
{
    // isApprover: the reader may review the change in Agent approvals, where its arguments are whole, so the note says so.
    (JsonNode Arguments, string Note) ShortenArguments(McpPendingChange change, bool isApprover);

    (JsonNode Result, string Note) ShortenResult(McpJob job);
}
