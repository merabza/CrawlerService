using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SystemTools.ReCounterAbstraction;
using SystemTools.ReCounterContracts;
using Xunit;

namespace CrawlerService.WebApi.Tests.WebApi;

// Dependencies of the handlers that queue a CrawlerReCounter background crawl (RunBatch, RunTask, TestOnePage).
// The queued work items are captured, so a test can run the crawl and observe the request it was started with.
internal sealed class CrawlHandlerTestContext
{
    public const string UserName = "crawler-user";
    public const int BatchId = 21;

    private readonly List<Func<CancellationToken, Task>> _queuedWorkItems = [];

    public CrawlHandlerTestContext()
    {
        ScopeFactory = new CrawlerRepositoryScopeFactory(Repository.Object);
        BackgroundTaskQueue
            .Setup(q => q.QueueBackgroundWorkItem(It.IsAny<Func<CancellationToken, Task>>()))
            .Callback<Func<CancellationToken, Task>>(_queuedWorkItems.Add);
    }

    public Mock<ICrawlerRepository> Repository { get; } = new();
    public CrawlerRepositoryScopeFactory ScopeFactory { get; }
    public Mock<IReCounterBackgroundTaskQueue> BackgroundTaskQueue { get; } = new();
    public Mock<IConfiguration> Configuration { get; } = new();
    public Mock<IProgressDataManager> ProgressDataManager { get; } = new();
    public Mock<IHttpClientFactory> HttpClientFactory { get; } = new();
    public ILoggerFactory LoggerFactory => NullLoggerFactory.Instance;

    //Valid parameters: ParseOnePageParameters can be created, so the crawl goes past the parameters check
    public CrawlerParameters CrawlerParameters { get; } = new()
    {
        Alphabet = "abc",
        Punctuations = new Dictionary<string, PunctuationModel>
        {
            ["."] = new() { PctRegexPattern = @"\.", PctSentenceFinisher = true }
        }
    };

    public IReadOnlyList<Func<CancellationToken, Task>> QueuedWorkItems => _queuedWorkItems;

    public Task RunQueuedWorkItem(CancellationToken cancellationToken)
    {
        return Assert.Single(_queuedWorkItems)(cancellationToken);
    }

    public Batch SetupBatch(string batchName)
    {
        var batch = new Batch { BatchId = BatchId, BatchName = batchName };
        Repository.Setup(r => r.GetBatchByName(batchName)).Returns(batch);
        return batch;
    }

    public void VerifyCrawlModeReported(ECrawlMode crawlMode)
    {
        string expectedMessage = $"Crawl mode: {crawlMode}";
        ProgressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ProcName, expectedMessage, true,
                It.IsAny<CancellationToken>()), Times.Once);
    }
}
