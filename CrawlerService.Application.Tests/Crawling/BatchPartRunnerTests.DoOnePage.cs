using System.Net;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    [Fact]
    public async Task DoOnePage_CancelledToken_ReturnsFalseWithoutResolvingUrl()
    {
        using var cancellationTokenSource = new CancellationTokenSource();
        await cancellationTokenSource.CancelAsync();

        bool result = await _ctx.CreateRunner().DoOnePage(PageUrl, false, cancellationTokenSource.Token);

        Assert.False(result);
        _ctx.Repository.Mock.Verify(r => r.CheckAddHostName(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DoOnePage_InvalidAddress_ReturnsFalse()
    {
        bool result = await _ctx.CreateRunner().DoOnePage("not an address", false);

        Assert.False(result);
    }

    [Fact]
    public async Task DoOnePage_NewUrl_ReturnsTrue()
    {
        bool result = await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        Assert.True(result);
    }

    [Fact]
    public async Task DoOnePage_NewUrl_FetchesPage()
    {
        await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        Assert.Equal([PageUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task DoOnePage_NewUrl_SavesUrlBeforeFetchingPage()
    {
        await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        AssertOrder(_ctx.Repository.Events, CrawlerRepositoryFake.SaveEvent, CrawlerRepositoryFake.FetchEvent(PageUrl));
    }

    [Fact]
    public async Task DoOnePage_NewUrl_CreatesAnalysisRecordForSavedUrl()
    {
        RespondHtml(PageUrl);

        await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        UrlModel page = AddedUrl(PageUrl);
        Assert.NotEqual(0, page.UrlId);
        Assert.Equal(new AnalysisRecord(BatchPartId, page.UrlId, HttpStatusCode.OK),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task DoOnePage_NewUrl_SavesChangesAfterAnalysis()
    {
        RespondHtml(PageUrl);

        await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        Assert.Equal(CrawlerRepositoryFake.SaveEvent, _ctx.Repository.Events[^1]);
    }

    [Fact]
    public async Task DoOnePage_AnalyzedUrlWithoutReanalyze_ReturnsFalse()
    {
        SavedPage();
        AddSavedAnalysis(PageId);

        bool result = await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        Assert.False(result);
    }

    [Fact]
    public async Task DoOnePage_AnalyzedUrlWithoutReanalyze_DoesNotFetchPage()
    {
        SavedPage();
        AddSavedAnalysis(PageId);

        await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        Assert.Empty(_ctx.Http.RequestedUris);
        _ctx.Repository.Mock.Verify(r => r.DeleteContentAnalysis(It.IsAny<ContentAnalysis>()), Times.Never);
    }

    [Fact]
    public async Task DoOnePage_AnalyzedUrlWithReanalyze_DeletesAnalysis()
    {
        SavedPage();
        ContentAnalysis contentAnalysis = AddSavedAnalysis(PageId);

        await _ctx.CreateRunner().DoOnePage(PageUrl, true);

        _ctx.Repository.Mock.Verify(r => r.DeleteContentAnalysis(contentAnalysis), Times.Once);
    }

    [Fact]
    public async Task DoOnePage_AnalyzedUrlWithReanalyze_ProcessesPageAgain()
    {
        SavedPage();
        AddSavedAnalysis(PageId);

        bool result = await _ctx.CreateRunner().DoOnePage(PageUrl, true);

        Assert.True(result);
        Assert.Equal([PageUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task DoOnePage_SavedUrlWithoutAnalysis_ProcessesPage()
    {
        SavedPage();

        bool result = await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        Assert.True(result);
        Assert.Equal([PageUrl], _ctx.Http.RequestedUris);
    }

    [Fact]
    public async Task DoOnePage_CalledTwice_ResolvesHostForEveryCall()
    {
        BatchPartRunner runner = _ctx.CreateRunner();

        await runner.DoOnePage(PageUrl, false);
        await runner.DoOnePage(SecondPageUrl, false);

        _ctx.Repository.Mock.Verify(r => r.CheckAddHostName(RunnerTestContext.ExampleHost), Times.Exactly(2));
    }

    [Fact]
    public async Task DoOnePage_CancelledWhileCheckingAnalysis_SavesNothing()
    {
        SavedPage();
        using var cancellationTokenSource = new CancellationTokenSource();
        _ctx.Repository.Mock.Setup(r => r.GetContentAnalysis(BatchPartId, PageId))
            .Callback(cancellationTokenSource.Cancel).Returns((ContentAnalysis?)null);

        await _ctx.CreateRunner().DoOnePage(PageUrl, false, cancellationTokenSource.Token);

        _ctx.Repository.Mock.Verify(r => r.SaveChangesWithTransaction(), Times.Never);
    }

    [Fact]
    public async Task DoOnePage_Redirect_AddsGraphNodeToTarget()
    {
        SavedPage();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Redirect(HttpStatusCode.MovedPermanently, "/moved.html"));

        await _ctx.CreateRunner().DoOnePage(PageUrl, false);

        UrlGraphNode graphNode = Assert.Single(_ctx.Repository.GraphNodes);
        Assert.Equal((PageId, MovedPageUrl), (graphNode.FromUrlId, graphNode.GotUrlNavigation.UrlName));
    }

    private ContentAnalysis AddSavedAnalysis(int urlId)
    {
        var contentAnalysis = new ContentAnalysis
        {
            CaId = 60, BatchPartId = BatchPartId, UrlId = urlId, ResponseStatusCode = (int)HttpStatusCode.OK
        };
        _ctx.Repository.SavedContentAnalyses[urlId] = contentAnalysis;
        return contentAnalysis;
    }
}
