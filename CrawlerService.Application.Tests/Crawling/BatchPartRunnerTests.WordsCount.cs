using System.Linq;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    private const string NestedPageUrl = "https://example.ge/news/today/page.html";

    [Fact]
    public async Task RunBatchPart_FirstCount_SavesWordsCountOnUrl()
    {
        UrlModel page = SavedPage();
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Equal(PageWordsCount, page.WordsCount);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsMode_SavesWordsCountOnUrl()
    {
        AllowAllRobotsInBase();
        UrlModel page = SavedPage();
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CountWords, page);

        Assert.Equal(PageWordsCount, page.WordsCount);
    }

    [Fact]
    public async Task RunBatchPart_FirstCount_AddsWordsAndPageToEveryContainingFolder()
    {
        RespondHtml(NestedPageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage(NestedPageUrl));

        Assert.Equal([("/", 2L, 1), ("/news/", 2L, 1), ("/news/today/", 2L, 1)],
            _ctx.Repository.AddedPseudoFolders.Select(f => (f.FolderPath, f.WordsCount, f.PagesCount)));
    }

    [Fact]
    public async Task RunBatchPart_Recount_AddsOnlyWordsDifferenceToFolder()
    {
        PseudoFolder rootFolder = SaveRootFolder(100, 10);
        UrlModel page = SavedPage();
        page.WordsCount = 5;
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Equal((97L, 10), (rootFolder.WordsCount, rootFolder.PagesCount));
    }

    [Fact]
    public async Task RunBatchPart_Recount_ReplacesWordsCountOnUrl()
    {
        UrlModel page = SavedPage();
        page.WordsCount = 5;
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Equal(PageWordsCount, page.WordsCount);
    }

    [Fact]
    public async Task RunBatchPart_FolderInBase_ReceivesWordsWithoutBeingAddedAgain()
    {
        PseudoFolder rootFolder = SaveRootFolder(0, 0);
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal((2L, 1), (rootFolder.WordsCount, rootFolder.PagesCount));
        Assert.Empty(_ctx.Repository.AddedPseudoFolders);
    }

    [Fact]
    public async Task RunBatchPart_UrlWithoutFolder_IsAttachedToDeepestContainingFolder()
    {
        UrlModel page = SavedPage(NestedPageUrl);
        RespondHtml(NestedPageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Equal("/news/today/", page.PseudoFolderNavigation?.FolderPath);
    }

    [Fact]
    public async Task RunBatchPart_UrlWithFolderId_KeepsItsFolder()
    {
        UrlModel page = SavedPage(NestedPageUrl);
        page.PseudoFolderId = 77;
        RespondHtml(NestedPageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Null(page.PseudoFolderNavigation);
    }

    [Fact]
    public async Task RunBatchPart_UrlWithFolderNavigation_KeepsItsFolder()
    {
        PseudoFolder rootFolder = SaveRootFolder(0, 0);
        UrlModel page = SavedPage(NestedPageUrl);
        page.PseudoFolderNavigation = rootFolder;
        RespondHtml(NestedPageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Same(rootFolder, page.PseudoFolderNavigation);
    }

    [Fact]
    public async Task RunBatchPart_ContentNotParsedAsHtml_DoesNotCountWords()
    {
        UrlModel page = SavedPage();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Ok("just a text without html", "text/plain"));

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Null(page.WordsCount);
        Assert.Null(page.TotalWordsCount);
        Assert.Null(page.ContentWordsCount);
        Assert.Empty(_ctx.Repository.AddedPseudoFolders);
    }

    [Fact]
    public async Task RunBatchPart_NonHttpPageWithHttpBaseAddress_CountsWordsWithoutFolders()
    {
        const string pageName = "file:///c:/site/page.html";
        var page = new UrlModel { UrlId = PageId, UrlName = pageName, IsAllowed = true };
        _ctx.Http.Respond(pageName,
            () => FakeResponses.Ok(
                $"<html><head><base href=\"{Site}/\"></head><body><p>{FirstWord} {SecondWord}.</p></body></html>"));

        await RunPortionAsync(ECrawlMode.CollectTexts, page);

        Assert.Equal(PageWordsCount, page.WordsCount);
        Assert.Empty(_ctx.Repository.AddedPseudoFolders);
    }

    [Theory]
    [InlineData(ECrawlMode.CollectTexts)]
    [InlineData(ECrawlMode.CountWords)]
    public async Task RunBatchPart_HtmlPage_SavesQualityMetricsOnUrl(ECrawlMode crawlMode)
    {
        AllowAllRobotsInBase();
        UrlModel page = SavedPage();
        string paragraph = string.Join(' ', Enumerable.Repeat($"{FirstWord} {SecondWord}", 10));
        _ctx.Http.Respond(PageUrl,
            () => FakeResponses.Ok(
                $"<html><body><nav><a href=\"/\">{FirstWord}</a></nav><p>{paragraph}.</p></body></html>"));

        await RunPortionAsync(crawlMode, page);

        Assert.Equal((21, 1, 20, 2, 1),
            (page.TotalWordsCount, page.LinkWordsCount, page.ContentWordsCount, page.ContentUniqueWordsCount,
                page.ContentSentencesCount));
    }

    private PseudoFolder SaveRootFolder(long wordsCount, int pagesCount)
    {
        var rootFolder = new PseudoFolder
        {
            PfId = 50,
            HostId = RunnerTestContext.ExampleHostId,
            SchemeId = RunnerTestContext.HttpsSchemeId,
            FolderPath = "/",
            FolderHashCode = $"{Site}/".GetDeterministicHashCode(),
            WordsCount = wordsCount,
            PagesCount = pagesCount,
            HostNavigation = _ctx.Repository.Hosts[RunnerTestContext.ExampleHost],
            SchemeNavigation = _ctx.Repository.Schemes["https"]
        };
        _ctx.Repository.SavedPseudoFolders.Add(rootFolder);
        return rootFolder;
    }
}
