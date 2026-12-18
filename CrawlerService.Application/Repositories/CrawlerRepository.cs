using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using CrawlerServiceRoot.Application.Abstractions;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostContentBlocks;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.HostsByBatches;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.Robots;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.TaskModels;
using CrawlerServiceRoot.Domain.TaskStartPoints;
using CrawlerServiceRoot.Domain.Terms;
using CrawlerServiceRoot.Domain.TermsByUrls;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace CrawlerService.Application.Repositories;

public sealed class CrawlerRepository : ICrawlerRepository
{
    private const int MaxChangesCount = 100000;

    //საქართველოს დომენები: .ge და ქართულენოვანი .გე (ASCII ფორმით .xn--node)
    private const string GeDomainSuffix = ".ge";
    private const string GeIdnDomainSuffix = ".გე";
    private const string GeIdnAsciiDomainSuffix = ".xn--node";

    //კარგი გვერდი (კორპუსისთვის გამოსადეგი ტექსტით): მინიმუმ ამდენი ქართული სიტყვა და წინადადება შინაარსის
    //ბლოკებში, განსხვავებული სიტყვების წილი კი მინიმუმ ამდენი პროცენტი (ტექსტი ერთი და იგივე სიტყვების გამეორება არ არის)
    internal const int GoodPageMinContentWords = 150;
    internal const int GoodPageMinContentSentences = 5;
    internal const int GoodPageMinUniqueWordsPercent = 30;

    //ჰოსტის ბიუჯეტი: ჰოსტი, რომლის ამდენ გაანალიზებულ გვერდში ერთი კარგი გვერდიც არ აღმოჩნდა, აღარ იქაჩება
    internal const int HostTrialPagesCount = 50;

    //ერთი ჰოსტის ბმულები ულუფის მაქსიმუმ ამდენ პროცენტს იკავებს, რომ რეიტინგიანმა დიდმა ჰოსტმა
    //ახალი ჰოსტები რიგში არ ჩაკეტოს
    internal const int MaxHostPortionPercent = 10;
    private readonly ICrawlerServiceApplicationDbContext _context;
    private readonly ILogger<CrawlerRepository> _logger;

    private int _changesCount;

    // ReSharper disable once ConvertToPrimaryConstructor
    public CrawlerRepository(ICrawlerServiceApplicationDbContext ctx, ILogger<CrawlerRepository> logger)
    {
        _context = ctx;
        _logger = logger;
    }

    public bool NeedSaveChanges()
    {
        return _changesCount >= MaxChangesCount;
    }

    public int SaveChanges()
    {
        _changesCount = 0;
        return _context.SaveChanges();
    }

    public int SaveChangesWithTransaction()
    {
        try
        {
            // ReSharper disable once using
            using IDbContextTransaction transaction = GetTransaction();
            try
            {
                int ret = _context.SaveChanges();
                transaction.Commit();
                _changesCount = 0;
                return ret;
            }
            catch (Exception e)
            {
                _logger.LogError(e, $"Error occurred executing {nameof(SaveChangesWithTransaction)}.");
                transaction.Rollback();
                throw new Exception(
                    $"Error occurred executing {nameof(SaveChangesWithTransaction)}. See inner exception for details.",
                    e);
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, $"Error occurred executing {nameof(SaveChangesWithTransaction)}.");
            throw new Exception(
                $"Error occurred executing {nameof(SaveChangesWithTransaction)}. See inner exception for details.", e);
        }
    }

    public IDbContextTransaction GetTransaction()
    {
        return _context.BeginTransaction();
    }

    //კონტექსტს წყდება ყველა ობიექტი, რომელსაც ის თვალყურს ადევნებს. გამოძახებამდე ყველა ცვლილება შენახული
    //უნდა იყოს, ხოლო მოწყვეტილი ობიექტები ახალ ჩანაწერებთან აღარ უნდა დაკავშირდეს
    public void ClearChangeTracker()
    {
        _context.ChangeTracker.Clear();
    }

