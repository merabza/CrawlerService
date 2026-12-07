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

public sealed class OnePageCrawlerRunnerToolAction : CrawlerToolAction
{
    private readonly bool _deleteContentForReanalyze;
    private readonly string _strUrName;

    public OnePageCrawlerRunnerToolAction(ILogger logger, IHttpClientFactory httpClientFactory,
        ICrawlerRepository crawlerRepository, CrawlerParameters par, ParseOnePageParameters parseOnePageParameters,
        string taskName, DoCrawlerTaskModel? task, string strUrName, int newPartsCreateLimit,
        bool deleteContentForReanalyze, ECrawlMode crawlMode) : base(logger, par, taskName, task, crawlerRepository,
        httpClientFactory, parseOnePageParameters, newPartsCreateLimit, crawlMode)
    {
        _strUrName = strUrName;
        _deleteContentForReanalyze = deleteContentForReanalyze;
    }

    protected override async ValueTask<bool> RunAction(CancellationToken cancellationToken = default)
    {
        //1. start
        (Batch? batch, BatchPart? batchPart) = PrepareBatchPart();

        if (batch is null)
        {
            return false;
        }
        //1. Finish

        //2. Start
        BatchPartRunner? batchPartRunner = CreateBatchPartRunner(batchPart, batch);
        //2. Finish
        return batchPartRunner is not null &&
               await batchPartRunner.DoOnePage(_strUrName, _deleteContentForReanalyze, cancellationToken);
    }
}
