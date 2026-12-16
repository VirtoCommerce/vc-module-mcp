using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using VirtoCommerce.MCP.Core;
using VirtoCommerce.MCP.Web.Controllers.Api;
using VirtoCommerce.MCP.Web.Models;
using VirtoCommerce.MCP.Web.Services;
using VirtoCommerce.Platform.Core;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Controllers;

// GET api/mcp/setup through the platform's way of checking permissions: a permission claim per policy.
[Trait("Category", "Unit")]
public sealed class McpSetupControllerTests : IAsyncLifetime
{
    private const string Path = "/api/mcp/setup";

    private readonly Mock<McpSetupService> _setupService = new(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
    private IHost _host;
    private HttpClient _client;

    public async ValueTask InitializeAsync()
    {
        _setupService.Setup(x => x.GetSetupAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new McpSetup { Rights = new McpSetupRights() });

        _host = await new HostBuilder()
            .ConfigureWebHost(webHost => webHost
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddControllers().AddApplicationPart(typeof(McpSetupController).Assembly);
                    services.AddAuthentication(PermissionsHeaderHandler.SchemeName)
                        .AddScheme<AuthenticationSchemeOptions, PermissionsHeaderHandler>(PermissionsHeaderHandler.SchemeName, null);
                    services.AddAuthorization(options => options.AddPolicy(ModuleConstants.Security.Permissions.Manage,
                        policy => policy.RequireClaim(PlatformConstants.Security.Claims.PermissionClaimType, ModuleConstants.Security.Permissions.Manage)));
                    services.AddSingleton(_setupService.Object);
                })
                .Configure(app => app
                    .UseRouting()
                    .UseAuthentication()
                    .UseAuthorization()
                    .UseEndpoints(endpoints => endpoints.MapControllers())))
            .StartAsync();

        _client = _host.GetTestClient();
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _host.StopAsync();
        _host.Dispose();
    }

    [Fact]
    public async Task GetSetup_Should_BeForbidden_WithoutMcpManage()
    {
        // Act
        var response = await GetAsync(PlatformConstants.Security.Permissions.SecurityQuery, ModuleConstants.Security.Permissions.Approve);

        // Assert
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        _setupService.Verify(x => x.GetSetupAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetSetup_Should_AnswerTheSetup_WithMcpManage()
    {
        // Act
        var response = await GetAsync(ModuleConstants.Security.Permissions.Manage);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        _setupService.Verify(x => x.GetSetupAsync(It.Is<ClaimsPrincipal>(user => user.HasClaim(PlatformConstants.Security.Claims.PermissionClaimType, ModuleConstants.Security.Permissions.Manage)),
            It.IsAny<HttpContext>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private Task<HttpResponseMessage> GetAsync(params string[] permissions)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, Path);
        request.Headers.Add(PermissionsHeaderHandler.HeaderName, string.Join(';', permissions));

        return _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    // A signed-in user with the permissions the request's header names.
    private sealed class PermissionsHeaderHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "Test";
        public const string HeaderName = "X-Test-Permissions";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "user-1") };
            claims.AddRange(Request.Headers[HeaderName].ToString().Split(';', System.StringSplitOptions.RemoveEmptyEntries)
                .Select(x => new Claim(PlatformConstants.Security.Claims.PermissionClaimType, x)));

            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
        }
    }
}