    public HostModel CheckAddHostName(string hostName)
    {
        HostModel? hostModel = _context.Hosts.SingleOrDefault(a => a.HostName == hostName);
        if (hostModel != null)
        {
            return hostModel;
        }

        _changesCount++;
        return _context.Hosts.Add(new HostModel { HostName = hostName }).Entity;
    }

    public ExtensionModel CheckAddExtensionName(string extensionName)
    {
        //ჯერ შეუნახავ ჩანაწერებში: ბაზა მათ ვერ ხედავს, unique index კი რეგისტრს არ არჩევს
        ExtensionModel? extensionModel =
            _context.Extensions.Local.FirstOrDefault(a =>
                string.Equals(a.ExtName, extensionName, StringComparison.OrdinalIgnoreCase)) ??
            _context.Extensions.SingleOrDefault(a => a.ExtName == extensionName);
        if (extensionModel != null)
        {
            return extensionModel;
        }

        _changesCount++;
        return _context.Extensions.Add(new ExtensionModel { ExtName = extensionName }).Entity;
    }

    public SchemeModel CheckAddSchemeName(string schemeName)
    {
        SchemeModel? schemeModel = _context.Schemes.SingleOrDefault(a => a.SchName == schemeName);
        if (schemeModel != null)
        {
            return schemeModel;
        }

        _changesCount++;
        return _context.Schemes.Add(new SchemeModel { SchName = schemeName }).Entity;
    }

    public UrlModel? GetUrl(int hostId, int extId, int scmId, int urlHashCode, string urName)
    {
        List<UrlModel> matchUrls =
        [
            .. _context.Urls.Where(w =>
                w.UrlHashCode == urlHashCode && w.HostId == hostId && w.ExtensionId == extId && w.SchemeId == scmId)
        ];
        return matchUrls.FirstOrDefault(url => url.UrlName == urName);
    }

    //public UrlModel AddUrl(string strUrl, int urlHashCode, HostModel host, ExtensionModel extension, SchemeModel scheme,
    //    bool isSiteMap)
    //{
    //    throw new NotImplementedException();
    //}

    //public UrlModel AddUrl(string strUrl, int urlHashCode, int hostId, int extensionId, int schemeId)
    public UrlModel AddUrl(string urName, int urlHashCode, HostModel host, ExtensionModel extension, SchemeModel scheme,
        bool isSiteMap, bool isAllowed, PseudoFolder? pseudoFolder)
    {
        _changesCount++;
        return _context.Urls.Add(new UrlModel
        {
            UrlName = urName,
            HostNavigation = host,
            ExtensionNavigation = extension,
            SchemeNavigation = scheme,
            UrlHashCode = urlHashCode,
            IsSiteMap = isSiteMap,
            IsAllowed = isAllowed,
            PseudoFolderNavigation = pseudoFolder
        }).Entity;
    }

    public PseudoFolder? GetPseudoFolder(int hostId, int schemeId, int folderHashCode, string folderPath)
    {
        //ბაზის კოლაცია რეგისტრს არ არჩევს, ბილიკები კი რეგისტრზეა დამოკიდებული, ამიტომ ბოლო შედარება აქ ხდება
        List<PseudoFolder> matchFolders =
        [
            .. _context.PseudoFolders.Where(w =>
                w.FolderHashCode == folderHashCode && w.HostId == hostId && w.SchemeId == schemeId)
        ];
        return matchFolders.FirstOrDefault(f => f.FolderPath == folderPath);
    }

    public PseudoFolder AddPseudoFolder(string folderPath, int folderHashCode, HostModel host, SchemeModel scheme,
        PseudoFolder? parentPseudoFolder)
    {
        _changesCount++;
        return _context.PseudoFolders.Add(new PseudoFolder
        {
            FolderPath = folderPath,
            FolderHashCode = folderHashCode,
            HostNavigation = host,
            SchemeNavigation = scheme,
            ParentPseudoFolderNavigation = parentPseudoFolder
        }).Entity;
    }

