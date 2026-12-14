using System;

namespace VirtoCommerce.MCP.Core.Attributes;

// A tool that starts its work as a platform background job (IMcpJobDispatcher). Without the VirtoCommerce.BackgroundJobs
// module it answers that background jobs are not available, and Agent setup tells an administrator so. On a class, every
// tool of the class starts jobs. McpToolsetConventions requires it on every tool that takes IMcpJobDispatcher.
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class McpRequiresBackgroundJobsAttribute : Attribute
{
}
