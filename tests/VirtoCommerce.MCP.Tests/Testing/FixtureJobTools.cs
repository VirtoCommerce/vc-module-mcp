using System.ComponentModel;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Attributes;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;

namespace VirtoCommerce.MCP.Tests.Testing;

// Bulk tools that start background jobs, marked on the class.
[McpServerToolType]
[McpScope(McpScopes.Admin)]
[McpRequiresBackgroundJobs]
public sealed class FixtureJobTools(IMcpJobDispatcher jobDispatcher)
{
    [McpServerTool(Name = "export_items", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Export the items by a background job.")]
    [Authorize(FixtureTools.ReadPermission)]
    public Task<McpJobHandle> ExportItems(RequestContext<CallToolRequestParams> context, [Description("Preview only.")] bool dryRun = false) =>
        jobDispatcher.EnqueueAsync<FixtureStore>(context, new { dryRun }, new McpJobRequest { Title = "Export the items" });
}
