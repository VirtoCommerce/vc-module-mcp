using System.Security.Claims;
using System.Threading.Tasks;
using ModelContextProtocol;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.Platform.Core.Common;

namespace VirtoCommerce.MCP.Core.Extensions;

public static class McpUserPrincipalFactoryExtensions
{
    // The requester of an approved change that another user, the approver, approved and runs: the change then does only
    // what both may do. Null without a requester, or when the approver requested the change: the approver's access alone
    // decides. A requester who no longer exists or is locked out refuses the run with an McpException.
    public static async Task<ClaimsPrincipal> CreateRequesterAsync(this IMcpUserPrincipalFactory factory, string requesterId, string approverId)
    {
        if (string.IsNullOrEmpty(requesterId) || requesterId.EqualsIgnoreCase(approverId))
        {
            return null;
        }

        return await factory.CreateAsync(requesterId)
            ?? throw new McpException("The user who requested the change no longer exists or is locked out.");
    }
}
