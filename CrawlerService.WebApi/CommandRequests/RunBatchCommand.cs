using CrawlerServiceShared.Contracts;
using SystemTools.Application.Abstractions.Messaging;

namespace CrawlerService.WebApi.CommandRequests;

public sealed class RunBatchCommand : ICommand<bool>
{
    // ReSharper disable once ConvertToPrimaryConstructor
    public RunBatchCommand(string? batchName, string? userName, int newPartsCreateLimit, ECrawlMode crawlMode)
    {
        BatchName = batchName;
        UserName = userName;
        NewPartsCreateLimit = newPartsCreateLimit;
        CrawlMode = crawlMode;
    }

    public string? BatchName { get; }
    public string? UserName { get; }
    public int NewPartsCreateLimit { get; }
    public ECrawlMode CrawlMode { get; }
}
