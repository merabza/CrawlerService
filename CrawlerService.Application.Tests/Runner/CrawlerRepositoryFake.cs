using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostContentBlocks;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.Terms;
using CrawlerServiceRoot.Domain.TermsByUrls;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using Moq;

namespace CrawlerService.Application.Tests.Runner;

//In-memory crawler database behind a Moq mock of ICrawlerRepository. As with the real database, entities added
//through the repository get identifiers only when the changes are saved, and only saved entities can be found again.
//Significant calls are recorded in order in Events
internal sealed class CrawlerRepositoryFake
{
    public const string SaveEvent = "Save";
    public const string ClearChangeTrackerEvent = "ClearChangeTracker";

    private readonly Queue<List<UrlModel>> _portions = new();
    private int _lastId = 1000;
    private int _savedAnalysisRecordsCount;

    public CrawlerRepositoryFake()
    {
        Mock.Setup(r => r.CheckAddHostName(It.IsAny<string>()))
            .Returns((string hostName) => GetOrAdd(Hosts, hostName, () => new HostModel { HostName = hostName }));
        Mock.Setup(r => r.CheckAddExtensionName(It.IsAny<string>())).Returns((string extensionName) =>
            GetOrAdd(Extensions, extensionName, () => new ExtensionModel { ExtName = extensionName }));
        Mock.Setup(r => r.CheckAddSchemeName(It.IsAny<string>())).Returns((string schemeName) =>
            GetOrAdd(Schemes, schemeName, () => new SchemeModel { SchName = schemeName }));
        Mock.Setup(r => r.CheckAddTermType(It.IsAny<string>())).Returns((string termTypeKey) =>
            GetOrAdd(TermTypes, termTypeKey, () => new TermType { TtKey = termTypeKey }));

        Mock.Setup(r => r.GetUrl(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<string>()))
            .Returns((int _, int _, int _, int _, string urlName) => SavedUrls.GetValueOrDefault(urlName));
        Mock.Setup(r => r.AddUrl(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HostModel>(),
                It.IsAny<ExtensionModel>(), It.IsAny<SchemeModel>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<PseudoFolder?>()))
            .Returns((string urlName, int urlHashCode, HostModel host, ExtensionModel extension, SchemeModel scheme,
                bool isSiteMap, bool isAllowed, PseudoFolder? pseudoFolder) => AddUrl(new UrlModel
            {
                UrlName = urlName,
                UrlHashCode = urlHashCode,
                HostNavigation = host,
                ExtensionNavigation = extension,
                SchemeNavigation = scheme,
                IsSiteMap = isSiteMap,
                IsAllowed = isAllowed,
                PseudoFolderNavigation = pseudoFolder
            }));

        Mock.Setup(r => r.GetPseudoFolder(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
            .Returns((int hostId, int schemeId, int _, string folderPath) => SavedPseudoFolders.FirstOrDefault(f =>
                f.HostId == hostId && f.SchemeId == schemeId && f.FolderPath == folderPath));
        Mock.Setup(r => r.AddPseudoFolder(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HostModel>(),
                It.IsAny<SchemeModel>(), It.IsAny<PseudoFolder?>()))
            .Returns((string folderPath, int folderHashCode, HostModel host, SchemeModel scheme,
                PseudoFolder? parentPseudoFolder) => AddPseudoFolder(new PseudoFolder
            {
                FolderPath = folderPath,
                FolderHashCode = folderHashCode,
                HostNavigation = host,
                SchemeNavigation = scheme,
                ParentPseudoFolderNavigation = parentPseudoFolder
            }));

        Mock.Setup(r => r.AddUrlGraph(It.IsAny<UrlGraphNode>())).Callback((UrlGraphNode urlGraphNode) =>
        {
            GraphNodes.Add(urlGraphNode);
            Events.Add(GraphEvent(urlGraphNode.FromUrlId, urlGraphNode.GotUrlNavigation.UrlName));
        });
        Mock.Setup(r => r.GetOrAddHostContentBlocks(It.IsAny<int>(), It.IsAny<IReadOnlyCollection<long>>()))
            .Returns((int hostId, IReadOnlyCollection<long> blockHashes) =>
                [.. blockHashes.Select(blockHash => GetOrAddHostContentBlock(hostId, blockHash))]);
        Mock.Setup(r => r.UrlGraphEntryExists(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int fromUrlPageId, int urlId, int _) => SavedGraphEntries.Contains((fromUrlPageId, urlId)));

        Mock.Setup(r => r.CreateContentAnalysisRecord(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<HttpStatusCode>(),
            It.IsAny<DateTime?>())).Callback((int batchPartId, int urlId, HttpStatusCode statusCode, DateTime? _) =>
        {
            AnalysisRecords.Add(new AnalysisRecord(batchPartId, urlId, statusCode));
            Events.Add(AnalysisEvent(urlId, statusCode));
        });
        Mock.Setup(r => r.GetContentAnalysis(It.IsAny<int>(), It.IsAny<int>())).Returns((int batchPartId, int urlId) =>
            SavedContentAnalyses.TryGetValue(urlId, out ContentAnalysis? contentAnalysis) &&
            contentAnalysis.BatchPartId == batchPartId
                ? contentAnalysis
                : null);

        Mock.Setup(r => r.LoadRobotsFromBase(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int _, int schemeId, int hostId) => RobotsTxtInBase.GetValueOrDefault((schemeId, hostId)));

        Mock.Setup(r => r.GetTerm(It.IsAny<string>()))
            .Returns((string termText) => SavedTerms.GetValueOrDefault(termText));
        Mock.Setup(r => r.AddTerm(It.IsAny<string>(), It.IsAny<TermType>())).Returns((string termText,
            TermType termType) => AddTerm(new Term { TermText = termText, TermTypeNavigation = termType }));
        Mock.Setup(r => r.AddTermByUrl(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<Term>(), It.IsAny<int>()))
            .Callback((int _, int urlId, Term term, int position) =>
                AddedTermsByUrl.Add(new TermByUrlRecord(urlId, term.TermText, position)));
        Mock.Setup(r => r.GeTermByUrlEntry(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int _, int urlId, int position) => SavedTermsByUrls.GetValueOrDefault((urlId, position)));

        Mock.Setup(r => r.GetHostStartUrlNamesByBatch(It.IsAny<Batch>())).Returns(() => [.. HostStartUrlNames]);
        Mock.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(NextPortion);
        Mock.Setup(r => r.GetOnePortionUrlsByWordsRating(It.IsAny<int>(), It.IsAny<int>())).Returns(NextPortion);

        Mock.Setup(r => r.SaveChangesWithTransaction()).Returns(SaveChanges);
        Mock.Setup(r => r.ClearChangeTracker()).Callback(() => Events.Add(ClearChangeTrackerEvent));
    }

    public Mock<ICrawlerRepository> Mock { get; } = new();
    public ICrawlerRepository Object => Mock.Object;
    public List<string> Events { get; } = [];

    //"database" content (seeded by tests, extended when changes are saved)
    public List<string> HostStartUrlNames { get; } = [];
    public Dictionary<string, HostModel> Hosts { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, ExtensionModel> Extensions { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, SchemeModel> Schemes { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, TermType> TermTypes { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, UrlModel> SavedUrls { get; } = new(StringComparer.Ordinal);
    public List<PseudoFolder> SavedPseudoFolders { get; } = [];
    public Dictionary<string, Term> SavedTerms { get; } = new(StringComparer.Ordinal);
    public Dictionary<(int UrlId, int Position), TermByUrl> SavedTermsByUrls { get; } = [];
    public Dictionary<int, ContentAnalysis> SavedContentAnalyses { get; } = [];
    public HashSet<(int FromUrlId, int GotUrlId)> SavedGraphEntries { get; } = [];
    public Dictionary<(int SchemeId, int HostId), string> RobotsTxtInBase { get; } = [];
    public Dictionary<(int HostId, long BlockHash), HostContentBlock> HostContentBlocks { get; } = [];

    //changes made through the repository
    public List<UrlModel> AddedUrls { get; } = [];
    public List<PseudoFolder> AddedPseudoFolders { get; } = [];
    public List<Term> AddedTerms { get; } = [];
    public List<TermByUrlRecord> AddedTermsByUrl { get; } = [];
    public List<UrlGraphNode> GraphNodes { get; } = [];
    public List<AnalysisRecord> AnalysisRecords { get; } = [];

    public static string GraphEvent(int fromUrlId, string urlName)
    {
        return $"Graph {fromUrlId} -> {urlName}";
    }

    public static string AnalysisEvent(int urlId, HttpStatusCode statusCode)
    {
        return $"Analysis {urlId} {(int)statusCode}";
    }

    public static string FetchEvent(string uri)
    {
        return $"Fetch {uri}";
    }

    public static string AddUrlEvent(string urlName)
    {
        return $"AddUrl {urlName}";
    }

    //every call of GetOnePortionUrls (or GetOnePortionUrlsByWordsRating) returns the next added portion,
    //an empty portion after the last one
    public void AddPortion(params UrlModel[] urls)
    {
        _portions.Enqueue([.. urls]);
    }

    private static T GetOrAdd<T>(Dictionary<string, T> entities, string key, Func<T> create)
    {
        if (!entities.TryGetValue(key, out T? entity))
        {
            entity = create();
            entities.Add(key, entity);
        }

        return entity;
    }

    private HostContentBlock GetOrAddHostContentBlock(int hostId, long blockHash)
    {
        if (!HostContentBlocks.TryGetValue((hostId, blockHash), out HostContentBlock? block))
        {
            block = new HostContentBlock { HostId = hostId, BlockHash = blockHash };
            HostContentBlocks.Add((hostId, blockHash), block);
        }

        return block;
    }

    private List<UrlModel> NextPortion()
    {
        return _portions.Count > 0 ? _portions.Dequeue() : [];
    }

    private UrlModel AddUrl(UrlModel url)
    {
        AddedUrls.Add(url);
        Events.Add(AddUrlEvent(url.UrlName));
        return url;
    }

    private PseudoFolder AddPseudoFolder(PseudoFolder pseudoFolder)
    {
        AddedPseudoFolders.Add(pseudoFolder);
        return pseudoFolder;
    }

    private Term AddTerm(Term term)
    {
        AddedTerms.Add(term);
        return term;
    }

    private int NextId()
    {
        return ++_lastId;
    }

    private int SaveChanges()
    {
        Events.Add(SaveEvent);

        foreach (HostModel host in Hosts.Values.Where(h => h.HostId == 0))
        {
            host.HostId = NextId();
        }

        foreach (ExtensionModel extension in Extensions.Values.Where(e => e.ExtId == 0))
        {
            extension.ExtId = NextId();
        }

        foreach (SchemeModel scheme in Schemes.Values.Where(s => s.SchId == 0))
        {
            scheme.SchId = NextId();
        }

        foreach (TermType termType in TermTypes.Values.Where(t => t.TtId == 0))
        {
            termType.TtId = NextId();
        }

        foreach (PseudoFolder pseudoFolder in AddedPseudoFolders.Where(f => f.PfId == 0))
        {
            pseudoFolder.PfId = NextId();
            pseudoFolder.HostId = pseudoFolder.HostNavigation.HostId;
            pseudoFolder.SchemeId = pseudoFolder.SchemeNavigation.SchId;
            SavedPseudoFolders.Add(pseudoFolder);
        }

        foreach (UrlModel url in AddedUrls.Where(u => u.UrlId == 0))
        {
            url.UrlId = NextId();
            url.HostId = url.HostNavigation.HostId;
            url.ExtensionId = url.ExtensionNavigation.ExtId;
            url.SchemeId = url.SchemeNavigation.SchId;
            SavedUrls[url.UrlName] = url;
        }

        foreach (Term term in AddedTerms.Where(t => t.TrmId == 0))
        {
            term.TrmId = NextId();
            SavedTerms[term.TermText] = term;
        }

        foreach (AnalysisRecord analysisRecord in AnalysisRecords.Skip(_savedAnalysisRecordsCount))
        {
            SavedContentAnalyses[analysisRecord.UrlId] = new ContentAnalysis
            {
                BatchPartId = analysisRecord.BatchPartId,
                UrlId = analysisRecord.UrlId,
                ResponseStatusCode = (int)analysisRecord.StatusCode
            };
        }

        _savedAnalysisRecordsCount = AnalysisRecords.Count;
        return 1;
    }
}

internal sealed record AnalysisRecord(int BatchPartId, int UrlId, HttpStatusCode StatusCode);

internal sealed record TermByUrlRecord(int UrlId, string TermText, int Position);
