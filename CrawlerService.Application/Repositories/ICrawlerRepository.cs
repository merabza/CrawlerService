using System;
using System.Collections.Generic;
using System.Net;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.HostContentBlocks;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.TaskModels;
using CrawlerServiceRoot.Domain.TaskStartPoints;
using CrawlerServiceRoot.Domain.Terms;
using CrawlerServiceRoot.Domain.TermsByUrls;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using Microsoft.EntityFrameworkCore.Storage;

namespace CrawlerService.Application.Repositories;

public interface ICrawlerRepository
{
    bool NeedSaveChanges();
    int SaveChanges();
    int SaveChangesWithTransaction();
    IDbContextTransaction GetTransaction();
    void ClearChangeTracker();

    List<HostModel> GetHostsList();
    HostModel? GetHostByName(string hostName);
    HostModel UpdateHost(HostModel host);
    HostModel CreateHost(HostModel newHost);
    HostModel DeleteHost(HostModel hostForDelete);
    void DeleteUrlGraphNodesByHostId(int hostId);

    List<SchemeModel> GetSchemesList();
    SchemeModel? GetSchemeByName(string schemeName);
    SchemeModel UpdateScheme(SchemeModel scheme);
    SchemeModel CreateScheme(SchemeModel newScheme);
    SchemeModel DeleteScheme(SchemeModel schemeForDelete);
    void DeleteUrlGraphNodesBySchemeId(int schemeId);

    List<Batch> GetBatchesList();
    Batch? GetBatchByName(string batchName);
    Batch UpdateBatch(Batch batch);
    Batch CreateBatch(Batch newBatch);
    Batch DeleteBatch(Batch batchForDelete);
    List<int> GetBatchExclusiveHostIds(int batchId);
    int DeleteUrlsByHostIds(List<int> hostIds);
    void DeletePseudoFoldersByHostIds(List<int> hostIds);

    List<TaskModel> GetTasksList();
    TaskModel? GetTaskByName(string taskName);
    TaskModel CreateTask(TaskModel newTask);
    TaskModel UpdateTask(TaskModel task);
    TaskModel DeleteTask(TaskModel taskForDelete);

    TaskStartPoint AddStartPoint(int taskId, string startPoint);
    TaskStartPoint? GetStartPoint(int taskId, string startPoint);
    TaskStartPoint UpdateStartPoint(TaskStartPoint startPointForUpdate);
    TaskStartPoint DeleteStartPoint(TaskStartPoint startPointForDelete);

    HostModel CheckAddHostName(string hostName);
    ExtensionModel CheckAddExtensionName(string extensionName);
    SchemeModel CheckAddSchemeName(string schemeName);
    UrlModel? GetUrl(int hostId, int extId, int scmId, int urlHashCode, string urName);

    UrlModel AddUrl(string urName, int urlHashCode, HostModel host, ExtensionModel extension, SchemeModel scheme,
        bool isSiteMap, bool isAllowed, PseudoFolder? pseudoFolder);

    PseudoFolder? GetPseudoFolder(int hostId, int schemeId, int folderHashCode, string folderPath);

    PseudoFolder AddPseudoFolder(string folderPath, int folderHashCode, HostModel host, SchemeModel scheme,
        PseudoFolder? parentPseudoFolder);

    //ჰოსტის შინაარსის ბლოკები მითითებული ჰეშებით; ჯერ უცნობი ბლოკები ემატება PagesCount = 0-ით
    List<HostContentBlock> GetOrAddHostContentBlocks(int hostId, IReadOnlyCollection<long> blockHashes);

    void AddUrlGraph(UrlGraphNode urlGraphNode);
    void AddUrlGraph(int fromUrlPageId, UrlModel gotUrl, int batchPartId);
    List<string> GetHostStartUrlNamesByBatch(Batch batch);
    void RemoveHostNamesByBatch(Batch batch, string schemeName, string hostName);
    void AddHostNamesByBatch(Batch batch, string schemeName, string hostName);
    BatchPart? GetOpenedBatchPart(int batchId);
    BatchPart TryCreateNewPart(int batchId);
    void FinishBatchPart(BatchPart batchPart);
    List<UrlModel> GetOnePortionUrls(int batchPartId, int maxCount);
    List<UrlModel> GetOnePortionUrlsByWordsRating(int batchPartId, int maxCount);
    bool UrlGraphEntryExists(int fromUrlPageId, int urlUrlId, int batchPartId);

    void CreateContentAnalysisRecord(int batchPartBpId, int urlId, HttpStatusCode statusCode,
        DateTime? lastModifiedDateOnServer);

    TermType CheckAddTermType(string termTypeKey);
    Term? GetTerm(string termText);
    Term AddTerm(string termText, TermType termTypeInBase);
    void AddTermByUrl(int batchPartId, int urlId, Term term, int position);
    TermByUrl? GeTermByUrlEntry(int batchPartId, int urlId, int position);
    void ClearTermsTail(int batchPartId, int urlId, int position);
    void EditTermByUrl(TermByUrl termByUrl, Term term);

    ContentAnalysis? GetContentAnalysis(int batchPartBpId, int urlId);

    //ContentAnalysis? GetContentAnalysisByUrlName(int batchPartBpId, Uri checkedUrlName);
    void DeleteContentAnalysis(ContentAnalysis contentAnalysis);

    UrlModel UpdateUrlData(UrlModel urlForProcess);

    //void ClearUrlAllows(int hostId);
    //UrlAllowModel AddUrlAllow(int hostId, string patternText, bool isAllowed);
    string? LoadRobotsFromBase(int batchPartId, int schemeId, int hostId);
    void SaveRobotsTxtToBase(int batchPartId, int schemeId, int hostId, string robotsTxt);
    long GetUrlsCount(int batchPartId);
    long GetTermsCount();
    long GetLoadedUrlsCount(int batchPartId);
    int GetHostId(string host);
    int GetExtensionId(string extension);
    int GetSchemeId(string scheme);
}
