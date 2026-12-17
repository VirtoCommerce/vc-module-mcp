using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Roles;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Web;
using VirtoCommerce.MCP.Web.Filters;
using VirtoCommerce.MCP.Web.Services;
using VirtoCommerce.Platform.Core.Jobs;
using Xunit;

namespace VirtoCommerce.MCP.Tests;

[Trait("Category", "Unit")]
public class ModuleTests
{
    [Theory]
    [InlineData(typeof(IMcpScopeRegistry), ServiceLifetime.Singleton)]
    [InlineData(typeof(McpCallToolFilter), ServiceLifetime.Scoped)]
    [InlineData(typeof(McpSettingsService), ServiceLifetime.Transient)]
    [InlineData(typeof(IMcpLinkResolver), ServiceLifetime.Transient)]
    [InlineData(typeof(IMcpJsonShortener), ServiceLifetime.Transient)]
    [InlineData(typeof(IMcpUserPrincipalFactory), ServiceLifetime.Transient)]
    [InlineData(typeof(IMcpRoleAssembler), ServiceLifetime.Transient)]
    [InlineData(typeof(McpToolListService), ServiceLifetime.Transient)]
    [InlineData(typeof(McpSetupService), ServiceLifetime.Transient)]
    public void Initialize_Should_RegisterServicesWithTheExpectedLifetime(Type serviceType, ServiceLifetime lifetime)
    {
        // Act
        var services = Initialize();

        // Assert
        Assert.Equal(lifetime, services.Single(x => x.ServiceType == serviceType).Lifetime);
    }

    [Fact]
    public void Initialize_Should_RegisterTheSettingsTools()
    {
        // Arrange
        using var serviceProvider = Initialize().BuildServiceProvider();

        // Act
        var names = serviceProvider.GetServices<McpServerTool>().Select(x => x.ProtocolTool.Name).ToList();

        // Assert
        Assert.Contains(ModuleConstants.ToolNames.SearchSettings, names);
        Assert.Contains(ModuleConstants.ToolNames.ExplainSetting, names);
    }

    // The people who approve agents' changes get mcp:approve alone; an approver also holds the toolset's own role.
    [Fact]
    public void Initialize_Should_DeclareTheAgentApprover_WithTheApprovePermissionAlone()
    {
        // Arrange
        using var serviceProvider = Initialize().BuildServiceProvider();

        // Act
        var role = serviceProvider.GetRequiredService<IMcpRoleAssembler>().GetRole(ModuleConstants.Roles.AgentApprover);

        // Assert
        Assert.Equal("Agent approver", role.Role.Name);
        Assert.Equal(ModuleConstants.ModuleId, role.Role.ModuleId);
        Assert.Equal(McpScopes.Admin, role.Role.ScopeName);
        Assert.Equal([ModuleConstants.Security.Permissions.Approve], role.GetPermissionNames());
        Assert.False(string.IsNullOrWhiteSpace(role.Role.Description));
        Assert.False(string.IsNullOrWhiteSpace(role.Permissions.Single().Reason));
    }

    // The kinds of agents Agent setup registers OAuth applications for, with the README's redirect URIs.
    [Fact]
    public void Initialize_Should_RegisterTheFourAgentKinds()
    {
        // Act
        var presets = Initialize()
            .Where(x => x.ServiceType == typeof(McpAgentClientPreset))
            .Select(x => (McpAgentClientPreset)x.ImplementationInstance)
            .ToList();

        // Assert
        Assert.Equal(["claude-code", "claude", "chatgpt", "vscode"], presets.Select(x => x.Id));
        Assert.Equal(["http://localhost:65111/callback"], presets[0].RedirectUris);
        Assert.Equal(["https://claude.ai/api/mcp/auth_callback"], presets[1].RedirectUris);
        Assert.Equal(["https://chatgpt.com/connector_platform_oauth_redirect"], presets[2].RedirectUris);
        Assert.Equal(["http://127.0.0.1:33418", "https://vscode.dev/redirect"], presets[3].RedirectUris);
    }

    // How to connect: each kind the module registers brings its steps, whose texts are translation keys every locale of the
    // screen has, so a renamed key cannot drop an agent to the generic step unnoticed.
    [Fact]
    public void Initialize_Should_GiveEachAgentKind_StepsWhoseTextsEveryLocaleHas()
    {
        // Arrange
        var presets = Initialize()
            .Where(x => x.ServiceType == typeof(McpAgentClientPreset))
            .Select(x => (McpAgentClientPreset)x.ImplementationInstance)
            .ToList();
        var locales = LocaleFiles();

        // Act
        var missing = locales
            .SelectMany(locale => presets.SelectMany(x => x.ConnectSteps).Where(x => !HasText(locale.Value, x.Text)).Select(x => $"{locale.Key}: {x.Text}"))
            .ToList();

        // Assert
        Assert.All(presets, x => Assert.NotEmpty(x.ConnectSteps));
        Assert.Contains("en.json", locales.Keys);
        Assert.Empty(missing);
        Assert.Equal("claude mcp add --transport http {server} {url} --client-id {clientId} --callback-port {callbackPort}", presets[0].ConnectSteps[0].Code);
    }

