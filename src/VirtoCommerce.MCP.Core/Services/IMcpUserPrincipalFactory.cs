using System.Security.Claims;
using System.Threading.Tasks;

namespace VirtoCommerce.MCP.Core.Services;

// The principal a sign-in gives a user other than the caller: a change's requester, or the user a job runs as.
public interface IMcpUserPrincipalFactory
{
    // Null when the user does not exist or is locked out.
    Task<ClaimsPrincipal> CreateAsync(string userId);
}
