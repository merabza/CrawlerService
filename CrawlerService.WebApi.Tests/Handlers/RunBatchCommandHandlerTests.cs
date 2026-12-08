using System;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Handlers;
using CrawlerService.WebApi.Tests.WebApi;
using CrawlerServiceShared.Contracts;
using Moq;
using SystemTools.SharedKernel;
using Xunit;

namespace CrawlerService.WebApi.Tests.Handlers;

public sealed class RunBatchCommandHandlerTests
{
    private const string BatchName = "news-batch";

    private readonly CrawlHandlerTestContext _context = new();
    private readonly RunBatchCommandHandler _sut;

    public RunBatchCommandHandlerTests()
    {
        _sut = new RunBatchCommandHandler(_context.ScopeFactory.Factory.Object, _context.BackgroundTaskQueue.Object,
            _context.Configuration.Object, _context.ProgressDataManager.Object, _context.HttpClientFactory.Object,
            _context.LoggerFactory, _context.CrawlerParameters);
    }

    [Fact]
    public async Task Handle_WhenCalled_ReturnsSuccessWithTrue()
    {
        // Act
        Result<bool> result = await _sut.Handle(CreateCommand(), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task Handle_WhenCalled_QueuesOneBackgroundWorkItem()
    {
        // Act
        await _sut.Handle(CreateCommand(), CancellationToken.None);

        // Assert
        Assert.Single(_context.QueuedWorkItems);
    }

    [Fact]
    public async Task Handle_WhenCalled_DoesNotStartCrawlBeforeWorkItemRuns()
    {
        // Act
        await _sut.Handle(CreateCommand(), CancellationToken.None);

        // Assert
        _context.ProgressDataManager.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task QueuedWorkItem_WhenRun_CrawlsRequestedBatch()
    {
        // Arrange
        await _sut.Handle(CreateCommand(), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.Repository.Verify(r => r.GetBatchByName(BatchName), Times.Once);
    }

    [Theory]
    [InlineData(ECrawlMode.CollectTexts)]
    [InlineData(ECrawlMode.CountWords)]
    public async Task QueuedWorkItem_WhenRun_ReportsRequestedCrawlModeToRequestingUser(ECrawlMode crawlMode)
    {
        // Arrange
        await _sut.Handle(CreateCommand(crawlMode), CancellationToken.None);

        // Act
        await _context.RunQueuedWorkItem(CancellationToken.None);

        // Assert
        _context.VerifyCrawlModeReported(crawlMode);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public async Task QueuedWorkItem_WhenBatchHasNoOpenedPart_CreatesNewPartOnlyWhenLimitAllows(
        int newPartsCreateLimit, int expectedCreatedParts)
    {
        // Arrange
        _context.SetupBatch(BatchName);
        await _sut.Handle(CreateCommand(newPartsCreateLimit: newPartsCreateLimit), CancellationToken.None);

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
        await _sut.Handle(CreateCommand(), CancellationToken.None);

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _context.RunQueuedWorkItem(new CancellationToken(true)));

        // Assert
        _context.ProgressDataManager.VerifyNoOtherCalls();
    }

    private static RunBatchCommand CreateCommand(ECrawlMode crawlMode = ECrawlMode.CollectTexts,
        int newPartsCreateLimit = 0)
    {
        return new RunBatchCommand(BatchName, CrawlHandlerTestContext.UserName, newPartsCreateLimit, crawlMode);
    }
}
