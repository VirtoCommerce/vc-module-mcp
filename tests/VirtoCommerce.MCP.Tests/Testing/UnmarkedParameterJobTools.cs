using System.ComponentModel;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Attributes;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;

namespace VirtoCommerce.MCP.Tests.Testing;

// A bulk tool that takes the dispatcher as an argument, without [McpRequiresBackgroundJobs].
[McpServerToolType]
[McpScope(McpScopes.Admin)]
public static class UnmarkedParameterJobTools
{
    [McpServerTool(Name = "import_things", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Import things by a background job.")]
    [McpAnyUser]
    public static Task<McpJobHandle> ImportThings(RequestContext<CallToolRequestParams> context, IMcpJobDispatcher jobDispatcher, bool dryRun = false) =>
        jobDispatcher.EnqueueAsync<FixtureStore>(context, new { dryRun }, new McpJobRequest { Title = "Import things" });
}
