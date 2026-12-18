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

// A bulk tool that takes the dispatcher as an argument, marked on the method.
[McpServerToolType]
[McpScope(McpScopes.Admin)]
public static class FixtureMethodJobTools
{
    [McpServerTool(Name = "import_items", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Import items by a background job.")]
    [Authorize(FixtureTools.UpdatePermission)]
    [McpRequiresBackgroundJobs]
    public static Task<McpJobHandle> ImportItems(RequestContext<CallToolRequestParams> context, IMcpJobDispatcher jobDispatcher, [Description("Preview only.")] bool dryRun = false) =>
        jobDispatcher.EnqueueAsync<FixtureStore>(context, new { dryRun }, new McpJobRequest { Title = "Import items" });
}
