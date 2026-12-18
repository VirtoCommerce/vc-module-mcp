using System.Collections.Generic;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.MCP.Web.Models;

// What Agent setup has read, for the readiness check, which reads none of it again.
public class McpReadinessContext
{
    // The declared roles with their platform roles and holders; their state is null when the user may not read roles
    public IList<McpSetupRole> Roles { get; set; } = [];

    // The MCP endpoints, as Agent setup offers them to the agents' applications
    public IList<McpSetupEndpoint> Endpoints { get; set; } = [];

    // The platform's roles with their permissions; null when the user may not read them (platform:security:read), and then
    // the roles and their approvers are not checked
    public IList<Role> PlatformRoles { get; set; }

    // The addresses the applications an administrator registered for agents may get tokens for; null when the user may
    // not read the applications
    public ISet<string> ApplicationResources { get; set; }
}
