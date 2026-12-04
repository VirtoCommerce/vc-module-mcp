using System.Threading;
using System.Threading.Tasks;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.Platform.Core.Jobs;

namespace VirtoCommerce.MCP.Core.Extensions;

public static class McpJobExecutionContextExtensions
{
    // Records the result of a tool's job (IMcpJobResultContext): get_job_status returns it, shortened when it is long
    // (IMcpJsonShortener). A context of a job that runs without the MCP module's tracking keeps no result, and the call
    // does nothing.
    public static Task SetMcpJobResultAsync(this IJobExecutionContext context, object result, CancellationToken cancellationToken = default)
    {
        return context is IMcpJobResultContext results ? results.SetResultAsync(result, cancellationToken) : Task.CompletedTask;
    }
}
