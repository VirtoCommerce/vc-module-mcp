using System;
using System.IO;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Moq;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Web.Jobs;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Services;

// A job keeps the preview of the call that started it, written as tool answers are (snake_case names): get_job_status
// shows it beside the job's result, which is written the same way.
[Trait("Category", "Unit")]
public class McpJobDispatcherTests
{
    [Fact]
    public void CreateJob_Should_KeepThePreview_AsToolAnswersAreWritten()
    {
        // Arrange
        var dispatcher = new TestDispatcher();
        var preview = new TestPreview { ObjectType = "product", RefusedCount = 2 };
        var request = new McpJobRequest { Title = "Save products", Preview = preview };

        // Act
        var job = dispatcher.Create(request);

        // Assert
        Assert.Contains("\"object_type\":\"product\"", job.Preview);
        Assert.Contains("\"refused_count\":2", job.Preview);
    }

    private sealed class TestPreview : McpChangePreview
    {
        public int RefusedCount { get; set; }
    }

    private sealed class TestDispatcher()
        : McpJobDispatcher(new ServiceCollection().BuildServiceProvider(), Mock.Of<IMcpJobService>(), new HttpContextAccessor())
    {
        public McpJob Create(McpJobRequest request)
        {
            var services = new ServiceCollection().BuildServiceProvider();
            var transport = new StreamServerTransport(Stream.Null, Stream.Null, loggerFactory: NullLoggerFactory.Instance);
            var server = McpServer.Create(transport, new McpServerOptions(), NullLoggerFactory.Instance, services);
            var parameters = new CallToolRequestParams { Name = "save_products" };
            var context = new RequestContext<CallToolRequestParams>(server, new JsonRpcRequest { Method = RequestMethods.ToolsCall }, parameters);

            return CreateJob(context, typeof(TestDispatcher), request);
        }
    }
}
