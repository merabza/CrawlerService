using System.Collections.Generic;
using System.Linq;
using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlModels;
using Xunit;

namespace CrawlerService.Application.Tests.Repositories;

public sealed partial class CrawlerRepositoryTests
{
    [Fact]
    public void GetOnePortionUrls_MixedUrls_ReturnsAllowedUrlsOfBatchNotAnalysedInPartOrderedById()
    {
        TwoBatchesData data = SeedTwoBatches();
        UrlModel analysedInPart = SeedUrl("/analysed", data.Host, data.Extension, data.Scheme, true);
        UrlModel notAnalysed = SeedUrl("/new", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/not-allowed", data.Host, data.Extension, data.Scheme, false);
        UrlModel analysedInOtherPart = SeedUrl("/analysed-other", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/other-scheme", data.Host, data.Extension, data.OtherScheme, true);
        SeedUrl("/other-batch", data.OtherBatchHost, data.Extension, data.Scheme, true);
        UrlModel last = SeedUrl("/last", data.Host, data.Extension, data.Scheme, true);
        SeedContentAnalysis(data.Part, analysedInPart);
        SeedContentAnalysis(data.OtherPartOfBatch, analysedInOtherPart);

        List<UrlModel> result = _repository.GetOnePortionUrls(data.Part.BpId, 10);

        List<int> expected = [notAnalysed.UrlId, analysedInOtherPart.UrlId, last.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrls_MoreUrlsThanMaxCount_ReturnsFirstUrlsWithExtensions()
    {
        TwoBatchesData data = SeedTwoBatches();
        UrlModel first = SeedUrl("/first", data.Host, data.Extension, data.Scheme, true);
        UrlModel second = SeedUrl("/second", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/third", data.Host, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrls(data.Part.BpId, 2);

        List<int> expected = [first.UrlId, second.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
        Assert.All(result, u => Assert.Equal(".html", u.ExtensionNavigation.ExtName));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_MixedUrls_ReturnsAllowedNotProhibitedUrlsNotAnalysedInPart()
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel host = data.Host;
        SchemeModel scheme = data.Scheme;
        ExtensionModel extension = data.Extension;
        HostModel prohibitedHost = Seed(new HostModel { HostName = "bad.ge", HostProhibited = true });
        SchemeModel prohibitedScheme = Seed(new SchemeModel { SchName = "ftp", SchProhibited = true });
        ExtensionModel prohibitedExtension = Seed(new ExtensionModel { ExtName = ".exe", ExtProhibited = true });
        UrlModel first = SeedUrl("/first", host, extension, scheme, true);
        SeedUrl("/not-allowed", host, extension, scheme, false);
        SeedUrl("/prohibited-host", prohibitedHost, extension, scheme, true);
        SeedUrl("/prohibited-scheme", host, extension, prohibitedScheme, true);
        SeedUrl("/prohibited-extension", host, prohibitedExtension, scheme, true);
        UrlModel analysedInPart = SeedUrl("/analysed", host, extension, scheme, true);
        UrlModel analysedInOtherPart = SeedUrl("/analysed-other", host, extension, scheme, true);
        SeedContentAnalysis(data.Part, analysedInPart);
        SeedContentAnalysis(data.OtherPartOfBatch, analysedInOtherPart);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        List<int> expected = [first.UrlId, analysedInOtherPart.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_UrlsInRatedFolders_OrdersByFolderWordsCountDescending()
    {
        TwoBatchesData data = SeedTwoBatches();
        PseudoFolder smallFolder = SeedPseudoFolder("/small/", data.Host, data.Scheme, 100);
        PseudoFolder largeFolder = SeedPseudoFolder("/large/", data.Host, data.Scheme, 500);
        UrlModel withoutFolder = SeedUrl("/page", data.Host, data.Extension, data.Scheme, true);
        UrlModel inSmallFolder = SeedUrlInFolder("/small/page", data.Host, data.Extension, data.Scheme, smallFolder);
        UrlModel inLargeFolder = SeedUrlInFolder("/large/page", data.Host, data.Extension, data.Scheme, largeFolder);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        List<int> expected = [inLargeFolder.UrlId, inSmallFolder.UrlId, withoutFolder.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Theory]
    [InlineData("/tag/politics")]
    [InlineData("/tags/politics")]
    [InlineData("/news/page/2")]
    [InlineData("/news?page=2")]
    [InlineData("/news?cat=1&page=2")]
    public void GetOnePortionUrlsByWordsRating_ListPage_GoesAfterOtherPagesOfHostDespiteLargerFolder(
        string listPageName)
    {
        TwoBatchesData data = SeedTwoBatches();
        PseudoFolder largeFolder = SeedPseudoFolder("/large/", data.Host, data.Scheme, 500);
        UrlModel listPage = SeedUrlInFolder(listPageName, data.Host, data.Extension, data.Scheme, largeFolder);
        UrlModel withoutFolder = SeedUrl("/article", data.Host, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        List<int> expected = [withoutFolder.UrlId, listPage.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_ListPageOfRatedHost_GoesBeforePageOfUnratedHost()
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel unratedHost = SeedHost("unrated.com");
        HostModel ratedHost = SeedHost("rated.com");
        UrlModel ofUnratedHost = SeedUrl("/article", unratedHost, data.Extension, data.Scheme, true);
        SeedAnalysedPage(data, ratedHost, "/good", 200, 10, 100);
        UrlModel listPage = SeedUrl("/tag/politics", ratedHost, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        List<int> expected = [listPage.UrlId, ofUnratedHost.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_RatedHost_GoesBeforeLargerFolderOfUnratedHost()
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel unratedHost = SeedHost("unrated.com");
        HostModel ratedHost = SeedHost("rated.com");
        PseudoFolder largeFolder = SeedPseudoFolder("/large/", unratedHost, data.Scheme, 500);
        UrlModel inLargeFolder = SeedUrlInFolder("/large/page", unratedHost, data.Extension, data.Scheme, largeFolder);
        SeedAnalysedPage(data, ratedHost, "/good", 200, 10, 100);
        UrlModel ofRatedHost = SeedUrl("/page", ratedHost, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        List<int> expected = [ofRatedHost.UrlId, inLargeFolder.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_RatedHosts_OrdersBySumOfGoodPageWordsDescending()
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel oneBigPageHost = SeedHost("one.com");
        HostModel twoPagesHost = SeedHost("two.com");
        SeedAnalysedPage(data, oneBigPageHost, "/big", 250, 10, 100);
        SeedAnalysedPage(data, twoPagesHost, "/first", 150, 5, 45);
        SeedAnalysedPage(data, twoPagesHost, "/second", 150, 5, 45);
        UrlModel ofOneBigPageHost = SeedUrl("/page", oneBigPageHost, data.Extension, data.Scheme, true);
        UrlModel ofTwoPagesHost = SeedUrl("/page", twoPagesHost, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        List<int> expected = [ofTwoPagesHost.UrlId, ofOneBigPageHost.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    //each bad page misses one of the good page thresholds by one
    [Theory]
    [InlineData(149, 5, 149)]
    [InlineData(1000, 4, 1000)]
    [InlineData(1000, 50, 299)]
    public void GetOnePortionUrlsByWordsRating_HostWithOnlyBadPages_IsNotRated(int contentWords,
        int contentSentences, int contentUniqueWords)
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel goodHost = SeedHost("good.com");
        HostModel badHost = SeedHost("bad.com");
        SeedAnalysedPage(data, goodHost, "/good", 150, 5, 45);
        SeedAnalysedPage(data, badHost, "/bad", contentWords, contentSentences, contentUniqueWords);
        PseudoFolder badHostFolder = SeedPseudoFolder("/folder/", badHost, data.Scheme, 500);
        UrlModel ofBadHost = SeedUrlInFolder("/folder/page", badHost, data.Extension, data.Scheme, badHostFolder);
        UrlModel ofGoodHost = SeedUrl("/page", goodHost, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        List<int> expected = [ofGoodHost.UrlId, ofBadHost.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Theory]
    [InlineData("news.ge")]
    [InlineData("news.გე")]
    [InlineData("news.xn--node")]
    public void GetOnePortionUrlsByWordsRating_EqualRating_PutsGeorgianDomainFirst(string georgianHostName)
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel foreignHost = SeedHost("news.com");
        HostModel georgianHost = SeedHost(georgianHostName);
        UrlModel foreignUrl = SeedUrl("/page", foreignHost, data.Extension, data.Scheme, true);
        UrlModel georgianUrl = SeedUrl("/page", georgianHost, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        List<int> expected = [georgianUrl.UrlId, foreignUrl.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_UrlWithoutFolder_RatesItLikeFolderWithoutWords()
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel foreignHost = SeedHost("site.com");
        PseudoFolder folderWithoutWords = SeedPseudoFolder("/empty/", foreignHost, data.Scheme, 0);
        UrlModel inFolder = SeedUrlInFolder("/empty/page", foreignHost, data.Extension, data.Scheme,
            folderWithoutWords);
        UrlModel withoutFolder = SeedUrl("/page", data.Host, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        //both are rated 0, so the .ge url goes first
        List<int> expected = [withoutFolder.UrlId, inFolder.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_MoreUrlsThanMaxCount_ReturnsFirstUrlsWithExtensions()
    {
        TwoBatchesData data = SeedTwoBatches();
        //maxCount 10 lets one url per host into the portion
        List<int> urlIds =
        [
            .. Enumerable.Range(0, 11).Select(i =>
                SeedUrl("/page", SeedHost($"site{i}.ge"), data.Extension, data.Scheme, true).UrlId)
        ];

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 10);

        Assert.Equal(urlIds.Take(10), result.Select(u => u.UrlId));
        Assert.All(result, u => Assert.Equal(".html", u.ExtensionNavigation.ExtName));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_HostWithMoreUrlsThanItsShare_GivesPlaceToOtherHosts()
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel ratedHost = SeedHost("rated.com");
        SeedAnalysedPage(data, ratedHost, "/good", 200, 10, 100);
        UrlModel first = SeedUrl("/first", ratedHost, data.Extension, data.Scheme, true);
        UrlModel second = SeedUrl("/second", ratedHost, data.Extension, data.Scheme, true);
        SeedUrl("/third", ratedHost, data.Extension, data.Scheme, true);
        UrlModel ofOtherHost = SeedUrl("/page", data.Host, data.Extension, data.Scheme, true);

        //10 % of 20 is 2 urls per host
        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 20);

        List<int> expected = [first.UrlId, second.UrlId, ofOtherHost.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_HostWithoutGoodPagesAfterTrialPages_IsStopped()
    {
        TwoBatchesData data = SeedTwoBatches();
        SeedTriedPages(data, data.Host, CrawlerRepository.HostTrialPagesCount);
        SeedUrl("/page", data.Host, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        Assert.Empty(result);
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_HostWithoutGoodPagesBeforeTrialPagesEnd_IsStillCrawled()
    {
        TwoBatchesData data = SeedTwoBatches();
        SeedTriedPages(data, data.Host, CrawlerRepository.HostTrialPagesCount - 1);
        UrlModel page = SeedUrl("/page", data.Host, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        Assert.Equal(page.UrlId, Assert.Single(result).UrlId);
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_HostWithGoodPageAfterTrialPages_IsStillCrawled()
    {
        TwoBatchesData data = SeedTwoBatches();
        SeedTriedPages(data, data.Host, CrawlerRepository.HostTrialPagesCount);
        SeedAnalysedPage(data, data.Host, "/good", 200, 10, 100);
        UrlModel page = SeedUrl("/page", data.Host, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        Assert.Equal(page.UrlId, Assert.Single(result).UrlId);
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_UnparsedPages_DoNotUseTrialPages()
    {
        TwoBatchesData data = SeedTwoBatches();
        for (int i = 0; i < CrawlerRepository.HostTrialPagesCount; i++)
        {
            SeedUrl($"/unparsed{i}", data.Host, data.Extension, data.Scheme, false);
        }

        UrlModel page = SeedUrl("/page", data.Host, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 100);

        Assert.Equal(page.UrlId, Assert.Single(result).UrlId);
    }

    private sealed class TwoBatchesData
    {
        //crawled by the first batch with Scheme
        public required HostModel Host { get; init; }

        //crawled by the second batch with Scheme
        public required HostModel OtherBatchHost { get; init; }

        public required SchemeModel Scheme { get; init; }

        //not used by any batch
        public required SchemeModel OtherScheme { get; init; }

        public required ExtensionModel Extension { get; init; }

        //the first and the second parts of the first batch
        public required BatchPart Part { get; init; }
        public required BatchPart OtherPartOfBatch { get; init; }
    }

    private TwoBatchesData SeedTwoBatches()
    {
        HostModel host = SeedHost("site.ge");
        HostModel otherBatchHost = SeedHost("other.ge");
        SchemeModel scheme = SeedScheme("https");
        SchemeModel otherScheme = SeedScheme("http");
        ExtensionModel extension = SeedExtension(".html");
        Batch batch = SeedBatch("first");
        Batch otherBatch = SeedBatch("second");
        SeedHostByBatch(batch, scheme, host);
        SeedHostByBatch(otherBatch, scheme, otherBatchHost);
        BatchPart part = SeedBatchPart(batch, FirstCreated, null);
        BatchPart otherPartOfBatch = SeedBatchPart(batch, SecondCreated, null);
        SeedBatchPart(otherBatch, ThirdCreated, null);
        return new TwoBatchesData
        {
            Host = host,
            OtherBatchHost = otherBatchHost,
            Scheme = scheme,
            OtherScheme = otherScheme,
            Extension = extension,
            Part = part,
            OtherPartOfBatch = otherPartOfBatch
        };
    }

    //pages of the host analysed without a good one among them: they are not in the portion themselves
    private void SeedTriedPages(TwoBatchesData data, HostModel host, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Seed(new UrlModel
            {
                UrlName = $"/tried{i}",
                UrlHashCode = i,
                HostId = host.HostId,
                ExtensionId = data.Extension.ExtId,
                SchemeId = data.Scheme.SchId,
                IsAllowed = false,
                TotalWordsCount = 300,
                ContentWordsCount = 100,
                ContentSentencesCount = 10,
                ContentUniqueWordsCount = 100
            });
        }
    }

    //a page of the host already analysed in the part: it rates the host, but is not in the portion itself
    private void SeedAnalysedPage(TwoBatchesData data, HostModel host, string urlName, int contentWords,
        int contentSentences, int contentUniqueWords)
    {
        UrlModel url = Seed(new UrlModel
        {
            UrlName = urlName,
            UrlHashCode = urlName.Length,
            HostId = host.HostId,
            ExtensionId = data.Extension.ExtId,
            SchemeId = data.Scheme.SchId,
            IsAllowed = true,
            ContentWordsCount = contentWords,
            ContentSentencesCount = contentSentences,
            ContentUniqueWordsCount = contentUniqueWords
        });
        SeedContentAnalysis(data.Part, url);
    }
}