    public List<HostContentBlock> GetOrAddHostContentBlocks(int hostId, IReadOnlyCollection<long> blockHashes)
    {
        List<HostContentBlock> result = [];
        List<long> notTrackedHashes = [];

        //ჯერ შეუნახავი (ამავე ულუფაში დამატებული) ბლოკი ბაზაში არ ჩანს, ამიტომ ჯერ change tracker-ში მოიძებნება
        foreach (long blockHash in blockHashes)
        {
            //შედგენილი გასაღებით ძებნა: generic FindEntry<TKey> მხოლოდ ერთნაწილიან გასაღებს იღებს
            HostContentBlock? tracked =
                _context.HostContentBlocks.Local.FindEntryUntyped([hostId, blockHash])?.Entity;
            if (tracked is null)
            {
                notTrackedHashes.Add(blockHash);
            }
            else
            {
                result.Add(tracked);
            }
        }

        if (notTrackedHashes.Count == 0)
        {
            return result;
        }

        List<HostContentBlock> fromBase =
        [
            .. _context.HostContentBlocks.Where(b => b.HostId == hostId && notTrackedHashes.Contains(b.BlockHash))
        ];
        result.AddRange(fromBase);

        HashSet<long> foundHashes = [.. fromBase.Select(b => b.BlockHash)];
        foreach (long blockHash in notTrackedHashes.Where(h => !foundHashes.Contains(h)))
        {
            _changesCount++;
            result.Add(_context.HostContentBlocks.Add(new HostContentBlock { HostId = hostId, BlockHash = blockHash })
                .Entity);
        }

        return result;
    }

    public void AddUrlGraph(UrlGraphNode urlGraphNode)
    {
        _changesCount++;
        _context.UrlGraphNodes.Add(urlGraphNode);
    }

    public void AddUrlGraph(int fromUrlPageId, UrlModel gotUrl, int batchPartId)
    {
        _changesCount++;
        _context.UrlGraphNodes.Add(new UrlGraphNode
        {
            FromUrlId = fromUrlPageId, GotUrlNavigation = gotUrl, BatchPartId = batchPartId
        });
    }

    public List<string> GetHostStartUrlNamesByBatch(Batch batch)
    {
        return
        [
            .. _context.HostsByBatches.Where(w => w.BatchId == batch.BatchId).Include(i => i.SchemeNavigation)
                .Include(i => i.HostNavigation)
                .Select(s => $"{s.SchemeNavigation.SchName}://{s.HostNavigation.HostName}")
        ];
    }

    public void RemoveHostNamesByBatch(Batch batch, string schemeName, string hostName)
    {
        HostByBatch? hostByBatch = _context.HostsByBatches.SingleOrDefault(w =>
            w.BatchId == batch.BatchId && w.SchemeNavigation.SchName == schemeName &&
            w.HostNavigation.HostName == hostName);

        if (hostByBatch != null)
        {
            _context.HostsByBatches.Remove(hostByBatch);
        }
    }

    public void AddHostNamesByBatch(Batch batch, string schemeName, string hostName)
    {
        HostByBatch? hostByBatch = _context.HostsByBatches.SingleOrDefault(w =>
            w.BatchId == batch.BatchId && w.SchemeNavigation.SchName == schemeName &&
            w.HostNavigation.HostName == hostName);

        if (hostByBatch != null)
        {
            return;
        }

        SchemeModel? scheme = _context.Schemes.SingleOrDefault(s => s.SchName == schemeName);
        if (scheme == null)
        {
            _changesCount++;
            scheme = _context.Schemes.Add(new SchemeModel { SchName = schemeName }).Entity;
        }

        HostModel? host = _context.Hosts.SingleOrDefault(s => s.HostName == hostName);
        if (host == null)
        {
            _changesCount++;
            host = _context.Hosts.Add(new HostModel { HostName = hostName }).Entity;
        }

        _context.HostsByBatches.Add(new HostByBatch
        {
            BatchId = batch.BatchId, SchemeNavigation = scheme, HostNavigation = host
        });
    }

