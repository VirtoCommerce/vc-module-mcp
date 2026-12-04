using System.Threading;
using System.Threading.Tasks;

namespace VirtoCommerce.MCP.Core.Services;

// The job context of a tracked MCP job implements it; a handler calls SetMcpJobResultAsync. Record the result before
// reporting progress: a progress save writes the result recorded so far.
public interface IMcpJobResultContext
{
    // Null removes it. Saved with the next progress save and when the job ends, even if it fails or is canceled.
    Task SetResultAsync(object result, CancellationToken cancellationToken = default);
}
