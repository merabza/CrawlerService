using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;

namespace CrawlerService.Application.Crawling.ToolActions;

public sealed class CrawlerRunnerToolAction : CrawlerToolAction
{
    private readonly Batch? _batch;

    //private readonly ICrawlerRepositoryCreatorFactory _crawlerRepositoryCreatorFactory;

    public CrawlerRunnerToolAction(ILogger logger, IHttpClientFactory httpClientFactory,
        ICrawlerRepository crawlerRepository, CrawlerParameters par, ParseOnePageParameters parseOnePageParameters,
        string taskName, DoCrawlerTaskModel? task, Batch? batch, int newPartsCreateLimit, ECrawlMode crawlMode,
        ICrawlProgressReporter? progressReporter = null) : base(logger, par, taskName, task, crawlerRepository,
        httpClientFactory, parseOnePageParameters, newPartsCreateLimit, crawlMode, progressReporter)
    {
        _batch = batch;
    }

    public CrawlerRunnerToolAction(ILogger logger, IHttpClientFactory httpClientFactory,
        ICrawlerRepository crawlerRepository, CrawlerParameters par, ParseOnePageParameters parseOnePageParameters,
        string taskName, Batch? batch, int newPartsCreateLimit, ECrawlMode crawlMode,
        ICrawlProgressReporter? progressReporter = null) : base(logger, par, taskName, null, crawlerRepository,
        httpClientFactory, parseOnePageParameters, newPartsCreateLimit, crawlMode, progressReporter)
    {
        _batch = batch;
    }

    protected override async ValueTask<bool> RunAction(CancellationToken cancellationToken = default)
    {
        //1. start
        (Batch? batch, BatchPart? batchPart) = PrepareBatchPart(_batch);

        if (batch is null)
        {
            return false;
        }
        //1. Finish

        while (true)
        {
            //თუ მოთხოვნილია პროცესის შეჩერება, გამოვიდეთ მეთოდიდან
            if (cancellationToken.IsCancellationRequested)
            {
                return true;
            }

            //გახსნილი ნაწილი თუ არ გვაქვს, CreateBatchPartRunner ახალ ნაწილს შექმნის
            bool isNewPart = batchPart is null;

            //2. Start
            BatchPartRunner? batchPartRunner = CreateBatchPartRunner(batchPart, batch);
            //2. Finish
            if (batchPartRunner is null)
            {
                return false;
            }

            batchPartRunner.InitBachPart(Task?.StartPoints ?? [], batch);

            bool anyUrlsLoaded = await batchPartRunner.RunBatchPart(cancellationToken);

            //ახლად შექმნილ ნაწილში მოსაქაჩი ბმული არ აღმოჩნდა, ასეთივე იქნება ყოველი შემდეგი ახალი ნაწილიც.
            //ამიტომ ახალი ნაწილები აღარ იქმნება, თორემ შეუზღუდავი ლიმიტისას ციკლი უსასრულოდ შექმნიდა ცარიელ ნაწილებს
            if (isNewPart && !anyUrlsLoaded && !cancellationToken.IsCancellationRequested)
            {
                CrLogger.LogWarning("New batch part has no Urls to crawl, new parts will not be created");
                return false;
            }

            batchPart = null;
        }
    }
}
