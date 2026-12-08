using System.Linq;
using System.Net;
using System.Threading.Tasks;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    private const string FirstListedUrl = "https://example.ge/a.html";
    private const string SecondListedUrl = "https://example.ge/b.html";

    private const string SiteMapIndexXml = """
                                           <?xml version="1.0" encoding="UTF-8"?>
                                           <sitemapindex xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
                                             <sitemap>
                                               <loc>https://example.ge/sitemap-a.xml</loc>
                                               <lastmod>2004-10-01T18:23:17+00:00</lastmod>
                                             </sitemap>
                                             <sitemap>
                                               <loc>https://example.ge/sitemap-b.xml.gz</loc>
                                             </sitemap>
                                           </sitemapindex>
                                           """;

    private const string UrlSetXml = """
                                     <?xml version="1.0" encoding="UTF-8"?>
                                     <urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
                                       <url>
                                         <loc>https://example.ge/a.html</loc>
                                         <lastmod>2017-06-14T19:55:25+02:00</lastmod>
                                       </url>
                                       <url>
                                         <loc>https://example.ge/b.html</loc>
                                       </url>
                                     </urlset>
                                     """;

    private const string UrlSetWithForeignNodesXml = """
                                                     <urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
                                                       <!-- comment -->
                                                       <sitemap>
                                                         <loc>https://example.ge/b.html</loc>
                                                       </sitemap>
                                                       <url>
                                                         <!-- comment -->
                                                         <lastmod>2017-06-14</lastmod>
                                                         <loc>https://example.ge/a.html</loc>
                                                       </url>
                                                     </urlset>
                                                     """;

    private const string UnknownRootXml = """
                                          <feed>
                                            <url>
                                              <loc>https://example.ge/a.html</loc>
                                            </url>
                                          </feed>
                                          """;

    private const string TextSiteMap = "https://example.ge/a.html\nhttps://example.ge/b.html\n";

    [Fact]
    public async Task RunBatchPart_SiteMapIndex_SavesListedAddressesAsSiteMaps()
    {
        RespondSiteMap(SiteMapIndexXml);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedSiteMap());

        AssertAddedUrls(("https://example.ge/sitemap-a.xml", true), ("https://example.ge/sitemap-b.xml.gz", true));
    }

    [Fact]
    public async Task RunBatchPart_UrlSet_SavesListedAddressesAsPages()
    {
        RespondSiteMap(UrlSetXml);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedSiteMap());

        AssertAddedUrls((FirstListedUrl, false), (SecondListedUrl, false));
    }

    [Fact]
    public async Task RunBatchPart_UrlSet_AddsGraphNodesFromSiteMap()
    {
        RespondSiteMap(UrlSetXml);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedSiteMap());

        Assert.Equal([(SiteMapId, FirstListedUrl), (SiteMapId, SecondListedUrl)],
            _ctx.Repository.GraphNodes.Select(n => (n.FromUrlId, n.GotUrlNavigation.UrlName)));
    }

    [Fact]
    public async Task RunBatchPart_UrlSetWithForeignNodes_SavesOnlyLocationsOfUrlNodes()
    {
        RespondSiteMap(UrlSetWithForeignNodesXml);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedSiteMap());

        AssertAddedUrls((FirstListedUrl, false));
    }

    [Fact]
    public async Task RunBatchPart_SiteMapWithUnknownRoot_SavesNoUrls()
    {
        RespondSiteMap(UnknownRootXml);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedSiteMap());

        Assert.Empty(_ctx.Repository.AddedUrls);
        Assert.Equal(new AnalysisRecord(BatchPartId, SiteMapId, HttpStatusCode.OK),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task RunBatchPart_TextSiteMap_SavesEveryListedAddress()
    {
        RespondSiteMap(TextSiteMap, "text/plain");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedSiteMap());

        AssertAddedUrls((FirstListedUrl, false), (SecondListedUrl, false));
    }

    [Fact]
    public async Task RunBatchPart_TextSiteMap_AddsGraphNodesFromSiteMap()
    {
        RespondSiteMap(TextSiteMap, "text/plain");

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedSiteMap());

        Assert.Equal([(SiteMapId, FirstListedUrl), (SiteMapId, SecondListedUrl)],
            _ctx.Repository.GraphNodes.Select(n => (n.FromUrlId, n.GotUrlNavigation.UrlName)));
    }

    [Theory]
    [InlineData("https://example.ge/sitemap.xml.gz")]
    [InlineData("https://example.ge/sitemap.xml.GZ")]
    public async Task RunBatchPart_GzippedSiteMap_SavesAddressesOfDecompressedContent(string siteMapName)
    {
        UrlModel siteMap = _ctx.AddSavedUrl(siteMapName, SiteMapId, true);
        _ctx.Http.Respond(siteMapName, () => FakeResponses.Gzipped(UrlSetXml, "application/gzip"));

        await RunPortionAsync(ECrawlMode.CollectTexts, siteMap);

        AssertAddedUrls((FirstListedUrl, false), (SecondListedUrl, false));
    }

    [Fact]
    public async Task RunBatchPart_CountWordsGzippedSiteMap_IsNotSkippedAsNonTextContent()
    {
        AllowAllRobotsInBase();
        UrlModel siteMap = _ctx.AddSavedUrl("https://example.ge/sitemap.xml.gz", SiteMapId, true);
        _ctx.Http.Respond(siteMap.UrlName, () => FakeResponses.Gzipped(UrlSetXml, "application/gzip"));

        await RunPortionAsync(ECrawlMode.CountWords, siteMap);

        AssertAddedUrls((FirstListedUrl, false), (SecondListedUrl, false));
    }

    private UrlModel SavedSiteMap()
    {
        return _ctx.AddSavedUrl(SiteMapUrl, SiteMapId, true);
    }

    private void RespondSiteMap(string content, string mediaType = "application/xml")
    {
        _ctx.Http.Respond(SiteMapUrl, () => FakeResponses.Ok(content, mediaType));
    }

    private void AssertAddedUrls(params (string UrlName, bool IsSiteMap)[] expectedUrls)
    {
        Assert.Equal(expectedUrls, _ctx.Repository.AddedUrls.Select(u => (u.UrlName, u.IsSiteMap)));
    }
}
