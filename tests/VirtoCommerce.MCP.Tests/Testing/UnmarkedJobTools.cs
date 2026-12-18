using System.ComponentModel;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Attributes;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;

namespace VirtoCommerce.MCP.Tests.Testing;

// A bulk tool whose class takes the dispatcher, without [McpRequiresBackgroundJobs].
[McpServerToolType]
[McpScope(McpScopes.Admin)]
public sealed class UnmarkedJobTools(IMcpJobDispatcher jobDispatcher)
{
    [McpServerTool(Name = "export_things", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Export things by a background job.")]
    [McpAnyUser]
    public Task<McpJobHandle> ExportThings(RequestContext<CallToolRequestParams> context, bool dryRun = false) =>
        jobDispatcher.EnqueueAsync<FixtureStore>(context, new { dryRun }, new McpJobRequest { Title = "Export things" });
}
