using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core.Attributes;

namespace VirtoCommerce.MCP.Tests.Testing;

// A tool that starts background jobs and names no scope: no scope shows it, so the checks leave it out
[McpServerToolType]
public sealed class ScopelessJobTools
{
    [McpServerTool(Name = "start_scopeless_job"), McpRequiresBackgroundJobs]
    public static string StartScopelessJob()
    {
        return "started";
    }
}
