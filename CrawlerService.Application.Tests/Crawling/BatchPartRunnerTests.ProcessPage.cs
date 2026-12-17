using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    private const string MovedPageUrl = "https://example.ge/moved.html";
    private static readonly DateTimeOffset ServerLastModified = new(2025, 5, 6, 7, 8, 9, TimeSpan.Zero);

    [Fact]
    public async Task RunBatchPart_InvalidUrlName_FetchesNothing()
    {
        var invalidUrl = new UrlModel { UrlId = PageId, UrlName = "not an address", IsAllowed = true };

        await RunPortionAsync(ECrawlMode.CollectTexts, invalidUrl);

        Assert.Empty(_ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task RunBatchPart_InvalidUrlName_CreatesUnprocessableContentRecord()
    {
        var invalidUrl = new UrlModel { UrlId = PageId, UrlName = "not an address", IsAllowed = true };

        await RunPortionAsync(ECrawlMode.CollectTexts, invalidUrl);

        Assert.Equal(new AnalysisRecord(BatchPartId, PageId, HttpStatusCode.UnprocessableContent),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task RunBatchPart_PageFailsAfterStopRequest_CreatesNoAnalysisRecord()
    {
        using var cancellation = new CancellationTokenSource();
        RespondHtml(PageUrl);
        _ctx.Repository.Mock.Setup(r => r.AddTerm(It.IsAny<string>(), It.IsAny<TermType>()))
            .Callback(() => cancellation.Cancel())
            .Throws(new InvalidOperationException("Term table is locked"));
        _ctx.Repository.AddPortion(SavedPage());

        await _ctx.CreateRunner().RunBatchPart(cancellation.Token);

        Assert.Empty(_ctx.Repository.AnalysisRecords);
    }

    [Fact]
    public async Task RunBatchPart_InvalidUrlName_LogsError()
    {
        var invalidUrl = new UrlModel { UrlId = PageId, UrlName = "not an address", IsAllowed = true };

        await RunPortionAsync(ECrawlMode.CollectTexts, invalidUrl);

        _ctx.Logger.VerifyLogged(LogLevel.Error, "Error when working on not an address", Times.Once());
    }

    [Fact]
    public async Task RunBatchPart_SuccessfulPage_CreatesAnalysisRecordWithOkStatus()
    {
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal(new AnalysisRecord(BatchPartId, PageId, HttpStatusCode.OK),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task RunBatchPart_HtmlPage_SavesFoundLink()
    {
        RespondHtml(PageUrl, "/news/item.html");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal(NewsItemUrl, Assert.Single(_ctx.Repository.AddedUrls).UrlName);
    }

    [Fact]
    public async Task RunBatchPart_HtmlPage_AddsGraphNodeFromPageToFoundLink()
    {
        RespondHtml(PageUrl, "/news/item.html");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        UrlGraphNode graphNode = Assert.Single(_ctx.Repository.GraphNodes);
        Assert.Equal((BatchPartId, PageId, NewsItemUrl),
            (graphNode.BatchPartId, graphNode.FromUrlId, graphNode.GotUrlNavigation.UrlName));
    }

    [Fact]
    public async Task RunBatchPart_HtmlPage_LogsDownloadedContentLength()
    {
        string html = Html();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Ok(html));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Logger.VerifyLogged(LogLevel.Information,
            $"Downloaded {PageUrl}: status 200, content length {html.Length}", Times.Once());
    }

    [Fact]
    public async Task RunBatchPart_HtmlPage_LogsParseSummary()
    {
        RespondHtml(PageUrl, "/news/item.html");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Logger.VerifyLogged(LogLevel.Information,
            $"Parsed {PageUrl}: extracted 1 links, {PageTermsCount} terms", Times.Once());
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task RunBatchPart_RedirectWithRelativeLocation_SavesTargetUrl(HttpStatusCode statusCode)
    {
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Redirect(statusCode, "/moved.html"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal(MovedPageUrl, Assert.Single(_ctx.Repository.AddedUrls).UrlName);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    [InlineData(HttpStatusCode.SeeOther)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task RunBatchPart_UnsuccessfulStatusWithLocation_CreatesSingleAnalysisRecordWithThatStatus(
        HttpStatusCode statusCode)
    {
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Redirect(statusCode, "/moved.html"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal(new AnalysisRecord(BatchPartId, PageId, statusCode),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task RunBatchPart_Redirect_AddsGraphNodeFromPageToTarget()
    {
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Redirect(HttpStatusCode.MovedPermanently, "/moved.html"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        UrlGraphNode graphNode = Assert.Single(_ctx.Repository.GraphNodes);
        Assert.Equal((PageId, MovedPageUrl), (graphNode.FromUrlId, graphNode.GotUrlNavigation.UrlName));
    }

    [Fact]
    public async Task RunBatchPart_RedirectWithAbsoluteLocation_SavesTargetUrl()
    {
        _ctx.Http.Respond(PageUrl,
            () => FakeResponses.Redirect(HttpStatusCode.Found, "https://other.ge/landing.html"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal("https://other.ge/landing.html", Assert.Single(_ctx.Repository.AddedUrls).UrlName);
    }

    [Fact]
    public async Task RunBatchPart_RedirectWithSeveralLocations_FollowsFirstLocation()
    {
        _ctx.Http.Respond(PageUrl,
            () => FakeResponses.Redirect(HttpStatusCode.MovedPermanently, "/moved.html", "/second.html"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal(MovedPageUrl, Assert.Single(_ctx.Repository.AddedUrls).UrlName);
    }

    [Fact]
    public async Task RunBatchPart_Redirect_LogsRedirection()
    {
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Redirect(HttpStatusCode.MovedPermanently, "/moved.html"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Logger.VerifyLogged(LogLevel.Information,
            $"Page {PageUrl} is redirected (301) to {MovedPageUrl}", Times.Once());
    }

    [Fact]
    public async Task RunBatchPart_RedirectWithoutLocation_CreatesAnalysisRecordWithoutSavingUrls()
    {
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Status(HttpStatusCode.MovedPermanently));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal(new AnalysisRecord(BatchPartId, PageId, HttpStatusCode.MovedPermanently),
            Assert.Single(_ctx.Repository.AnalysisRecords));
        Assert.Empty(_ctx.Repository.AddedUrls);
    }

    [Fact]
    public async Task RunBatchPart_SeeOtherWithLocation_DoesNotFollowLocation()
    {
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Redirect(HttpStatusCode.SeeOther, "/moved.html"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Empty(_ctx.Repository.AddedUrls);
    }

    [Fact]
    public async Task RunBatchPart_UnsuccessfulStatus_LogsWarning()
    {
        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Logger.VerifyLogged(LogLevel.Warning, $"Page not loaded {PageUrl}: status 404", Times.Once());
    }

    [Fact]
    public async Task RunBatchPart_UnsuccessfulStatus_LogsNoError()
    {
        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Logger.VerifyLogged(LogLevel.Error, string.Empty, Times.Never());
    }

    [Fact]
    public async Task RunBatchPart_RequestFails_CreatesBadRequestAnalysisRecord()
    {
        _ctx.Http.Respond(PageUrl, () => throw new HttpRequestException("Connection refused"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal(new AnalysisRecord(BatchPartId, PageId, HttpStatusCode.BadRequest),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task RunBatchPart_RequestFails_LogsDownloadError()
    {
        _ctx.Http.Respond(PageUrl, () => throw new HttpRequestException("Connection refused"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Logger.VerifyLogged(LogLevel.Error, $"Error when downloading {PageUrl}", Times.Once());
    }

    [Theory]
    [InlineData("image/png")]
    [InlineData("application/pdf")]
    public async Task RunBatchPart_CountWordsNonTextContent_CreatesUnsupportedMediaTypeRecordWithoutReadingBody(
        string mediaType)
    {
        AllowAllRobotsInBase();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Unreadable(mediaType));

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        Assert.Equal(new AnalysisRecord(BatchPartId, PageId, HttpStatusCode.UnsupportedMediaType),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task RunBatchPart_CountWordsNonTextContent_LogsSkippedContent()
    {
        AllowAllRobotsInBase();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Unreadable("image/png"));

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        _ctx.Logger.VerifyLogged(LogLevel.Information, $"Skipped non-text content image/png of {PageUrl}",
            Times.Once());
    }

    [Theory]
    [InlineData(FakeResponses.HtmlMediaType)]
    [InlineData("TEXT/PLAIN")]
    [InlineData("application/xhtml+xml")]
    [InlineData("application/rss+xml")]
    public async Task RunBatchPart_CountWordsTextContent_CountsWords(string mediaType)
    {
        AllowAllRobotsInBase();
        UrlModel page = SavedPage();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Ok(Html(), mediaType));

        await RunPortionAsync(ECrawlMode.CountWords, page);

        Assert.Equal(PageWordsCount, page.WordsCount);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsContentWithoutMediaType_CountsWords()
    {
        AllowAllRobotsInBase();
        UrlModel page = SavedPage();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Ok(Html(), null));

        await RunPortionAsync(ECrawlMode.CountWords, page);

        Assert.Equal(PageWordsCount, page.WordsCount);
    }

    [Fact]
    public async Task RunBatchPart_CollectTextsNonTextContent_AnalyzesContent()
    {
        UrlModel page = SavedPage();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Ok(Html(), "image/png"));

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Equal(PageWordsCount, page.WordsCount);
    }

    [Fact]
    public async Task RunBatchPart_GzUrlThatIsNoSiteMap_ReadsContentWithoutDecompressing()
    {
        UrlModel page = SavedPage("https://example.ge/archive.gz");
        _ctx.Http.Respond(page.UrlName, () => FakeResponses.Ok(Html()));

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Equal(PageWordsCount, page.WordsCount);
    }

    // --- Last-Modified is a content header: HttpClient keeps it in Content.Headers, not in Headers ---

    [Fact]
    public async Task RunBatchPart_PageWithLastModifiedHeader_SavesServerDateInAnalysisRecord()
    {
        _ctx.Http.Respond(PageUrl, () => WithLastModified(FakeResponses.Ok(Html())));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        VerifyAnalysisRecordWithLastModified(HttpStatusCode.OK, ServerLastModified.LocalDateTime);
    }

    [Fact]
    public async Task RunBatchPart_PageWithoutLastModifiedHeader_SavesAnalysisRecordWithoutServerDate()
    {
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        VerifyAnalysisRecordWithLastModified(HttpStatusCode.OK, null);
    }

    [Fact]
    public async Task RunBatchPart_RedirectWithLastModifiedHeader_SavesServerDateInAnalysisRecord()
    {
        _ctx.Http.Respond(PageUrl,
            () => WithLastModified(FakeResponses.Redirect(HttpStatusCode.MovedPermanently, "/moved.html")));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        VerifyAnalysisRecordWithLastModified(HttpStatusCode.MovedPermanently, ServerLastModified.LocalDateTime);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsNonTextContentWithLastModifiedHeader_SavesServerDateInAnalysisRecord()
    {
        AllowAllRobotsInBase();
        _ctx.Http.Respond(PageUrl, () => WithLastModified(FakeResponses.Unreadable("image/png")));

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        VerifyAnalysisRecordWithLastModified(HttpStatusCode.UnsupportedMediaType, ServerLastModified.LocalDateTime);
    }

    private static HttpResponseMessage WithLastModified(HttpResponseMessage response)
    {
        response.Content.Headers.LastModified = ServerLastModified;
        return response;
    }

    private void VerifyAnalysisRecordWithLastModified(HttpStatusCode statusCode, DateTime? lastModified)
    {
        _ctx.Repository.Mock.Verify(
            r => r.CreateContentAnalysisRecord(BatchPartId, PageId, statusCode, lastModified), Times.Once);
    }
}
