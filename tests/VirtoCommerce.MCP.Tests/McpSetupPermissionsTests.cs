using VirtoCommerce.MCP.Core.Models;
using Xunit;

namespace VirtoCommerce.MCP.Tests;

// The permissions a role for a setup holds of one of its parts (IMcpRoleSource).
[Trait("Category", "Unit")]
public class McpSetupPermissionsTests
{
    // Reading, changing and setting the part up, each once whatever its case: a part whose Create is its Update, as
    // Payment's is, gives two. ScopeType names a permission scope, not a permission.
    [Fact]
    public void GetPermissionNames_Should_GiveReadUpdateAndCreate_EachOnce()
    {
        // Arrange
        var permissions = new McpSetupPermissions { Read = "payment:read", Update = "payment:update", Create = "PAYMENT:UPDATE", ScopeType = "StoreSelectedScope" };

        // Act
        var names = permissions.GetPermissionNames();

        // Assert
        Assert.Equal(["payment:read", "payment:update"], names);
    }

    [Fact]
    public void GetPermissionNames_Should_LeaveOut_WhatThePartDoesNotName()
    {
        // Arrange
        var permissions = new McpSetupPermissions { Read = "pricing:read", Update = string.Empty };

        // Act
        var names = permissions.GetPermissionNames();

        // Assert
        Assert.Equal(["pricing:read"], names);
    }
}
