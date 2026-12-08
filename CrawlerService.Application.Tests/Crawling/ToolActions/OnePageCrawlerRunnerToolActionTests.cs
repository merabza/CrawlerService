using System;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.Crawling.ToolActions;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.Tests.Actions;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling.ToolActions;

public sealed class OnePageCrawlerRunnerToolActionTests : IDisposable
{
    private const int AnalyzedUrlId = 31;
    private const string PageUrl = "https://example.com/page";
    private const string TaskName = "TestTask";

    private readonly Batch _batch = CrawlerTestData.CreateBatch();
    private readonly FakeHttpMessageHandler _httpMessageHandler = new(HttpStatusCode.NotFound);
    private readonly HttpClient _httpClient;
    private readonly Mock<IHttpClientFactory> _httpClientFactory = new();
    private readonly Mock<ILogger> _logger = new();
    private readonly Mock<ICrawlerRepository> _repository = CrawlerRepositoryMockFactory.Create();

    public OnePageCrawlerRunnerToolActionTests()
    {
        _httpClient = new HttpClient(_httpMessageHandler, false);
        _httpClientFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(_httpClient);
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId))
            .Returns(CrawlerTestData.CreateBatchPart(_batch, CrawlerTestData.OpenedPartId));
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _httpMessageHandler.Dispose();
    }

    [Fact]
    public async Task Run_WhenBatchCannotBePrepared_ReturnsFalse()
    {
        // Arrange
        OnePageCrawlerRunnerToolAction sut = CreateSut(null);

        // Act
        bool result = await sut.Run();

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task Run_WhenBatchCannotBePrepared_StopsWithoutException()
    {
        // Arrange
        OnePageCrawlerRunnerToolAction sut = CreateSut(null);

        // Act
        await sut.Run();

        // Assert
        _logger.VerifyNoExceptionLogged();
    }

    [Fact]
    public async Task Run_WhenNoPartAndNewPartsNotAllowed_ReturnsFalse()
    {
        // Arrange
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId)).Returns((BatchPart?)null);
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        bool result = await sut.Run();

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task Run_WhenNoPartAndNewPartsNotAllowed_StopsWithoutException()
    {
        // Arrange
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId)).Returns((BatchPart?)null);
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        await sut.Run();

        // Assert
        _logger.VerifyNoExceptionLogged();
    }

    [Fact]
    public async Task Run_WhenPageProcessed_ReturnsTrue()
    {
        // Arrange
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        bool result = await sut.Run();

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task Run_WhenPageProcessed_DownloadsRequestedPage()
    {
        // Arrange
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        await sut.Run();

        // Assert
        Uri? requestedUri = Assert.Single(_httpMessageHandler.RequestedUris);
        Assert.Equal(new Uri(PageUrl), requestedUri);
    }

    [Fact]
    public async Task Run_WhenPageProcessed_SavesAnalysisResultInOpenedPart()
    {
        // Arrange
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(
            r => r.CreateContentAnalysisRecord(CrawlerTestData.OpenedPartId, CrawlerRepositoryMockFactory.SavedUrlId,
                HttpStatusCode.NotFound, null), Times.Once);
    }

    [Fact]
    public async Task Run_WhenNoPartAndNewPartAllowed_ProcessesPageInNewPart()
    {
        // Arrange
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId)).Returns((BatchPart?)null);
        _repository.Setup(r => r.TryCreateNewPart(_batch.BatchId))
            .Returns(() => CrawlerTestData.CreateBatchPart(_batch, CrawlerTestData.NewPartId));
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask(), 1);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(
            r => r.CreateContentAnalysisRecord(CrawlerTestData.NewPartId, CrawlerRepositoryMockFactory.SavedUrlId,
                HttpStatusCode.NotFound, null), Times.Once);
    }

    [Fact]
    public async Task Run_WhenPageUrlIsInvalid_ReturnsFalse()
    {
        // Arrange
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask(), pageUrl: "not a valid uri");

        // Act
        bool result = await sut.Run();

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task Run_WhenPageAlreadyAnalyzedAndReanalyzeRequested_DeletesPreviousAnalysis()
    {
        // Arrange
        ContentAnalysis contentAnalysis = SetupAlreadyAnalyzedPage();
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask(), deleteContentForReanalyze: true);

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(r => r.DeleteContentAnalysis(contentAnalysis), Times.Once);
    }

    [Fact]
    public async Task Run_WhenPageAlreadyAnalyzedAndReanalyzeRequested_ReturnsTrue()
    {
        // Arrange
        SetupAlreadyAnalyzedPage();
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask(), deleteContentForReanalyze: true);

        // Act
        bool result = await sut.Run();

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task Run_WhenPageAlreadyAnalyzedAndReanalyzeNotRequested_ReturnsFalse()
    {
        // Arrange
        SetupAlreadyAnalyzedPage();
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        bool result = await sut.Run();

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task Run_WhenPageAlreadyAnalyzedAndReanalyzeNotRequested_KeepsPreviousAnalysis()
    {
        // Arrange
        SetupAlreadyAnalyzedPage();
        OnePageCrawlerRunnerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        await sut.Run();

        // Assert
        _repository.Verify(r => r.DeleteContentAnalysis(It.IsAny<ContentAnalysis>()), Times.Never);
    }

    private ContentAnalysis SetupAlreadyAnalyzedPage()
    {
        var contentAnalysis = new ContentAnalysis
        {
            CaId = 5, BatchPartId = CrawlerTestData.OpenedPartId, UrlId = AnalyzedUrlId
        };
        _repository.Setup(r => r.GetUrl(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), PageUrl))
            .Returns(CrawlerTestData.CreateUrl(AnalyzedUrlId, PageUrl));
        _repository.Setup(r => r.GetContentAnalysis(CrawlerTestData.OpenedPartId, AnalyzedUrlId))
            .Returns(contentAnalysis);
        return contentAnalysis;
    }

    private OnePageCrawlerRunnerToolAction CreateSut(DoCrawlerTaskModel? task, int newPartsCreateLimit = 0,
        string pageUrl = PageUrl, bool deleteContentForReanalyze = false)
    {
        return new OnePageCrawlerRunnerToolAction(_logger.Object, _httpClientFactory.Object, _repository.Object,
            CrawlerTestData.CreateValidParameters(), CrawlerTestData.CreateParseOnePageParameters(), TaskName, task,
            pageUrl, newPartsCreateLimit, deleteContentForReanalyze, ECrawlMode.CollectTexts);
    }
}
