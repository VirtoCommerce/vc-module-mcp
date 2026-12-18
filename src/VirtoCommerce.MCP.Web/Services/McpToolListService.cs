using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Web.Models;
using VirtoCommerce.Platform.Core.Common;

namespace VirtoCommerce.MCP.Web.Services;

// The tools a user sees in tools/list of a scope, worked out as the endpoint works them out: the tools a session of the
// scope holds (McpToolCatalog.GetSessionTools), switched on (IMcpToolAvailabilityService), and listed for the user
// (McpToolAuthorizationService.IsListedAsync). Agent setup lists with it what a role opens.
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

        // By whether the tool is switched off
        var tools = toolCatalog.GetSessionTools(scope).ToLookup(x => McpToolAvailabilityService.IsDisabled(disabledToolNames, x.ProtocolTool.Name));

        var result = AbstractTypeFactory<McpToolList>.TryCreateInstance();
        result.Listed = await GetListedAsync(user, isApprover, tools[false]);
        result.SwitchedOff = await GetListedAsync(user, isApprover, tools[true]);

        return result;
    }

    // The tools listed for the user, sorted by name.
    protected virtual async Task<IList<McpServerTool>> GetListedAsync(ClaimsPrincipal user, bool isApprover, IEnumerable<McpServerTool> tools)
    {
        var result = new List<McpServerTool>();

        foreach (var tool in tools)
        {
            if (await toolAuthorizationService.IsListedAsync(user, tool, isApprover))
            {
                result.Add(tool);
            }
        }

        return result.OrderBy(x => x.ProtocolTool.Name, StringComparer.Ordinal).ToList();
    }
}
