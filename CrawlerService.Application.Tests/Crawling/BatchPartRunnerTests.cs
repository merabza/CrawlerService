using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

//BatchPartRunner tests are split by the runner's areas into the partial files BatchPartRunnerTests.*.cs
public sealed partial class BatchPartRunnerTests : IDisposable
{
    private const int BatchPartId = RunnerTestContext.BatchPartId;

    private const string Site = "https://example.ge";
    private const string PageUrl = "https://example.ge/page.html";
    private const string SecondPageUrl = "https://example.ge/second.html";
    private const string RobotsTxtUrl = "https://example.ge/robots.txt";
    private const string SiteMapUrl = "https://example.ge/sitemap.xml";
    private const string NewsItemUrl = "https://example.ge/news/item.html";
    private const int PageId = 10;
    private const int RobotsTxtId = 11;
    private const int SecondPageId = 12;
    private const int SiteMapId = 13;

    //"<p>გამარჯობა მსოფლიო.</p>" is parsed into 5 terms: <s>, გამარჯობა, მსოფლიო, ".", </s> (2 of them are words)
    private const string FirstWord = "გამარჯობა";
    private const string SecondWord = "მსოფლიო";
    private const int PageTermsCount = 5;
    private const int PageWordsCount = 2;

    private const string AllowAllRobotsTxt = "User-agent: *\nDisallow:";
    private const string DisallowPrivateRobotsTxt = "User-agent: *\nDisallow: /private/";

    private readonly RunnerTestContext _ctx = new();

    public void Dispose()
    {
        _ctx.Dispose();
    }

    //html page with a Georgian sentence and links to the given addresses
    private static string Html(params string[] links)
    {
        return $"<html><head></head><body><p>{FirstWord} {SecondWord}.</p>" +
               string.Concat(links.Select(link => $"<a href=\"{link}\">link</a>")) + "</body></html>";
    }

    private static void AssertOrder(List<string> events, string earlierEvent, string laterEvent)
    {
        int earlierIndex = events.IndexOf(earlierEvent);
        int laterIndex = events.IndexOf(laterEvent);
        Assert.InRange(earlierIndex, 0, laterIndex - 1);
    }

    private UrlModel SavedPage(string urlName = PageUrl, int urlId = PageId)
    {
        return _ctx.AddSavedUrl(urlName, urlId);
    }

    private void RespondHtml(string urlName, params string[] links)
    {
        _ctx.Http.Respond(urlName, () => FakeResponses.Ok(Html(links)));
    }

    private void AllowAllRobotsInBase()
    {
        _ctx.Repository.RobotsTxtInBase[(RunnerTestContext.HttpsSchemeId, RunnerTestContext.ExampleHostId)] =
            AllowAllRobotsTxt;
    }

    private IEnumerable<AnalysisRecord> AnalysisRecordsOf(int urlId)
    {
        return _ctx.Repository.AnalysisRecords.Where(r => r.UrlId == urlId);
    }

    private UrlModel AddedUrl(string urlName)
    {
        return Assert.Single(_ctx.Repository.AddedUrls, u => u.UrlName == urlName);
    }

    private async Task RunPortionAsync(ECrawlMode crawlMode, params UrlModel[] urls)
    {
        _ctx.Repository.AddPortion(urls);
        await _ctx.CreateRunner(crawlMode).RunBatchPart();
    }
}
