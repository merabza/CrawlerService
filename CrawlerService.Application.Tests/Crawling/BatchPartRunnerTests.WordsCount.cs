using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.HostContentBlocks;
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

    //previousTotalWords: null - the page is analysed for the first time; otherwise it is already counted
    //in the pages of its blocks
    [Theory]
    [InlineData(null, 0, 20, 1)]
    [InlineData(null, 2, 20, 3)]
    [InlineData(null, 3, 0, 4)]
    [InlineData(5, 3, 20, 3)]
    [InlineData(5, 4, 0, 4)]
    public async Task RunBatchPart_BlockRepeatedOnOtherPagesOfHost_IsLeftOutOfContentOnlyFromThreePages(
        int? previousTotalWords, int pagesCountBefore, int expectedContentWords, int expectedPagesCountAfter)
    {
        AllowAllRobotsInBase();
        UrlModel page = SavedPage();
        page.TotalWordsCount = previousTotalWords;
        string paragraph = string.Join(' ', Enumerable.Repeat($"{FirstWord} {SecondWord}", 10));
        long blockHash = PageQualityAnalyzer.GetBlockHash(paragraph.Split(' '));
        if (pagesCountBefore > 0)
        {
            _ctx.Repository.HostContentBlocks[(RunnerTestContext.ExampleHostId, blockHash)] = new HostContentBlock
            {
                HostId = RunnerTestContext.ExampleHostId, BlockHash = blockHash, PagesCount = pagesCountBefore
            };
        }

        _ctx.Http.Respond(PageUrl, () => FakeResponses.Ok($"<html><body><p>{paragraph}.</p></body></html>"));

        await RunPortionAsync(ECrawlMode.CountWords, page);

        Assert.Equal((20, expectedContentWords, expectedPagesCountAfter),
            (page.TotalWordsCount, page.ContentWordsCount,
                _ctx.Repository.HostContentBlocks[(RunnerTestContext.ExampleHostId, blockHash)].PagesCount));
    }

    [Fact]
    public async Task RunBatchPart_PageWithoutContentBlocks_DoesNotLookForHostBlocks()
    {
        AllowAllRobotsInBase();
        UrlModel page = SavedPage();
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Ok($"<html><body><p>{FirstWord}.</p></body></html>"));

        await RunPortionAsync(ECrawlMode.CountWords, page);

        _ctx.Repository.Mock.Verify(
            r => r.GetOrAddHostContentBlocks(It.IsAny<int>(), It.IsAny<IReadOnlyCollection<long>>()), Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_PageOfUnsavedHost_CountsContentWithoutHostBlocks()
    {
        AllowAllRobotsInBase();
        UrlModel page = SavedPage();
        page.HostId = 0;
        string paragraph = string.Join(' ', Enumerable.Repeat($"{FirstWord} {SecondWord}", 10));
        _ctx.Http.Respond(PageUrl, () => FakeResponses.Ok($"<html><body><p>{paragraph}.</p></body></html>"));

        await RunPortionAsync(ECrawlMode.CountWords, page);

        Assert.Equal(20, page.ContentWordsCount);
        _ctx.Repository.Mock.Verify(
            r => r.GetOrAddHostContentBlocks(It.IsAny<int>(), It.IsAny<IReadOnlyCollection<long>>()), Times.Never);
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
