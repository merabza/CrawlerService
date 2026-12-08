using CrawlerService.Application.Crawling.Models;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlModels;

namespace CrawlerService.Application.Tests.Actions;

internal static class CrawlerTestData
{
    public const string Alphabet = "abcdefghijklmnopqrstuvwxyz";
    public const int BatchId = 7;
    public const string BatchName = "TestBatch";
    public const int ExtensionId = 2;
    public const int HostId = 1;
    public const int LoadPagesMaxCount = 25;
    public const int NewPartId = 12;
    public const int OpenedPartId = 11;
    public const int SchemeId = 3;
    public const string StartPoint = "https://example.com/";

    public static CrawlerParameters CreateValidParameters()
    {
        return new CrawlerParameters
        {
            LoadPagesMaxCount = LoadPagesMaxCount,
            Alphabet = Alphabet,
            Punctuations =
            {
                ["Dot"] = new PunctuationModel
                {
                    PctName = "Dot",
                    PctPunctuation = ".",
                    PctRegexPattern = @"\.",
                    PctSortId = 1,
                    PctSentenceFinisher = true
                }
            }
        };
    }

    //Alphabet is not specified, so ParseOnePageParameters cannot be created
    public static CrawlerParameters CreateInvalidParameters()
    {
        return new CrawlerParameters { LoadPagesMaxCount = LoadPagesMaxCount };
    }

    public static ParseOnePageParameters CreateParseOnePageParameters()
    {
        return new ParseOnePageParameters(Alphabet, @"(\.)", @"(\.)", @"({(\.)|(\s)|(\n)})");
    }

    public static Batch CreateBatch(bool autoCreateNextPart = false)
    {
        return new Batch { BatchId = BatchId, BatchName = BatchName, AutoCreateNextPart = autoCreateNextPart };
    }

    public static BatchPart CreateBatchPart(Batch batch, int batchPartId)
    {
        return new BatchPart { BpId = batchPartId, BatchId = batch.BatchId, BatchNavigation = batch };
    }

    public static DoCrawlerTaskModel CreateTask()
    {
        return new DoCrawlerTaskModel { StartPoints = [StartPoint] };
    }

    public static UrlModel CreateUrl(int urlId, string urlName)
    {
        return new UrlModel
        {
            UrlId = urlId,
            UrlName = urlName,
            HostId = HostId,
            ExtensionId = ExtensionId,
            SchemeId = SchemeId,
            IsAllowed = true,
            HostNavigation = new HostModel { HostId = HostId, HostName = "example.com" },
            ExtensionNavigation = new ExtensionModel { ExtId = ExtensionId, ExtName = "NoExtension" },
            SchemeNavigation = new SchemeModel { SchId = SchemeId, SchName = "https" }
        };
    }
}
