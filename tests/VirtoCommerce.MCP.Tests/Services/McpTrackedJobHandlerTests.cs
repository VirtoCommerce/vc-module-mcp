using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Newtonsoft.Json;
using VirtoCommerce.MCP.Core.Models;
using VirtoCommerce.MCP.Core.Services;
using VirtoCommerce.MCP.Web.Jobs;
using VirtoCommerce.MCP.Web.Services;
using VirtoCommerce.Platform.Core.Jobs;
using Xunit;

namespace VirtoCommerce.MCP.Tests.Services;

[Trait("Category", "Unit")]
public class McpTrackedJobHandlerTests
{
    private readonly Dictionary<string, McpJob> _jobs = [];
    private readonly List<string> _savedStatuses = [];
    private readonly List<string> _savedResults = [];
    private readonly Mock<IJobProgress> _progress = new();
    private bool _storedStatusChanged;

    [Fact]
    public async Task Execute_Should_NotStartTheJob_When_ItWasCanceledAfterItWasRead()
    {
        // Arrange: a cancel saved Canceled between reading the job and starting it
        var handler = CreateHandler();
        _storedStatusChanged = true;

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 3 }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, CountingJob.Executions);
    }

    [Fact]
    public async Task Execute_Should_NotStartTheJob_When_ItsToolIsSwitchedOff()
    {
        // Arrange
        var availability = new Mock<McpToolAvailabilityService>(Mock.Of<VirtoCommerce.Platform.Core.Settings.ISettingsManager>());
        availability.Setup(x => x.IsDisabledAsync(It.Is<McpToolAvailabilityContext>(c => c.ScopeName == "admin" && c.ToolName == "count"))).ReturnsAsync(true);
        var handler = CreateHandler(availability.Object);

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 3 }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, CountingJob.Executions);
        Assert.Equal(McpJobStatus.Canceled, _jobs["job-1"].Status);
        Assert.Contains("switched off", _jobs["job-1"].Message);
    }

    [Fact]
    public async Task Execute_Should_NotStartTheJob_When_ItsToolIsSwitchedOffForTheRequester()
    {
        // Arrange: a switch that turns the tool off for one user, the one who submitted the change the approver ran
        var availability = new Mock<McpToolAvailabilityService>(Mock.Of<VirtoCommerce.Platform.Core.Settings.ISettingsManager>());
        availability.Setup(x => x.IsDisabledAsync(It.IsAny<McpToolAvailabilityContext>()))
            .ReturnsAsync((McpToolAvailabilityContext c) => c.User?.FindFirst("sub")?.Value == "requester");
        var handler = CreateHandler(availability.Object);
        _jobs["job-1"].UserId = "approver";
        _jobs["job-1"].RequestedByUserId = "requester";

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 3 }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, CountingJob.Executions);
        Assert.Equal(McpJobStatus.Canceled, _jobs["job-1"].Status);
        availability.Verify(x => x.IsDisabledAsync(It.Is<McpToolAvailabilityContext>(c => c.User.FindFirst("sub").Value == "approver")), Times.Once);
    }

    [Theory]
    [InlineData("approver", "requester", "requester")]
    [InlineData("approver", "requester", "approver")]
    [InlineData("user-1", null, "user-1")]
    public async Task Execute_Should_NotStartTheJob_When_TheAccountOfOneOfItsUsersNoLongerExistsOrIsLocked(string userId, string requestedByUserId, string goneUserId)
    {
        // Arrange: no tool switches, so only the account check stops the job
        var handler = CreateHandler(goneUserId: goneUserId);
        _jobs["job-1"].UserId = userId;
        _jobs["job-1"].RequestedByUserId = requestedByUserId;

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 3 }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, CountingJob.Executions);
        Assert.Equal(McpJobStatus.Canceled, _jobs["job-1"].Status);
        Assert.Contains("no longer exists or is locked", _jobs["job-1"].Message);
    }

    [Fact]
    public async Task Execute_Should_RunTheJob_When_ItsUsersExist()
    {
        // Arrange
        var handler = CreateHandler(goneUserId: "someone-else");
        _jobs["job-1"].UserId = "approver";
        _jobs["job-1"].RequestedByUserId = "requester";

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 1 }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, CountingJob.Executions);
        Assert.Equal(McpJobStatus.Succeeded, _jobs["job-1"].Status);
    }

    [Fact]
    public async Task Execute_Should_RunTheModuleHandler_And_RecordItsProgressAndSuccess()
    {
        // Arrange
        var handler = CreateHandler();

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 3 }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        var job = _jobs["job-1"];
        Assert.Equal(McpJobStatus.Succeeded, job.Status);
        Assert.Equal("engine-1", job.EngineJobId);
        Assert.Equal(3, job.ProcessedCount);
        Assert.Equal(3, job.TotalCount);
        Assert.Equal("3 of 3 done", job.Message);
        Assert.NotNull(job.StartedDate);
        Assert.NotNull(job.FinishedDate);
        Assert.Equal(McpJobStatus.Running, _savedStatuses.First());
        _progress.Verify(x => x.Report(It.IsAny<JobProgressInfo>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task Execute_Should_RecordTheFailure_And_RethrowIt()
    {
        // Arrange
        var handler = CreateHandler();

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.Execute(CreatePayload(new CountPayload { Count = 1, Fail = true }), CreateContext(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(CountingJob.FailureMessage, exception.Message);
        Assert.Equal(McpJobStatus.Failed, _jobs["job-1"].Status);
        Assert.Equal(CountingJob.FailureMessage, _jobs["job-1"].Message);
        Assert.NotNull(_jobs["job-1"].FinishedDate);
    }

    // The handler's result is serialized as tool answers are (snake_case) and saved with the job.
    [Fact]
    public async Task Execute_Should_SaveTheResultTheHandlerSets()
    {
        // Arrange
        var handler = CreateHandler();

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 3, SetResult = true }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(McpJobStatus.Succeeded, _jobs["job-1"].Status);
        Assert.Equal("{\"done_count\":3,\"refused_items\":[2]}", _savedResults.Last());
    }

    // A result the handler sets before it reports progress is saved with that progress, while the job still runs, so
    // get_job_status returns it before the job ends.
    [Fact]
    public async Task Execute_Should_SaveTheResult_With_TheNextProgressSave()
    {
        // Arrange: the results saved so far when the handler reports its second item, while the job runs
        var handler = CreateHandler();
        var savedWhileRunning = new List<string>();
        _progress
            .Setup(x => x.Report(It.Is<JobProgressInfo>(p => p.ProcessedCount == 2), It.IsAny<CancellationToken>()))
            .Callback(() => savedWhileRunning.AddRange(_savedResults))
            .Returns(Task.CompletedTask);

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 2, SetResult = true }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["{\"done_count\":2,\"refused_items\":[2]}"], savedWhileRunning);
    }

    // A job that fails after its handler set a result keeps that result: it says what was done before the failure.
    [Fact]
    public async Task Execute_Should_SaveThePartialResult_When_TheJobFails()
    {
        // Arrange
        var handler = CreateHandler();

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.Execute(CreatePayload(new CountPayload { Count = 1, SetResult = true, Fail = true }), CreateContext(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(McpJobStatus.Failed, _jobs["job-1"].Status);
        Assert.Equal("{\"done_count\":1,\"refused_items\":[2]}", _savedResults.Last());
    }

    // A job canceled after its handler set a result keeps that result: it says what was done before the cancel.
    [Fact]
    public async Task Execute_Should_SaveThePartialResult_When_TheJobIsCanceled()
    {
        // Arrange
        var handler = CreateHandler();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            handler.Execute(CreatePayload(new CountPayload { Count = 2, SetResult = true, Cancel = true }), CreateContext(), cancellation.Token));

        // Assert
        Assert.Equal(McpJobStatus.Canceled, _jobs["job-1"].Status);
        Assert.Equal("{\"done_count\":2,\"refused_items\":[2]}", _savedResults.Last());
    }

    [Fact]
    public async Task Execute_Should_SaveNoResult_When_TheHandlerSetsNone()
    {
        // Arrange
        var handler = CreateHandler();

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 1 }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(_savedResults.Last());
    }

    // A result set to null is removed.
    [Fact]
    public async Task Execute_Should_RemoveTheResult_When_TheHandlerSetsNull()
    {
        // Arrange
        var handler = CreateHandler();

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 1, SetResult = true, RemoveResult = true }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(_savedResults.Last());
    }

    [Fact]
    public async Task Execute_Should_NotStartAJob_That_WasCanceledInTheQueue()
    {
        // Arrange
        var handler = CreateHandler();
        _jobs["job-1"].Status = McpJobStatus.Canceled;

        // Act
        await handler.Execute(CreatePayload(new CountPayload { Count = 1 }), CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, CountingJob.Executions);
        Assert.Equal(McpJobStatus.Canceled, _jobs["job-1"].Status);
    }

    [Fact]
    public async Task Execute_Should_RecordACanceledJob_When_TheEngineStopsIt()
    {
        // Arrange
        var handler = CreateHandler();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            handler.Execute(CreatePayload(new CountPayload { Count = 2, Cancel = true }), CreateContext(), cancellation.Token));

        // Assert
        Assert.Equal(McpJobStatus.Canceled, _jobs["job-1"].Status);
        Assert.NotNull(_jobs["job-1"].FinishedDate);
    }

    [Fact]
    public async Task Execute_Should_SkipTheJob_When_TheMcpJobIsUnknown()
    {
        // Arrange
        var handler = CreateHandler();
        var payload = CreatePayload(new CountPayload { Count = 1 });
        payload.McpJobId = "unknown";

        // Act
        await handler.Execute(payload, CreateContext(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(0, CountingJob.Executions);
    }

    private McpTrackedJobHandler CreateHandler(McpToolAvailabilityService toolAvailabilityService = null, string goneUserId = null)
    {
        CountingJob.Executions = 0;
        _jobs["job-1"] = new McpJob { Id = "job-1", ScopeName = "admin", ToolName = "count", Status = McpJobStatus.Queued };

        var jobService = new Mock<IMcpJobService>();
        jobService
            .Setup(x => x.GetAsync(It.IsAny<IList<string>>(), It.IsAny<string>(), It.IsAny<bool>()))
            .ReturnsAsync((IList<string> ids, string _, bool _) => ids.Where(_jobs.ContainsKey).Select(id => _jobs[id]).ToList());
        jobService
            .Setup(x => x.SaveChangesAsync(It.IsAny<IList<McpJob>>()))
            .Callback<IList<McpJob>>(jobs =>
            {
                _savedStatuses.AddRange(jobs.Select(x => x.Status));
                _savedResults.AddRange(jobs.Select(x => x.Result));
            })
            .Returns(Task.CompletedTask);
        jobService
            .Setup(x => x.TryChangeStatusAsync(It.IsAny<McpJob>(), It.IsAny<string>()))
            .ReturnsAsync((McpJob job, string expectedStatus) =>
            {
                if (_storedStatusChanged)
                {
                    return false;
                }

                _savedStatuses.Add(job.Status);
                return true;
            });

        var principalFactory = new Mock<McpUserPrincipalFactory>(null, null);
        principalFactory
            .Setup(x => x.CreateAsync(It.IsAny<string>()))
            .ReturnsAsync((string userId) => userId == goneUserId ? null : new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", userId)], "test")));

        var services = new ServiceCollection()
            .AddTransient<CountingJob>()
            .AddSingleton(principalFactory.Object)
            .BuildServiceProvider();

        return new McpTrackedJobHandler(services, jobService.Object, new TestTimeProvider(), NullLogger<McpTrackedJobHandler>.Instance, toolAvailabilityService);
    }

    private IJobExecutionContext CreateContext()
    {
        var context = new Mock<IJobExecutionContext>();
        context.SetupGet(x => x.JobId).Returns("engine-1");
        context.SetupGet(x => x.Progress).Returns(_progress.Object);
        context.SetupGet(x => x.Headers).Returns(new Dictionary<string, string>());

        return context.Object;
    }

    private static McpTrackedJobPayload CreatePayload(CountPayload payload)
    {
        return new McpTrackedJobPayload
        {
            McpJobId = "job-1",
            HandlerType = typeof(CountingJob).AssemblyQualifiedName,
            HandlerPayloadType = typeof(CountPayload).AssemblyQualifiedName,
            PayloadType = typeof(CountPayload).AssemblyQualifiedName,
            Payload = JsonConvert.SerializeObject(payload),
        };
    }

    public class CountPayload
    {
        public int Count { get; set; }

        public bool Fail { get; set; }

        public bool Cancel { get; set; }

        public bool SetResult { get; set; }

        public bool RemoveResult { get; set; }
    }

    public class CountResult
    {
        public int DoneCount { get; set; }

        public IList<int> RefusedItems { get; set; }
    }

    public class CountingJob : IBackgroundJobHandler<CountPayload>
    {
        public const string FailureMessage = "The coupon store is not available.";

        public static int Executions { get; set; }

        public async Task Execute(CountPayload payload, IJobExecutionContext context, CancellationToken cancellationToken = default)
        {
            Executions++;

            if (payload.SetResult && context is IMcpJobResultContext results)
            {
                await results.SetResultAsync(new CountResult { DoneCount = payload.Count, RefusedItems = [2] }, cancellationToken);
            }

            if (payload.RemoveResult && context is IMcpJobResultContext removed)
            {
                await removed.SetResultAsync(null, cancellationToken);
            }

            if (payload.Fail)
            {
                throw new InvalidOperationException(FailureMessage);
            }

            if (payload.Cancel)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            for (var i = 1; i <= payload.Count; i++)
            {
                await context.Progress.Report(new JobProgressInfo { ProcessedCount = i, TotalCount = payload.Count, Message = $"{i} of {payload.Count} done" }, cancellationToken);
            }
        }
    }
}
