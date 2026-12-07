using CrawlerServiceShared.Contracts;
using SystemTools.Application.Abstractions.Messaging;

namespace CrawlerService.WebApi.CommandRequests;

public sealed class RunTaskCommand : ICommand<bool>
{
    // ReSharper disable once ConvertToPrimaryConstructor
    public RunTaskCommand(string? taskName, string? userName, int newPartsCreateLimit, ECrawlMode crawlMode)
    {
        TaskName = taskName;
        UserName = userName;
        NewPartsCreateLimit = newPartsCreateLimit;
        CrawlMode = crawlMode;
    }

    public string? TaskName { get; }
    public string? UserName { get; }
    public int NewPartsCreateLimit { get; }
    public ECrawlMode CrawlMode { get; }
}
