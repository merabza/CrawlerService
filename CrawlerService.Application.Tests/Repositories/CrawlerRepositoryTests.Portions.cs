using System.Collections.Generic;
using System.Linq;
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

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 10);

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

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 10);

        List<int> expected = [inLargeFolder.UrlId, inSmallFolder.UrlId, withoutFolder.UrlId];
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

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 10);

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

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 10);

        //both are rated 0, so the .ge url goes first
        List<int> expected = [withoutFolder.UrlId, inFolder.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
    }

    [Fact]
    public void GetOnePortionUrlsByWordsRating_MoreUrlsThanMaxCount_ReturnsFirstUrlsWithExtensions()
    {
        TwoBatchesData data = SeedTwoBatches();
        UrlModel first = SeedUrl("/first", data.Host, data.Extension, data.Scheme, true);
        UrlModel second = SeedUrl("/second", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/third", data.Host, data.Extension, data.Scheme, true);

        List<UrlModel> result = _repository.GetOnePortionUrlsByWordsRating(data.Part.BpId, 2);

        List<int> expected = [first.UrlId, second.UrlId];
        Assert.Equal(expected, result.Select(u => u.UrlId));
        Assert.All(result, u => Assert.Equal(".html", u.ExtensionNavigation.ExtName));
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
}
