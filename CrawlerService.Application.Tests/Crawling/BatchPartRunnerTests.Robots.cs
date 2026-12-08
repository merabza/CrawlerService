using System.Net;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    private const string PrivatePageUrl = "https://example.ge/private/page.html";
    private const string PublicPageUrl = "https://example.ge/public/page.html";
    private const string DisallowAllRobotsTxt = "User-agent: *\nDisallow: /";
    private const string RobotsTxtWithSiteMap = DisallowPrivateRobotsTxt + "\nSitemap: " + SiteMapUrl;

    // --- robots.txt content (analyzed in its turn) ---

    [Fact]
    public async Task RunBatchPart_RobotsTxt_SavesContentToBase()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok(DisallowPrivateRobotsTxt, "text/plain"));

        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        _ctx.Repository.Mock.Verify(r => r.SaveRobotsTxtToBase(BatchPartId, RunnerTestContext.HttpsSchemeId,
            RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_RobotsTxt_SavesChangesBeforeCreatingAnalysisRecord()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok(DisallowPrivateRobotsTxt, "text/plain"));

        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        AssertOrder(_ctx.Repository.Events, CrawlerRepositoryFake.SaveEvent,
            CrawlerRepositoryFake.AnalysisEvent(RobotsTxtId, HttpStatusCode.OK));
    }

    [Fact]
    public async Task RunBatchPart_RobotsTxtWithSiteMap_SavesSiteMapAsSiteMapUrl()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok(RobotsTxtWithSiteMap, "text/plain"));

        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        Assert.True(AddedUrl(SiteMapUrl).IsSiteMap);
    }

    [Fact]
    public async Task RunBatchPart_RobotsTxtWithSiteMap_AddsGraphNodeFromRobotsTxt()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok(RobotsTxtWithSiteMap, "text/plain"));

        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        UrlGraphNode graphNode = Assert.Single(_ctx.Repository.GraphNodes);
        Assert.Equal((RobotsTxtId, SiteMapUrl), (graphNode.FromUrlId, graphNode.GotUrlNavigation.UrlName));
    }

    [Fact]
    public async Task RunBatchPart_RobotsTxtWithSiteMap_FlushesGraphNodesBeforeSaving()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok(RobotsTxtWithSiteMap, "text/plain"));

        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        AssertOrder(_ctx.Repository.Events, CrawlerRepositoryFake.GraphEvent(RobotsTxtId, SiteMapUrl),
            CrawlerRepositoryFake.SaveEvent);
    }

    [Fact]
    public async Task RunBatchPart_EmptyRobotsTxt_CreatesAnalysisRecord()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok("   ", "text/plain"));

        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        Assert.Equal(new AnalysisRecord(BatchPartId, RobotsTxtId, HttpStatusCode.OK),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task RunBatchPart_MissingRobotsTxt_DoesNotSaveRobotsTxtToBase()
    {
        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        _ctx.Repository.Mock.Verify(
            r => r.SaveRobotsTxtToBase(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_RobotsTxtInPortion_SavesDisallowedLinkOfLaterPageAsNotAllowed()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok(DisallowPrivateRobotsTxt, "text/plain"));
        RespondHtml(PageUrl, PrivatePageUrl, PublicPageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId), SavedPage());

        Assert.False(AddedUrl(PrivatePageUrl).IsAllowed);
    }

    [Fact]
    public async Task RunBatchPart_RobotsTxtInPortion_SavesOtherLinkOfLaterPageAsAllowed()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok(DisallowPrivateRobotsTxt, "text/plain"));
        RespondHtml(PageUrl, PrivatePageUrl, PublicPageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId), SavedPage());

        Assert.True(AddedUrl(PublicPageUrl).IsAllowed);
    }

    // --- robots rules applied when a new url is saved ---

    [Fact]
    public void TrySaveUrl_BatchHostWithDisallowingRobotsInBase_SavesUrlAsNotAllowed()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);

        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PrivatePageUrl, 0, BatchPartId);

        Assert.False(url?.IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_DisallowedUrlTwiceBeforeSaving_AddsItOnce()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);
        BatchPartRunner runner = _ctx.CreateRunner();

        UrlModel? firstUrl = runner.TrySaveUrl(_ctx.Repository.Object, PrivatePageUrl, 0, BatchPartId);
        UrlModel? secondUrl = runner.TrySaveUrl(_ctx.Repository.Object, PrivatePageUrl, 0, BatchPartId);

        Assert.Single(_ctx.Repository.AddedUrls);
        Assert.Same(firstUrl, secondUrl);
    }

    [Fact]
    public async Task RunBatchPart_TwoPagesLinkingToDisallowedUrl_AddItOnce()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);
        RespondHtml(PageUrl, PrivatePageUrl);
        RespondHtml(SecondPageUrl, PrivatePageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        Assert.False(AddedUrl(PrivatePageUrl).IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_BatchHostWithAllowingRobotsInBase_SavesUrlAsAllowed()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);

        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PublicPageUrl, 0, BatchPartId);

        Assert.True(url?.IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_BatchHostWithoutRobotsInBase_SavesUrlAsAllowed()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PrivatePageUrl, 0, BatchPartId);

        Assert.True(url?.IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_NonBatchHost_SavesUrlAsAllowedDespiteRobots()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.OtherHostId, DisallowAllRobotsTxt);

        UrlModel? url = _ctx.CreateRunner()
            .TrySaveUrl(_ctx.Repository.Object, "https://other.ge/page.html", 0, BatchPartId);

        Assert.True(url?.IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_NonBatchHost_DoesNotLoadRobotsFromBase()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "https://other.ge/page.html", 0, BatchPartId);

        _ctx.Repository.Mock.Verify(r => r.LoadRobotsFromBase(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    [Fact]
    public void TrySaveUrl_BatchHostWithOtherScheme_SavesUrlAsAllowedDespiteRobots()
    {
        AddRobotsToBase(RunnerTestContext.HttpSchemeId, RunnerTestContext.ExampleHostId, DisallowAllRobotsTxt);

        UrlModel? url = _ctx.CreateRunner()
            .TrySaveUrl(_ctx.Repository.Object, "http://example.ge/page.html", 0, BatchPartId);

        Assert.True(url?.IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_RobotsTxtUrl_IsSavedAsAllowedWithoutRobotsCheck()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowAllRobotsTxt);

        UrlModel? url = _ctx.CreateRunner()
            .TrySaveUrl(_ctx.Repository.Object, RobotsTxtUrl, 0, BatchPartId, isRobotsTxt: true);

        Assert.True(url?.IsAllowed);
    }

    // --- robots rules checked before fetching (CountWords mode) ---

    [Fact]
    public async Task RunBatchPart_CountWordsRobotsTxtUrl_IsFetchedWithoutRobotsCheck()
    {
        await RunPortionAsync(ECrawlMode.CountWords, _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId));

        _ctx.Repository.Mock.Verify(r => r.LoadRobotsFromBase(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
        Assert.Equal([RobotsTxtUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsPageDisallowedByRobotsInBase_IsMarkedNotAllowed()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);
        UrlModel page = SavedPage(PrivatePageUrl);

        await RunPortionAsync(ECrawlMode.CountWords, page);

        Assert.False(page.IsAllowed);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsPageDisallowedByRobotsInBase_IsNotFetched()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage(PrivatePageUrl));

        Assert.Empty(_ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsPageDisallowedByRobotsInBase_LogsDisallowance()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage(PrivatePageUrl));

        _ctx.Logger.VerifyLogged(LogLevel.Information, $"Page {PrivatePageUrl} is disallowed by robots.txt",
            Times.Once());
    }

    [Fact]
    public async Task RunBatchPart_CountWordsPageAllowedByRobotsInBase_IsFetched()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);
        UrlModel page = SavedPage(PublicPageUrl);

        await RunPortionAsync(ECrawlMode.CountWords, page);

        Assert.Equal([PublicPageUrl], _ctx.Http.RequestedUris);
        Assert.True(page.IsAllowed);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsPagesOfSameHost_LoadRobotsFromBaseOnce()
    {
        AddRobotsToBase(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId, DisallowPrivateRobotsTxt);

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage(), SavedPage(SecondPageUrl, SecondPageId));

        _ctx.Repository.Mock.Verify(r => r.LoadRobotsFromBase(BatchPartId, RunnerTestContext.HttpsSchemeId,
            RunnerTestContext.ExampleHostId), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsRobotsNotInBase_FetchesRobotsTxtBeforePage()
    {
        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        AssertOrder(_ctx.Repository.Events, CrawlerRepositoryFake.FetchEvent(RobotsTxtUrl),
            CrawlerRepositoryFake.FetchEvent(PageUrl));
    }

    [Fact]
    public async Task RunBatchPart_CountWordsNewRobotsTxtUrl_IsSavedBeforeItsAnalysis()
    {
        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        UrlModel robotsTxt = AddedUrl(RobotsTxtUrl);
        Assert.NotEqual(0, robotsTxt.UrlId);
        Assert.Contains(new AnalysisRecord(BatchPartId, robotsTxt.UrlId, HttpStatusCode.NotFound),
            _ctx.Repository.AnalysisRecords);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsNewRobotsTxtUrl_IsSavedAsAllowedNonSiteMapUrl()
    {
        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        UrlModel robotsTxt = AddedUrl(RobotsTxtUrl);
        Assert.Equal((false, true), (robotsTxt.IsSiteMap, robotsTxt.IsAllowed));
    }

    [Fact]
    public async Task RunBatchPart_CountWordsRobotsTxtDisallowingPage_PageIsNotFetched()
    {
        _ctx.Http.Respond(RobotsTxtUrl, () => FakeResponses.Ok(DisallowPrivateRobotsTxt, "text/plain"));

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage(PrivatePageUrl));

        Assert.Equal([RobotsTxtUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsMissingRobotsTxt_PageIsFetched()
    {
        await RunPortionAsync(ECrawlMode.CountWords, SavedPage(PrivatePageUrl));

        Assert.Equal([RobotsTxtUrl, PrivatePageUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsRobotsTxtAnalyzedInPreviousRun_IsNotFetchedAgain()
    {
        _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId);
        _ctx.Repository.SavedContentAnalyses[RobotsTxtId] = new ContentAnalysis
        {
            BatchPartId = BatchPartId, UrlId = RobotsTxtId, ResponseStatusCode = (int)HttpStatusCode.NotFound
        };

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        Assert.Equal([PageUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsRobotsTxtAnalyzedEarlierInPortion_IsNotFetchedAgain()
    {
        UrlModel robotsTxt = _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId);

        await RunPortionAsync(ECrawlMode.CountWords, robotsTxt, SavedPage());

        Assert.Equal([RobotsTxtUrl, PageUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsHostWithoutRobotsTxt_LoadsRobotsFromBaseOnlyOnce()
    {
        RespondHtml(PageUrl, "/news/item.html");

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        _ctx.Repository.Mock.Verify(r => r.LoadRobotsFromBase(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsHostWithoutRobotsTxt_SavesLinksOfHostAsAllowed()
    {
        RespondHtml(PageUrl, PrivatePageUrl);

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        Assert.True(AddedUrl(PrivatePageUrl).IsAllowed);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsCancelledBeforeRobotsTxtFetch_DoesNotAnalyzeRobotsTxt()
    {
        _ctx.AddSavedUrl(RobotsTxtUrl, RobotsTxtId);
        using var cancellationTokenSource = new CancellationTokenSource();
        _ctx.Repository.Mock.Setup(r => r.GetContentAnalysis(BatchPartId, RobotsTxtId))
            .Callback(cancellationTokenSource.Cancel).Returns((ContentAnalysis?)null);
        _ctx.Repository.AddPortion(SavedPage());

        await _ctx.CreateRunner(ECrawlMode.CountWords).RunBatchPart(cancellationTokenSource.Token);

        Assert.Empty(AnalysisRecordsOf(RobotsTxtId));
    }

    [Fact]
    public async Task RunBatchPart_CountWordsPageWithoutRobotsTxtAddress_IsAnalyzed()
    {
        var page = new UrlModel { UrlId = PageId, UrlName = "file:///c:/site/page.html", IsAllowed = true };

        await RunPortionAsync(ECrawlMode.CountWords, page);

        Assert.Equal(new AnalysisRecord(BatchPartId, PageId, HttpStatusCode.NotFound),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    private void AddRobotsToBase(int schemeId, int hostId, string robotsTxt)
    {
        _ctx.Repository.RobotsTxtInBase[(schemeId, hostId)] = robotsTxt;
    }
}
