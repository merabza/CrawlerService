using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Crawling.Models;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.HostsByBatches;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;

namespace CrawlerService.Application.Tests.Runner;

//Everything a BatchPartRunner needs: a batch part whose batch contains the hosts example.ge and second.ge (https),
//an in-memory repository with saved schemes, hosts and extensions, fake http responses, a logger with every level
//enabled and the realistic crawler parameters of appsettings.json
internal sealed class RunnerTestContext : IDisposable
{
    public const int BatchId = 2;
    public const int BatchPartId = 3;
    public const int LoadPagesMaxCount = 50;

    public const int HttpsSchemeId = 1;
    public const int HttpSchemeId = 2;

    public const string ExampleHost = "example.ge";
    public const string SecondHost = "second.ge";
    public const string OtherHost = "other.ge";
    public const int ExampleHostId = 1;
    public const int SecondHostId = 2;
    public const int OtherHostId = 3;

    public const string NoExtension = "NoExtension";
    public const string GeorgianAlphabet = "აბგდევზთიკლმნოპჟრსტუფქღყშჩცძწჭხჯჰ";

    private readonly HttpClient _httpClient;
    private int _lastExtensionId;

    public RunnerTestContext()
    {
        Http = new FakeHttpMessageHandler(uri => Repository.Events.Add(CrawlerRepositoryFake.FetchEvent(uri)));
        _httpClient = new HttpClient(Http, false);
        HttpClientFactory.Setup(f => f.CreateClient(BatchPartRunner.CrawlerClient)).Returns(_httpClient);
        Logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);

        Repository.Schemes.Add("https", new SchemeModel { SchId = HttpsSchemeId, SchName = "https" });
        Repository.Schemes.Add("http", new SchemeModel { SchId = HttpSchemeId, SchName = "http" });
        Repository.Hosts.Add(ExampleHost, new HostModel { HostId = ExampleHostId, HostName = ExampleHost });
        Repository.Hosts.Add(SecondHost, new HostModel { HostId = SecondHostId, HostName = SecondHost });
        Repository.Hosts.Add(OtherHost, new HostModel { HostId = OtherHostId, HostName = OtherHost });
        string[] savedExtensionNames = [NoExtension, ".html", ".txt", ".xml", ".gz"];
        foreach (string extensionName in savedExtensionNames)
        {
            AddExtension(extensionName);
        }

        Batch = new Batch
        {
            BatchId = BatchId,
            BatchName = "Test batch",
            HostsByBatches =
            {
                new HostByBatch { BatchId = BatchId, SchemeId = HttpsSchemeId, HostId = ExampleHostId },
                new HostByBatch { BatchId = BatchId, SchemeId = HttpsSchemeId, HostId = SecondHostId }
            }
        };
        BatchPart = new BatchPart { BpId = BatchPartId, BatchId = BatchId, BatchNavigation = Batch };

        Parameters = new CrawlerParameters
        {
            LoadPagesMaxCount = LoadPagesMaxCount,
            Alphabet = GeorgianAlphabet,
            Punctuations = new Dictionary<string, PunctuationModel>
            {
                ["Ellipsis"] = new()
                {
                    PctPunctuation = "...", PctRegexPattern = @"\.\.\.", PctSortId = 0, PctSentenceFinisher = true
                },
                ["Hyphen"] = new() { PctPunctuation = "-", PctRegexPattern = @"\-", PctSortId = 2, PctCanBePartOfWord = true },
                ["Exclamation mark"] = new() { PctPunctuation = "!", PctSortId = 5, PctSentenceFinisher = true },
                ["Comma"] = new() { PctPunctuation = ",", PctSortId = 6 },
                ["Dot"] = new()
                {
                    PctPunctuation = ".", PctRegexPattern = @"\.", PctSortId = 7, PctSentenceFinisher = true
                },
                ["Question mark"] = new()
                {
                    PctPunctuation = "?", PctRegexPattern = @"\?", PctSortId = 10, PctSentenceFinisher = true
                }
            }
        };
        ParseParameters = ParseOnePageParameters.Create(Parameters)!;
    }

    public CrawlerRepositoryFake Repository { get; } = new();
    public FakeHttpMessageHandler Http { get; }
    public Mock<IHttpClientFactory> HttpClientFactory { get; } = new();
    public Mock<ILogger> Logger { get; } = new();
    public Mock<ICrawlProgressReporter> Progress { get; } = new();
    public Batch Batch { get; }
    public BatchPart BatchPart { get; }
    public CrawlerParameters Parameters { get; }
    public ParseOnePageParameters ParseParameters { get; set; }

    public void Dispose()
    {
        _httpClient.Dispose();
        Http.Dispose();
    }

    public BatchPartRunner CreateRunner(ECrawlMode crawlMode = ECrawlMode.CollectTexts)
    {
        return new BatchPartRunner(Logger.Object, HttpClientFactory.Object, Repository.Object, Parameters,
            ParseParameters, BatchPart, crawlMode);
    }

    public BatchPartRunner CreateRunnerWithProgress(ECrawlMode crawlMode = ECrawlMode.CollectTexts)
    {
        return new BatchPartRunner(Logger.Object, HttpClientFactory.Object, Repository.Object, Parameters,
            ParseParameters, BatchPart, crawlMode, Progress.Object);
    }

    //url saved in the database (its host and scheme must be saved too, a new extension is saved with it)
    public UrlModel AddSavedUrl(string urlName, int urlId, bool isSiteMap = false)
    {
        var uri = new Uri(urlName);
        HostModel host = Repository.Hosts[uri.Host];
        SchemeModel scheme = Repository.Schemes[uri.Scheme];
        string extensionName = Path.GetExtension(uri.AbsolutePath);
        if (extensionName.Length == 0)
        {
            extensionName = NoExtension;
        }

        if (!Repository.Extensions.TryGetValue(extensionName, out ExtensionModel? extension))
        {
            extension = AddExtension(extensionName);
        }

        var url = new UrlModel
        {
            UrlId = urlId,
            UrlName = urlName,
            UrlHashCode = urlName.GetDeterministicHashCode(),
            HostId = host.HostId,
            ExtensionId = extension.ExtId,
            SchemeId = scheme.SchId,
            IsSiteMap = isSiteMap,
            IsAllowed = true,
            HostNavigation = host,
            ExtensionNavigation = extension,
            SchemeNavigation = scheme
        };
        Repository.SavedUrls.Add(urlName, url);
        return url;
    }

    private ExtensionModel AddExtension(string extensionName)
    {
        var extension = new ExtensionModel { ExtId = ++_lastExtensionId, ExtName = extensionName };
        Repository.Extensions.Add(extensionName, extension);
        return extension;
    }
}
