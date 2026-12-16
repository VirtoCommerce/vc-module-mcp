using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Roles;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Extensions;

[Trait("Category", "Unit")]
public class McpRoleRegistrationTests
{
    private const string RoleId = "catalog-manager";

    // The assembler resolves without the platform's permissions registrar, as in a module's tests.
    [Fact]
    public void AddMcpRole_AddMcpRolePermissions_AndAddMcpRoleSource_Should_FeedTheAssembler()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddTransient<IMcpRoleAssembler, McpRoleAssembler>();

        // Act
        services
            .AddMcpRole(new McpRole { Id = RoleId, ModuleId = "VirtoCommerce.Catalog", Permissions = [new McpRolePermission { Name = "catalog:read" }] })
            .AddMcpRolePermissions(RoleId, "VirtoCommerce.Inventory", new McpRolePermission { Name = "inventory:access", Reason = "The Inventory screen." })
            .AddMcpRoleSource<PricePartSource>();
        using var provider = services.BuildServiceProvider();

        // Assert
        var role = provider.GetRequiredService<IMcpRoleAssembler>().GetRole(RoleId);
        Assert.Equal(
            [("catalog:read", "VirtoCommerce.Catalog"), ("inventory:access", "VirtoCommerce.Inventory"), ("pricing:read", "VirtoCommerce.Pricing")],
            role.Permissions.Select(x => (x.Name, x.ModuleId)));
        Assert.Equal("The Inventory screen.", role.Permissions[1].Reason);
    }

    [Fact]
    public void AddMcpRole_Should_RequireAnId()
    {
        Assert.ThrowsAny<ArgumentException>(() => new ServiceCollection().AddMcpRole(new McpRole { Name = "No id" }));
    }

    [Fact]
    public void AddMcpRolePermissions_Should_RequireARoleId()
    {
        Assert.Throws<ArgumentException>(() => new ServiceCollection().AddMcpRolePermissions("", "VirtoCommerce.Inventory", new McpRolePermission { Name = "inventory:access" }));
    }

    [Fact]
    public void AddMcpAgentClientPreset_Should_RegisterThePreset_WithAnId()
    {
        // Arrange
        var services = new ServiceCollection();
        var preset = new McpAgentClientPreset { Id = "chatgpt", Title = "ChatGPT", RedirectUris = ["https://chatgpt.com/connector_platform_oauth_redirect"] };

        // Act
        services.AddMcpAgentClientPreset(preset);
        using var provider = services.BuildServiceProvider();

        // Assert
        Assert.Same(preset, Assert.Single(provider.GetServices<McpAgentClientPreset>()));
        Assert.ThrowsAny<ArgumentException>(() => services.AddMcpAgentClientPreset(new McpAgentClientPreset { Title = "No id" }));
    }

    private sealed class PricePartSource : IMcpRoleSource
    {
        public IEnumerable<McpRoleAddition> GetAdditions()
        {
            yield return new McpRoleAddition
            {
                RoleId = RoleId,
                ModuleId = "VirtoCommerce.Pricing",
                Permissions = [new McpRolePermission { Name = "pricing:read" }],
            };
        }
    }
}
