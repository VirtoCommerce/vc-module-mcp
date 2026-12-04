using System.Security.Claims;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.Platform.Core;
using Xunit;

namespace VirtoCommerce.MCP.Tests;

[Trait("Category", "Unit")]
public class McpClaimsPrincipalExtensionsTests
{
    private const string Permission = "marketing:read";
    private const string StoreScope = "MarketingStoreSelectedScope";
    private const string ScopedClaim = Permission + "|[{\"Type\":\"MarketingStoreSelectedScope\",\"Scope\":\"B2B-store\"}]";

    [Fact]
    public void GetMcpPermissionGrant_Should_ReturnNull_When_ThePermissionIsNotGranted()
    {
        // Arrange
        var user = CreateUser("marketing:update");

        // Act & Assert
        Assert.Null(user.GetMcpPermissionGrant(Permission));
    }

    [Fact]
    public void GetMcpPermissionGrant_Should_BeGlobal_For_ABarePermissionClaim()
    {
        // Arrange
        var user = CreateUser(Permission);

        // Act
        var grant = user.GetMcpPermissionGrant(Permission);

        // Assert
        Assert.True(grant.IsGlobal);
        Assert.Empty(grant.GetScopeValues(StoreScope));
        Assert.True(grant.Allows(StoreScope, "any-store"));
    }

    [Fact]
    public void GetMcpPermissionGrant_Should_ReturnTheScopes_Of_AScopedPermissionClaim()
    {
        // Arrange
        var user = CreateUser(
            Permission + "|[{\"Type\":\"MarketingStoreSelectedScope\",\"Scope\":\"B2B-store\"}]",
            Permission + "|[{\"Type\":\"MarketingStoreSelectedScope\",\"Scope\":\"Electronics\"}]");

        // Act
        var grant = user.GetMcpPermissionGrant(Permission);

        // Assert
        Assert.False(grant.IsGlobal);
        Assert.Equal(["B2B-store", "Electronics"], grant.GetScopeValues(StoreScope));
        Assert.True(grant.Allows(StoreScope, "electronics"));
        Assert.False(grant.Allows(StoreScope, "Fashion"));
    }

    [Fact]
    public void GetMcpPermissionGrant_Should_NotBeGlobal_When_TheScopesCannotBeRead()
    {
        // Arrange
        var user = CreateUser(Permission + "|not json");

        // Act
        var grant = user.GetMcpPermissionGrant(Permission);

        // Assert
        Assert.False(grant.IsGlobal);
        Assert.Empty(grant.GetScopeValues(StoreScope));
    }

    [Fact]
    public void GetMcpPermissionGrant_Should_BeGlobal_For_AnAdministrator()
    {
        // Arrange
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Role, PlatformConstants.Security.SystemRoles.Administrator)], "test");

        // Act
        var grant = new ClaimsPrincipal(identity).GetMcpPermissionGrant(Permission);

        // Assert
        Assert.True(grant.IsGlobal);
    }

    // A global grant allows every value of the scope type; a scoped grant only its own values, in any case.
    [Theory]
    [InlineData(Permission, "B2B-store", true)]
    [InlineData(Permission, "Fashion", true)]
    [InlineData(ScopedClaim, "b2b-STORE", true)]
    [InlineData(ScopedClaim, "Fashion", false)]
    [InlineData("marketing:update", "B2B-store", false)]
    public void IsGranted_Should_AllowTheValuesOfTheGrant(string permissionClaim, string store, bool expected)
    {
        // Arrange
        var user = CreateUser(permissionClaim);

        // Act
        var result = user.IsGranted(Permission, StoreScope, store);

        // Assert
        Assert.Equal(expected, result);
    }

    // A permission whose module cannot limit it is checked without a scope type: only a global grant counts.
    [Theory]
    [InlineData(Permission, true)]
    [InlineData(ScopedClaim, false)]
    public void IsGranted_Should_CountOnlyAGlobalGrant_When_ThePermissionHasNoScopeType(string permissionClaim, bool expected)
    {
        // Arrange
        var user = CreateUser(permissionClaim);

        // Act & Assert
        Assert.Equal(expected, user.IsGranted(Permission, scopeType: null, scopeValue: "B2B-store"));
        Assert.Equal(expected, user.IsGranted(Permission, scopeType: string.Empty, scopeValue: null));
    }

    [Fact]
    public void IsGranted_Should_AllowEveryValue_To_AnAdministrator()
    {
        // Arrange
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, PlatformConstants.Security.SystemRoles.Administrator)], "test"));

        // Act & Assert
        Assert.True(user.IsGranted(Permission, StoreScope, "Fashion"));
        Assert.True(user.IsGranted(Permission, scopeType: null, scopeValue: null));
    }

    [Fact]
    public void IsGranted_Should_BeFalse_Without_AUserOrAPermission()
    {
        // Act & Assert
        Assert.False(((ClaimsPrincipal)null).IsGranted(Permission, StoreScope, "B2B-store"));
        Assert.False(CreateUser(Permission).IsGranted(permission: null, StoreScope, "B2B-store"));
    }

    private static ClaimsPrincipal CreateUser(params string[] permissionClaims)
    {
        var identity = new ClaimsIdentity("test");
        foreach (var claim in permissionClaims)
        {
            identity.AddClaim(new Claim(PlatformConstants.Security.Claims.PermissionClaimType, claim));
        }

        return new ClaimsPrincipal(identity);
    }
}
