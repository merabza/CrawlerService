using System;
using System.Linq;
using System.Net;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.Robots;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CrawlerService.Application.Tests.Repositories;

public sealed partial class CrawlerRepositoryTests
{
    [Fact]
    public void GetUrl_StoredUrl_ReturnsUrlWithExactName()
    {
        HostModel host = SeedHost("site.ge");
        ExtensionModel extension = SeedExtension(".html");
        SchemeModel scheme = SeedScheme("https");
        //same hash code, host, extension and scheme, but another name
        SeedHashedUrl("/collision", 10, host, extension, scheme);
        UrlModel stored = SeedHashedUrl("/page", 10, host, extension, scheme);

        UrlModel? result = _repository.GetUrl(host.HostId, extension.ExtId, scheme.SchId, 10, "/page");

        Assert.NotNull(result);
        Assert.Equal(stored.UrlId, result.UrlId);
    }

    [Fact]
    public void GetUrl_OnlyPartiallyMatchingUrls_ReturnsNull()
    {
        HostModel host = SeedHost("site.ge");
        HostModel otherHost = SeedHost("other.ge");
        ExtensionModel extension = SeedExtension(".html");
        ExtensionModel otherExtension = SeedExtension(".php");
        SchemeModel scheme = SeedScheme("https");
        SchemeModel otherScheme = SeedScheme("http");
        SeedHashedUrl("/page", 11, host, extension, scheme);
        SeedHashedUrl("/page", 10, otherHost, extension, scheme);
        SeedHashedUrl("/page", 10, host, otherExtension, scheme);
        SeedHashedUrl("/page", 10, host, extension, otherScheme);

        UrlModel? result = _repository.GetUrl(host.HostId, extension.ExtId, scheme.SchId, 10, "/page");

        Assert.Null(result);
    }

    [Fact]
    public void AddUrl_WithPseudoFolder_AddsUrlWithGivenValues()
    {
        HostModel host = _repository.CheckAddHostName("site.ge");
        ExtensionModel extension = _repository.CheckAddExtensionName(".html");
        SchemeModel scheme = _repository.CheckAddSchemeName("https");
        PseudoFolder pseudoFolder = _repository.AddPseudoFolder("/news/", 6, host, scheme, null);

        UrlModel result = _repository.AddUrl("/news/a.html", 42, host, extension, scheme, true, false, pseudoFolder);
        _repository.SaveChanges();

        UrlModel stored = _context.Urls.AsNoTracking().Single();
        Assert.Equal(result.UrlId, stored.UrlId);
        Assert.Equal("/news/a.html", stored.UrlName);
        Assert.Equal(42, stored.UrlHashCode);
        Assert.Equal(host.HostId, stored.HostId);
        Assert.Equal(extension.ExtId, stored.ExtensionId);
        Assert.Equal(scheme.SchId, stored.SchemeId);
        Assert.True(stored.IsSiteMap);
        Assert.False(stored.IsAllowed);
        Assert.Equal(pseudoFolder.PfId, stored.PseudoFolderId);
    }

    [Fact]
    public void AddUrl_WithoutPseudoFolder_AddsUrlOutsideAnyFolder()
    {
        HostModel host = _repository.CheckAddHostName("site.ge");
        ExtensionModel extension = _repository.CheckAddExtensionName(".html");
        SchemeModel scheme = _repository.CheckAddSchemeName("https");

        _repository.AddUrl("/a.html", 7, host, extension, scheme, false, true, null);
        _repository.SaveChanges();

        UrlModel stored = _context.Urls.AsNoTracking().Single();
        Assert.False(stored.IsSiteMap);
        Assert.True(stored.IsAllowed);
        Assert.Null(stored.PseudoFolderId);
    }

