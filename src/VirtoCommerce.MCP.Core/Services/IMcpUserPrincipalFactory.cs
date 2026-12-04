using System.Security.Claims;
using System.Threading.Tasks;

namespace VirtoCommerce.MCP.Core.Services;

// The principal of a platform user other than the one making the request, with the roles and permissions a sign-in gives
// them: the requester of a pending change, whose access is checked again when the change is approved, or the user a job
// runs as, outside any request. The MCP module registers it; a toolset takes it from DI.
public interface IMcpUserPrincipalFactory
{
    // Null when the user does not exist or is locked out.
    Task<ClaimsPrincipal> CreateAsync(string userId);
}
