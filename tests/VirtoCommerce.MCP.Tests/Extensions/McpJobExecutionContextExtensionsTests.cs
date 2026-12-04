using System.Threading;
using System.Threading.Tasks;
using Moq;
using VirtoCommerce.MCP.Core.Extensions;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.Platform.Core.Jobs;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Extensions;

// A tool's job records its result through the context the MCP module gives it; a job run without that tracking keeps none.
[Trait("Category", "Unit")]
public class McpJobExecutionContextExtensionsTests
{
    [Fact]
    public async Task SetMcpJobResultAsync_Should_RecordTheResult_InTheContextOfAnMcpJob()
    {
        // Arrange
        var context = new Mock<IJobExecutionContext>();
        var results = context.As<IMcpJobResultContext>();
        var result = new { created = 2 };
        using var cancellation = new CancellationTokenSource();

        // Act
        await context.Object.SetMcpJobResultAsync(result, cancellation.Token);

        // Assert
        results.Verify(x => x.SetResultAsync(result, cancellation.Token), Times.Once);
    }

    [Fact]
    public async Task SetMcpJobResultAsync_Should_DoNothing_InTheContextOfAnotherJob()
    {
        // Arrange: a strict double fails on any call
        var context = new Mock<IJobExecutionContext>(MockBehavior.Strict);

        // Act
        var exception = await Record.ExceptionAsync(() => context.Object.SetMcpJobResultAsync(new { created = 2 }, TestContext.Current.CancellationToken));

        // Assert
        Assert.Null(exception);
    }
}