    [Fact]
    public void AddUrl_NewUrl_CountsOneChange()
    {
        HostModel host = SeedHost("site.ge");
        ExtensionModel extension = SeedExtension(".html");
        SchemeModel scheme = SeedScheme("https");
        AddCountedChanges(MaxChangesCount - 1);

        _repository.AddUrl("/a.html", 7, host, extension, scheme, false, true, null);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void UpdateUrlData_DetachedUrl_ReturnsUrlAndPersistsItsChanges()
    {
        UrlModel url = SeedUrl("/page", SeedHost("site.ge"), SeedExtension(".html"), SeedScheme("https"), true);
        url.WordsCount = 42;

        UrlModel result = _repository.UpdateUrlData(url);
        _repository.SaveChanges();

        Assert.Same(url, result);
        Assert.Equal(42, _context.Urls.AsNoTracking().Single().WordsCount);
    }

    [Fact]
    public void UpdateUrlData_Url_CountsOneChange()
    {
        UrlModel url = SeedUrl("/page", SeedHost("site.ge"), SeedExtension(".html"), SeedScheme("https"), true);
        AddCountedChanges(MaxChangesCount - 1);

        _repository.UpdateUrlData(url);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void GetPseudoFolder_StoredFolder_ReturnsFolderWithExactPathCase()
    {
        HostModel host = SeedHost("site.ge");
        SchemeModel scheme = SeedScheme("https");
        //the same length gives the same hash code
        SeedPseudoFolder("/News/", host, scheme, 0);
        PseudoFolder stored = SeedPseudoFolder("/news/", host, scheme, 0);

        PseudoFolder? result = _repository.GetPseudoFolder(host.HostId, scheme.SchId, "/news/".Length, "/news/");

        Assert.NotNull(result);
        Assert.Equal(stored.PfId, result.PfId);
    }

    [Fact]
    public void GetPseudoFolder_OnlyPartiallyMatchingFolders_ReturnsNull()
    {
        HostModel host = SeedHost("site.ge");
        HostModel otherHost = SeedHost("other.ge");
        SchemeModel scheme = SeedScheme("https");
        SchemeModel otherScheme = SeedScheme("http");
        Seed(new PseudoFolder
        {
            FolderPath = "/news/", FolderHashCode = 99, HostId = host.HostId, SchemeId = scheme.SchId
        });
        SeedPseudoFolder("/news/", otherHost, scheme, 0);
        SeedPseudoFolder("/news/", host, otherScheme, 0);

        PseudoFolder? result = _repository.GetPseudoFolder(host.HostId, scheme.SchId, "/news/".Length, "/news/");

        Assert.Null(result);
    }

    [Fact]
    public void AddPseudoFolder_WithParent_AddsFolderWithGivenValues()
    {
        HostModel host = _repository.CheckAddHostName("site.ge");
        SchemeModel scheme = _repository.CheckAddSchemeName("https");
        PseudoFolder parent = _repository.AddPseudoFolder("/", 1, host, scheme, null);

        PseudoFolder result = _repository.AddPseudoFolder("/news/", 7, host, scheme, parent);
        _repository.SaveChanges();

        PseudoFolder stored = _context.PseudoFolders.AsNoTracking().Single(f => f.FolderPath == "/news/");
        Assert.Equal(result.PfId, stored.PfId);
        Assert.Equal(7, stored.FolderHashCode);
        Assert.Equal(host.HostId, stored.HostId);
        Assert.Equal(scheme.SchId, stored.SchemeId);
        Assert.Equal(parent.PfId, stored.ParentPseudoFolderId);
    }

    [Fact]
    public void AddPseudoFolder_WithoutParent_AddsRootFolder()
    {
        HostModel host = _repository.CheckAddHostName("site.ge");
        SchemeModel scheme = _repository.CheckAddSchemeName("https");

        _repository.AddPseudoFolder("/", 1, host, scheme, null);
        _repository.SaveChanges();

        PseudoFolder stored = _context.PseudoFolders.AsNoTracking().Single();
        Assert.Equal("/", stored.FolderPath);
        Assert.Null(stored.ParentPseudoFolderId);
    }

    [Fact]
    public void AddPseudoFolder_NewFolder_CountsOneChange()
    {
        HostModel host = SeedHost("site.ge");
        SchemeModel scheme = SeedScheme("https");
        AddCountedChanges(MaxChangesCount - 1);

        _repository.AddPseudoFolder("/", 1, host, scheme, null);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void AddUrlGraph_Node_AddsNode()
    {
        TwoBatchesData data = SeedTwoBatches();
        UrlModel fromUrl = SeedUrl("/from", data.Host, data.Extension, data.Scheme, true);
        UrlModel gotUrl = SeedUrl("/got", data.Host, data.Extension, data.Scheme, true);

        _repository.AddUrlGraph(new UrlGraphNode
        {
            BatchPartId = data.Part.BpId, FromUrlId = fromUrl.UrlId, GotUrlId = gotUrl.UrlId
        });
        _repository.SaveChanges();

        UrlGraphNode stored = _context.UrlGraphNodes.AsNoTracking().Single();
        Assert.Equal(data.Part.BpId, stored.BatchPartId);
        Assert.Equal(fromUrl.UrlId, stored.FromUrlId);
        Assert.Equal(gotUrl.UrlId, stored.GotUrlId);
    }

    [Fact]
    public void AddUrlGraph_Node_CountsOneChange()
    {
        AddCountedChanges(MaxChangesCount - 1);

        _repository.AddUrlGraph(new UrlGraphNode());

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void AddUrlGraph_FromUrlIdAndGotUrl_AddsNodeWithGivenValues()
    {
        TwoBatchesData data = SeedTwoBatches();
        UrlModel fromUrl = SeedUrl("/from", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/got", data.Host, data.Extension, data.Scheme, true);
        UrlModel gotUrl = _context.Urls.Single(u => u.UrlName == "/got");

        _repository.AddUrlGraph(fromUrl.UrlId, gotUrl, data.Part.BpId);
        _repository.SaveChanges();

        UrlGraphNode stored = _context.UrlGraphNodes.AsNoTracking().Single();
        Assert.Equal(data.Part.BpId, stored.BatchPartId);
        Assert.Equal(fromUrl.UrlId, stored.FromUrlId);
        Assert.Equal(gotUrl.UrlId, stored.GotUrlId);
    }

    [Fact]
    public void AddUrlGraph_FromUrlIdAndGotUrl_CountsOneChange()
    {
        UrlModel gotUrl = SeedUrl("/got", SeedHost("site.ge"), SeedExtension(".html"), SeedScheme("https"), true);
        AddCountedChanges(MaxChangesCount - 1);

        _repository.AddUrlGraph(1, gotUrl, 1);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void UrlGraphEntryExists_MatchingNode_ReturnsTrue()
    {
        TwoBatchesData data = SeedTwoBatches();
        (UrlModel fromUrl, UrlModel gotUrl) = SeedPartiallyMatchingGraphNodes(data);
        SeedUrlGraphNode(data.Part, fromUrl, gotUrl);

        bool result = _repository.UrlGraphEntryExists(fromUrl.UrlId, gotUrl.UrlId, data.Part.BpId);

        Assert.True(result);
    }

    [Fact]
    public void UrlGraphEntryExists_OnlyPartiallyMatchingNodes_ReturnsFalse()
    {
        TwoBatchesData data = SeedTwoBatches();
        (UrlModel fromUrl, UrlModel gotUrl) = SeedPartiallyMatchingGraphNodes(data);

        bool result = _repository.UrlGraphEntryExists(fromUrl.UrlId, gotUrl.UrlId, data.Part.BpId);

        Assert.False(result);
    }

    [Fact]
    public void GetContentAnalysis_MatchingRecord_ReturnsIt()
    {
        TwoBatchesData data = SeedTwoBatches();
        (UrlModel url, UrlModel otherUrl) = SeedTwoUrls(data);
        SeedContentAnalysis(data.Part, otherUrl);
        SeedContentAnalysis(data.OtherPartOfBatch, url);
        ContentAnalysis stored = SeedContentAnalysis(data.Part, url);

        ContentAnalysis? result = _repository.GetContentAnalysis(data.Part.BpId, url.UrlId);

        Assert.NotNull(result);
        Assert.Equal(stored.CaId, result.CaId);
    }

    [Fact]
    public void GetContentAnalysis_OnlyPartiallyMatchingRecords_ReturnsNull()
    {
        TwoBatchesData data = SeedTwoBatches();
        (UrlModel url, UrlModel otherUrl) = SeedTwoUrls(data);
        SeedContentAnalysis(data.Part, otherUrl);
        SeedContentAnalysis(data.OtherPartOfBatch, url);

        ContentAnalysis? result = _repository.GetContentAnalysis(data.Part.BpId, url.UrlId);

        Assert.Null(result);
    }

    [Fact]
    public void DeleteContentAnalysis_TrackedRecord_RemovesItFromDatabase()
    {
        TwoBatchesData data = SeedTwoBatches();
        (UrlModel url, UrlModel otherUrl) = SeedTwoUrls(data);
        SeedContentAnalysis(data.Part, url);
        ContentAnalysis kept = SeedContentAnalysis(data.Part, otherUrl);
        ContentAnalysis tracked = _context.ContentsAnalysis.Single(c => c.UrlId == url.UrlId);

        _repository.DeleteContentAnalysis(tracked);
        _repository.SaveChanges();

        Assert.Equal(kept.CaId, Assert.Single(_context.ContentsAnalysis.AsNoTracking()).CaId);
    }

    [Fact]
    public void DeleteContentAnalysis_Record_CountsOneChange()
    {
        TwoBatchesData data = SeedTwoBatches();
        (UrlModel url, _) = SeedTwoUrls(data);
        SeedContentAnalysis(data.Part, url);
        ContentAnalysis tracked = _context.ContentsAnalysis.Single();
        AddCountedChanges(MaxChangesCount - 1);

        _repository.DeleteContentAnalysis(tracked);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void CreateContentAnalysisRecord_NewRecord_AddsRecordWithGivenValuesAndCurrentFinishTime()
    {
        TwoBatchesData data = SeedTwoBatches();
        (UrlModel url, _) = SeedTwoUrls(data);
        DateTime lastModified = new(2025, 5, 6, 7, 8, 9, DateTimeKind.Local);
        DateTime before = DateTime.Now;

        _repository.CreateContentAnalysisRecord(data.Part.BpId, url.UrlId, HttpStatusCode.NotFound, lastModified);

        DateTime after = DateTime.Now;
        _repository.SaveChanges();
        ContentAnalysis stored = _context.ContentsAnalysis.AsNoTracking().Single();
        Assert.Equal(data.Part.BpId, stored.BatchPartId);
        Assert.Equal(url.UrlId, stored.UrlId);
        Assert.Equal(404, stored.ResponseStatusCode);
        Assert.InRange(stored.Finish, before, after);
        Assert.Equal(lastModified, stored.LastModifiedDateOnServer);
    }

    [Fact]
    public void CreateContentAnalysisRecord_NewRecord_CountsOneChange()
    {
        AddCountedChanges(MaxChangesCount - 1);

        _repository.CreateContentAnalysisRecord(1, 1, HttpStatusCode.OK, null);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void LoadRobotsFromBase_MatchingRobot_ReturnsItsRobotsTxt()
    {
        RobotKeys keys = SeedPartiallyMatchingRobots();
        SeedRobot(keys.Part, keys.Scheme, keys.Host, "target");

        string? result = _repository.LoadRobotsFromBase(keys.Part.BpId, keys.Scheme.SchId, keys.Host.HostId);

        Assert.Equal("target", result);
    }

    [Fact]
    public void LoadRobotsFromBase_OnlyPartiallyMatchingRobots_ReturnsNull()
    {
        RobotKeys keys = SeedPartiallyMatchingRobots();

        string? result = _repository.LoadRobotsFromBase(keys.Part.BpId, keys.Scheme.SchId, keys.Host.HostId);

        Assert.Null(result);
    }

    [Fact]
    public void SaveRobotsTxtToBase_NoStoredRobot_AddsRobot()
    {
        RobotKeys keys = SeedPartiallyMatchingRobots();

        _repository.SaveRobotsTxtToBase(keys.Part.BpId, keys.Scheme.SchId, keys.Host.HostId, "new");
        _repository.SaveChanges();

        Assert.Equal("new", RobotsTxtInDatabase(keys.Part, keys.Scheme, keys.Host));
        AssertPartiallyMatchingRobotsUnchanged(keys);
    }

    [Fact]
    public void SaveRobotsTxtToBase_StoredRobot_ReplacesItsRobotsTxt()
    {
        RobotKeys keys = SeedPartiallyMatchingRobots();
        SeedRobot(keys.Part, keys.Scheme, keys.Host, "old");

        _repository.SaveRobotsTxtToBase(keys.Part.BpId, keys.Scheme.SchId, keys.Host.HostId, "new");
        _repository.SaveChanges();

        Assert.Equal("new", RobotsTxtInDatabase(keys.Part, keys.Scheme, keys.Host));
        AssertPartiallyMatchingRobotsUnchanged(keys);
    }

    [Fact]
    public void SaveRobotsTxtToBase_StoredRobotWithoutAutoDetectChanges_StillPersistsNewRobotsTxt()
    {
        RobotKeys keys = SeedPartiallyMatchingRobots();
        SeedRobot(keys.Part, keys.Scheme, keys.Host, "old");
        _context.ChangeTracker.AutoDetectChangesEnabled = false;

        _repository.SaveRobotsTxtToBase(keys.Part.BpId, keys.Scheme.SchId, keys.Host.HostId, "new");
        _repository.SaveChanges();

        Assert.Equal("new", RobotsTxtInDatabase(keys.Part, keys.Scheme, keys.Host));
    }

    [Fact]
    public void GetUrlsCount_MixedUrls_CountsAllowedUrlsOfBatchHostsAndSchemes()
    {
        TwoBatchesData data = SeedTwoBatches();
        SeedUrl("/a", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/b", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/not-allowed", data.Host, data.Extension, data.Scheme, false);
        SeedUrl("/other-scheme", data.Host, data.Extension, data.OtherScheme, true);
        SeedUrl("/other-batch", data.OtherBatchHost, data.Extension, data.Scheme, true);

        long result = _repository.GetUrlsCount(data.Part.BpId);

        Assert.Equal(2, result);
    }

    [Fact]
    public void GetLoadedUrlsCount_MixedUrls_CountsAllowedUrlsAnalysedInThePart()
    {
        TwoBatchesData data = SeedTwoBatches();
        UrlModel first = SeedUrl("/first", data.Host, data.Extension, data.Scheme, true);
        UrlModel second = SeedUrl("/second", data.Host, data.Extension, data.Scheme, true);
        UrlModel analysedInOtherPart = SeedUrl("/other-part", data.Host, data.Extension, data.Scheme, true);
        SeedUrl("/not-analysed", data.Host, data.Extension, data.Scheme, true);
        UrlModel notAllowed = SeedUrl("/not-allowed", data.Host, data.Extension, data.Scheme, false);
        UrlModel otherBatchUrl = SeedUrl("/other-batch", data.OtherBatchHost, data.Extension, data.Scheme, true);
        SeedContentAnalysis(data.Part, first);
        SeedContentAnalysis(data.Part, second);
        SeedContentAnalysis(data.OtherPartOfBatch, analysedInOtherPart);
        SeedContentAnalysis(data.Part, notAllowed);
        SeedContentAnalysis(data.Part, otherBatchUrl);

        long result = _repository.GetLoadedUrlsCount(data.Part.BpId);

        Assert.Equal(2, result);
    }

    private UrlModel SeedHashedUrl(string urlName, int urlHashCode, HostModel host, ExtensionModel extension,
        SchemeModel scheme)
    {
        return Seed(new UrlModel
        {
            UrlName = urlName,
            UrlHashCode = urlHashCode,
            HostId = host.HostId,
            ExtensionId = extension.ExtId,
            SchemeId = scheme.SchId
        });
    }

    private (UrlModel Url, UrlModel OtherUrl) SeedTwoUrls(TwoBatchesData data)
    {
        return (SeedUrl("/url", data.Host, data.Extension, data.Scheme, true),
            SeedUrl("/other-url", data.Host, data.Extension, data.Scheme, true));
    }

    //Every stored node differs from the returned pair (from, got) in the data's part in exactly one value
    private (UrlModel FromUrl, UrlModel GotUrl) SeedPartiallyMatchingGraphNodes(TwoBatchesData data)
    {
        UrlModel fromUrl = SeedUrl("/from", data.Host, data.Extension, data.Scheme, true);
        UrlModel gotUrl = SeedUrl("/got", data.Host, data.Extension, data.Scheme, true);
        UrlModel otherUrl = SeedUrl("/other", data.Host, data.Extension, data.Scheme, true);
        SeedUrlGraphNode(data.Part, otherUrl, gotUrl);
        SeedUrlGraphNode(data.Part, fromUrl, otherUrl);
        SeedUrlGraphNode(data.OtherPartOfBatch, fromUrl, gotUrl);
        return (fromUrl, gotUrl);
    }

    //Every stored robot differs from the returned keys in exactly one value
    private RobotKeys SeedPartiallyMatchingRobots()
    {
        TwoBatchesData data = SeedTwoBatches();
        SeedRobot(data.OtherPartOfBatch, data.Scheme, data.Host, "other part");
        SeedRobot(data.Part, data.OtherScheme, data.Host, "other scheme");
        SeedRobot(data.Part, data.Scheme, data.OtherBatchHost, "other host");
        return new RobotKeys
        {
            Part = data.Part,
            OtherPart = data.OtherPartOfBatch,
            Scheme = data.Scheme,
            OtherScheme = data.OtherScheme,
            Host = data.Host,
            OtherHost = data.OtherBatchHost
        };
    }

    private void AssertPartiallyMatchingRobotsUnchanged(RobotKeys keys)
    {
        Assert.Equal("other part", RobotsTxtInDatabase(keys.OtherPart, keys.Scheme, keys.Host));
        Assert.Equal("other scheme", RobotsTxtInDatabase(keys.Part, keys.OtherScheme, keys.Host));
        Assert.Equal("other host", RobotsTxtInDatabase(keys.Part, keys.Scheme, keys.OtherHost));
        Assert.Equal(4, _context.Robots.AsNoTracking().Count());
    }

    private void SeedRobot(BatchPart batchPart, SchemeModel scheme, HostModel host, string robotsTxt)
    {
        Seed(new Robot
        {
            BatchPartId = batchPart.BpId, SchemeId = scheme.SchId, HostId = host.HostId, RobotsTxt = robotsTxt
        });
    }

    private string? RobotsTxtInDatabase(BatchPart batchPart, SchemeModel scheme, HostModel host)
    {
        return _context.Robots.AsNoTracking()
            .Single(r => r.BatchPartId == batchPart.BpId && r.SchemeId == scheme.SchId && r.HostId == host.HostId)
            .RobotsTxt;
    }

    private sealed class RobotKeys
    {
        public required BatchPart Part { get; init; }
        public required BatchPart OtherPart { get; init; }
        public required SchemeModel Scheme { get; init; }
        public required SchemeModel OtherScheme { get; init; }
        public required HostModel Host { get; init; }
        public required HostModel OtherHost { get; init; }
    }
}