    public BatchPart? GetOpenedBatchPart(int batchId)
    {
        return _context.BatchParts.Include(i => i.BatchNavigation).ThenInclude(x => x.HostsByBatches)
            .SingleOrDefault(s => s.BatchId == batchId && s.Finished == null);
    }

    public BatchPart TryCreateNewPart(int batchId)
    {
        var newBatchPart = new BatchPart { BatchId = batchId, Created = DateTime.Now };
        BatchPart ent = _context.BatchParts.Add(newBatchPart).Entity;
        _context.Entry(ent).Reference(e => e.BatchNavigation).Load();
        _context.Entry(ent.BatchNavigation).Collection(b => b.HostsByBatches).Load();
        return ent;
    }

    public void FinishBatchPart(BatchPart batchPart)
    {
        batchPart.Finished = DateTime.Now;
        //ქრაულერის ნაწილი კონტექსტს მოწყვეტილია, ამიტომ Update-ის ნაცვლად (რომელიც მთელ მიბმულ გრაფს
        //თავიდან მიამაგრებდა და ყველა მის ჩანაწერს განაახლებდა) ბაზაში მხოლოდ ეს ერთი ველი ახლდება
        DateTime? finished = batchPart.Finished;
        _context.BatchParts.Where(w => w.BpId == batchPart.BpId)
            .ExecuteUpdate(s => s.SetProperty(p => p.Finished, finished));
    }

    public bool UrlGraphEntryExists(int fromUrlPageId, int urlUrlId, int batchPartId)
    {
        return _context.UrlGraphNodes.Any(s =>
            s.FromUrlId == fromUrlPageId && s.GotUrlId == urlUrlId && s.BatchPartId == batchPartId);
    }

    public ContentAnalysis? GetContentAnalysis(int batchPartBpId, int urlId)
    {
        return _context.ContentsAnalysis.SingleOrDefault(s => s.BatchPartId == batchPartBpId && s.UrlId == urlId);
    }

    public void DeleteContentAnalysis(ContentAnalysis contentAnalysis)
    {
        _changesCount++;
        _context.ContentsAnalysis.Remove(contentAnalysis);
    }

    public UrlModel UpdateUrlData(UrlModel urlForProcess)
    {
        _changesCount++;
        return _context.Update(urlForProcess).Entity;
    }

    //public void ClearUrlAllows(int hostId)
    //{
    //    throw new NotImplementedException();
    //}

    //public void ClearUrlAllows(int hostId)
    //{
    //    _context.RemoveRange(_context.UrlAllows.Where(x => x.HostId == hostId));
    //}

    //public UrlAllowModel AddUrlAllow(int hostId, string patternText, bool isAllowed)
    //{
    //    return _context.UrlAllows.Add(new UrlAllowModel(hostId, patternText, isAllowed)).Entity;
    //}

    public string? LoadRobotsFromBase(int batchPartId, int schemeId, int hostId)
    {
        return _context.Robots
            .SingleOrDefault(x => x.BatchPartId == batchPartId && x.SchemeId == schemeId && x.HostId == hostId)
            ?.RobotsTxt;
    }

    public void SaveRobotsTxtToBase(int batchPartId, int schemeId, int hostId, string robotsTxt)
    {
        Robot? robot = _context.Robots.SingleOrDefault(x =>
            x.BatchPartId == batchPartId && x.SchemeId == schemeId && x.HostId == hostId);
        if (robot is null)
        {
            robot = new Robot
            {
                BatchPartId = batchPartId, SchemeId = schemeId, HostId = hostId, RobotsTxt = robotsTxt
            };
            _context.Robots.Add(robot);
        }
        else
        {
            robot.RobotsTxt = robotsTxt;
            _context.Robots.Update(robot);
        }
    }

