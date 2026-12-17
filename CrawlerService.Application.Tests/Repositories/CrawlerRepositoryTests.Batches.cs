using System;
using System.Collections.Generic;
using System.Linq;
using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Application.Abstractions;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.HostsByBatches;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Repositories;

public sealed partial class CrawlerRepositoryTests
{
    [Fact]
    public void GetHostStartUrlNamesByBatch_BatchWithHosts_ReturnsSchemeAndHostUrlsOfThatBatch()
    {
        SchemeModel https = SeedScheme("https");
        SchemeModel http = SeedScheme("http");
        Batch batch = SeedBatch("first");
        Batch otherBatch = SeedBatch("second");
        SeedHostByBatch(batch, https, SeedHost("a.ge"));
        SeedHostByBatch(batch, http, SeedHost("b.ge"));
        SeedHostByBatch(otherBatch, https, SeedHost("c.ge"));

        List<string> result = _repository.GetHostStartUrlNamesByBatch(batch);

        List<string> expected = ["http://b.ge", "https://a.ge"];
        Assert.Equal(expected, result.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void GetHostStartUrlNamesByBatch_BatchWithoutHosts_ReturnsEmptyList()
    {
        Batch batch = SeedBatch("first");
        SeedHostByBatch(SeedBatch("second"), SeedScheme("https"), SeedHost("a.ge"));

        List<string> result = _repository.GetHostStartUrlNamesByBatch(batch);

        Assert.Empty(result);
    }

    [Fact]
    public void RemoveHostNamesByBatch_StoredPair_RemovesOnlyThatPair()
    {
        HostsByBatchData data = SeedPartiallyMatchingHostsByBatch();
        SeedHostByBatch(data.Batch, data.Https, data.Host);

        _repository.RemoveHostNamesByBatch(data.Batch, "https", "a.ge");
        _repository.SaveChanges();

        Assert.Equal(data.PartiallyMatchingIds, HostByBatchIdsInDatabase());
    }

    [Fact]
    public void RemoveHostNamesByBatch_UnknownPair_RemovesNothing()
    {
        HostsByBatchData data = SeedPartiallyMatchingHostsByBatch();

        _repository.RemoveHostNamesByBatch(data.Batch, "https", "a.ge");
        _repository.SaveChanges();

        Assert.Equal(data.PartiallyMatchingIds, HostByBatchIdsInDatabase());
    }

    [Fact]
    public void AddHostNamesByBatch_StoredPair_DoesNotAddDuplicate()
    {
        Batch batch = SeedBatch("first");
        HostByBatch stored = SeedHostByBatch(batch, SeedScheme("https"), SeedHost("a.ge"));

        _repository.AddHostNamesByBatch(batch, "https", "a.ge");
        _repository.SaveChanges();

        Assert.Equal(stored.HbbId, Assert.Single(HostByBatchIdsInDatabase()));
    }

    [Fact]
    public void AddHostNamesByBatch_PairStoredOnlyPartially_AddsPairWithStoredSchemeAndHost()
    {
        HostsByBatchData data = SeedPartiallyMatchingHostsByBatch();

        _repository.AddHostNamesByBatch(data.Batch, "https", "a.ge");
        _repository.SaveChanges();

        Assert.Single(_context.HostsByBatches.AsNoTracking().Where(h =>
            h.BatchId == data.Batch.BatchId && h.SchemeId == data.Https.SchId && h.HostId == data.Host.HostId));
        Assert.Equal(2, _context.Schemes.AsNoTracking().Count());
        Assert.Equal(2, _context.Hosts.AsNoTracking().Count());
    }

    [Fact]
    public void AddHostNamesByBatch_NewSchemeAndHost_AddsThemWithPair()
    {
        Batch batch = SeedBatch("first");
        SeedScheme("http");
        SeedHost("b.ge");

        _repository.AddHostNamesByBatch(batch, "https", "a.ge");
        _repository.SaveChanges();

        HostByBatch stored = _context.HostsByBatches.AsNoTracking().Include(h => h.SchemeNavigation)
            .Include(h => h.HostNavigation).Single();
        Assert.Equal(batch.BatchId, stored.BatchId);
        Assert.Equal("https", stored.SchemeNavigation.SchName);
        Assert.Equal("a.ge", stored.HostNavigation.HostName);
    }

    [Fact]
    public void AddHostNamesByBatch_NewSchemeAndHost_CountsTwoChanges()
    {
        Batch batch = SeedBatch("first");
        AddCountedChanges(MaxChangesCount - 2);

        _repository.AddHostNamesByBatch(batch, "https", "a.ge");

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void AddHostNamesByBatch_StoredSchemeAndHost_DoesNotCountChanges()
    {
        Batch batch = SeedBatch("first");
        SeedScheme("https");
        SeedHost("a.ge");
        AddCountedChanges(MaxChangesCount - 1);

        _repository.AddHostNamesByBatch(batch, "https", "a.ge");

        Assert.False(_repository.NeedSaveChanges());
    }

    [Fact]
    public void GetOpenedBatchPart_BatchWithOpenedPart_ReturnsItWithBatchAndHosts()
    {
        Batch batch = SeedBatch("first");
        Batch otherBatch = SeedBatch("second");
        SeedHostByBatch(batch, SeedScheme("https"), SeedHost("a.ge"));
        SeedBatchPart(batch, FirstCreated, SecondCreated);
        BatchPart opened = SeedBatchPart(batch, SecondCreated, null);
        SeedBatchPart(otherBatch, ThirdCreated, null);

        BatchPart? result = _repository.GetOpenedBatchPart(batch.BatchId);

        Assert.NotNull(result);
        Assert.Equal(opened.BpId, result.BpId);
        Assert.Equal("first", result.BatchNavigation.BatchName);
        Assert.Single(result.BatchNavigation.HostsByBatches);
    }

    [Fact]
    public void GetOpenedBatchPart_AllPartsFinished_ReturnsNull()
    {
        Batch batch = SeedBatch("first");
        SeedBatchPart(batch, FirstCreated, SecondCreated);
        SeedBatchPart(SeedBatch("second"), ThirdCreated, null);

        BatchPart? result = _repository.GetOpenedBatchPart(batch.BatchId);

        Assert.Null(result);
    }

    [Fact]
    public void TryCreateNewPart_Batch_AddsOpenedPartCreatedNow()
    {
        Batch batch = SeedBatch("first");
        DateTime before = DateTime.Now;

        BatchPart result = _repository.TryCreateNewPart(batch.BatchId);

        DateTime after = DateTime.Now;
        Assert.Equal(batch.BatchId, result.BatchId);
        Assert.InRange(result.Created, before, after);
        Assert.Null(result.Finished);
        Assert.Equal(EntityState.Added, _context.Entry(result).State);
    }

    [Fact]
    public void TryCreateNewPart_Batch_LoadsBatchWithItsHosts()
    {
        Batch batch = SeedBatch("first");
        SeedHostByBatch(batch, SeedScheme("https"), SeedHost("a.ge"));
        SeedHostByBatch(batch, SeedScheme("http"), SeedHost("b.ge"));
        SeedHostByBatch(SeedBatch("second"), SeedScheme("ftp"), SeedHost("c.ge"));

        BatchPart result = _repository.TryCreateNewPart(batch.BatchId);

        Assert.Equal("first", result.BatchNavigation.BatchName);
        Assert.Equal(2, result.BatchNavigation.HostsByBatches.Count);
    }

    [Fact]
    public void FinishBatchPart_OpenedPart_StoresCurrentFinishTime()
    {
        Batch batch = SeedBatch("first");
        BatchPart part = SeedBatchPart(batch, FirstCreated, null);
        DateTime before = DateTime.Now;

        _repository.FinishBatchPart(part);

        DateTime after = DateTime.Now;
        DateTime finished = Assert.NotNull(part.Finished);
        Assert.InRange(finished, before, after);
        Assert.Equal(finished, _context.BatchParts.AsNoTracking().Single(p => p.BpId == part.BpId).Finished);
    }

    [Fact]
    public void FinishBatchPart_OpenedPart_LeavesOtherPartsOpened()
    {
        Batch batch = SeedBatch("first");
        BatchPart part = SeedBatchPart(batch, FirstCreated, null);
        BatchPart otherPart = SeedBatchPart(batch, SecondCreated, null);

        _repository.FinishBatchPart(part);

        Assert.Null(_context.BatchParts.AsNoTracking().Single(p => p.BpId == otherPart.BpId).Finished);
    }

    [Fact]
    public void GetBatchesList_StoredBatches_ReturnsAll()
    {
        SeedBatch("first");
        SeedBatch("second");

        List<Batch> result = _repository.GetBatchesList();

        List<string> expected = ["first", "second"];
        Assert.Equal(expected, result.Select(b => b.BatchName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void GetBatchByName_StoredBatch_ReturnsIt()
    {
        SeedBatch("first");
        Batch stored = SeedBatch("second");

        Batch? result = _repository.GetBatchByName("second");

        Assert.NotNull(result);
        Assert.Equal(stored.BatchId, result.BatchId);
    }

    [Fact]
    public void GetBatchByName_UnknownBatch_ReturnsNull()
    {
        SeedBatch("first");

        Batch? result = _repository.GetBatchByName("second");

        Assert.Null(result);
    }

    [Fact]
    public void UpdateBatch_DetachedBatch_ReturnsItAndPersistsItsChanges()
    {
        Batch batch = SeedBatch("first");
        batch.IsOpen = true;

        Batch result = _repository.UpdateBatch(batch);
        _repository.SaveChanges();

        Assert.Same(batch, result);
        Assert.True(_context.Batches.AsNoTracking().Single().IsOpen);
    }

    [Fact]
    public void CreateBatch_NewBatch_ReturnsItAndPersistsIt()
    {
        Batch batch = new() { BatchName = "first", AutoCreateNextPart = true };

        Batch result = _repository.CreateBatch(batch);
        _repository.SaveChanges();

        Assert.Same(batch, result);
        Batch stored = _context.Batches.AsNoTracking().Single();
        Assert.Equal("first", stored.BatchName);
        Assert.True(stored.AutoCreateNextPart);
    }

    [Fact]
    public void DeleteBatch_StoredBatch_ReturnsItAndRemovesIt()
    {
        Batch batch = SeedBatch("first");
        SeedBatch("second");

        Batch result = _repository.DeleteBatch(batch);
        _repository.SaveChanges();

        Assert.Same(batch, result);
        Assert.Equal("second", Assert.Single(_context.Batches.AsNoTracking()).BatchName);
    }

    [Fact]
    public void GetBatchExclusiveHostIds_SharedAndExclusiveHosts_ReturnsDistinctHostsUsedOnlyByThatBatch()
    {
        SchemeModel https = SeedScheme("https");
        SchemeModel http = SeedScheme("http");
        HostModel exclusiveWithTwoSchemes = SeedHost("a.ge");
        HostModel shared = SeedHost("b.ge");
        HostModel exclusive = SeedHost("c.ge");
        HostModel otherBatchHost = SeedHost("d.ge");
        Batch batch = SeedBatch("first");
        Batch otherBatch = SeedBatch("second");
        SeedHostByBatch(batch, https, exclusiveWithTwoSchemes);
        SeedHostByBatch(batch, http, exclusiveWithTwoSchemes);
        SeedHostByBatch(batch, https, shared);
        SeedHostByBatch(batch, https, exclusive);
        SeedHostByBatch(otherBatch, http, shared);
        SeedHostByBatch(otherBatch, https, otherBatchHost);

        List<int> result = _repository.GetBatchExclusiveHostIds(batch.BatchId);

        List<int> expected = [exclusiveWithTwoSchemes.HostId, exclusive.HostId];
        Assert.Equal(expected, result.Order());
    }

    [Fact]
    public void DeleteUrlsByHostIds_EmptyHostIds_ReturnsZeroWithoutUsingContext()
    {
        Mock<ICrawlerServiceApplicationDbContext> context = new(MockBehavior.Strict);
        CrawlerRepository repository = new(context.Object, NullLogger<CrawlerRepository>.Instance);

        int result = repository.DeleteUrlsByHostIds([]);

        Assert.Equal(0, result);
        Assert.Empty(context.Invocations);
    }

    [Fact]
    public void DeleteUrlsByHostIds_UrlsOfHosts_DeletesUrlsNotReferencedByGraphNodes()
    {
        TwoBatchesData data = SeedTwoBatches();
        HostModel thirdHost = SeedHost("third.ge");
        SeedUrl("/unreferenced", data.Host, data.Extension, data.Scheme, true);
        UrlModel referencedAsFrom = SeedUrl("/from", data.Host, data.Extension, data.Scheme, true);
        UrlModel referencedAsGot = SeedUrl("/got", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/unreferenced", data.OtherBatchHost, data.Extension, data.Scheme, true);
        UrlModel keptHostUrl = SeedUrl("/kept", thirdHost, data.Extension, data.Scheme, true);
        SeedUrlGraphNode(data.Part, referencedAsFrom, keptHostUrl);
        SeedUrlGraphNode(data.Part, keptHostUrl, referencedAsGot);

        int result = _repository.DeleteUrlsByHostIds([data.Host.HostId, data.OtherBatchHost.HostId]);

        Assert.Equal(2, result);
        List<int> expected = [referencedAsFrom.UrlId, referencedAsGot.UrlId, keptHostUrl.UrlId];
        Assert.Equal(expected, _context.Urls.AsNoTracking().OrderBy(u => u.UrlId).Select(u => u.UrlId));
    }

    [Fact]
    public void DeletePseudoFoldersByHostIds_EmptyHostIds_DoesNotUseContext()
    {
        Mock<ICrawlerServiceApplicationDbContext> context = new(MockBehavior.Strict);
        CrawlerRepository repository = new(context.Object, NullLogger<CrawlerRepository>.Instance);

        repository.DeletePseudoFoldersByHostIds([]);

        Assert.Empty(context.Invocations);
    }

    [Fact]
    public void DeletePseudoFoldersByHostIds_FoldersOfHost_DeletesThemAndResetsTheirUrls()
    {
        TwoBatchesData data = SeedTwoBatches();
        PseudoFolder root = SeedPseudoFolder("/", data.Host, data.Scheme, 10);
        PseudoFolder child = Seed(new PseudoFolder
        {
            FolderPath = "/news/",
            FolderHashCode = 6,
            HostId = data.Host.HostId,
            SchemeId = data.Scheme.SchId,
            ParentPseudoFolderId = root.PfId
        });
        PseudoFolder otherHostFolder = SeedPseudoFolder("/", data.OtherBatchHost, data.Scheme, 20);
        UrlModel url = SeedUrlInFolder("/news/a", data.Host, data.Extension, data.Scheme, child);
        UrlModel otherHostUrl = SeedUrlInFolder("/b", data.OtherBatchHost, data.Extension, data.Scheme,
            otherHostFolder);
        _context.Urls.Where(u => u.UrlId == url.UrlId).ExecuteUpdate(s => s.SetProperty(p => p.TotalWordsCount, 30)
            .SetProperty(p => p.LinkWordsCount, 4).SetProperty(p => p.ContentWordsCount, 20)
            .SetProperty(p => p.ContentUniqueWordsCount, 15).SetProperty(p => p.ContentSentencesCount, 2));

        _repository.DeletePseudoFoldersByHostIds([data.Host.HostId]);

        Assert.Equal(otherHostFolder.PfId, Assert.Single(_context.PseudoFolders.AsNoTracking()).PfId);
        UrlModel storedUrl = _context.Urls.AsNoTracking().Single(u => u.UrlId == url.UrlId);
        Assert.Null(storedUrl.PseudoFolderId);
        Assert.Null(storedUrl.WordsCount);
        Assert.Equal((null, null, null, null, null),
            (storedUrl.TotalWordsCount, storedUrl.LinkWordsCount, storedUrl.ContentWordsCount,
                storedUrl.ContentUniqueWordsCount, storedUrl.ContentSentencesCount));
        UrlModel storedOtherHostUrl = _context.Urls.AsNoTracking().Single(u => u.UrlId == otherHostUrl.UrlId);
        Assert.Equal(otherHostFolder.PfId, storedOtherHostUrl.PseudoFolderId);
        Assert.Equal(5, storedOtherHostUrl.WordsCount);
    }

    private List<int> HostByBatchIdsInDatabase()
    {
        return [.. _context.HostsByBatches.AsNoTracking().OrderBy(h => h.HbbId).Select(h => h.HbbId)];
    }

    //Every stored pair differs from (Batch, https, a.ge) in exactly one value
    private HostsByBatchData SeedPartiallyMatchingHostsByBatch()
    {
        SchemeModel https = SeedScheme("https");
        SchemeModel http = SeedScheme("http");
        HostModel host = SeedHost("a.ge");
        HostModel otherHost = SeedHost("b.ge");
        Batch batch = SeedBatch("first");
        Batch otherBatch = SeedBatch("second");
        return new HostsByBatchData
        {
            Batch = batch,
            Https = https,
            Host = host,
            PartiallyMatchingIds =
            [
                SeedHostByBatch(batch, http, host).HbbId, SeedHostByBatch(batch, https, otherHost).HbbId,
                SeedHostByBatch(otherBatch, https, host).HbbId
            ]
        };
    }

    private sealed class HostsByBatchData
    {
        public required Batch Batch { get; init; }
        public required SchemeModel Https { get; init; }
        public required HostModel Host { get; init; }
        public required List<int> PartiallyMatchingIds { get; init; }
    }
}
