using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core.Attributes;

namespace VirtoCommerce.MCP.Tests.Testing;

// A tool that needs a permission in another scope: the admin scope does not show it, so no role there has to open it
[McpServerToolType]
[McpScope("other")]
public sealed class OtherScopeTools
{
    [McpServerTool(Name = "archive_items"), Authorize(FixtureTools.UpdatePermission)]
    public static string ArchiveItems()
    {
        return "archived";
    }
}
