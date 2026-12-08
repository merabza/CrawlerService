using System.Collections.Generic;
using CrawlerService.Application.Crawling.States;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.Tests.Actions;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling.States;

public sealed class GetPagesStateTests
{
    private readonly Mock<ILogger> _logger = new();
    private readonly Mock<ICrawlerRepository> _repository = new();

    [Fact]
    public void GetPages_InCollectTextsMode_ReturnsPortionInAdditionOrder()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        List<UrlModel> urls = CreateUrls();
        _repository.Setup(r => r.GetOnePortionUrls(CrawlerTestData.OpenedPartId, CrawlerTestData.LoadPagesMaxCount))
            .Returns(urls);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        List<UrlModel> result = sut.GetPages();

        // Assert
        Assert.Same(urls, result);
    }

    [Fact]
    public void GetPages_InCollectTextsMode_DoesNotLoadPortionByWordsRating()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(CreateUrls());
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _repository.Verify(r => r.GetOnePortionUrlsByWordsRating(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void GetPages_InCountWordsMode_ReturnsPortionByWordsRating()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        List<UrlModel> urls = CreateUrls();
        _repository.Setup(r =>
            r.GetOnePortionUrlsByWordsRating(CrawlerTestData.OpenedPartId, CrawlerTestData.LoadPagesMaxCount)).Returns(urls);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CountWords);

        // Act
        List<UrlModel> result = sut.GetPages();

        // Assert
        Assert.Same(urls, result);
    }

    [Fact]
    public void GetPages_InCountWordsMode_DoesNotLoadPortionInAdditionOrder()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrlsByWordsRating(It.IsAny<int>(), It.IsAny<int>()))
            .Returns(CreateUrls());
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CountWords);

        // Act
        sut.GetPages();

        // Assert
        _repository.Verify(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void GetPages_WhenUrlsLoaded_DoesNotFinishBatchPart()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart(true);
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(CreateUrls());
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _repository.Verify(r => r.FinishBatchPart(It.IsAny<BatchPart>()), Times.Never);
    }

    [Fact]
    public void GetPages_WhenUrlsLoaded_DoesNotSaveChanges()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart(true);
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(CreateUrls());
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _repository.Verify(r => r.SaveChanges(), Times.Never);
    }

    [Fact]
    public void GetPages_WhenUrlsLoaded_LogsThatUrlsAreQueued()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(CreateUrls());
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _logger.VerifyLog(LogLevel.Information, "Add urls to Queue", Times.Once());
    }

    [Fact]
    public void GetPages_WhenCalled_LogsThatUrlsAreLoading()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(CreateUrls());
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _logger.VerifyLog(LogLevel.Information, "Loading Urls", Times.Once());
    }

    [Fact]
    public void GetPages_WhenInformationLoggingEnabled_LogsLoadedUrlsCount()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _logger.Setup(l => l.IsEnabled(LogLevel.Information)).Returns(true);
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(CreateUrls());
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _logger.VerifyLog(LogLevel.Information, "Loaded 2 Urls", Times.Once());
    }

    [Fact]
    public void GetPages_WhenInformationLoggingDisabled_DoesNotLogLoadedUrlsCount()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _logger.Setup(l => l.IsEnabled(LogLevel.Information)).Returns(false);
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(CreateUrls());
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _logger.VerifyLog(LogLevel.Information, "Loaded 2 Urls", Times.Never());
    }

    [Fact]
    public void GetPages_WhenNoUrlsLeft_ReturnsEmptyList()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        List<UrlModel> result = sut.GetPages();

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void GetPages_WhenNoUrlsLeft_FinishesBatchPart()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _repository.Verify(r => r.FinishBatchPart(batchPart), Times.Once);
    }

    [Fact]
    public void GetPages_WhenNoUrlsLeft_LogsThatBatchPartIsFinishing()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _logger.VerifyLog(LogLevel.Information, "Finish Batch Part", Times.Once());
    }

    [Fact]
    public void GetPages_WhenNoUrlsLeftAndAutoCreateDisabled_DoesNotCreateNewPart()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _repository.Verify(r => r.TryCreateNewPart(It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void GetPages_WhenNoUrlsLeftAndAutoCreateDisabled_SavesFinishedPartOnce()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart();
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _repository.Verify(r => r.SaveChanges(), Times.Once);
    }

    [Fact]
    public void GetPages_WhenNoUrlsLeftAndAutoCreateEnabled_CreatesNewPartOfSameBatch()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart(true);
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        sut.GetPages();

        // Assert
        _repository.Verify(r => r.TryCreateNewPart(CrawlerTestData.BatchId), Times.Once);
    }

    [Fact]
    public void GetPages_WhenNoUrlsLeftAndAutoCreateEnabled_FinishesPartBeforeCreatingNewOne()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart(true);
        List<string> calls = [];
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        _repository.Setup(r => r.FinishBatchPart(It.IsAny<BatchPart>()))
            .Callback(() => calls.Add(nameof(ICrawlerRepository.FinishBatchPart)));
        _repository.Setup(r => r.SaveChanges()).Callback(() => calls.Add(nameof(ICrawlerRepository.SaveChanges)));
        _repository.Setup(r => r.TryCreateNewPart(It.IsAny<int>()))
            .Callback(() => calls.Add(nameof(ICrawlerRepository.TryCreateNewPart)));
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);
        string[] expectedCalls =
        [
            nameof(ICrawlerRepository.FinishBatchPart), nameof(ICrawlerRepository.SaveChanges),
            nameof(ICrawlerRepository.TryCreateNewPart), nameof(ICrawlerRepository.SaveChanges)
        ];

        // Act
        sut.GetPages();

        // Assert
        Assert.Equal(expectedCalls, calls);
    }

    [Fact]
    public void GetPages_WhenNoUrlsLeftAndAutoCreateEnabled_ReturnsEmptyList()
    {
        // Arrange
        BatchPart batchPart = CreateBatchPart(true);
        _repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        GetPagesState sut = CreateSut(batchPart, ECrawlMode.CollectTexts);

        // Act
        List<UrlModel> result = sut.GetPages();

        // Assert
        Assert.Empty(result);
    }

    private static BatchPart CreateBatchPart(bool autoCreateNextPart = false)
    {
        Batch batch = CrawlerTestData.CreateBatch(autoCreateNextPart);
        return CrawlerTestData.CreateBatchPart(batch, CrawlerTestData.OpenedPartId);
    }

    private static List<UrlModel> CreateUrls()
    {
        return
        [
            CrawlerTestData.CreateUrl(1, "https://example.com/first"),
            CrawlerTestData.CreateUrl(2, "https://example.com/second")
        ];
    }

    private GetPagesState CreateSut(BatchPart batchPart, ECrawlMode crawlMode)
    {
        return new GetPagesState(_logger.Object, _repository.Object, CrawlerTestData.CreateValidParameters(),
            batchPart, crawlMode);
    }
}
