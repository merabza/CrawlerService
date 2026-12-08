using System.Linq;
using CrawlerService.Application.Crawling;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    [Fact]
    public void InitBachPart_BatchHosts_SavesRootAndRobotsTxtUrlOfEveryHost()
    {
        _ctx.Repository.HostStartUrlNames.Add(Site);
        _ctx.Repository.HostStartUrlNames.Add("https://second.ge");
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.InitBachPart([], _ctx.Batch);

        string[] expectedUrlNames =
        [
            "https://example.ge/", "https://example.ge/robots.txt", "https://second.ge/",
            "https://second.ge/robots.txt"
        ];
        Assert.Equal(expectedUrlNames, _ctx.Repository.AddedUrls.Select(u => u.UrlName));
    }

    [Fact]
    public void InitBachPart_StartPoints_SavesOnlyValidStartPoints()
    {
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.InitBachPart([PageUrl, "not an address"], _ctx.Batch);

        Assert.Equal(PageUrl, Assert.Single(_ctx.Repository.AddedUrls).UrlName);
    }

    [Fact]
    public void InitBachPart_SavedStartPoint_IsNotAddedAgain()
    {
        SavedPage();
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.InitBachPart([PageUrl], _ctx.Batch);

        Assert.Empty(_ctx.Repository.AddedUrls);
    }

    [Fact]
    public void InitBachPart_Always_SavesChangesOnce()
    {
        _ctx.Repository.HostStartUrlNames.Add(Site);
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.InitBachPart([PageUrl], _ctx.Batch);

        _ctx.Repository.Mock.Verify(r => r.SaveChangesWithTransaction(), Times.Once);
    }

    [Fact]
    public void InitBachPart_Always_CountsStatisticsOfBatchPart()
    {
        BatchPartRunner runner = _ctx.CreateRunner();

        runner.InitBachPart([], _ctx.Batch);

        _ctx.Repository.Mock.Verify(r => r.GetUrlsCount(BatchPartId), Times.Once);
        _ctx.Repository.Mock.Verify(r => r.GetLoadedUrlsCount(BatchPartId), Times.Once);
        _ctx.Repository.Mock.Verify(r => r.GetTermsCount(), Times.Once);
    }
}
