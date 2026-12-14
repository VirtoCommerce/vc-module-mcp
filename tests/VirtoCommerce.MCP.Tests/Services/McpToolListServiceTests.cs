using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using Moq;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Testing;
using VirtoCommerce.MCP.Tests.Testing;
using VirtoCommerce.MCP.Web.Services;
using VirtoCommerce.Platform.Core;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Services;

[Trait("Category", "Unit")]
public class McpToolListServiceTests
{
    private static readonly McpScope _scope = McpToolHarness.DefaultScope();

    [Fact]
    public async Task GetTools_Should_ListTheUsersTools_AndPutTheSwitchedOffOnesApart()
    {
        // Arrange
        var service = CreateService("search_items");

        // Act
        var tools = await service.GetToolsAsync(McpSetupService.CreateRolePrincipal([FixtureTools.ReadPermission]), _scope);

        // Assert
        Assert.Equal(["check_health", "get_store_report"], Names(tools.Listed));
        Assert.Equal(["search_items"], Names(tools.SwitchedOff));
    }

    // A switched-off tool the user could not see anyway is not named.
    [Fact]
    public async Task GetTools_Should_NotNameASwitchedOffTool_TheUserMayNotSee()
    {
        // Arrange
        var service = CreateService("delete_item");

        // Act
        var tools = await service.GetToolsAsync(McpSetupService.CreateRolePrincipal([FixtureTools.ReadPermission]), _scope);

        // Assert
        Assert.Empty(tools.SwitchedOff);
    }

    private static string[] Names(IEnumerable<McpServerTool> tools)
    {
        return tools.Select(x => x.ProtocolTool.Name).ToArray();
    }

    // The fixture's tools behind the platform's way of checking permissions: a permission claim per policy.
    private static McpToolListService CreateService(params string[] disabledToolNames)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthorization(options =>
        {
            foreach (var permission in new[] { FixtureTools.ReadPermission, FixtureTools.UpdatePermission, ModuleConstants.Security.Permissions.Approve })
            {
                options.AddPolicy(permission, policy => policy.RequireClaim(PlatformConstants.Security.Claims.PermissionClaimType, permission));
            }
        });
        services.AddSingleton(new FixtureStore());
        services.AddMcpTools<FixtureTools>();
        var provider = services.BuildServiceProvider();

        var availability = new Mock<IMcpToolAvailabilityService>();
        availability.Setup(x => x.GetDisabledToolNamesAsync(It.IsAny<McpToolAvailabilityContext>()))
            .ReturnsAsync((IReadOnlySet<string>)new HashSet<string>(disabledToolNames));
        var authorization = new McpToolAuthorizationService(provider.GetRequiredService<IAuthorizationPolicyProvider>(), provider.GetRequiredService<IAuthorizationService>());

        return new McpToolListService(new McpToolCatalog(provider.GetServices<McpServerTool>(), []), availability.Object, authorization);
    }
}
