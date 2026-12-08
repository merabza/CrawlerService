using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.Crawling.ToolActions;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.Tests.Actions;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;
using SystemTools.SystemToolsShared;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling.ToolActions;

//some tests capture the process-wide Console output, so the class must not run in parallel with other tests
[Collection(ActionsConsoleCollection.Name)]
public sealed class CrawlerToolActionTests
{
    private const string TaskName = "TestTask";
    private const string StartPointWithoutScheme = "example.com";
    private const string ValidStartPoint = "https://example.com/news/";

    private readonly Batch _batch = CrawlerTestData.CreateBatch();
    private readonly Mock<IHttpClientFactory> _httpClientFactory = new();
    private readonly Mock<ILogger> _logger = new();
    private readonly BatchPart _openedPart;
    private readonly Mock<ICrawlerRepository> _repository = CrawlerRepositoryMockFactory.Create();

    public CrawlerToolActionTests()
    {
        //ParseOnePageParameters.Create pauses after reporting invalid parameters; tests must never wait for a key
        StShared.SkipPause = true;
        _openedPart = CrawlerTestData.CreateBatchPart(_batch, CrawlerTestData.OpenedPartId);
        _repository.Setup(r => r.GetOpenedBatchPart(_batch.BatchId)).Returns(_openedPart);
    }