    public long GetUrlsCount(int batchPartId)
    {
        return (from bp in _context.BatchParts
            join hbb in _context.HostsByBatches on bp.BatchId equals hbb.BatchId
            join u in _context.Urls on new { hbb.HostId, hbb.SchemeId } equals new { u.HostId, u.SchemeId }
            where bp.BpId == batchPartId && u.IsAllowed
            select u).Count();
    }

    public long GetTermsCount()
    {
        return _context.Terms.Count();
    }

    public long GetLoadedUrlsCount(int batchPartId)
    {
        return (from bp in _context.BatchParts
            join hbb in _context.HostsByBatches on bp.BatchId equals hbb.BatchId
            join u in _context.Urls on new { hbb.HostId, hbb.SchemeId } equals new { u.HostId, u.SchemeId }
            join ca in _context.ContentsAnalysis on new { BatchPartId = bp.BpId, u.UrlId } equals new
            {
                ca.BatchPartId, ca.UrlId
            }
            where bp.BpId == batchPartId && u.IsAllowed
            select u).Count();
    }

    public int GetHostId(string host)
    {
        var hostModel = _context.Hosts.FirstOrDefault(h => h.HostName == host);
        return hostModel?.HostId ?? 0;
    }

    public int GetExtensionId(string extension)
    {
        var extensionModel = _context.Extensions.FirstOrDefault(e => e.ExtName == extension);
        return extensionModel?.ExtId ?? 0;
    }

    public int GetSchemeId(string scheme)
    {
        var schemeModel = _context.Schemes.FirstOrDefault(s => s.SchName == scheme);
        return schemeModel?.SchId ?? 0;
    }

    public TermType CheckAddTermType(string termTypeKey)
    {
        return _context.TermTypes.SingleOrDefault(a => a.TtKey == termTypeKey) ??
               _context.TermTypes.Add(new TermType { TtKey = termTypeKey }).Entity;
    }

    public Term? GetTerm(string termText)
    {
        return _context.Terms.FirstOrDefault(s => s.TermText == termText);
    }

    public Term AddTerm(string termText, TermType termTypeInBase)
    {
        _changesCount++;
        return _context.Terms.Add(new Term { TermText = termText, TermTypeNavigation = termTypeInBase }).Entity;
    }

    public void AddTermByUrl(int batchPartId, int urlId, Term term, int position)
    {
        _changesCount++;
        _context.TermsByUrls.Add(new TermByUrl
        {
            BatchPartId = batchPartId, UrlId = urlId, TermNavigation = term, Position = position
        });
    }

    public TermByUrl? GeTermByUrlEntry(int batchPartId, int urlId, int position)
    {
        return _context.TermsByUrls.SingleOrDefault(s =>
            s.BatchPartId == batchPartId && s.UrlId == urlId && s.Position == position);
    }

    public void ClearTermsTail(int batchPartId, int urlId, int position)
    {
        _context.TermsByUrls.RemoveRange(_context.TermsByUrls.Where(s =>
            s.BatchPartId == batchPartId && s.UrlId == urlId && s.Position >= position));
    }

    public void EditTermByUrl(TermByUrl termByUrl, Term term)
    {
        _changesCount++;
        termByUrl.TermNavigation = term;
        _context.TermsByUrls.Update(termByUrl);
    }

    public List<UrlModel> GetOnePortionUrls(int batchPartId, int maxCount)
    {
        return
        [
            .. (from bp in _context.BatchParts
                join hbb in _context.HostsByBatches on bp.BatchId equals hbb.BatchId
                join u in _context.Urls on new { hbb.HostId, hbb.SchemeId } equals new { u.HostId, u.SchemeId }
                join ca in _context.ContentsAnalysis on new { BatchPartId = bp.BpId, u.UrlId } equals
                    new { ca.BatchPartId, ca.UrlId } into gj
                from g in gj.DefaultIfEmpty()
                where g == null
                where bp.BpId == batchPartId && u.IsAllowed
                orderby u.UrlId
                select u).Take(maxCount).Include(x => x.ExtensionNavigation)
        ];
    }

