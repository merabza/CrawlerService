using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Endpoints.V1;
using CrawlerService.WebApi.Tests.WebApi;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using CrawlerServiceShared.Contracts.V1.Routes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Serilog;
using SystemTools.Application.Abstractions.Messaging;
using SystemTools.ReCounterAbstraction;
using SystemTools.ReCounterContracts;
using SystemTools.SharedKernel;
using Xunit;

namespace CrawlerService.WebApi.Tests.Endpoints.V1;

public sealed class CrawlerEndpointsTests
{
    private const string UserName = "crawler-user";
    private const string BatchName = "news-batch";
    private const string TaskName = "news-task";
    private const string PageUrl = "https://example.com/page.html";
    private const int BatchId = 21;
    private const int BatchPartId = 7;
    private const int UrlId = 11;

    private static readonly Error HandlerError = Error.Problem("CrawlFailed", "Crawl failed");

    private readonly Mock<IProgressDataManager> _progressDataManager = new();
    private readonly Mock<ICrawlerRepository> _repository = new();
    private readonly CrawlerRepositoryScopeFactory _scopeFactory;

    public CrawlerEndpointsTests()
    {
        _scopeFactory = new CrawlerRepositoryScopeFactory(_repository.Object);
    }

    // MapCrawlerEndpoints

    [Fact]
    public void MapCrawlerEndpoints_WhenCalled_ReturnsTrue()
    {
        // Arrange
        using ServiceProvider services = CreateEndpointServices();
        var endpoints = new FakeEndpointRouteBuilder(services);

        // Act
        bool result = endpoints.MapCrawlerEndpoints(null);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void MapCrawlerEndpoints_WhenCalled_MapsFourEndpoints()
    {
        // Arrange
        using ServiceProvider services = CreateEndpointServices();
        var endpoints = new FakeEndpointRouteBuilder(services);

        // Act
        endpoints.MapCrawlerEndpoints(null);

        // Assert
        Assert.Equal(4, GetMappedEndpoints(endpoints).Count);
    }

    [Theory]
    [InlineData(CrawlerServiceApiRoutes.CrawlerRoute.RunBatch, "POST", nameof(CrawlerEndpoints.RunBatch))]
    [InlineData(CrawlerServiceApiRoutes.CrawlerRoute.RunTask, "POST", nameof(CrawlerEndpoints.RunTask))]
    [InlineData(CrawlerServiceApiRoutes.CrawlerRoute.TestOnePage, "POST", nameof(CrawlerEndpoints.TestOnePage))]
    [InlineData(CrawlerServiceApiRoutes.CrawlerRoute.PreCheck, "GET", nameof(CrawlerEndpoints.PreCheck))]
    public void MapCrawlerEndpoints_WhenCalled_MapsRouteOfCrawlerGroupToHandler(string route, string httpMethod,
        string handlerName)
    {
        // Arrange
        using ServiceProvider services = CreateEndpointServices();
        var endpoints = new FakeEndpointRouteBuilder(services);
        string routePattern = CrawlerServiceApiRoutes.ApiBase + CrawlerServiceApiRoutes.CrawlerRoute.CrawlerBase + route;

        // Act
        endpoints.MapCrawlerEndpoints(null);

        // Assert
        RouteEndpoint endpoint = Assert.Single(GetMappedEndpoints(endpoints), e => e.RoutePattern.RawText == routePattern);
        Assert.Equal([httpMethod], endpoint.Metadata.GetRequiredMetadata<IHttpMethodMetadata>().HttpMethods);
        Assert.Equal(handlerName, endpoint.Metadata.GetRequiredMetadata<MethodInfo>().Name);
    }

    [Fact]
    public void MapCrawlerEndpoints_WhenCalled_RequiresAuthorizationForAllEndpoints()
    {
        // Arrange
        using ServiceProvider services = CreateEndpointServices();
        var endpoints = new FakeEndpointRouteBuilder(services);

        // Act
        endpoints.MapCrawlerEndpoints(null);

        // Assert
        Assert.All(GetMappedEndpoints(endpoints), e => Assert.NotNull(e.Metadata.GetMetadata<IAuthorizeData>()));
    }

    [Fact]
    public void MapCrawlerEndpoints_WhenDebugLoggerIsGiven_LogsStart()
    {
        // Arrange
        using ServiceProvider services = CreateEndpointServices();
        var endpoints = new FakeEndpointRouteBuilder(services);
        var debugLogger = new Mock<ILogger>();

        // Act
        endpoints.MapCrawlerEndpoints(debugLogger.Object);

        // Assert
        debugLogger.Verify(l => l.Information("{MethodName} Started", nameof(CrawlerEndpoints.MapCrawlerEndpoints)),
            Times.Once);
    }

    [Fact]
    public void MapCrawlerEndpoints_WhenDebugLoggerIsGiven_LogsFinish()
    {
        // Arrange
        using ServiceProvider services = CreateEndpointServices();
        var endpoints = new FakeEndpointRouteBuilder(services);
        var debugLogger = new Mock<ILogger>();

        // Act
        endpoints.MapCrawlerEndpoints(debugLogger.Object);

        // Assert
        debugLogger.Verify(l => l.Information("{MethodName} Finished", nameof(CrawlerEndpoints.MapCrawlerEndpoints)),
            Times.Once);
    }

    // RunBatch

    [Fact]
    public async Task RunBatch_WhenHandlerSucceeds_ReturnsOkWithTrue()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler = CreateHandler<RunBatchCommand>(Result.Success(true));

        // Act
        IResult result = await CrawlerEndpoints.RunBatch(CreateHttpRequest(UserName), _progressDataManager.Object,
            BatchName, handler.Object, 2, 3, ECrawlMode.CountWords, CancellationToken.None);

        // Assert
        Assert.True(Assert.IsType<Ok<bool>>(result).Value);
    }