    [Fact]
    public void Initialize_Should_RegisterOnlyAdminScope_AllowingSelfRegisteredClients()
    {
        // Act
        var scopes = Initialize()
            .Where(x => x.ServiceType == typeof(McpScope))
            .Select(x => (McpScope)x.ImplementationInstance)
            .ToDictionary(x => x.Name);

        // Assert
        Assert.Equal([McpScopes.Admin], scopes.Keys.ToArray());
        Assert.True(scopes[McpScopes.Admin].RequireAuthenticatedUser);
        Assert.Empty(scopes[McpScopes.Admin].Permissions);
        Assert.True(scopes[McpScopes.Admin].AllowSelfRegisteredClients);
    }

    [Fact]
    public void Initialize_Should_ScheduleTheCleanupJobFromSettings()
    {
        // Act
        var registration = Initialize()
            .Select(x => x.ImplementationInstance)
            .OfType<RecurringJobRegistration>()
            .Single(x => x.Id == ModuleConstants.Jobs.CleanupJobId);

        // Assert
        Assert.Equal(ModuleConstants.Settings.Cleanup.Enabled, registration.EnablerSetting);
        Assert.Equal(ModuleConstants.Settings.Cleanup.Cron, registration.CronSetting);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("https://admin.example.com", null)]
    [InlineData("http://localhost:10645/", null)]
    [InlineData(null, "https://store.example.com")]
    public void Initialize_Should_AcceptValidOrigins(string publicOrigin, string scopeOrigin)
    {
        // Arrange
        using var serviceProvider = Initialize(Configuration(publicOrigin, scopeOrigin)).BuildServiceProvider();

        // Act
        var options = serviceProvider.GetRequiredService<IOptions<McpOptions>>().Value;

        // Assert
        Assert.Equal(publicOrigin, options.PublicOrigin);
    }

    [Theory]
    [InlineData("admin.example.com", null)]
    [InlineData("ftp://admin.example.com", null)]
    [InlineData("https://admin.example.com/admin/mcp", null)]
    [InlineData("https://admin.example.com?x=1", null)]
    [InlineData(null, "https://store.example.com/ucp")]
    public void Initialize_Should_RejectInvalidOrigins(string publicOrigin, string scopeOrigin)
    {
        // Arrange
        using var serviceProvider = Initialize(Configuration(publicOrigin, scopeOrigin)).BuildServiceProvider();

        // Act & Assert
        Assert.Throws<OptionsValidationException>(() => serviceProvider.GetRequiredService<IOptions<McpOptions>>().Value);
    }

    [Fact]
    public void FindScopesWithoutPublicOrigin_Should_LeaveOut_TheScopesWithTheirOwnOriginResolver()
    {
        // Arrange
        var services = Initialize(new Dictionary<string, string> { ["MCP:Scopes:vendor:PublicOrigin"] = "https://vendor.example.com" });
        services.AddMcpScope(new McpScope { Name = "ucp" }, scope => scope.WithPublicOriginResolver<McpPublicOriginResolver>());
        services.AddMcpScope(new McpScope { Name = "shop" });
        using var serviceProvider = services.BuildServiceProvider();

        // Act
        var scopes = Module.FindScopesWithoutPublicOrigin(serviceProvider);

        // Assert
        Assert.Equal([McpScopes.Admin, "shop"], scopes.Select(x => x.Name).Order().ToArray());
    }

    [Fact]
    public void FindScopesWithoutPublicOrigin_Should_FindNone_When_TheModuleOriginIsSet()
    {
        // Arrange
        using var serviceProvider = Initialize(Configuration("https://admin.example.com", null)).BuildServiceProvider();

        // Act & Assert
        Assert.Empty(Module.FindScopesWithoutPublicOrigin(serviceProvider));
    }

    private static Dictionary<string, string> Configuration(string publicOrigin, string scopeOrigin)
    {
        var configuration = new Dictionary<string, string>();

        if (publicOrigin != null)
        {
            configuration["MCP:PublicOrigin"] = publicOrigin;
        }

        if (scopeOrigin != null)
        {
            configuration["MCP:Scopes:ucp:PublicOrigin"] = scopeOrigin;
        }

        return configuration;
    }

    // The screen's locale files: src/VirtoCommerce.MCP.Web/vue/src/modules/locales beside the solution, by file name
    private static Dictionary<string, JsonElement> LocaleFiles()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && folder.GetFiles("*.sln").Length == 0)
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return Directory.GetFiles(Path.Combine(folder.FullName, "src", "VirtoCommerce.MCP.Web", "vue", "src", "modules", "locales"), "*.json")
            .ToDictionary(x => Path.GetFileName(x), x => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(x)));
    }

    // Whether the locale has a text under the key, such as MCP.SETUP.GUIDE.CLAUDE_OPEN
    private static bool HasText(JsonElement locale, string key)
    {
        var node = locale;
        foreach (var part in key.Split('.'))
        {
            if (node.ValueKind != JsonValueKind.Object || !node.TryGetProperty(part, out node))
            {
                return false;
            }
        }

        return node.ValueKind == JsonValueKind.String;
    }

    private static ServiceCollection Initialize(Dictionary<string, string> configuration = null)
    {
        var services = new ServiceCollection();
        var module = new Module
        {
            Configuration = new ConfigurationBuilder().AddInMemoryCollection(configuration ?? []).Build(),
        };

        module.Initialize(services);

        return services;
    }
}