    //სიტყვების დათვლის რეჟიმის პორცია: ნებისმიერი საიტის ჯერ გაუანალიზებელი ბმულები (აკრძალული ჰოსტების,
    //სქემების და გაფართოებების გარდა), დალაგებული ჯერ ჰოსტის რეიტინგის (ჰოსტის კარგ გვერდებზე შინაარსის
    //ქართული სიტყვების ჯამის) კლებით, შემდეგ იმ ფსევდოფოლდერში ნაპოვნი სიტყვების რაოდენობის კლებით,
    //რომელშიც ბმული დევს. თანაბარ რეიტინგში .ge დომენები წინ დგება.
    //ჰოსტის ბიუჯეტი: ჰოსტი, რომელმაც HostTrialPagesCount გაანალიზებულ გვერდში კარგი გვერდი ვერ აჩვენა, აღარ
    //იქაჩება, ერთი ჰოსტიდან კი ულუფაში მაქსიმუმ MaxHostPortionPercent პროცენტი ბმული შედის
    public List<UrlModel> GetOnePortionUrlsByWordsRating(int batchPartId, int maxCount)
    {
        int maxUrlsPerHost = Math.Max(1, maxCount * MaxHostPortionPercent / 100);

        var hosts = from h in _context.Hosts
            where !h.HostProhibited
            let hostRating = _context.Urls
                .Where(r => r.HostId == h.HostId && r.ContentWordsCount >= GoodPageMinContentWords &&
                            r.ContentSentencesCount >= GoodPageMinContentSentences &&
                            r.ContentUniqueWordsCount * 100 >= r.ContentWordsCount * GoodPageMinUniqueWordsPercent)
                .Sum(r => (long?)r.ContentWordsCount) ?? 0L
            let analysedPagesCount = _context.Urls.Count(r => r.HostId == h.HostId && r.TotalWordsCount != null)
            where hostRating > 0 || analysedPagesCount < HostTrialPagesCount
            select new { h.HostId, h.HostName, HostRating = hostRating };

        return
        [
            .. (from h in hosts
                from c in _context.Urls.Include(x => x.ExtensionNavigation)
                    .Where(u => u.HostId == h.HostId && u.IsAllowed && !u.SchemeNavigation.SchProhibited &&
                                !u.ExtensionNavigation.ExtProhibited &&
                                !_context.ContentsAnalysis.Any(ca =>
                                    ca.BatchPartId == batchPartId && ca.UrlId == u.UrlId))
                    .Select(u => new
                    {
                        Url = u,
                        //ტეგების და გვერდების სიები არქივზე გადის, ამიტომ არ იკრძალება, მაგრამ ჰოსტის ფარგლებში
                        //ბოლოს მიდის
                        IsListPage = u.UrlName.Contains("/tag/") || u.UrlName.Contains("/tags/") ||
                                     u.UrlName.Contains("/page/") || u.UrlName.Contains("?page=") ||
                                     u.UrlName.Contains("&page="),
                        FolderWordsCount = u.PseudoFolderNavigation == null ? 0L : u.PseudoFolderNavigation.WordsCount
                    })
                    .OrderBy(x => x.IsListPage).ThenByDescending(x => x.FolderWordsCount).ThenBy(x => x.Url.UrlId)
                    .Take(maxUrlsPerHost)
                orderby h.HostRating descending, c.IsListPage, c.FolderWordsCount descending,
                    h.HostName.EndsWith(GeDomainSuffix) || h.HostName.EndsWith(GeIdnDomainSuffix) ||
                    h.HostName.EndsWith(GeIdnAsciiDomainSuffix) descending,
                    c.Url.UrlId
                select c.Url).Take(maxCount)
        ];
    }

