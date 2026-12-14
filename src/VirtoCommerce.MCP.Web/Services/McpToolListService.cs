using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Web.Filters;
using VirtoCommerce.MCP.Web.Models;

namespace VirtoCommerce.MCP.Web.Services;

// The tools a user sees in tools/list of a scope, worked out as the endpoint works them out: the tools the scope serves
// (McpToolCatalog), switched on (IMcpToolAvailabilityService), the first registration of a name (as the session's tool
// collection keeps it), and listed for the user (McpToolAuthorizationService.IsListedAsync). Agent setup lists with it
// what a role opens.
public class McpToolListService(
    McpToolCatalog toolCatalog,
    IMcpToolAvailabilityService toolAvailabilityService,
    McpToolAuthorizationService toolAuthorizationService)
{
    public virtual async Task<McpToolList> GetToolsAsync(ClaimsPrincipal user, McpScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var disabledToolNames = await toolAvailabilityService.GetDisabledToolNamesAsync(new McpToolAvailabilityContext(scope.Name, user: user));
        var isApprover = await toolAuthorizationService.IsApproverAsync(user, scope);
        var served = toolCatalog.GetTools(scope).Where(x => McpScopeSessionConfigurator.IsVisible(x, scope)).ToList();
        var enabled = served.Where(x => !McpToolAvailabilityService.IsDisabled(disabledToolNames, x.ProtocolTool.Name));
        var disabled = served.Where(x => McpToolAvailabilityService.IsDisabled(disabledToolNames, x.ProtocolTool.Name));

        var result = new McpToolList
        {
            Listed = await GetListedAsync(user, isApprover, enabled),
        };
        result.SwitchedOff = (await GetListedAsync(user, isApprover, disabled))
            .Where(x => result.Listed.All(listed => listed.ProtocolTool.Name != x.ProtocolTool.Name))
            .ToList();

        return result;
    }

    // The tools of the user, one per name, the first registration of each, sorted by name.
    protected virtual async Task<IList<McpServerTool>> GetListedAsync(ClaimsPrincipal user, bool isApprover, IEnumerable<McpServerTool> tools)
    {
        var result = new List<McpServerTool>();

        foreach (var tool in tools.DistinctBy(x => x.ProtocolTool.Name, StringComparer.Ordinal))
        {
            if (await toolAuthorizationService.IsListedAsync(user, tool, isApprover))
            {
                result.Add(tool);
            }
        }

        return result.OrderBy(x => x.ProtocolTool.Name, StringComparer.Ordinal).ToList();
    }
}
