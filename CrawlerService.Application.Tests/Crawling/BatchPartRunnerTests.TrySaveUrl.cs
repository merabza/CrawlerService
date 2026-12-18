using System;
using System.Linq;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    private const string DeepPageUrl = "https://example.ge/a/b/page.html";
    private const int LinkedUrlId = 20;
    private const int SourcePageId = 30;

    //two different addresses with the same deterministic hash code
    private const string FirstCollidingUrl = "https://example.ge/p48800.html";
    private const string SecondCollidingUrl = "https://example.ge/p118275.html";

    //the same on a host that is not saved yet (its urls are not looked up in the database)
    private const string FirstCollidingNewHostUrl = "https://new.ge/p50872.html";
    private const string SecondCollidingNewHostUrl = "https://new.ge/p270687.html";

    [Fact]
    public void TrySaveUrl_InvalidAddress_ReturnsNullWithoutSaving()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "not an address", 0, BatchPartId);

        Assert.Null(url);
        Assert.Empty(_ctx.Repository.AddedUrls);
    }

    [Fact]
    public void TrySaveUrl_NewUrl_ReturnsAddedUrl()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);

        Assert.Same(Assert.Single(_ctx.Repository.AddedUrls), url);
    }

    [Fact]
    public void TrySaveUrl_NewUrl_IsAddedWithItsHashCodeHostExtensionAndScheme()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);

        Assert.Equal((PageUrl.GetDeterministicHashCode(), RunnerTestContext.ExampleHost, ".html", "https"),
            (url?.UrlHashCode, url?.HostNavigation.HostName, url?.ExtensionNavigation.ExtName,
                url?.SchemeNavigation.SchName));
    }

    [Fact]
    public void TrySaveUrl_UrlWithoutExtension_UsesNoExtensionPlaceholder()
    {
        UrlModel? url = _ctx.CreateRunner()
            .TrySaveUrl(_ctx.Repository.Object, "https://example.ge/news/", 0, BatchPartId);

        Assert.Equal(RunnerTestContext.NoExtension, url?.ExtensionNavigation.ExtName);
    }

    [Fact]
    public void TrySaveUrl_UrlWithoutHost_UsesInvalidHostNamePlaceholder()
    {
        UrlModel? url = _ctx.CreateRunner()
            .TrySaveUrl(_ctx.Repository.Object, "urn:isbn:0451450523", 0, BatchPartId);

        Assert.Equal("InvalidHostName", url?.HostNavigation.HostName);
    }

    [Fact]
    public void TrySaveUrl_NonAsciiAddress_SavesEscapedAddress()
    {
        UrlModel? url = _ctx.CreateRunner()
            .TrySaveUrl(_ctx.Repository.Object, "https://example.ge/ა.html", 0, BatchPartId);

        Assert.Equal("https://example.ge/%E1%83%90.html", url?.UrlName);
    }

    [Fact]
    public void TrySaveUrl_NonAsciiAddressLongerThanColumnWhenEscaped_ReturnsNullWithoutSaving()
    {
        string longUrl = NonAsciiUrlOfEscapedLength(UrlModelConstants.UrlNameLength + 1);

        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, longUrl, 0, BatchPartId);

        Assert.Null(url);
        Assert.Empty(_ctx.Repository.AddedUrls);
    }

    [Fact]
    public void TrySaveUrl_NonAsciiAddressFillingColumnWhenEscaped_SavesIt()
    {
        string longUrl = NonAsciiUrlOfEscapedLength(UrlModelConstants.UrlNameLength);

        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, longUrl, 0, BatchPartId);

        Assert.Equal(UrlModelConstants.UrlNameLength, url?.UrlName.Length);
    }

    [Fact]
    public void TrySaveUrl_AsciiAddressLongerThanColumn_ReturnsNullInsteadOfTruncating()
    {
        string longUrl = "https://example.ge/" + new string('a', UrlModelConstants.UrlNameLength);

        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, longUrl, 0, BatchPartId);

        Assert.Null(url);
        Assert.Empty(_ctx.Repository.AddedUrls);
    }

    //decoding would turn these into other addresses: "+" into a space, %2F into a new path segment,
    //%3F into a query, %26 into a new parameter, %2B into a space, and non-UTF-8 bytes into U+FFFD
    [Theory]
    [InlineData("https://example.ge/c++/page.html")]
    [InlineData("https://example.ge/a%2Fb.html")]
    [InlineData("https://example.ge/a%3Fb.html")]
    [InlineData("https://example.ge/search?q=a%26b&x=1")]
    [InlineData("https://example.ge/search?q=1%2B1")]
    [InlineData("https://example.ge/%D7%E0.html")]
    public void TrySaveUrl_AddressThatDecodingWouldChange_IsSavedUnchanged(string address)
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, address, 0, BatchPartId);

        Assert.Equal(address, url?.UrlName);
    }

    [Fact]
    public void TrySaveUrl_LowercaseEscapes_AreSavedUppercase()
    {
        UrlModel? url = _ctx.CreateRunner()
            .TrySaveUrl(_ctx.Repository.Object, "https://example.ge/%e1%83%90.html", 0, BatchPartId);

        Assert.Equal("https://example.ge/%E1%83%90.html", url?.UrlName);
    }

    [Fact]
    public void TrySaveUrl_SiteMapFlag_IsSavedOnNewUrl()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, SiteMapUrl, 0, BatchPartId, true);

        Assert.True(url?.IsSiteMap);
    }

    [Fact]
    public void TrySaveUrl_NewUrl_IsPlacedIntoDeepestContainingFolder()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, DeepPageUrl, 0, BatchPartId);

        Assert.Equal("/a/b/", url?.PseudoFolderNavigation?.FolderPath);
    }

    [Fact]
    public void TrySaveUrl_NewUrl_CreatesFolderChainFromRoot()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, DeepPageUrl, 0, BatchPartId);

        Assert.Equal([("/", null), ("/a/", "/"), ("/a/b/", "/a/")],
            _ctx.Repository.AddedPseudoFolders.Select(f => (f.FolderPath, f.ParentPseudoFolderNavigation?.FolderPath)));
    }

    [Fact]
    public void TrySaveUrl_NewFolders_GetHashCodesOfTheirAddresses()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, DeepPageUrl, 0, BatchPartId);

        Assert.Equal(
            [
                "https://example.ge/".GetDeterministicHashCode(), "https://example.ge/a/".GetDeterministicHashCode(),
                "https://example.ge/a/b/".GetDeterministicHashCode()
            ],
            _ctx.Repository.AddedPseudoFolders.Select(f => f.FolderHashCode));
    }

    [Fact]
    public void TrySaveUrl_NewFolders_BelongToHostAndSchemeOfUrl()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);

        PseudoFolder rootFolder = Assert.Single(_ctx.Repository.AddedPseudoFolders);
        Assert.Equal((RunnerTestContext.ExampleHost, "https"),
            (rootFolder.HostNavigation.HostName, rootFolder.SchemeNavigation.SchName));
    }

    [Fact]
    public void TrySaveUrl_UrlsOfSameFolder_CreateFolderOnce()
    {
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.TrySaveUrl(_ctx.Repository.Object, "https://example.ge/a/first.html", 0, BatchPartId);
        runner.TrySaveUrl(_ctx.Repository.Object, "https://example.ge/a/second.html", 0, BatchPartId);

        Assert.Equal(["/", "/a/"], _ctx.Repository.AddedPseudoFolders.Select(f => f.FolderPath));
    }

    [Fact]
    public void TrySaveUrl_FolderInBase_IsReused()
    {
        PseudoFolder rootFolder = SaveRootFolder(0, 0);

        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);

        Assert.Same(rootFolder, url?.PseudoFolderNavigation);
        Assert.Empty(_ctx.Repository.AddedPseudoFolders);
    }

    [Fact]
    public void TrySaveUrl_NewHost_DoesNotLookUpFoldersInBase()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "https://new.ge/page.html", 0, BatchPartId);

        _ctx.Repository.Mock.Verify(
            r => r.GetPseudoFolder(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public void TrySaveUrl_NewScheme_DoesNotLookUpFoldersInBase()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "ftp://example.ge/page.html", 0, BatchPartId);

        _ctx.Repository.Mock.Verify(
            r => r.GetPseudoFolder(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public void TrySaveUrl_NewHost_DoesNotLookUpUrlInBase()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "https://new.ge/page.html", 0, BatchPartId);

        VerifyUrlNotLookedUp();
    }

    [Fact]
    public void TrySaveUrl_NewExtension_DoesNotLookUpUrlInBase()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "https://example.ge/page.newext", 0, BatchPartId);

        VerifyUrlNotLookedUp();
    }

    [Fact]
    public void TrySaveUrl_NewScheme_DoesNotLookUpUrlInBase()
    {
        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "ftp://example.ge/page.html", 0, BatchPartId);

        VerifyUrlNotLookedUp();
    }

    [Fact]
    public void TrySaveUrl_SavedUrl_ReturnsItWithoutAdding()
    {
        UrlModel savedUrl = SavedPage();

        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);

        Assert.Same(savedUrl, url);
        Assert.Empty(_ctx.Repository.AddedUrls);
    }

    [Fact]
    public void TrySaveUrl_SameNewUrlTwice_AddsItOnce()
    {
        BatchPartRunner runner = _ctx.CreateRunner();

        UrlModel? firstUrl = runner.TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);
        UrlModel? secondUrl = runner.TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);

        Assert.Single(_ctx.Repository.AddedUrls);
        Assert.Same(firstUrl, secondUrl);
    }

    [Fact]
    public void TrySaveUrl_HashCodeCollision_AddsBothUrls()
    {
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.TrySaveUrl(_ctx.Repository.Object, FirstCollidingUrl, 0, BatchPartId);
        runner.TrySaveUrl(_ctx.Repository.Object, SecondCollidingUrl, 0, BatchPartId);

        Assert.Equal([FirstCollidingUrl, SecondCollidingUrl], _ctx.Repository.AddedUrls.Select(u => u.UrlName));
    }

    [Fact]
    public void TrySaveUrl_HashCodeCollisionOnNewHost_AddsBothUrls()
    {
        Assert.Equal(FirstCollidingNewHostUrl.GetDeterministicHashCode(),
            SecondCollidingNewHostUrl.GetDeterministicHashCode());
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.TrySaveUrl(_ctx.Repository.Object, FirstCollidingNewHostUrl, 0, BatchPartId);
        UrlModel? secondUrl = runner.TrySaveUrl(_ctx.Repository.Object, SecondCollidingNewHostUrl, 0, BatchPartId);

        Assert.Equal(SecondCollidingNewHostUrl, secondUrl?.UrlName);
        Assert.Equal([FirstCollidingNewHostUrl, SecondCollidingNewHostUrl],
            _ctx.Repository.AddedUrls.Select(u => u.UrlName));
    }

    [Fact]
    public void TrySaveUrl_FirstCollidingUrlAgainBeforeSaving_ReturnsItWithoutAdding()
    {
        BatchPartRunner runner = _ctx.CreateRunner();
        UrlModel? firstUrl = runner.TrySaveUrl(_ctx.Repository.Object, FirstCollidingUrl, 0, BatchPartId);
        runner.TrySaveUrl(_ctx.Repository.Object, SecondCollidingUrl, 0, BatchPartId);

        UrlModel? firstUrlAgain = runner.TrySaveUrl(_ctx.Repository.Object, FirstCollidingUrl, 0, BatchPartId);

        Assert.Same(firstUrl, firstUrlAgain);
        Assert.Equal(2, _ctx.Repository.AddedUrls.Count);
    }

    [Fact]
    public void TrySaveUrl_SeveralUrls_ResolveHostExtensionAndSchemeOnce()
    {
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);
        runner.TrySaveUrl(_ctx.Repository.Object, SecondPageUrl, 0, BatchPartId);

        _ctx.Repository.Mock.Verify(r => r.CheckAddHostName(RunnerTestContext.ExampleHost), Times.Once);
        _ctx.Repository.Mock.Verify(r => r.CheckAddExtensionName(".html"), Times.Once);
        _ctx.Repository.Mock.Verify(r => r.CheckAddSchemeName("https"), Times.Once);
    }

    [Fact]
    public void TrySaveUrl_SavedUrlWithoutSourcePage_DoesNotCheckGraph()
    {
        SavedPage();

        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId);

        VerifyGraphNotChecked();
    }

    [Fact]
    public void TrySaveUrl_SavedUrlWithoutBatchPart_DoesNotCheckGraph()
    {
        SavedPage();

        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, SourcePageId, 0);

        VerifyGraphNotChecked();
    }

    [Fact]
    public void TrySaveUrl_SavedUrlLinkedFromPage_ChecksGraphEntryInBase()
    {
        SavedPage();

        _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, SourcePageId, BatchPartId);

        _ctx.Repository.Mock.Verify(r => r.UrlGraphEntryExists(SourcePageId, PageId, BatchPartId), Times.Once);
    }

    [Fact]
    public void TrySaveUrl_RepositoryFails_ThrowsExceptionWithAddress()
    {
        var repositoryException = new InvalidOperationException("Database is not available");
        _ctx.Repository.Mock.Setup(r => r.CheckAddHostName(It.IsAny<string>())).Throws(repositoryException);
        BatchPartRunner runner = _ctx.CreateRunner();

        var exception =
            Assert.Throws<Exception>(() => runner.TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId));

        Assert.Equal($"Error occurred executing TrySaveUrl for {PageUrl}", exception.Message);
        Assert.Same(repositoryException, exception.InnerException);
    }

    [Fact]
    public void TrySaveUrl_RepositoryFails_LogsError()
    {
        _ctx.Repository.Mock.Setup(r => r.CheckAddHostName(It.IsAny<string>()))
            .Throws(new InvalidOperationException("Database is not available"));
        BatchPartRunner runner = _ctx.CreateRunner();

        Assert.Throws<Exception>(() => runner.TrySaveUrl(_ctx.Repository.Object, PageUrl, 0, BatchPartId));

        _ctx.Logger.VerifyLogged(LogLevel.Error, $"Error occurred executing TrySaveUrl for {PageUrl}",
            Times.Once());
    }

    // --- graph nodes of links found on a page ---

    [Fact]
    public async Task RunBatchPart_LinkToSavedUrl_AddsGraphNode()
    {
        _ctx.AddSavedUrl(NewsItemUrl, LinkedUrlId);
        RespondHtml(PageUrl, "/news/item.html");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        UrlGraphNode graphNode = Assert.Single(_ctx.Repository.GraphNodes);
        Assert.Equal((PageId, LinkedUrlId), (graphNode.FromUrlId, graphNode.GotUrlNavigation.UrlId));
    }

    [Fact]
    public async Task RunBatchPart_LinkToSavedUrlWithGraphEntryInBase_AddsNoGraphNode()
    {
        _ctx.AddSavedUrl(NewsItemUrl, LinkedUrlId);
        _ctx.Repository.SavedGraphEntries.Add((PageId, LinkedUrlId));
        RespondHtml(PageUrl, "/news/item.html");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Empty(_ctx.Repository.GraphNodes);
    }

    [Fact]
    public async Task RunBatchPart_LinkRepeatedOnPage_AddsUrlOnce()
    {
        RespondHtml(PageUrl, "/news/item.html", "/news/item.html");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Single(_ctx.Repository.AddedUrls);
    }

    [Fact]
    public async Task RunBatchPart_LinkRepeatedOnPage_AddsGraphNodeOnce()
    {
        RespondHtml(PageUrl, "/news/item.html", "/news/item.html");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Single(_ctx.Repository.GraphNodes);
    }

    [Fact]
    public async Task RunBatchPart_LinkRepeatedOnPage_DoesNotCheckGraphEntryOfUnsavedUrl()
    {
        RespondHtml(PageUrl, "/news/item.html", "/news/item.html");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        VerifyGraphNotChecked();
    }

    private void VerifyUrlNotLookedUp()
    {
        _ctx.Repository.Mock.Verify(
            r => r.GetUrl(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
            Times.Never);
        _ctx.Repository.Mock.Verify(r => r.AddUrl(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HostModel>(),
            It.IsAny<ExtensionModel>(), It.IsAny<SchemeModel>(), It.IsAny<bool>(), It.IsAny<bool>(),
            It.IsAny<PseudoFolder?>()), Times.Once);
    }

    [Fact]
    public void TrySaveUrl_UselessPageLinkedFromPage_SavesUrlAsNotAllowed()
    {
        UrlModel? url = _ctx.CreateRunner()
            .TrySaveUrl(_ctx.Repository.Object, "https://example.ge/login", SourcePageId, BatchPartId);

        Assert.False(url?.IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_UselessPageAsStartPoint_SavesUrlAsAllowed()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "https://example.ge/login", 0,
            BatchPartId);

        Assert.True(url?.IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_UselessPageFromSiteMapIndex_SavesUrlAsAllowed()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, "https://example.ge/en/sitemap.xml",
            SourcePageId, BatchPartId, true);

        Assert.True(url?.IsAllowed);
    }

    [Fact]
    public void TrySaveUrl_OrdinaryPageLinkedFromPage_SavesUrlAsAllowed()
    {
        UrlModel? url = _ctx.CreateRunner().TrySaveUrl(_ctx.Repository.Object, PageUrl, SourcePageId, BatchPartId);

        Assert.True(url?.IsAllowed);
    }

    private void VerifyGraphNotChecked()
    {
        _ctx.Repository.Mock.Verify(r => r.UrlGraphEntryExists(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    //unescaped, the address is far shorter than the UrlName column: escaping turns each Georgian letter
    //into 9 characters ("ა" -> "%E1%83%90")
    private static string NonAsciiUrlOfEscapedLength(int escapedLength)
    {
        const string prefix = "https://example.ge/";
        const int georgianLettersCount = 200;
        const int escapedGeorgianLetterLength = 9;

        return prefix + new string('ა', georgianLettersCount) + new string('a',
            escapedLength - prefix.Length - georgianLettersCount * escapedGeorgianLetterLength);
    }
}
