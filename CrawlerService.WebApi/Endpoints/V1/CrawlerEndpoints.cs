using System;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Repositories;
using CrawlerService.WebApi.CommandRequests;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceShared.Contracts;
using CrawlerServiceShared.Contracts.V1.Routes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using SystemTools.Application.Abstractions.Messaging;
using SystemTools.ReCounterAbstraction;
using SystemTools.ReCounterContracts;
using SystemTools.SharedKernel;

namespace CrawlerService.WebApi.Endpoints.V1;

// ReSharper disable once UnusedType.Global
public static class CrawlerEndpoints
{
    public static bool MapCrawlerEndpoints(this IEndpointRouteBuilder endpoints, ILogger? debugLogger)
    {
        debugLogger?.Information("{MethodName} Started", nameof(MapCrawlerEndpoints));

        RouteGroupBuilder group = endpoints
            .MapGroup(CrawlerServiceApiRoutes.ApiBase + CrawlerServiceApiRoutes.CrawlerRoute.CrawlerBase)
            .RequireAuthorization();

        // POST api/v1/crawler/runbatch
        group.MapPost(CrawlerServiceApiRoutes.CrawlerRoute.RunBatch, RunBatch);
        // POST api/v1/crawler/runtask
        group.MapPost(CrawlerServiceApiRoutes.CrawlerRoute.RunTask, RunTask);
        // POST api/v1/crawler/testonepage
        group.MapPost(CrawlerServiceApiRoutes.CrawlerRoute.TestOnePage, TestOnePage);
        // GET api/v1/crawler/precheck
        group.MapGet(CrawlerServiceApiRoutes.CrawlerRoute.PreCheck, PreCheck);

        debugLogger?.Information("{MethodName} Finished", nameof(MapCrawlerEndpoints));

        return true;
    }

    // POST api/v1/crawler/runbatch
    internal static async Task<IResult> RunBatch(HttpRequest httpRequest, IProgressDataManager progressDataManager,
        [FromQuery] string? batchName, ICommandHandler<RunBatchCommand, bool> handler,
        [FromQuery] int newPartsCreateLimit = 0, [FromQuery] int progressDelaySeconds = 1,
        [FromQuery] ECrawlMode crawlMode = ECrawlMode.CollectTexts, CancellationToken cancellationToken = default)
    {
        string? userName = httpRequest.HttpContext.User.Identity?.Name;
        //კლიენტიდან მოსული დაყოვნება დაიმახსოვროს, რომ პროგრესის ინფორმაცია ამ პერიოდზე ხშირად არ გაიგზავნოს
        progressDataManager.SetSendDelay(TimeSpan.FromSeconds(progressDelaySeconds));
        await progressDataManager.SetProgressData(userName, ReCounterConstants.ProcName, $"{nameof(RunBatch)} started",
            true, cancellationToken);

        var command = new RunBatchCommand(batchName, userName, newPartsCreateLimit, crawlMode);
        Result<bool> result = await handler.Handle(command, cancellationToken);

        return result.Match(Results.Ok, failure => Results.BadRequest(failure.Error.ToErrorArray()));
    }

    // POST api/v1/crawler/runtask
    internal static async Task<IResult> RunTask(HttpRequest httpRequest, IProgressDataManager progressDataManager,
        [FromBody] RunTaskRequest request, ICommandHandler<RunTaskCommand, bool> handler,
        CancellationToken cancellationToken = default)
    {
        string? userName = httpRequest.HttpContext.User.Identity?.Name;
        //კლიენტიდან მოსული დაყოვნება დაიმახსოვროს, რომ პროგრესის ინფორმაცია ამ პერიოდზე ხშირად არ გაიგზავნოს
        progressDataManager.SetSendDelay(TimeSpan.FromSeconds(request.ProgressDelaySeconds));
        await progressDataManager.SetProgressData(userName, ReCounterConstants.ProcName, $"{nameof(RunTask)} started",
            true, cancellationToken);

        var command = new RunTaskCommand(request.TaskName, userName, request.NewPartsCreateLimit, request.CrawlMode);
        Result<bool> result = await handler.Handle(command, cancellationToken);

        return result.Match(Results.Ok, failure => Results.BadRequest(failure.Error.ToErrorArray()));
    }

    // POST api/v1/crawler/testonepage
    internal static async Task<IResult> TestOnePage(HttpRequest httpRequest, IProgressDataManager progressDataManager,
        [FromBody] TestOnePageRequest request, ICommandHandler<TestOnePageCommand, bool> handler,
        CancellationToken cancellationToken = default)
    {
        string? userName = httpRequest.HttpContext.User.Identity?.Name;
        //კლიენტიდან მოსული დაყოვნება დაიმახსოვროს, რომ პროგრესის ინფორმაცია ამ პერიოდზე ხშირად არ გაიგზავნოს
        progressDataManager.SetSendDelay(TimeSpan.FromSeconds(request.ProgressDelaySeconds));
        await progressDataManager.SetProgressData(userName, ReCounterConstants.ProcName,
            $"{nameof(TestOnePage)} started", true, cancellationToken);

        var command = new TestOnePageCommand(request.TaskName, request.Url, userName, request.DeleteContentForReanalyze,
            request.NewPartsCreateLimit, request.CrawlMode);
        Result<bool> result = await handler.Handle(command, cancellationToken);

        return result.Match(Results.Ok, failure => Results.BadRequest(failure.Error.ToErrorArray()));
    }

    // GET api/v1/crawler/precheck
    internal static Task<IResult> PreCheck(IServiceScopeFactory scopeFactory, [FromQuery] string batchName,
        [FromQuery] string? url)
    {
        // ReSharper disable once using
        using IServiceScope scope = scopeFactory.CreateScope();
        var crawlerRepository = scope.ServiceProvider.GetRequiredService<ICrawlerRepository>();

        var result = new CrawlerPreCheckResult();

        Batch? batch = crawlerRepository.GetBatchByName(batchName);
        if (batch is null)
        {
            return Task.FromResult(Results.Ok(result));
        }

        result.AutoCreateNextPart = batch.AutoCreateNextPart;

        BatchPart? openPart = crawlerRepository.GetOpenedBatchPart(batch.BatchId);
        result.HasOpenPart = openPart is not null;

        if (openPart is not null && !string.IsNullOrWhiteSpace(url))
        {
            result.PageAlreadyAnalyzed = UrlNameHelper.IsPageAlreadyAnalyzed(crawlerRepository, openPart.BpId, url);
        }

        return Task.FromResult(Results.Ok(result));
    }
}
