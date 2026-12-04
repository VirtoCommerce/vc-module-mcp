using System.Threading;
using System.Threading.Tasks;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.Platform.Core.Jobs;

namespace VirtoCommerce.MCP.Core.Extensions;

public static class McpJobExecutionContextExtensions
{
    // Does nothing in a job without the MCP module's tracking, whose context keeps no result.
    public static Task SetMcpJobResultAsync(this IJobExecutionContext context, object result, CancellationToken cancellationToken = default)
    {
        return context is IMcpJobResultContext results ? results.SetResultAsync(result, cancellationToken) : Task.CompletedTask;
    }
}