    [Fact]
    public async Task RunBatch_WhenHandlerFails_ReturnsBadRequestWithErrorArray()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler =
            CreateHandler<RunBatchCommand>(Result.Failure<bool>(HandlerError));

        // Act
        IResult result = await CrawlerEndpoints.RunBatch(CreateHttpRequest(UserName), _progressDataManager.Object,
            BatchName, handler.Object, 2, 3, ECrawlMode.CountWords, CancellationToken.None);

        // Assert
        Assert.Equal([HandlerError], GetBadRequestErrors(result));
    }

    [Fact]
    public async Task RunBatch_WhenCalled_PassesQueryValuesAndUserNameToCommand()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler = CreateHandler<RunBatchCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunBatch(CreateHttpRequest(UserName), _progressDataManager.Object, BatchName,
            handler.Object, 2, 3, ECrawlMode.CountWords, CancellationToken.None);

        // Assert
        RunBatchCommand command = GetHandledCommand(handler);
        Assert.Equal(BatchName, command.BatchName);
        Assert.Equal(UserName, command.UserName);
        Assert.Equal(2, command.NewPartsCreateLimit);
        Assert.Equal(ECrawlMode.CountWords, command.CrawlMode);
    }

    [Fact]
    public async Task RunBatch_WhenOptionalQueryValuesAreOmitted_CollectsTextsWithoutCreatingNewParts()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler = CreateHandler<RunBatchCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunBatch(CreateHttpRequest(UserName), _progressDataManager.Object, BatchName,
            handler.Object);

        // Assert
        RunBatchCommand command = GetHandledCommand(handler);
        Assert.Equal(0, command.NewPartsCreateLimit);
        Assert.Equal(ECrawlMode.CollectTexts, command.CrawlMode);
    }

    [Fact]
    public async Task RunBatch_WhenOptionalQueryValuesAreOmitted_SetsOneSecondProgressSendDelay()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler = CreateHandler<RunBatchCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunBatch(CreateHttpRequest(UserName), _progressDataManager.Object, BatchName,
            handler.Object);

        // Assert
        _progressDataManager.Verify(m => m.SetSendDelay(TimeSpan.FromSeconds(1)), Times.Once);
    }

    [Fact]
    public async Task RunBatch_WhenUserIsAnonymous_PassesNullUserNameToCommand()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler = CreateHandler<RunBatchCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunBatch(CreateAnonymousHttpRequest(), _progressDataManager.Object, BatchName,
            handler.Object, 2, 3, ECrawlMode.CountWords, CancellationToken.None);

        // Assert
        Assert.Null(GetHandledCommand(handler).UserName);
    }

    [Fact]
    public async Task RunBatch_WhenCalled_SetsProgressSendDelayFromQuery()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler = CreateHandler<RunBatchCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunBatch(CreateHttpRequest(UserName), _progressDataManager.Object, BatchName,
            handler.Object, 2, 3, ECrawlMode.CountWords, CancellationToken.None);

        // Assert
        _progressDataManager.Verify(m => m.SetSendDelay(TimeSpan.FromSeconds(3)), Times.Once);
    }

    [Fact]
    public async Task RunBatch_WhenCalled_ReportsStartToUserInstantly()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler = CreateHandler<RunBatchCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunBatch(CreateHttpRequest(UserName), _progressDataManager.Object, BatchName,
            handler.Object, 2, 3, ECrawlMode.CountWords, CancellationToken.None);

        // Assert
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ProcName, "RunBatch started", true,
                CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task RunBatch_WhenCalled_PassesCancellationTokenToHandler()
    {
        // Arrange
        Mock<ICommandHandler<RunBatchCommand, bool>> handler = CreateHandler<RunBatchCommand>(Result.Success(true));
        using var cancellationTokenSource = new CancellationTokenSource();

        // Act
        await CrawlerEndpoints.RunBatch(CreateHttpRequest(UserName), _progressDataManager.Object, BatchName,
            handler.Object, 2, 3, ECrawlMode.CountWords, cancellationTokenSource.Token);

        // Assert
        handler.Verify(h => h.Handle(It.IsAny<RunBatchCommand>(), cancellationTokenSource.Token), Times.Once);
    }

    // RunTask

    [Fact]
    public async Task RunTask_WhenHandlerSucceeds_ReturnsOkWithTrue()
    {
        // Arrange
        Mock<ICommandHandler<RunTaskCommand, bool>> handler = CreateHandler<RunTaskCommand>(Result.Success(true));

        // Act
        IResult result = await CrawlerEndpoints.RunTask(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateRunTaskRequest(), handler.Object, CancellationToken.None);

        // Assert
        Assert.True(Assert.IsType<Ok<bool>>(result).Value);
    }

    [Fact]
    public async Task RunTask_WhenHandlerFails_ReturnsBadRequestWithErrorArray()
    {
        // Arrange
        Mock<ICommandHandler<RunTaskCommand, bool>> handler =
            CreateHandler<RunTaskCommand>(Result.Failure<bool>(HandlerError));

        // Act
        IResult result = await CrawlerEndpoints.RunTask(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateRunTaskRequest(), handler.Object, CancellationToken.None);

        // Assert
        Assert.Equal([HandlerError], GetBadRequestErrors(result));
    }

    [Fact]
    public async Task RunTask_WhenCalled_PassesRequestValuesAndUserNameToCommand()
    {
        // Arrange
        Mock<ICommandHandler<RunTaskCommand, bool>> handler = CreateHandler<RunTaskCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunTask(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateRunTaskRequest(), handler.Object, CancellationToken.None);

        // Assert
        RunTaskCommand command = GetHandledCommand(handler);
        Assert.Equal(TaskName, command.TaskName);
        Assert.Equal(UserName, command.UserName);
        Assert.Equal(4, command.NewPartsCreateLimit);
        Assert.Equal(ECrawlMode.CountWords, command.CrawlMode);
    }

    [Fact]
    public async Task RunTask_WhenUserIsAnonymous_PassesNullUserNameToCommand()
    {
        // Arrange
        Mock<ICommandHandler<RunTaskCommand, bool>> handler = CreateHandler<RunTaskCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunTask(CreateAnonymousHttpRequest(), _progressDataManager.Object,
            CreateRunTaskRequest(), handler.Object, CancellationToken.None);

        // Assert
        Assert.Null(GetHandledCommand(handler).UserName);
    }

    [Fact]
    public async Task RunTask_WhenCalled_SetsProgressSendDelayFromRequest()
    {
        // Arrange
        Mock<ICommandHandler<RunTaskCommand, bool>> handler = CreateHandler<RunTaskCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunTask(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateRunTaskRequest(), handler.Object, CancellationToken.None);

        // Assert
        _progressDataManager.Verify(m => m.SetSendDelay(TimeSpan.FromSeconds(5)), Times.Once);
    }

    [Fact]
    public async Task RunTask_WhenCalled_ReportsStartToUserInstantly()
    {
        // Arrange
        Mock<ICommandHandler<RunTaskCommand, bool>> handler = CreateHandler<RunTaskCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.RunTask(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateRunTaskRequest(), handler.Object, CancellationToken.None);

        // Assert
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ProcName, "RunTask started", true,
                CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task RunTask_WhenCalled_PassesCancellationTokenToHandler()
    {
        // Arrange
        Mock<ICommandHandler<RunTaskCommand, bool>> handler = CreateHandler<RunTaskCommand>(Result.Success(true));
        using var cancellationTokenSource = new CancellationTokenSource();

        // Act
        await CrawlerEndpoints.RunTask(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateRunTaskRequest(), handler.Object, cancellationTokenSource.Token);

        // Assert
        handler.Verify(h => h.Handle(It.IsAny<RunTaskCommand>(), cancellationTokenSource.Token), Times.Once);
    }

    // TestOnePage

    [Fact]
    public async Task TestOnePage_WhenHandlerSucceeds_ReturnsOkWithTrue()
    {
        // Arrange
        Mock<ICommandHandler<TestOnePageCommand, bool>> handler =
            CreateHandler<TestOnePageCommand>(Result.Success(true));

        // Act
        IResult result = await CrawlerEndpoints.TestOnePage(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateTestOnePageRequest(), handler.Object, CancellationToken.None);

        // Assert
        Assert.True(Assert.IsType<Ok<bool>>(result).Value);
    }

    [Fact]
    public async Task TestOnePage_WhenHandlerFails_ReturnsBadRequestWithErrorArray()
    {
        // Arrange
        Mock<ICommandHandler<TestOnePageCommand, bool>> handler =
            CreateHandler<TestOnePageCommand>(Result.Failure<bool>(HandlerError));

        // Act
        IResult result = await CrawlerEndpoints.TestOnePage(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateTestOnePageRequest(), handler.Object, CancellationToken.None);

        // Assert
        Assert.Equal([HandlerError], GetBadRequestErrors(result));
    }

    [Fact]
    public async Task TestOnePage_WhenCalled_PassesRequestValuesAndUserNameToCommand()
    {
        // Arrange
        Mock<ICommandHandler<TestOnePageCommand, bool>> handler =
            CreateHandler<TestOnePageCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.TestOnePage(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateTestOnePageRequest(), handler.Object, CancellationToken.None);

        // Assert
        TestOnePageCommand command = GetHandledCommand(handler);
        Assert.Equal(TaskName, command.TaskName);
        Assert.Equal(PageUrl, command.Url);
        Assert.Equal(UserName, command.UserName);
        Assert.True(command.DeleteContentForReanalyze);
        Assert.Equal(6, command.NewPartsCreateLimit);
        Assert.Equal(ECrawlMode.CountWords, command.CrawlMode);
    }

    [Fact]
    public async Task TestOnePage_WhenUserIsAnonymous_PassesNullUserNameToCommand()
    {
        // Arrange
        Mock<ICommandHandler<TestOnePageCommand, bool>> handler =
            CreateHandler<TestOnePageCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.TestOnePage(CreateAnonymousHttpRequest(), _progressDataManager.Object,
            CreateTestOnePageRequest(), handler.Object, CancellationToken.None);

        // Assert
        Assert.Null(GetHandledCommand(handler).UserName);
    }

    [Fact]
    public async Task TestOnePage_WhenCalled_SetsProgressSendDelayFromRequest()
    {
        // Arrange
        Mock<ICommandHandler<TestOnePageCommand, bool>> handler =
            CreateHandler<TestOnePageCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.TestOnePage(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateTestOnePageRequest(), handler.Object, CancellationToken.None);

        // Assert
        _progressDataManager.Verify(m => m.SetSendDelay(TimeSpan.FromSeconds(8)), Times.Once);
    }

    [Fact]
    public async Task TestOnePage_WhenCalled_ReportsStartToUserInstantly()
    {
        // Arrange
        Mock<ICommandHandler<TestOnePageCommand, bool>> handler =
            CreateHandler<TestOnePageCommand>(Result.Success(true));

        // Act
        await CrawlerEndpoints.TestOnePage(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateTestOnePageRequest(), handler.Object, CancellationToken.None);

        // Assert
        _progressDataManager.Verify(
            m => m.SetProgressData(UserName, ReCounterConstants.ProcName, "TestOnePage started", true,
                CancellationToken.None), Times.Once);
    }

    [Fact]
    public async Task TestOnePage_WhenCalled_PassesCancellationTokenToHandler()
    {
        // Arrange
        Mock<ICommandHandler<TestOnePageCommand, bool>> handler =
            CreateHandler<TestOnePageCommand>(Result.Success(true));
        using var cancellationTokenSource = new CancellationTokenSource();

        // Act
        await CrawlerEndpoints.TestOnePage(CreateHttpRequest(UserName), _progressDataManager.Object,
            CreateTestOnePageRequest(), handler.Object, cancellationTokenSource.Token);

        // Assert
        handler.Verify(h => h.Handle(It.IsAny<TestOnePageCommand>(), cancellationTokenSource.Token), Times.Once);
    }

    // PreCheck

    [Fact]
    public async Task PreCheck_WhenBatchNotFound_ReturnsOkWithAllFlagsFalse()
    {
        // Act
        IResult result = await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        CrawlerPreCheckResult preCheckResult = GetPreCheckResult(result);
        Assert.False(preCheckResult.AutoCreateNextPart);
        Assert.False(preCheckResult.HasOpenPart);
        Assert.False(preCheckResult.PageAlreadyAnalyzed);
    }

    [Fact]
    public async Task PreCheck_WhenBatchNotFound_DoesNotLookForOpenedPart()
    {
        // Act
        await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        _repository.Verify(r => r.GetOpenedBatchPart(It.IsAny<int>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreCheck_WhenBatchExists_ReturnsAutoCreateNextPartOfBatch(bool autoCreateNextPart)
    {
        // Arrange
        SetupBatch(autoCreateNextPart);

        // Act
        IResult result = await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        Assert.Equal(autoCreateNextPart, GetPreCheckResult(result).AutoCreateNextPart);
    }

    [Fact]
    public async Task PreCheck_WhenBatchHasOpenedPart_ReturnsHasOpenPartTrue()
    {
        // Arrange
        SetupOpenedPart(SetupBatch(false));

        // Act
        IResult result = await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        Assert.True(GetPreCheckResult(result).HasOpenPart);
    }

    [Fact]
    public async Task PreCheck_WhenBatchHasNoOpenedPart_ReturnsHasOpenPartFalse()
    {
        // Arrange
        SetupBatch(true);

        // Act
        IResult result = await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        Assert.False(GetPreCheckResult(result).HasOpenPart);
    }

    [Fact]
    public async Task PreCheck_WhenBatchHasNoOpenedPart_DoesNotCheckPage()
    {
        // Arrange
        SetupBatch(true);
        SetupAnalyzedPage();

        // Act
        IResult result = await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        Assert.False(GetPreCheckResult(result).PageAlreadyAnalyzed);
        _repository.Verify(r => r.GetHostId(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task PreCheck_WhenPageIsAnalyzedInOpenedPart_ReturnsPageAlreadyAnalyzedTrue()
    {
        // Arrange
        SetupOpenedPart(SetupBatch(false));
        SetupAnalyzedPage();

        // Act
        IResult result = await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        Assert.True(GetPreCheckResult(result).PageAlreadyAnalyzed);
    }

    [Fact]
    public async Task PreCheck_WhenPageIsNotAnalyzedInOpenedPart_ReturnsPageAlreadyAnalyzedFalse()
    {
        // Arrange
        SetupOpenedPart(SetupBatch(false));
        SetupAnalyzedPage();
        _repository.Setup(r => r.GetContentAnalysis(BatchPartId, UrlId)).Returns((ContentAnalysis?)null);

        // Act
        IResult result = await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        Assert.False(GetPreCheckResult(result).PageAlreadyAnalyzed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task PreCheck_WhenUrlIsNullOrWhiteSpace_DoesNotCheckPage(string? pageAddress)
    {
        // Arrange
        SetupOpenedPart(SetupBatch(false));
        SetupAnalyzedPage();

        // Act
        IResult result = await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, pageAddress);

        // Assert
        Assert.False(GetPreCheckResult(result).PageAlreadyAnalyzed);
        _repository.Verify(r => r.GetHostId(It.IsAny<string>()), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PreCheck_WhenCalled_DisposesRepositoryScope(bool batchExists)
    {
        // Arrange
        if (batchExists)
        {
            SetupBatch(true);
        }

        // Act
        await CrawlerEndpoints.PreCheck(_scopeFactory.Factory.Object, BatchName, PageUrl);

        // Assert
        _scopeFactory.Scope.Verify(s => s.Dispose(), Times.Once);
    }

    private static ServiceProvider CreateEndpointServices()
    {
        //The endpoint handlers' service parameters must be known services, so that the request delegates can be built
        var services = new ServiceCollection();
        services.AddSingleton(Mock.Of<IProgressDataManager>());
        services.AddSingleton(Mock.Of<ICommandHandler<RunBatchCommand, bool>>());
        services.AddSingleton(Mock.Of<ICommandHandler<RunTaskCommand, bool>>());
        services.AddSingleton(Mock.Of<ICommandHandler<TestOnePageCommand, bool>>());
        return services.BuildServiceProvider();
    }

    private static List<RouteEndpoint> GetMappedEndpoints(FakeEndpointRouteBuilder endpoints)
    {
        return [.. endpoints.DataSources.SelectMany(ds => ds.Endpoints).OfType<RouteEndpoint>()];
    }

    private static HttpRequest CreateHttpRequest(string userName)
    {
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, userName)], "Test");
        return new DefaultHttpContext { User = new ClaimsPrincipal(identity) }.Request;
    }

    private static HttpRequest CreateAnonymousHttpRequest()
    {
        //A principal without identities: User.Identity is null
        return new DefaultHttpContext { User = new ClaimsPrincipal() }.Request;
    }

    private static Mock<ICommandHandler<TCommand, bool>> CreateHandler<TCommand>(Result<bool> result)
        where TCommand : ICommand<bool>
    {
        var handler = new Mock<ICommandHandler<TCommand, bool>>();
        handler.Setup(h => h.Handle(It.IsAny<TCommand>(), It.IsAny<CancellationToken>())).ReturnsAsync(result);
        return handler;
    }

    private static TCommand GetHandledCommand<TCommand>(Mock<ICommandHandler<TCommand, bool>> handler)
        where TCommand : ICommand<bool>
    {
        return Assert.IsType<TCommand>(Assert.Single(handler.Invocations).Arguments[0]);
    }

    private static RunTaskRequest CreateRunTaskRequest()
    {
        return new RunTaskRequest
        {
            TaskName = TaskName, NewPartsCreateLimit = 4, CrawlMode = ECrawlMode.CountWords, ProgressDelaySeconds = 5
        };
    }

    private static TestOnePageRequest CreateTestOnePageRequest()
    {
        return new TestOnePageRequest
        {
            TaskName = TaskName,
            Url = PageUrl,
            DeleteContentForReanalyze = true,
            NewPartsCreateLimit = 6,
            CrawlMode = ECrawlMode.CountWords,
            ProgressDelaySeconds = 8
        };
    }

    private static Error[] GetBadRequestErrors(IResult result)
    {
        Error[]? errors = Assert.IsType<BadRequest<Error[]>>(result).Value;
        Assert.NotNull(errors);
        return errors;
    }

    private static CrawlerPreCheckResult GetPreCheckResult(IResult result)
    {
        CrawlerPreCheckResult? preCheckResult = Assert.IsType<Ok<CrawlerPreCheckResult>>(result).Value;
        Assert.NotNull(preCheckResult);
        return preCheckResult;
    }

    private Batch SetupBatch(bool autoCreateNextPart)
    {
        var batch = new Batch { BatchId = BatchId, BatchName = BatchName, AutoCreateNextPart = autoCreateNextPart };
        _repository.Setup(r => r.GetBatchByName(BatchName)).Returns(batch);
        return batch;
    }

    private void SetupOpenedPart(Batch batch)
    {
        _repository.Setup(r => r.GetOpenedBatchPart(batch.BatchId))
            .Returns(new BatchPart { BpId = BatchPartId, BatchId = batch.BatchId });
    }

    //The page is registered (host, extension, scheme and url are known) and analyzed in the opened part
    private void SetupAnalyzedPage()
    {
        _repository.Setup(r => r.GetHostId("example.com")).Returns(1);
        _repository.Setup(r => r.GetExtensionId(".html")).Returns(2);
        _repository.Setup(r => r.GetSchemeId("https")).Returns(3);
        _repository.Setup(r => r.GetUrl(1, 2, 3, It.IsAny<int>(), PageUrl))
            .Returns(new UrlModel { UrlId = UrlId, UrlName = PageUrl });
        _repository.Setup(r => r.GetContentAnalysis(BatchPartId, UrlId))
            .Returns(new ContentAnalysis { CaId = 31, BatchPartId = BatchPartId, UrlId = UrlId });
    }

    //Minimal route builder: collects the data sources the mapped endpoints are registered in
    internal sealed class FakeEndpointRouteBuilder : IEndpointRouteBuilder
    {
        public FakeEndpointRouteBuilder(IServiceProvider serviceProvider)
        {
            ServiceProvider = serviceProvider;
        }

        public IServiceProvider ServiceProvider { get; }
        public ICollection<EndpointDataSource> DataSources { get; } = [];

        public IApplicationBuilder CreateApplicationBuilder()
        {
            throw new NotSupportedException();
        }
    }
}
