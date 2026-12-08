using System;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    //more urls than ProcData caches before it asks for saving (MaxCacheRecordCount = 10000)
    private const int CacheOverflowingLinksCount = 10001;

    [Fact]
    public async Task RunBatchPart_CollectTextsMode_LoadsPortionsWithoutWordsRating()
    {
        await _ctx.CreateRunner().RunBatchPart();

        _ctx.Repository.Mock.Verify(r => r.GetOnePortionUrls(BatchPartId, RunnerTestContext.LoadPagesMaxCount),
            Times.Once);
        _ctx.Repository.Mock.Verify(r => r.GetOnePortionUrlsByWordsRating(It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsMode_LoadsPortionsByWordsRating()
    {
        await _ctx.CreateRunner(ECrawlMode.CountWords).RunBatchPart();

        _ctx.Repository.Mock.Verify(
            r => r.GetOnePortionUrlsByWordsRating(BatchPartId, RunnerTestContext.LoadPagesMaxCount), Times.Once);
        _ctx.Repository.Mock.Verify(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_EmptyPortion_FinishesWithoutSaving()
    {
        await _ctx.CreateRunner().RunBatchPart();

        _ctx.Repository.Mock.Verify(r => r.SaveChangesWithTransaction(), Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_EmptyPortion_CountsStatisticsBeforeLoading()
    {
        await _ctx.CreateRunner().RunBatchPart();

        _ctx.Repository.Mock.Verify(r => r.GetUrlsCount(BatchPartId), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_EmptyPortion_ReturnsFalse()
    {
        bool anyUrlsLoaded = await _ctx.CreateRunner().RunBatchPart();

        Assert.False(anyUrlsLoaded);
    }

    [Fact]
    public async Task RunBatchPart_LoadedPortion_ReturnsTrue()
    {
        _ctx.Repository.AddPortion(SavedPage());

        bool anyUrlsLoaded = await _ctx.CreateRunner().RunBatchPart();

        Assert.True(anyUrlsLoaded);
    }

    [Fact]
    public async Task RunBatchPart_TwoPortions_ProcessesUrlsOfBothPortions()
    {
        RespondHtml(PageUrl);
        RespondHtml(SecondPageUrl);
        _ctx.Repository.AddPortion(SavedPage());
        _ctx.Repository.AddPortion(SavedPage(SecondPageUrl, SecondPageId));

        await _ctx.CreateRunner().RunBatchPart();

        Assert.Equal([PageUrl, SecondPageUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task RunBatchPart_TwoPortions_ClearsChangeTrackerAfterEveryPortion()
    {
        _ctx.Repository.AddPortion(SavedPage());
        _ctx.Repository.AddPortion(SavedPage(SecondPageUrl, SecondPageId));

        await _ctx.CreateRunner().RunBatchPart();

        _ctx.Repository.Mock.Verify(r => r.ClearChangeTracker(), Times.Exactly(2));
    }

    [Fact]
    public async Task RunBatchPart_PortionEnd_SavesPortionResultsBeforeClearingChangeTracker()
    {
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        AssertOrder(_ctx.Repository.Events, CrawlerRepositoryFake.AnalysisEvent(PageId, HttpStatusCode.OK),
            CrawlerRepositoryFake.SaveEvent);
        AssertOrder(_ctx.Repository.Events, CrawlerRepositoryFake.SaveEvent,
            CrawlerRepositoryFake.ClearChangeTrackerEvent);
    }

    [Fact]
    public async Task RunBatchPart_SecondPortion_ReloadsCachedEntitiesFromRepository()
    {
        RespondHtml(PageUrl);
        RespondHtml(SecondPageUrl);
        _ctx.Repository.AddPortion(SavedPage());
        _ctx.Repository.AddPortion(SavedPage(SecondPageUrl, SecondPageId));

        await _ctx.CreateRunner().RunBatchPart();

        _ctx.Repository.Mock.Verify(r => r.CheckAddHostName(RunnerTestContext.ExampleHost), Times.Exactly(2));
    }

    [Fact]
    public async Task RunBatchPart_CancelledBeforeStart_DoesNotLoadUrls()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        await _ctx.CreateRunner().RunBatchPart(cancellationTokenSource.Token);

        _ctx.Repository.Mock.Verify(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_CancelledDuringPortion_StopsBeforeNextUrl()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        _ctx.Progress.Setup(p => p.IncreasePosition(It.IsAny<CancellationToken>()))
            .Callback(cancellationTokenSource.Cancel).Returns(ValueTask.CompletedTask);
        _ctx.Repository.AddPortion(SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        await _ctx.CreateRunnerWithProgress().RunBatchPart(cancellationTokenSource.Token);

        _ctx.Progress.Verify(p => p.IncreasePosition(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_CancelledDuringPortion_DoesNotFinishPortion()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        _ctx.Progress.Setup(p => p.IncreasePosition(It.IsAny<CancellationToken>()))
            .Callback(cancellationTokenSource.Cancel).Returns(ValueTask.CompletedTask);
        _ctx.Repository.AddPortion(SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        await _ctx.CreateRunnerWithProgress().RunBatchPart(cancellationTokenSource.Token);

        _ctx.Repository.Mock.Verify(r => r.ClearChangeTracker(), Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_WithProgressReporter_ReportsLoadingOfEveryPortion()
    {
        _ctx.Repository.AddPortion(SavedPage());

        await _ctx.CreateRunnerWithProgress().RunBatchPart();

        _ctx.Progress.Verify(p => p.SetMessage("Loading next part Urls...", It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task RunBatchPart_WithProgressReporter_ReportsQueueLength()
    {
        _ctx.Repository.AddPortion(SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        await _ctx.CreateRunnerWithProgress().RunBatchPart();

        _ctx.Progress.Verify(
            p => p.SetMessage("Crawling. Urls count in queue is 2", It.IsAny<CancellationToken>()), Times.Once);
        _ctx.Progress.Verify(p => p.SetLength(2, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_WithProgressReporter_IncreasesPositionForEveryUrl()
    {
        _ctx.Repository.AddPortion(SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        await _ctx.CreateRunnerWithProgress().RunBatchPart();

        _ctx.Progress.Verify(p => p.IncreasePosition(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task RunBatchPart_WithProgressReporter_ReportsPageBeingProcessed()
    {
        _ctx.Repository.AddPortion(SavedPage());

        await _ctx.CreateRunnerWithProgress().RunBatchPart();

        _ctx.Progress.Verify(
            p => p.SetMessage(CrawlerReCounterConstants.WorkingOn, PageUrl, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_RepositoryNeedsSaving_ReportsAnalyzedCountAfterEverySave()
    {
        _ctx.Repository.Mock.Setup(r => r.NeedSaveChanges()).Returns(true);
        _ctx.Repository.AddPortion(SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        await _ctx.CreateRunnerWithProgress().RunBatchPart();

        _ctx.Progress.Verify(p => p.SetMessage("Analyzed 1 from 2 loaded Urls", It.IsAny<CancellationToken>()),
            Times.Once);
        _ctx.Progress.Verify(p => p.SetMessage("Analyzed 2 from 2 loaded Urls", It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_RepositoryNeedsSaving_SavesAfterEveryUrl()
    {
        _ctx.Repository.Mock.Setup(r => r.NeedSaveChanges()).Returns(true);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        _ctx.Repository.Mock.Verify(r => r.SaveChangesWithTransaction(), Times.Exactly(3));
    }

    [Fact]
    public async Task RunBatchPart_RepositoryDoesNotNeedSaving_SavesOnlyAtPortionEnd()
    {
        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        _ctx.Repository.Mock.Verify(r => r.SaveChangesWithTransaction(), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_RepositoryNeedsSaving_ReloadsCachedEntitiesAfterSave()
    {
        RespondHtml(PageUrl);
        RespondHtml(SecondPageUrl);
        _ctx.Repository.Mock.Setup(r => r.NeedSaveChanges()).Returns(true);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        _ctx.Repository.Mock.Verify(r => r.CheckAddHostName(RunnerTestContext.ExampleHost), Times.Exactly(2));
    }

    [Fact]
    public async Task RunBatchPart_ProcessingCacheOverflows_SavesInMiddleOfPortion()
    {
        string[] links =
        [
            .. Enumerable.Range(0, CacheOverflowingLinksCount).Select(i => $"https://other.ge/p{i}.html")
        ];
        RespondHtml(PageUrl, links);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Repository.Mock.Verify(r => r.SaveChangesWithTransaction(), Times.Exactly(2));
    }

    [Fact]
    public async Task RunBatchPart_PageAnalysisFails_FlushesGraphNodesOfPageAtPortionEnd()
    {
        RespondHtml(PageUrl, "/news/item.html");
        _ctx.Repository.Mock.Setup(r => r.AddTerm(It.IsAny<string>(), It.IsAny<TermType>()))
            .Throws(new InvalidOperationException("Term table is locked"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Contains(CrawlerRepositoryFake.GraphEvent(PageId, NewsItemUrl), _ctx.Repository.Events);
    }

    [Fact]
    public async Task RunBatchPart_GraphNodesLeftByFailedPage_AreFlushedBeforeNextAnalysisRecord()
    {
        RespondHtml(PageUrl, "/news/item.html");
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok("   ", "text/plain"));
        _ctx.Repository.Mock.Setup(r => r.AddTerm(It.IsAny<string>(), It.IsAny<TermType>()))
            .Throws(new InvalidOperationException("Term table is locked"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage(), _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        AssertOrder(_ctx.Repository.Events, CrawlerRepositoryFake.GraphEvent(PageId, NewsItemUrl),
            CrawlerRepositoryFake.AnalysisEvent(RobotsTxtId, HttpStatusCode.OK));
    }

    [Fact]
    public async Task RunBatchPart_RobotsTxtProcessedOutOfTurn_IsNotProcessedAgainInSamePortion()
    {
        UrlModel robotsTxt = _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId);

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage(), robotsTxt);

        Assert.Single(_ctx.Http.RequestedUris, uri => uri == RobotsTxtUrl);
    }

    [Fact]
    public async Task RunBatchPart_RobotsTxtProcessedOutOfTurnInPreviousPortion_IsProcessedInNextPortion()
    {
        UrlModel robotsTxt = _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId);
        _ctx.Repository.AddPortion(SavedPage());
        _ctx.Repository.AddPortion(robotsTxt);

        await _ctx.CreateRunner(ECrawlMode.CountWords).RunBatchPart();

        Assert.Equal(2, _ctx.Http.RequestedUris.Count(uri => uri == RobotsTxtUrl));
    }
}
