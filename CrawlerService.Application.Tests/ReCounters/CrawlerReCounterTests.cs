using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.ReCounters;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.Tests.Actions;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using SystemTools.ReCounterAbstraction;
using SystemTools.ReCounterContracts;
using SystemTools.SystemToolsShared;
using Xunit;

namespace CrawlerService.Application.Tests.ReCounters;

public sealed class CrawlerReCounterTests : IDisposable
{
    private const string PageUrl = "https://example.com/page";
    private const string ReCounterLogsFolderKey = "DatabaseReCounterSettings:ReCounterLogsFolderName";
    private const string TaskName = "TestTask";
    private const string UserName = "tester";

    private readonly Batch _batch = CrawlerTestData.CreateBatch();
    private readonly Mock<IConfiguration> _configuration = new();
    private readonly FakeHttpMessageHandler _httpMessageHandler = new(HttpStatusCode.NotFound);
    private readonly HttpClient _httpClient;
    private readonly Mock<IHttpClientFactory> _httpClientFactory = new();
    private readonly Mock<ILogger> _logger = new();
    private readonly Mock<ILoggerFactory> _loggerFactory = new();
    private readonly Mock<IProgressDataManager> _progressDataManager = new();
    private readonly Mock<ICrawlerRepository> _repository = CrawlerRepositoryMockFactory.Create();
    private readonly Mock<IServiceScope> _scope = new();
    private readonly Mock<IServiceScopeFactory> _scopeFactory = new();