    public void CreateContentAnalysisRecord(int batchPartBpId, int urlId, HttpStatusCode statusCode,
        DateTime? lastModifiedDateOnServer)
    {
        _changesCount++;
        _context.ContentsAnalysis.Add(new ContentAnalysis
        {
            BatchPartId = batchPartBpId,
            UrlId = urlId,
            ResponseStatusCode = (int)statusCode,
            Finish = DateTime.Now,
            LastModifiedDateOnServer = lastModifiedDateOnServer
        });
    }

    //public ContentAnalysis? GetContentAnalysisByUrlName(int batchPartBpId, int urlId)
    //{
    //    return _context.ContentsAnalysis.SingleOrDefault(s => s.BatchPartId == batchPartBpId && s.UrlId == urlId);
    //}

    #region Host cruder

    public List<HostModel> GetHostsList()
    {
        return [.. _context.Hosts];
    }

    public HostModel? GetHostByName(string hostName)
    {
        return _context.Hosts.SingleOrDefault(w => w.HostName == hostName);
    }

    public HostModel UpdateHost(HostModel host)
    {
        return _context.Update(host).Entity;
    }

    public HostModel CreateHost(HostModel newHost)
    {
        return _context.Hosts.Add(newHost).Entity;
    }

    public HostModel DeleteHost(HostModel hostForDelete)
    {
        return _context.Hosts.Remove(hostForDelete).Entity;
    }

    public void DeleteUrlGraphNodesByHostId(int hostId)
    {
        //ჰოსტის წაშლა მის Urls-ებს cascade-ით შლის, მაგრამ UrlGraphNodes→Urls FK-ს ბაზაში NO ACTION აქვს,
        //ამიტომ ჯერ უნდა წაიშალოს გრაფის კვანძები, რომლებიც ამ ჰოსტის Urls-ებზე მიუთითებენ
        _context.UrlGraphNodes
            .Where(w => w.FromUrlNavigation.HostId == hostId || w.GotUrlNavigation.HostId == hostId)
            .ExecuteDelete();
    }

    #endregion

    #region Scheme cruder

    public List<SchemeModel> GetSchemesList()
    {
        return [.. _context.Schemes];
    }

    public SchemeModel? GetSchemeByName(string schemeName)
    {
        return _context.Schemes.SingleOrDefault(w => w.SchName == schemeName);
    }

    public SchemeModel UpdateScheme(SchemeModel scheme)
    {
        return _context.Update(scheme).Entity;
    }

    public SchemeModel CreateScheme(SchemeModel newScheme)
    {
        return _context.Schemes.Add(newScheme).Entity;
    }

    public SchemeModel DeleteScheme(SchemeModel schemeForDelete)
    {
        return _context.Schemes.Remove(schemeForDelete).Entity;
    }

    public void DeleteUrlGraphNodesBySchemeId(int schemeId)
    {
        //სქემის წაშლა მის Urls-ებს cascade-ით შლის, მაგრამ UrlGraphNodes→Urls FK-ს ბაზაში NO ACTION აქვს,
        //ამიტომ ჯერ უნდა წაიშალოს გრაფის კვანძები, რომლებიც ამ სქემის Urls-ებზე მიუთითებენ
        _context.UrlGraphNodes
            .Where(w => w.FromUrlNavigation.SchemeId == schemeId || w.GotUrlNavigation.SchemeId == schemeId)
            .ExecuteDelete();
    }

    #endregion

    #region Task cruder

    public List<TaskModel> GetTasksList()
    {
        return [.. _context.Tasks.Include(i => i.StartPoints)];
    }

    public TaskModel? GetTaskByName(string taskName)
    {
        return _context.Tasks.Include(i => i.StartPoints).SingleOrDefault(w => w.TaskName == taskName);
    }

    public TaskModel CreateTask(TaskModel newTask)
    {
        return _context.Tasks.Add(newTask).Entity;
    }

    public TaskModel UpdateTask(TaskModel task)
    {
        return _context.Update(task).Entity;
    }

    public TaskModel DeleteTask(TaskModel taskForDelete)
    {
        return _context.Tasks.Remove(taskForDelete).Entity;
    }

