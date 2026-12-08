using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Handlers;
using CrawlerService.WebApi.Tests.WebApi;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.TaskModels;
using CrawlerServiceRoot.Domain.TaskStartPoints;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using CrawlerServiceShared.Contracts.Errors;
using Moq;
using SystemTools.SharedKernel;
using Xunit;

namespace CrawlerService.WebApi.Tests.Handlers;

public sealed class TestOnePageCommandHandlerTests
{
    private const string TaskName = "news-task";
    private const string PageUrl = "https://example.com/page.html";
    private const int BatchPartId = 7;
    private const int HostId = 1;
    private const int ExtensionId = 2;
    private const int SchemeId = 3;
    private const int UrlId = 11;

    private readonly CrawlHandlerTestContext _context = new();
    private readonly TestOnePageCommandHandler _sut;

    public TestOnePageCommandHandlerTests()
    {
        _sut = new TestOnePageCommandHandler(_context.ScopeFactory.Factory.Object,
            _context.BackgroundTaskQueue.Object, _context.Configuration.Object, _context.ProgressDataManager.Object,
            _context.HttpClientFactory.Object, _context.LoggerFactory, _context.CrawlerParameters);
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
        await _sut.Handle(CreateCommand(TaskName, crawlMode: crawlMode), CancellationToken.None);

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
    public async Task QueuedWorkItem_WhenTaskBatchHasOpenedPart_LooksUpRequestedPage()
    {
        // Arrange
        Batch batch = SetupTask();
        SetupOpenedPartWithAnalyzedPage(batch);
        await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.Repository.Verify(r => r.GetUrl(HostId, ExtensionId, SchemeId, It.IsAny<int>(), PageUrl),
            Times.Once);
    }

    [Fact]
    public async Task QueuedWorkItem_WhenPageIsAnalyzedAndReanalyzeIsNotRequested_KeepsExistingAnalysis()
    {
        // Arrange
        Batch batch = SetupTask();
        SetupOpenedPartWithAnalyzedPage(batch);
        await _sut.Handle(CreateCommand(TaskName), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.Repository.Verify(r => r.DeleteContentAnalysis(It.IsAny<ContentAnalysis>()), Times.Never);
    }

    [Fact]
    public async Task QueuedWorkItem_WhenPageIsAnalyzedAndReanalyzeIsRequested_DeletesExistingAnalysis()
    {
        // Arrange
        Batch batch = SetupTask();
        ContentAnalysis contentAnalysis = SetupOpenedPartWithAnalyzedPage(batch);
        await _sut.Handle(CreateCommand(TaskName, deleteContentForReanalyze: true), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.Repository.Verify(r => r.DeleteContentAnalysis(contentAnalysis), Times.Once);
    }

    [Fact]
    public async Task QueuedWorkItem_WhenPageIsAnalyzedAndReanalyzeIsRequested_DownloadsPageAgain()
    {
        // Arrange
        Batch batch = SetupTask();
        SetupOpenedPartWithAnalyzedPage(batch);
        await _sut.Handle(CreateCommand(TaskName, deleteContentForReanalyze: true), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.HttpClientFactory.Verify(f => f.CreateClient(BatchPartRunner.CrawlerClient), Times.Once);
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

    //The batch has an opened part, in which the requested page is already analyzed.
    //Downloading the page fails, so a requested reanalysis ends right after the download attempt
    private ContentAnalysis SetupOpenedPartWithAnalyzedPage(Batch batch)
    {
        var contentAnalysis = new ContentAnalysis { CaId = 31, BatchPartId = BatchPartId, UrlId = UrlId };
        _context.Repository.Setup(r => r.GetOpenedBatchPart(batch.BatchId))
            .Returns(new BatchPart { BpId = BatchPartId, BatchId = batch.BatchId });
        _context.Repository.Setup(r => r.CheckAddHostName("example.com"))
            .Returns(new HostModel { HostId = HostId, HostName = "example.com" });
        _context.Repository.Setup(r => r.CheckAddExtensionName(".html"))
            .Returns(new ExtensionModel { ExtId = ExtensionId, ExtName = ".html" });
        _context.Repository.Setup(r => r.CheckAddSchemeName("https"))
            .Returns(new SchemeModel { SchId = SchemeId, SchName = "https" });
        _context.Repository.Setup(r => r.GetUrl(HostId, ExtensionId, SchemeId, It.IsAny<int>(), PageUrl))
            .Returns(new UrlModel { UrlId = UrlId, UrlName = PageUrl });
        _context.Repository.Setup(r => r.GetContentAnalysis(BatchPartId, UrlId)).Returns(contentAnalysis);
        _context.HttpClientFactory.Setup(f => f.CreateClient(It.IsAny<string>()))
            .Throws(new HttpRequestException("The page is not available"));
        return contentAnalysis;
    }

    private static TestOnePageCommand CreateCommand(string? taskName, bool deleteContentForReanalyze = false,
        ECrawlMode crawlMode = ECrawlMode.CollectTexts, int newPartsCreateLimit = 0)
    {
        return new TestOnePageCommand(taskName, PageUrl, CrawlHandlerTestContext.UserName, deleteContentForReanalyze,
            newPartsCreateLimit, crawlMode);
    }
}
