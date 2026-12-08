using System.Collections.Generic;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;

namespace CrawlerService.Application.Crawling.States;

public sealed class GetPagesState // : State
{
    private readonly BatchPart _batchPart;
    private readonly ECrawlMode _crawlMode;
    private readonly ILogger _logger;
    private readonly CrawlerParameters _par;
    private readonly ICrawlerRepository _repository;

    // ReSharper disable once ConvertToPrimaryConstructor
    public GetPagesState(ILogger logger, ICrawlerRepository repository, CrawlerParameters par, BatchPart batchPart,
        ECrawlMode crawlMode)
        //:
        //base(logger, "Get Pages")
    {
        _logger = logger;
        _repository = repository;
        _par = par;
        _batchPart = batchPart;
        _crawlMode = crawlMode;
    }

    //public bool UrlsLoaded { get; private set; }

    //BackProcessor bp
    //public override void Execute()
    //{
    //    UrlsLoaded = GetPages();
    //}

    //BackProcessor bp
    //public override void GoNext()
    //{
    //  Processes.Instance.GetPagesStateFinished();
    //}

    //BackProcessor bp
    public List<UrlModel> GetPages()
    {
        _logger.LogInformation("Loading Urls");
        List<UrlModel> urls = _crawlMode == ECrawlMode.CountWords
            ? _repository.GetOnePortionUrlsByWordsRating(_batchPart.BpId, _par.LoadPagesMaxCount)
            : _repository.GetOnePortionUrls(_batchPart.BpId, _par.LoadPagesMaxCount);
        int urlsCount = urls.Count;
        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Loaded {UrlsCount} Urls", urlsCount);
        }

        if (urls.Count > 0)
        {
            _logger.LogInformation("Add urls to Queue");
            //foreach (var urlModel in urls)
            //    ProcData.Instance.UrlsQueue.Enqueue(urlModel);
            return urls;
        }

        _logger.LogInformation("Finish Batch Part");
        _repository.FinishBatchPart(_batchPart);
        _repository.SaveChanges();

        //შემდეგ ნაწილს (Batch.AutoCreateNextPart-ის გათვალისწინებით) ნაწილების ციკლი ქმნის CrawlerRunnerToolAction-ში.
        //აქაც რომ იქმნებოდა, ყოველი დასრულებული ნაწილის შემდეგ ორი ნაწილი ჩნდებოდა: ერთს ციკლი იყენებდა,
        //მეორე დაუსრულებელი რჩებოდა და GetOpenedBatchPart შემდეგ გაშვებაზე შეცდომას აგდებდა
        return [];
    }
}
