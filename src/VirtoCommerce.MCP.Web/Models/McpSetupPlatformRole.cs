using System.Collections.Generic;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.MCP.Web.Models;

public class McpSetupPlatformRole
{
    public string Id { get; set; }

    public string Name { get; set; }

    // true: it holds every permission of the declared role; false: it was made for it and lacks MissingPermissions
    public bool Covers { get; set; }

    // The holders who may sign in: all but the locked-out ones
    public int HolderCount { get; set; }

    // How many permissions it holds besides the declared role's
    public int OtherPermissionCount { get; set; }

    // The declared role's permissions it holds limited to some stores or catalogs
    public IList<string> LimitedPermissions { get; set; } = [];

    public IList<string> MissingPermissions { get; set; } = [];

    // For a role that lacks permissions: the role as stored, its permissions and their limits kept, with the missing ones
    // added, for PUT api/platform/security/roles
    public Role UpdatePayload { get; set; }
}
