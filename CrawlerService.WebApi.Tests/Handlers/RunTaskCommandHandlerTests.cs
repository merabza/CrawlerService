using System;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Handlers;
using CrawlerService.WebApi.Tests.WebApi;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.TaskModels;
using CrawlerServiceRoot.Domain.TaskStartPoints;
using CrawlerServiceShared.Contracts;
using CrawlerServiceShared.Contracts.Errors;
using Moq;
using SystemTools.SharedKernel;
using Xunit;

namespace CrawlerService.WebApi.Tests.Handlers;

public sealed class RunTaskCommandHandlerTests
{
    private const string TaskName = "news-task";

    private readonly CrawlHandlerTestContext _context = new();
    private readonly RunTaskCommandHandler _sut;

    public RunTaskCommandHandlerTests()
    {
        _sut = new RunTaskCommandHandler(_context.ScopeFactory.Factory.Object, _context.BackgroundTaskQueue.Object,
            _context.Configuration.Object, _context.ProgressDataManager.Object, _context.HttpClientFactory.Object,
            _context.LoggerFactory, _context.CrawlerParameters);
    }

    [Fact]
    public async Task Handle_WhenTaskNameIsNull_ReturnsTaskWithNameNotFoundError()
    {
        // Act
        Result<bool> result = await _sut.Handle(CreateCommand(null), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(CrawlerServiceErrors.TaskWithNameNotFound(null), result.Error);
    }

    [Fact]
    public async Task Handle_WhenTaskNameIsNull_DoesNotQueryTask()
    {
        // Act
        await _sut.Handle(CreateCommand(null), CancellationToken.None);

        // Assert
        _context.Repository.Verify(r => r.GetTaskByName(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenTaskNotFound_ReturnsTaskWithNameNotFoundError()
    {
        // Act
        Result<bool> result = await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(CrawlerServiceErrors.TaskWithNameNotFound(TaskName), result.Error);
    }

    [Fact]
    public async Task Handle_WhenTaskNotFound_DoesNotQueueWorkItem()
    {
        // Act
        await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Assert
        Assert.Empty(_context.QueuedWorkItems);
    }

    [Fact]
    public async Task Handle_WhenTaskNotFound_DisposesRepositoryScope()
    {
        // Act
        await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Assert
        _context.ScopeFactory.Scope.Verify(s => s.Dispose(), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenTaskExists_ReturnsSuccessWithTrue()
    {
        // Arrange
        SetupTask();

        // Act
        Result<bool> result = await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task Handle_WhenTaskExists_QueuesOneBackgroundWorkItem()
    {
        // Arrange
        SetupTask();

        // Act
        await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Assert
        Assert.Single(_context.QueuedWorkItems);
    }

    [Fact]
    public async Task Handle_WhenTaskExists_DisposesRepositoryScope()
    {
        // Arrange
        SetupTask();

        // Act
        await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Assert
        _context.ScopeFactory.Scope.Verify(s => s.Dispose(), Times.Once);
    }

    [Theory]
    [InlineData(ECrawlMode.CollectTexts)]
    [InlineData(ECrawlMode.CountWords)]
    public async Task QueuedWorkItem_WhenRun_ReportsRequestedCrawlModeToRequestingUser(ECrawlMode crawlMode)
    {
        // Arrange
        SetupTask();
        await _sut.Handle(CreateCommand(TaskName, crawlMode), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.VerifyCrawlModeReported(crawlMode);
    }

    [Fact]
    public async Task QueuedWorkItem_WhenRun_RegistersHostsOfAllTaskStartPointsInTaskBatch()
    {
        // Arrange
        Batch batch = SetupTask();
        await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.Repository.Verify(r => r.AddHostNamesByBatch(batch, "https", "example.com"), Times.Once);
        _context.Repository.Verify(r => r.AddHostNamesByBatch(batch, "http", "example.org"), Times.Once);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public async Task QueuedWorkItem_WhenTaskBatchHasNoOpenedPart_CreatesNewPartOnlyWhenLimitAllows(
        int newPartsCreateLimit, int expectedCreatedParts)
    {
        // Arrange
        SetupTask();
        await _sut.Handle(CreateCommand(TaskName, newPartsCreateLimit: newPartsCreateLimit), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.Repository.Verify(r => r.TryCreateNewPart(CrawlHandlerTestContext.BatchId),
            Times.Exactly(expectedCreatedParts));
    }

    [Fact]
    public async Task QueuedWorkItem_WhenTokenIsAlreadyCanceled_DoesNotStartCrawl()
    {
        // Arrange
        SetupTask();
        await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _context.RunQueuedWorkItem(new CancellationToken(true)));

        // Assert
        _context.ProgressDataManager.VerifyNoOtherCalls();
    }

    //The task and the batch, which is created with the task name at the first run of the task
    private Batch SetupTask()
    {
        var task = new TaskModel
        {
            TaskId = 5,
            TaskName = TaskName,
            StartPoints =
            [
                new TaskStartPoint { TaskId = 5, StartPoint = "https://example.com/start" },
                new TaskStartPoint { TaskId = 5, StartPoint = "http://example.org/news" }
            ]
        };
        _context.Repository.Setup(r => r.GetTaskByName(TaskName)).Returns(task);
        return _context.SetupBatch(TaskName);
    }

    private static RunTaskCommand CreateCommand(string? taskName, ECrawlMode crawlMode = ECrawlMode.CollectTexts,
        int newPartsCreateLimit = 0)
    {
        return new RunTaskCommand(taskName, CrawlHandlerTestContext.UserName, newPartsCreateLimit, crawlMode);
    }
}
