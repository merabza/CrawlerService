using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.Crawling.ToolActions;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.Tests.Actions;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling.ToolActions;

public sealed class CrawlerRunnerToolActionTests
{
    private const string StartPointPage = "https://example.com/page";
    private const string TaskName = "TestTask";

    private readonly Batch _batch = CrawlerTestData.CreateBatch();
    private readonly Mock<IHttpClientFactory> _httpClientFactory = new();
    private readonly Mock<ILogger> _logger = new();
    private readonly Mock<ICrawlerRepository> _repository = CrawlerRepositoryMockFactory.Create();

    public CrawlerRunnerToolActionTests()
    {
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId))
            .Returns(CrawlerTestData.CreateBatchPart(_batch, CrawlerTestData.OpenedPartId));
    }

    [Fact]
    public async Task Run_WhenBatchCannotBePrepared_ReturnsFalse()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(null);

        // Act
        bool result = await sut.Run();

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task Run_WhenBatchCannotBePrepared_StopsWithoutException()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(null);

        // Act
        await sut.Run();

        // Assert
        _logger.VerifyNoExceptionLogged();
    }

    [Fact]
    public async Task Run_WhenCancellationRequested_ReturnsTrue()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(_batch);

        // Act
        bool result = await sut.Run(new CancellationToken(true));

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task Run_WhenCancellationRequested_DoesNotRunBatchPart()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(_batch);

        // Act
        await sut.Run(new CancellationToken(true));

        // Assert
        _repository.Verify(r => r.ClearChangeTracker(), Times.Never);
    }

    [Fact]
    public async Task Run_WithOpenedPart_InitializesThatPartForBatch()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(_batch);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(r => r.GetHostStartUrlNamesByBatch(_batch), Times.Once);
    }

    [Fact]
    public async Task Run_WithOpenedPart_RunsThatPart()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(_batch);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(
            r => r.GetOnePortionUrls(CrawlerTestData.OpenedPartId, CrawlerTestData.LoadPagesMaxCount), Times.Once);
    }

    [Fact]
    public async Task Run_WhenNoMorePartsCanBeCreated_ReturnsFalse()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(_batch);

        // Act
        bool result = await sut.Run();

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task Run_WhenNoMorePartsCanBeCreated_StopsWithoutException()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(_batch);

        // Act
        await sut.Run();

        // Assert
        _logger.VerifyNoExceptionLogged();
    }

    [Fact]
    public async Task Run_WithoutOpenedPart_RunsNewPartWhileLimitAllows()
    {
        // Arrange
        SetupNoOpenedPartAndNewPartCreation();
        CrawlerRunnerToolAction sut = CreateSut(_batch, 1);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(
            r => r.GetOnePortionUrls(CrawlerTestData.NewPartId, CrawlerTestData.LoadPagesMaxCount), Times.Once);
    }

    [Fact]
    public async Task Run_WithoutOpenedPart_CreatesNoMoreNewPartsThanLimit()
    {
        // Arrange
        SetupNoOpenedPartAndNewPartCreation();
        CrawlerRunnerToolAction sut = CreateSut(_batch, 2);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(r => r.TryCreateNewPart(CrawlerTestData.BatchId), Times.Exactly(2));
    }

    [Fact]
    public async Task Run_WhenCancelledWhileRunningParts_ReturnsTrue()
    {
        // Arrange
        Batch batch = CrawlerTestData.CreateBatch(true);
        using var cancellationTokenSource = new CancellationTokenSource();
        _repository.Setup(r => r.GetOpenedBatchPart(batch.BatchId))
            .Returns(CrawlerTestData.CreateBatchPart(batch, CrawlerTestData.OpenedPartId));
        _repository.Setup(r => r.TryCreateNewPart(batch.BatchId))
            .Callback(() => cancellationTokenSource.Cancel())
            .Returns(() => CrawlerTestData.CreateBatchPart(batch, CrawlerTestData.NewPartId));
        CrawlerRunnerToolAction sut = CreateSut(batch);

        // Act
        bool result = await sut.Run(cancellationTokenSource.Token);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task Run_WithTask_SavesTaskStartPointsInPart()
    {
        // Arrange
        var task = new DoCrawlerTaskModel { StartPoints = [StartPointPage] };
        CrawlerRunnerToolAction sut = CreateSutWithTask(task, _batch);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(
            r => r.AddUrl(StartPointPage, It.IsAny<int>(), It.IsAny<HostModel>(), It.IsAny<ExtensionModel>(),
                It.IsAny<SchemeModel>(), false, true, It.IsAny<PseudoFolder?>()), Times.Once);
    }

    [Fact]
    public async Task Run_WithoutTask_RunsPartWithoutStartPoints()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(_batch);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(
            r => r.AddUrl(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HostModel>(), It.IsAny<ExtensionModel>(),
                It.IsAny<SchemeModel>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<PseudoFolder?>()),
            Times.Never);
    }

    [Fact]
    public async Task Run_WithProgressReporter_ReportsPartProgress()
    {
        // Arrange
        var progressReporter = new Mock<ICrawlProgressReporter>();
        CrawlerRunnerToolAction sut = CreateSut(_batch, progressReporter: progressReporter.Object);

        // Act
        await sut.Run();

        // Assert
        progressReporter.Verify(p => p.SetMessage("Loading next part Urls...", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Run_InCountWordsMode_LoadsUrlsByWordsRating()
    {
        // Arrange
        CrawlerRunnerToolAction sut = CreateSut(_batch, crawlMode: ECrawlMode.CountWords);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(
            r => r.GetOnePortionUrlsByWordsRating(CrawlerTestData.OpenedPartId, CrawlerTestData.LoadPagesMaxCount),
            Times.Once);
    }

    private void SetupNoOpenedPartAndNewPartCreation()
    {
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId)).Returns((BatchPart?)null);
        _repository.Setup(r => r.TryCreateNewPart(_batch.BatchId))
            .Returns(() => CrawlerTestData.CreateBatchPart(_batch, CrawlerTestData.NewPartId));
    }

    private CrawlerRunnerToolAction CreateSut(Batch? batch, int newPartsCreateLimit = 0,
        ECrawlMode crawlMode = ECrawlMode.CollectTexts, ICrawlProgressReporter? progressReporter = null)
    {
        return new CrawlerRunnerToolAction(_logger.Object, _httpClientFactory.Object, _repository.Object,
            CrawlerTestData.CreateValidParameters(), CrawlerTestData.CreateParseOnePageParameters(), TaskName, batch,
            newPartsCreateLimit, crawlMode, progressReporter);
    }

    private CrawlerRunnerToolAction CreateSutWithTask(DoCrawlerTaskModel task, Batch? batch)
    {
        return new CrawlerRunnerToolAction(_logger.Object, _httpClientFactory.Object, _repository.Object,
            CrawlerTestData.CreateValidParameters(), CrawlerTestData.CreateParseOnePageParameters(), TaskName, task,
            batch, 0, ECrawlMode.CollectTexts);
    }
}