    public TaskStartPoint AddStartPoint(int taskId, string startPoint)
    {
        return _context.TaskStartPoints.Add(new TaskStartPoint { TaskId = taskId, StartPoint = startPoint }).Entity;
    }

    public TaskStartPoint? GetStartPoint(int taskId, string startPoint)
    {
        return _context.TaskStartPoints.SingleOrDefault(w => w.TaskId == taskId && w.StartPoint == startPoint);
    }

    public TaskStartPoint UpdateStartPoint(TaskStartPoint startPointForUpdate)
    {
        return _context.Update(startPointForUpdate).Entity;
    }

    public TaskStartPoint DeleteStartPoint(TaskStartPoint startPointForDelete)
    {
        return _context.TaskStartPoints.Remove(startPointForDelete).Entity;
    }

    #endregion

    #region Batch cruder

    public List<Batch> GetBatchesList()
    {
        return [.. _context.Batches];
    }

    public Batch? GetBatchByName(string batchName)
    {
        return _context.Batches.SingleOrDefault(w => w.BatchName == batchName);
    }

    public Batch UpdateBatch(Batch batch)
    {
        return _context.Update(batch).Entity;
    }

    public Batch CreateBatch(Batch newBatch)
    {
        return _context.Batches.Add(newBatch).Entity;
    }

    public Batch DeleteBatch(Batch batchForDelete)
    {
        return _context.Batches.Remove(batchForDelete).Entity;
    }

    public List<int> GetBatchExclusiveHostIds(int batchId)
    {
        return
        [
            .. _context.HostsByBatches.Where(w => w.BatchId == batchId)
                .Where(w => !_context.HostsByBatches.Any(o => o.BatchId != batchId && o.HostId == w.HostId))
                .Select(s => s.HostId).Distinct()
        ];
    }

    public int DeleteUrlsByHostIds(List<int> hostIds)
    {
        if (hostIds.Count == 0)
        {
            return 0;
        }

        //წაიშლება მხოლოდ ის Urls-ები, რომლებზეც გრაფის კვანძები აღარ მიუთითებენ,
        //რადგან UrlGraphNodes→Urls FK-ს ბაზაში NO ACTION აქვს
        return _context.Urls.Where(w => hostIds.Contains(w.HostId))
            .Where(w => !_context.UrlGraphNodes.Any(g => g.FromUrlId == w.UrlId || g.GotUrlId == w.UrlId))
            .ExecuteDelete();
    }

    public void DeletePseudoFoldersByHostIds(List<int> hostIds)
    {
        if (hostIds.Count == 0)
        {
            return;
        }

        //ფსევდოფოლდერების რეიტინგი წაშლილი ბმულების სიტყვებსაც შეიცავს, ამიტომ ამ ჰოსტების ფოლდერები იშლება,
        //დარჩენილ ბმულებს კი ფოლდერი და სიტყვების რაოდენობა ნულდება — შემდეგი ანალიზისას თავიდან დაითვლება
        _context.Urls.Where(w => hostIds.Contains(w.HostId)).ExecuteUpdate(s =>
            s.SetProperty(p => p.PseudoFolderId, (int?)null).SetProperty(p => p.WordsCount, (int?)null)
                .SetProperty(p => p.TotalWordsCount, (int?)null).SetProperty(p => p.LinkWordsCount, (int?)null)
                .SetProperty(p => p.ContentWordsCount, (int?)null)
                .SetProperty(p => p.ContentUniqueWordsCount, (int?)null)
                .SetProperty(p => p.ContentSentencesCount, (int?)null));
        _context.PseudoFolders.Where(w => hostIds.Contains(w.HostId)).ExecuteDelete();
        //ბლოკების გვერდები ბმულის პირველი ანალიზისას ითვლება, ამიტომ მეტრიკებთან ერთად ესენიც თავიდან დაითვლება
        _context.HostContentBlocks.Where(w => hostIds.Contains(w.HostId)).ExecuteDelete();
    }

    #endregion
}
