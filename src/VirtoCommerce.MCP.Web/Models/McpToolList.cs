using System.Collections.Generic;
using ModelContextProtocol.Server;

namespace VirtoCommerce.MCP.Web.Models;

// The tools a user sees in tools/list of a scope, and apart from them the ones the user would see if they were not
// switched off (MCP.Tools.Disabled).
public class McpToolList
{
    public IList<McpServerTool> Listed { get; set; } = [];

    public IList<McpServerTool> SwitchedOff { get; set; } = [];
}