    public CrawlerReCounterTests()
    {
        //ParseOnePageParameters.Create pauses after reporting invalid parameters; tests must never wait for a key
        StShared.SkipPause = true;
        _httpClient = new HttpClient(_httpMessageHandler, false);
        _httpClientFactory.Setup(f => f.CreateClient(It.IsAny<string>())).Returns(_httpClient);
        _loggerFactory.Setup(f => f.CreateLogger(It.IsAny<string>())).Returns(_logger.Object);
        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider.Setup(p => p.GetService(typeof(ICrawlerRepository))).Returns(_repository.Object);
        _scope.Setup(s => s.ServiceProvider).Returns(serviceProvider.Object);
        _scopeFactory.Setup(f => f.CreateScope()).Returns(_scope.Object);
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId))
            .Returns(CrawlerTestData.CreateBatchPart(_batch, CrawlerTestData.OpenedPartId));
    }

    public void Dispose()
    {
        _httpClient.Dispose();
        _httpMessageHandler.Dispose();
    }

    [Fact]
    public void Constructor_WithConfiguration_ReadsReCounterLogsFolder()
    {
        // Act
        _ = CreateSut(CreateBatchRequest());

        // Assert
        _configuration.VerifyGet(c => c[ReCounterLogsFolderKey], Times.Once);
    }

    [Fact]
    public async Task SetLength_WhenReportingSucceeds_ReportsProcessLengthInstantly()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.SetLength(42);

        // Assert
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ProcLength, 42, true, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SetLength_WhenReportingFails_LogsErrorInsteadOfThrowing()
    {
        // Arrange
        SetupIntProgressReportingFailure();
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.SetLength(42);

        // Assert
        _logger.VerifyLog(LogLevel.Error, "Error occurred reporting progress length", Times.Once());
    }

    [Fact]
    public async Task IncreasePosition_WhenReportingSucceeds_ReportsIncreasedPositionWithDelay()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.IncreasePosition();

        // Assert
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ProcPosition, 1, false, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task IncreasePosition_WhenReportingFails_LogsErrorInsteadOfThrowing()
    {
        // Arrange
        SetupIntProgressReportingFailure();
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.IncreasePosition();

        // Assert
        _logger.VerifyLog(LogLevel.Error, "Error occurred reporting progress position", Times.Once());
    }

    [Fact]
    public async Task SetMessage_WhenReportingSucceeds_ReportsProcessMessageInstantly()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.SetMessage("Crawling started");

        // Assert
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ProcName, "Crawling started", true,
                It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SetMessage_WhenReportingFails_LogsErrorInsteadOfThrowing()
    {
        // Arrange
        SetupStringProgressReportingFailure();
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.SetMessage("Crawling started");

        // Assert
        _logger.VerifyLog(LogLevel.Error, "Error occurred reporting progress message", Times.Once());
    }

    [Fact]
    public async Task SetMessage_WithMessageName_ReportsNamedMessageWithDelay()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.SetMessage(CrawlerReCounterConstants.WorkingOn, PageUrl);

        // Assert
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, CrawlerReCounterConstants.WorkingOn, PageUrl, false,
                It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SetMessage_WithMessageNameWhenReportingFails_LogsErrorInsteadOfThrowing()
    {
        // Arrange
        SetupStringProgressReportingFailure();
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.SetMessage(CrawlerReCounterConstants.WorkingOn, PageUrl);

        // Assert
        _logger.VerifyLog(LogLevel.Error, "Error occurred reporting progress message", Times.Once());
    }

    [Fact]
    public async Task Recount_WhenParseParametersCannotBeCreated_ReportsError()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest(), CrawlerTestData.CreateInvalidParameters());

        // Act
        await sut.Recount();

        // Assert
        VerifyReportedError("ParseOnePageParameters does not created");
    }

    [Fact]
    public async Task Recount_WhenParseParametersCannotBeCreated_DoesNotStartCrawling()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest(), CrawlerTestData.CreateInvalidParameters());

        // Act
        await sut.Recount();

        // Assert
        _scopeFactory.Verify(f => f.CreateScope(), Times.Never);
    }

    [Fact]
    public async Task Recount_WithValidParameters_ReportsCrawlMode()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest(crawlMode: ECrawlMode.CountWords));

        // Act
        await sut.Recount();

        // Assert
        VerifyReportedProcessMessage("Crawl mode: CountWords");
    }

    [Fact]
    public async Task Recount_WithValidParameters_DisposesServiceScope()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.Recount();

        // Assert
        _scope.Verify(s => s.Dispose(), Times.Once);
    }

    [Fact]
    public async Task Recount_WhenCrawlKindIsUnsupported_ReportsUnsupportedKind()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(new CrawlRequest { Kind = (ECrawlKind)99, UserName = UserName });

        // Act
        await sut.Recount();

        // Assert
        VerifyReportedProcessMessage("Unsupported crawl kind 99");
    }

    [Fact]
    public async Task Recount_WhenBatchNotFound_ReportsError()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest("MissingBatch"));

        // Act
        await sut.Recount();

        // Assert
        VerifyReportedError("Batch with name MissingBatch not found");
    }

    [Fact]
    public async Task Recount_WhenBatchNotFound_DoesNotStartCrawler()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest("MissingBatch"));

        // Act
        await sut.Recount();

        // Assert
        _logger.VerifyNoErrorLogged();
    }

    [Fact]
    public async Task Recount_WhenBatchNameMissing_LooksUpBatchWithEmptyName()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateBatchRequest(null));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(r => r.GetBatchByName(string.Empty), Times.Once);
    }

    [Fact]
    public async Task Recount_WhenBatchExists_CrawlsItsOpenedPart()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(CrawlerTestData.BatchName)).Returns(_batch);
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(
            r => r.GetOnePortionUrls(CrawlerTestData.OpenedPartId, CrawlerTestData.LoadPagesMaxCount), Times.Once);
    }

    [Fact]
    public async Task Recount_WhenBatchExists_ReportsCrawlerProgress()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(CrawlerTestData.BatchName)).Returns(_batch);
        CrawlerReCounter sut = CreateSut(CreateBatchRequest());

        // Act
        await sut.Recount();

        // Assert
        VerifyReportedProcessMessage("Loading next part Urls...");
    }

    [Fact]
    public async Task Recount_WhenBatchExists_CreatesRequestedNumberOfNewParts()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(CrawlerTestData.BatchName)).Returns(_batch);
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId)).Returns((BatchPart?)null);
        _repository.Setup(r => r.TryCreateNewPart(_batch.BatchId))
            .Returns(() => CrawlerTestData.CreateBatchPart(_batch, CrawlerTestData.NewPartId));
        _repository.SetupOneUrlInEveryPart();
        CrawlerReCounter sut = CreateSut(CreateBatchRequest(newPartsCreateLimit: 2));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(r => r.TryCreateNewPart(_batch.BatchId), Times.Exactly(2));
    }

    [Fact]
    public async Task Recount_WhenBatchExists_CrawlsInRequestedMode()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(CrawlerTestData.BatchName)).Returns(_batch);
        CrawlerReCounter sut = CreateSut(CreateBatchRequest(crawlMode: ECrawlMode.CountWords));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(
            r => r.GetOnePortionUrlsByWordsRating(CrawlerTestData.OpenedPartId, CrawlerTestData.LoadPagesMaxCount),
            Times.Once);
    }

    [Fact]
    public async Task Recount_ForTask_LooksUpBatchByTaskName()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.Task, TaskName));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(r => r.GetBatchByName(TaskName), Times.Once);
    }

    [Fact]
    public async Task Recount_ForTaskWithoutName_LooksUpBatchWithEmptyName()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.Task, null));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(r => r.GetBatchByName(string.Empty), Times.Once);
    }

    [Fact]
    public async Task Recount_ForTask_RegistersStartPointHostsInBatch()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.Task, TaskName));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(r => r.AddHostNamesByBatch(_batch, "https", "example.com"), Times.Once);
    }

    [Fact]
    public async Task Recount_ForTask_CrawlsOpenedPartOfTaskBatch()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.Task, TaskName));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(
            r => r.GetOnePortionUrls(CrawlerTestData.OpenedPartId, CrawlerTestData.LoadPagesMaxCount), Times.Once);
    }

    [Fact]
    public async Task Recount_ForOnePage_LooksUpBatchByTaskName()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.OnePage, TaskName));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(r => r.GetBatchByName(TaskName), Times.Once);
    }

    [Fact]
    public async Task Recount_ForOnePageWithoutTaskName_UsesTestOnePageTaskName()
    {
        // Arrange
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.OnePage, null));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(r => r.GetBatchByName("TestOnePage"), Times.Once);
    }

    [Fact]
    public async Task Recount_ForOnePage_DownloadsRequestedPage()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.OnePage, TaskName, PageUrl));

        // Act
        await sut.Recount();

        // Assert
        Uri? requestedUri = Assert.Single(_httpMessageHandler.RequestedUris);
        Assert.Equal(new Uri(PageUrl), requestedUri);
    }

    [Fact]
    public async Task Recount_ForOnePageWithoutUrl_LogsThatEmptyUrlCannotBePrepared()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.OnePage, TaskName));

        // Act
        await sut.Recount();

        // Assert
        _logger.VerifyLog(LogLevel.Error, "Cannot prepare data for uri ", Times.Once());
    }

    [Fact]
    public async Task Recount_ForOnePageWithReanalyzeRequested_DeletesPreviousAnalysis()
    {
        // Arrange
        const int analyzedUrlId = 31;
        var contentAnalysis = new ContentAnalysis
        {
            CaId = 5, BatchPartId = CrawlerTestData.OpenedPartId, UrlId = analyzedUrlId
        };
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        _repository.Setup(r => r.GetUrl(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), PageUrl))
            .Returns(CrawlerTestData.CreateUrl(analyzedUrlId, PageUrl));
        _repository.Setup(r => r.GetContentAnalysis(CrawlerTestData.OpenedPartId, analyzedUrlId))
            .Returns(contentAnalysis);
        CrawlerReCounter sut = CreateSut(CreateTaskRequest(ECrawlKind.OnePage, TaskName, PageUrl, true));

        // Act
        await sut.Recount();

        // Assert
        _repository.Verify(r => r.DeleteContentAnalysis(contentAnalysis), Times.Once);
    }

    private static CrawlRequest CreateBatchRequest(string? batchName = CrawlerTestData.BatchName,
        ECrawlMode crawlMode = ECrawlMode.CollectTexts, int newPartsCreateLimit = 0)
    {
        return new CrawlRequest
        {
            Kind = ECrawlKind.Batch,
            CrawlMode = crawlMode,
            UserName = UserName,
            BatchName = batchName,
            NewPartsCreateLimit = newPartsCreateLimit
        };
    }

    private static CrawlRequest CreateTaskRequest(ECrawlKind kind, string? taskName, string? url = null,
        bool deleteContentForReanalyze = false)
    {
        return new CrawlRequest
        {
            Kind = kind,
            UserName = UserName,
            TaskName = taskName,
            Url = url,
            StartPoints = [CrawlerTestData.StartPoint],
            DeleteContentForReanalyze = deleteContentForReanalyze
        };
    }

    private void SetupIntProgressReportingFailure()
    {
        _progressDataManager
            .Setup(m => m.SetProgressData(It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<bool>(),
                It.IsAny<CancellationToken>())).Throws(new InvalidOperationException("Progress is not available"));
    }

    private void SetupStringProgressReportingFailure()
    {
        _progressDataManager
            .Setup(m => m.SetProgressData(It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("Progress is not available"));
    }

    private void VerifyReportedError(string message)
    {
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ReCounterError, message, true,
                It.IsAny<CancellationToken>()), Times.Once);
    }

    private void VerifyReportedProcessMessage(string message)
    {
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ProcName, message, true,
                It.IsAny<CancellationToken>()), Times.Once);
    }

    private CrawlerReCounter CreateSut(CrawlRequest request, CrawlerParameters? parameters = null)
    {
        return new CrawlerReCounter(_scopeFactory.Object, _configuration.Object, _progressDataManager.Object,
            _httpClientFactory.Object, _loggerFactory.Object, parameters ?? CrawlerTestData.CreateValidParameters(),
            request);
    }
}
