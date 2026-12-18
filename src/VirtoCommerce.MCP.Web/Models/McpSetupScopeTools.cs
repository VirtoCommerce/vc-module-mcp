using System.Collections.Generic;

namespace VirtoCommerce.MCP.Web.Models;

public class McpSetupScopeTools
{
    public string ScopeName { get; set; }

    public IList<string> Tools { get; set; } = [];
}
