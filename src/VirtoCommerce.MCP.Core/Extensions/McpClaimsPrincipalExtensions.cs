using System;
using System.Linq;
using System.Security.Claims;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.Platform.Core;
using VirtoCommerce.Platform.Core.Security;

namespace VirtoCommerce.MCP.Core.Extensions;

public static class McpClaimsPrincipalExtensions
{
    private const char ScopeSeparator = '|';

    // How the permission is granted to the user, or null when it is not granted. A permission claim is either the bare
    // permission name (global) or the name followed by '|' and the JSON array of its scopes. The scopes are read as
    // type and value only, so a tool does not depend on the scope classes of the module that defines them.
    public static McpPermissionGrant GetMcpPermissionGrant(this ClaimsPrincipal user, string permission)
    {
        if (user == null || string.IsNullOrEmpty(permission))
        {
            return null;
        }

        if (user.IsInRole(PlatformConstants.Security.SystemRoles.Administrator))
        {
            return new McpPermissionGrant { Permission = permission, IsGlobal = true };
        }

        McpPermissionGrant grant = null;

        foreach (var value in user.FindAll(PlatformConstants.Security.Claims.PermissionClaimType).Select(x => x.Value))
        {
            var separatorIndex = value.IndexOf(ScopeSeparator);
            var name = separatorIndex < 0 ? value : value[..separatorIndex];
            if (!string.Equals(name, permission, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            grant ??= new McpPermissionGrant { Permission = permission };

            if (separatorIndex < 0)
            {
                grant.IsGlobal = true;
                continue;
            }

            foreach (var scope in ParseScopes(value[(separatorIndex + 1)..]))
            {
                grant.Scopes.Add(scope);
            }
        }

        // A scoped claim that cannot be read grants no scope at all, never the global permission.
        return grant;
    }

    // Whether the user has the permission for a value of a permission scope, such as a store id of StoreSelectedScope:
    // granted globally, or for that value (McpPermissionGrant.Allows). A permission whose module cannot limit it, checked
    // without a scope type, counts only when it is granted globally.
    public static bool IsGranted(this ClaimsPrincipal user, string permission, string scopeType, string scopeValue)
    {
        var grant = user.GetMcpPermissionGrant(permission);

        return grant != null && (string.IsNullOrEmpty(scopeType) ? grant.IsGlobal : grant.Allows(scopeType, scopeValue));
    }

    // The user who signs in as this one (security:loginOnBehalf), or null when the user signed in as themselves.
    public static string GetMcpOperatorUserId(this ClaimsPrincipal user)
    {
        var operatorUserId = user?.FindFirst(PlatformConstants.Security.Claims.OperatorUserId)?.Value;

        return string.IsNullOrEmpty(operatorUserId) ? null : operatorUserId;
    }

    // Whether the user, or the operator signed in as the user, requested the change: an operator who impersonates
    // another approver must not approve their own change through them.
    public static bool HasRequested(this ClaimsPrincipal user, McpPendingChange change)
    {
        if (user == null || change == null || string.IsNullOrEmpty(change.RequestedByUserId))
        {
            return false;
        }

        return new[] { user.GetUserId(), user.GetMcpOperatorUserId() }
            .Any(x => !string.IsNullOrEmpty(x) && string.Equals(x, change.RequestedByUserId, StringComparison.OrdinalIgnoreCase));
    }

    private static McpPermissionScope[] ParseScopes(string json)
    {
        try
        {
            return JArray.Parse(json)
                .OfType<JObject>()
                .Select(x => new McpPermissionScope
                {
                    Type = (string)(x["Type"] ?? x["type"]),
                    Scope = (string)(x["Scope"] ?? x["scope"]),
                })
                .ToArray();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
