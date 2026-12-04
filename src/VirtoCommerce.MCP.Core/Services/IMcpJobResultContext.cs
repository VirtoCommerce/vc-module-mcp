using System.Threading;
using System.Threading.Tasks;

namespace VirtoCommerce.MCP.Core.Services;

// The result of an MCP job. The IJobExecutionContext that the handler of a tool's job gets also implements this
// interface, so the handler can record what the job did, such as its counts and every item it refused, and
// get_job_status returns it, shortened when it is long (IMcpJsonShortener). A handler records it through the
// SetMcpJobResultAsync extension of its job context (McpJobExecutionContextExtensions), which does nothing outside an MCP
// job. It records the result before it reports progress, as a progress save writes the result recorded so far.
public interface IMcpJobResultContext
{
    // Replaces the job's result with the object, serialized as tool answers are; null removes it. It is saved with the
    // job's next progress save and when the job ends, also when the job fails or is canceled, so a partial result is kept.
    Task SetResultAsync(object result, CancellationToken cancellationToken = default);
}