    [Fact]
    public void PrepareBatchPart_WhenParseParametersCannotBeCreated_ReturnsNoBatchAndNoPart()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask(),
            parameters: CrawlerTestData.CreateInvalidParameters());

        // Act
        (Batch? batch, BatchPart? batchPart) = sut.CallPrepareBatchPart(_batch);

        // Assert
        Assert.Null(batch);
        Assert.Null(batchPart);
    }

    [Fact]
    public void PrepareBatchPart_WhenParseParametersCannotBeCreated_LogsError()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask(),
            parameters: CrawlerTestData.CreateInvalidParameters());

        // Act
        sut.CallPrepareBatchPart(_batch);

        // Assert
        _logger.VerifyLog(LogLevel.Error, "ParseOnePageParameters does not created", Times.Once());
    }

    [Fact]
    public void PrepareBatchPart_WhenParseParametersCannotBeCreated_WritesErrorToConsole()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask(),
            parameters: CrawlerTestData.CreateInvalidParameters());

        // Act
        string consoleOutput = CaptureConsoleOutput(() => sut.CallPrepareBatchPart(_batch));

        // Assert
        Assert.Contains("[ERROR] ParseOnePageParameters does not created", consoleOutput);
    }

    [Fact]
    public void PrepareBatchPart_WhenStartBatchGiven_ReturnsStartBatchWithItsOpenedPart()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        (Batch? batch, BatchPart? batchPart) = sut.CallPrepareBatchPart(_batch);

        // Assert
        Assert.Same(_batch, batch);
        Assert.Same(_openedPart, batchPart);
    }

    [Fact]
    public void PrepareBatchPart_WhenStartBatchGiven_DoesNotLookUpBatchByTaskName()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        sut.CallPrepareBatchPart(_batch);

        // Assert
        _repository.Verify(r => r.GetBatchByName(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskNameIsNull_ReturnsNoBatch()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(It.IsAny<string>())).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask(), taskName: null!);

        // Act
        (Batch? batch, _) = sut.CallPrepareBatchPart();

        // Assert
        Assert.Null(batch);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskIsNull_ReturnsNoBatch()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        (Batch? batch, _) = sut.CallPrepareBatchPart();

        // Assert
        Assert.Null(batch);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskHasNoStartPoints_ReturnsNoBatch()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(new DoCrawlerTaskModel());

        // Act
        (Batch? batch, _) = sut.CallPrepareBatchPart();

        // Assert
        Assert.Null(batch);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskIsNull_LogsNotEnoughInformationError()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _logger.VerifyLog(LogLevel.Error, "Not enough Information About Task", Times.Once());
    }

    [Fact]
    public void PrepareBatchPart_WhenBatchCannotBeDetermined_LogsBatchIsNullError()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _logger.VerifyLog(LogLevel.Error, "batch is null", Times.Once());
    }

    [Fact]
    public void PrepareBatchPart_WhenBatchCannotBeDetermined_WritesErrorToConsole()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        string consoleOutput = CaptureConsoleOutput(() => sut.CallPrepareBatchPart());

        // Assert
        Assert.Contains("[ERROR] batch is null", consoleOutput);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskBatchExists_ReturnsItWithItsOpenedPart()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        (Batch? batch, BatchPart? batchPart) = sut.CallPrepareBatchPart();

        // Assert
        Assert.Same(_batch, batch);
        Assert.Same(_openedPart, batchPart);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskBatchExists_DoesNotCreateBatch()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _repository.Verify(r => r.CreateBatch(It.IsAny<Batch>()), Times.Never);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskBatchExists_SavesChangesOnce()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _repository.Verify(r => r.SaveChanges(), Times.Once);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskBatchDoesNotExist_CreatesClosedBatchWithoutAutoCreatedParts()
    {
        // Arrange
        _repository.Setup(r => r.CreateBatch(It.IsAny<Batch>())).Returns((Batch newBatch) => newBatch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _repository.Verify(
            r => r.CreateBatch(It.Is<Batch>(b => b.BatchName == TaskName && !b.IsOpen && !b.AutoCreateNextPart)),
            Times.Once);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskBatchDoesNotExist_ReturnsCreatedBatch()
    {
        // Arrange
        _repository.Setup(r => r.CreateBatch(It.IsAny<Batch>())).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        (Batch? batch, _) = sut.CallPrepareBatchPart();

        // Assert
        Assert.Same(_batch, batch);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskBatchDoesNotExist_SavesCreatedBatchBeforeRegisteringHosts()
    {
        // Arrange
        List<string> calls = [];
        _repository.Setup(r => r.CreateBatch(It.IsAny<Batch>()))
            .Callback(() => calls.Add(nameof(ICrawlerRepository.CreateBatch))).Returns((Batch newBatch) => newBatch);
        _repository.Setup(r => r.SaveChanges()).Callback(() => calls.Add(nameof(ICrawlerRepository.SaveChanges)));
        _repository.Setup(r => r.AddHostNamesByBatch(It.IsAny<Batch>(), It.IsAny<string>(), It.IsAny<string>()))
            .Callback(() => calls.Add(nameof(ICrawlerRepository.AddHostNamesByBatch)));
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());
        string[] expectedCalls =
        [
            nameof(ICrawlerRepository.CreateBatch), nameof(ICrawlerRepository.SaveChanges),
            nameof(ICrawlerRepository.AddHostNamesByBatch), nameof(ICrawlerRepository.SaveChanges)
        ];

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        Assert.Equal(expectedCalls, calls);
    }

    [Fact]
    public void PrepareBatchPart_WhenTaskNameIsTooLongForBatch_CreatesBatchWithTruncatedName()
    {
        // Arrange
        string longTaskName = new('t', BatchConstants.BatchNameLength + 10);
        string expectedBatchName = new string('t', BatchConstants.BatchNameLength - 1) + "\u2026";
        _repository.Setup(r => r.CreateBatch(It.IsAny<Batch>())).Returns((Batch newBatch) => newBatch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask(), taskName: longTaskName);

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _repository.Verify(r => r.CreateBatch(It.Is<Batch>(b => b.BatchName == expectedBatchName)), Times.Once);
    }

    [Fact]
    public void PrepareBatchPart_WithStartPoints_RegistersSchemeAndHostOfEachValidStartPoint()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CreateTaskWithMixedStartPoints());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _repository.Verify(r => r.AddHostNamesByBatch(_batch, "https", "example.com"), Times.Once);
        _repository.Verify(r => r.AddHostNamesByBatch(_batch, "http", "other.org"), Times.Once);
    }

    [Fact]
    public void PrepareBatchPart_WithStartPoints_SkipsInvalidStartPoints()
    {
        // Arrange
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CreateTaskWithMixedStartPoints());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _repository.Verify(
            r => r.AddHostNamesByBatch(It.IsAny<Batch>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Exactly(2));
    }

    [Fact]
    public void PrepareBatchPart_WhenWarningLoggingEnabled_LogsStartPointWithoutSchemeAsIgnored()
    {
        // Arrange
        _logger.Setup(l => l.IsEnabled(LogLevel.Warning)).Returns(true);
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CreateTaskWithStartPointWithoutScheme());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _logger.VerifyLog(LogLevel.Warning, IgnoredStartPointWarning(StartPointWithoutScheme), Times.Once());
    }

    [Fact]
    public void PrepareBatchPart_WhenWarningLoggingEnabled_DoesNotLogValidStartPointAsIgnored()
    {
        // Arrange
        _logger.Setup(l => l.IsEnabled(LogLevel.Warning)).Returns(true);
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CreateTaskWithStartPointWithoutScheme());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _logger.VerifyLog(LogLevel.Warning, IgnoredStartPointWarning(ValidStartPoint), Times.Never());
    }

    [Fact]
    public void PrepareBatchPart_WhenWarningLoggingDisabled_DoesNotLogIgnoredStartPoint()
    {
        // Arrange
        _logger.Setup(l => l.IsEnabled(LogLevel.Warning)).Returns(false);
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CreateTaskWithStartPointWithoutScheme());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _logger.VerifyLog(LogLevel.Warning, IgnoredStartPointWarning(StartPointWithoutScheme), Times.Never());
    }

    [Fact]
    public void PrepareBatchPart_WhenInformationLoggingEnabled_LogsCrawledBatchName()
    {
        // Arrange
        _logger.Setup(l => l.IsEnabled(LogLevel.Information)).Returns(true);
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _logger.VerifyLog(LogLevel.Information, $"Crawling for batch {CrawlerTestData.BatchName}", Times.Once());
    }

    [Fact]
    public void PrepareBatchPart_WhenInformationLoggingDisabled_DoesNotLogCrawledBatchName()
    {
        // Arrange
        _logger.Setup(l => l.IsEnabled(LogLevel.Information)).Returns(false);
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(_batch);
        TestableCrawlerToolAction sut = CreateSut(CrawlerTestData.CreateTask());

        // Act
        sut.CallPrepareBatchPart();

        // Assert
        _logger.VerifyLog(LogLevel.Information, $"Crawling for batch {CrawlerTestData.BatchName}", Times.Never());
    }

    [Fact]
    public void CreateBatchPartRunner_WhenBatchPartGiven_ReturnsRunner()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        BatchPartRunner? runner = sut.CallCreateBatchPartRunner(_openedPart, _batch);

        // Assert
        Assert.NotNull(runner);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenBatchPartGiven_DoesNotCreateNewPart()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut(newPartsCreateLimit: -1);

        // Act
        sut.CallCreateBatchPartRunner(_openedPart, _batch);

        // Assert
        _repository.Verify(r => r.TryCreateNewPart(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenBatchPartGiven_ClearsChangeTracker()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        sut.CallCreateBatchPartRunner(_openedPart, _batch);

        // Assert
        _repository.Verify(r => r.ClearChangeTracker(), Times.Once);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNoPartAndNewPartsNotAllowed_ReturnsNull()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        BatchPartRunner? runner = sut.CallCreateBatchPartRunner(null, _batch);

        // Assert
        Assert.Null(runner);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNoPartAndNewPartsNotAllowed_DoesNotCreateNewPart()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        sut.CallCreateBatchPartRunner(null, _batch);

        // Assert
        _repository.Verify(r => r.TryCreateNewPart(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNoPartAndNewPartsNotAllowed_DoesNotClearChangeTracker()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        sut.CallCreateBatchPartRunner(null, _batch);

        // Assert
        _repository.Verify(r => r.ClearChangeTracker(), Times.Never);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNoPartAndNewPartsNotAllowed_DoesNotLogError()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        sut.CallCreateBatchPartRunner(null, _batch);

        // Assert
        _logger.VerifyNoErrorLogged();
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNoPartAndBatchAutoCreatesParts_CreatesNewPartOfBatch()
    {
        // Arrange
        Batch batch = CrawlerTestData.CreateBatch(true);
        SetupNewPartCreation(batch);
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        sut.CallCreateBatchPartRunner(null, batch);

        // Assert
        _repository.Verify(r => r.TryCreateNewPart(CrawlerTestData.BatchId), Times.Once);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNoPartAndBatchAutoCreatesParts_ReturnsRunner()
    {
        // Arrange
        Batch batch = CrawlerTestData.CreateBatch(true);
        SetupNewPartCreation(batch);
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        BatchPartRunner? runner = sut.CallCreateBatchPartRunner(null, batch);

        // Assert
        Assert.NotNull(runner);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNewPartCreated_SavesItAndClearsChangeTrackerAfterwards()
    {
        // Arrange
        List<string> calls = [];
        _repository.Setup(r => r.TryCreateNewPart(It.IsAny<int>()))
            .Callback(() => calls.Add(nameof(ICrawlerRepository.TryCreateNewPart)))
            .Returns(CrawlerTestData.CreateBatchPart(_batch, CrawlerTestData.NewPartId));
        _repository.Setup(r => r.SaveChanges()).Callback(() => calls.Add(nameof(ICrawlerRepository.SaveChanges)));
        _repository.Setup(r => r.ClearChangeTracker())
            .Callback(() => calls.Add(nameof(ICrawlerRepository.ClearChangeTracker)));
        TestableCrawlerToolAction sut = CreateSut(newPartsCreateLimit: 1);
        string[] expectedCalls =
        [
            nameof(ICrawlerRepository.TryCreateNewPart), nameof(ICrawlerRepository.SaveChanges),
            nameof(ICrawlerRepository.ClearChangeTracker)
        ];

        // Act
        sut.CallCreateBatchPartRunner(null, _batch);

        // Assert
        Assert.Equal(expectedCalls, calls);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNewPartCannotBeCreated_ReturnsNull()
    {
        // Arrange
        _repository.Setup(r => r.TryCreateNewPart(It.IsAny<int>())).Returns((BatchPart)null!);
        TestableCrawlerToolAction sut = CreateSut(newPartsCreateLimit: 1);

        // Act
        BatchPartRunner? runner = sut.CallCreateBatchPartRunner(null, _batch);

        // Assert
        Assert.Null(runner);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNewPartCannotBeCreated_LogsError()
    {
        // Arrange
        _repository.Setup(r => r.TryCreateNewPart(It.IsAny<int>())).Returns((BatchPart)null!);
        TestableCrawlerToolAction sut = CreateSut(newPartsCreateLimit: 1);

        // Act
        sut.CallCreateBatchPartRunner(null, _batch);

        // Assert
        _logger.VerifyLog(LogLevel.Error, "batchPartRunner is null", Times.Once());
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNewPartsLimitIsNegative_CreatesNewPartEveryTime()
    {
        // Arrange
        SetupNewPartCreation(_batch);
        TestableCrawlerToolAction sut = CreateSut(newPartsCreateLimit: -1);

        // Act
        List<BatchPartRunner?> runners = CreateRunnersWithoutParts(sut, 3);

        // Assert
        Assert.DoesNotContain(null, runners);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNewPartsLimitIsPositive_CreatesOnlyThatManyNewParts()
    {
        // Arrange
        SetupNewPartCreation(_batch);
        TestableCrawlerToolAction sut = CreateSut(newPartsCreateLimit: 2);

        // Act
        List<BatchPartRunner?> runners = CreateRunnersWithoutParts(sut, 3);

        // Assert
        Assert.Collection(runners, Assert.NotNull, Assert.NotNull, Assert.Null);
    }

    [Fact]
    public void CreateBatchPartRunner_WhenNewPartsLimitIsOne_CreatesExactlyOneNewPart()
    {
        // Arrange
        SetupNewPartCreation(_batch);
        TestableCrawlerToolAction sut = CreateSut(newPartsCreateLimit: 1);

        // Act
        CreateRunnersWithoutParts(sut, 3);

        // Assert
        _repository.Verify(r => r.TryCreateNewPart(CrawlerTestData.BatchId), Times.Once);
    }

    [Fact]
    public async Task Run_WhenActionRuns_ReportsStartAndFinishToConsoleInsteadOfLogger()
    {
        // Arrange
        TestableCrawlerToolAction sut = CreateSut();

        // Act
        await sut.Run();

        // Assert
        _logger.VerifyNoInformationLogged();
    }

    private static string CaptureConsoleOutput(Action action)
    {
        TextWriter originalOutput = Console.Out;
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        Console.SetOut(output);
        try
        {
            action();
        }
        finally
        {
            Console.SetOut(originalOutput);
        }

        return output.ToString();
    }

    private static DoCrawlerTaskModel CreateTaskWithMixedStartPoints()
    {
        return new DoCrawlerTaskModel
        {
            StartPoints = ["https://example.com/news/", "not a valid uri", "http://other.org/"]
        };
    }

    private static DoCrawlerTaskModel CreateTaskWithStartPointWithoutScheme()
    {
        return new DoCrawlerTaskModel { StartPoints = [StartPointWithoutScheme, ValidStartPoint] };
    }

    private static string IgnoredStartPointWarning(string startPoint)
    {
        return $"Start point {startPoint} is not a valid address and is ignored";
    }

    private List<BatchPartRunner?> CreateRunnersWithoutParts(TestableCrawlerToolAction sut, int count)
    {
        List<BatchPartRunner?> runners = [];
        for (int i = 0; i < count; i++)
        {
            runners.Add(sut.CallCreateBatchPartRunner(null, _batch));
        }

        return runners;
    }

    private void SetupNewPartCreation(Batch batch)
    {
        _repository.Setup(r => r.TryCreateNewPart(It.IsAny<int>()))
            .Returns(() => CrawlerTestData.CreateBatchPart(batch, CrawlerTestData.NewPartId));
    }

    private TestableCrawlerToolAction CreateSut(DoCrawlerTaskModel? task = null, int newPartsCreateLimit = 0,
        CrawlerParameters? parameters = null, string taskName = TaskName)
    {
        return new TestableCrawlerToolAction(_logger.Object, parameters ?? CrawlerTestData.CreateValidParameters(),
            taskName, task, _repository.Object, _httpClientFactory.Object, newPartsCreateLimit);
    }

    //exposes the protected members of CrawlerToolAction to the tests
    private sealed class TestableCrawlerToolAction : CrawlerToolAction
    {
        public TestableCrawlerToolAction(ILogger logger, CrawlerParameters par, string taskName,
            DoCrawlerTaskModel? task, ICrawlerRepository crawlerRepository, IHttpClientFactory httpClientFactory,
            int newPartsCreateLimit) : base(logger, par, taskName, task, crawlerRepository, httpClientFactory,
            CrawlerTestData.CreateParseOnePageParameters(), newPartsCreateLimit, ECrawlMode.CollectTexts)
        {
        }

        public (Batch?, BatchPart?) CallPrepareBatchPart(Batch? startBatch = null)
        {
            return PrepareBatchPart(startBatch);
        }

        public BatchPartRunner? CallCreateBatchPartRunner(BatchPart? batchPart, Batch batch)
        {
            return CreateBatchPartRunner(batchPart, batch);
        }
    }
}
