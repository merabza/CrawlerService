using CrawlerService.Application.Crawling;
using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed class UrlGraphDeDuplicatorTests
{
    private const int BatchPartId = 7;
    private const int FromUrlPageId = 5;
    private const string TargetUrlName = "https://example.com/news/article.html";
    private const string OtherUrlName = "https://example.com/about.html";

    private readonly Mock<ICrawlerRepository> _repository = new();
    private readonly UrlGraphDeDuplicator _sut;

    public UrlGraphDeDuplicatorTests()
    {
        _sut = new UrlGraphDeDuplicator(_repository.Object);
    }

    [Fact]
    public void CopyToRepository_NothingAdded_DoesNotCallRepository()
    {
        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void AddUrlGraph_ZeroFromUrlPageId_IsIgnored()
    {
        // Arrange
        _sut.AddUrlGraph(0, CreateUrl(TargetUrlName), BatchPartId);

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(r => r.AddUrlGraph(It.IsAny<UrlGraphNode>()), Times.Never);
    }

    [Fact]
    public void AddUrlGraph_ZeroBatchPartId_IsIgnored()
    {
        // Arrange
        _sut.AddUrlGraph(FromUrlPageId, CreateUrl(TargetUrlName), 0);

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(r => r.AddUrlGraph(It.IsAny<UrlGraphNode>()), Times.Never);
    }

    [Fact]
    public void CopyToRepository_AddedLink_PassesNodeWithLinkDataToRepository()
    {
        // Arrange
        UrlModel url = CreateUrl(TargetUrlName);
        _sut.AddUrlGraph(FromUrlPageId, url, BatchPartId);

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(
            r => r.AddUrlGraph(It.Is<UrlGraphNode>(n =>
                n.FromUrlId == FromUrlPageId && n.BatchPartId == BatchPartId &&
                ReferenceEquals(n.GotUrlNavigation, url))), Times.Once);
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void AddUrlGraph_SameLinkTwice_IsCopiedOnce()
    {
        // Arrange
        UrlModel url = CreateUrl(TargetUrlName);
        _sut.AddUrlGraph(FromUrlPageId, url, BatchPartId);
        _sut.AddUrlGraph(FromUrlPageId, url, BatchPartId);

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(r => r.AddUrlGraph(It.IsAny<UrlGraphNode>()), Times.Once);
    }

    [Fact]
    public void AddUrlGraph_DifferentUrlModelsWithSameName_KeepsFirstUrlModel()
    {
        // Arrange
        UrlModel firstUrl = CreateUrl(TargetUrlName);
        _sut.AddUrlGraph(FromUrlPageId, firstUrl, BatchPartId);
        _sut.AddUrlGraph(FromUrlPageId, CreateUrl(TargetUrlName), BatchPartId);

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(r => r.AddUrlGraph(It.Is<UrlGraphNode>(n => ReferenceEquals(n.GotUrlNavigation, firstUrl))),
            Times.Once);
        _repository.VerifyNoOtherCalls();
    }

    [Fact]
    public void AddUrlGraph_SameTargetFromDifferentPages_KeepsBothNodes()
    {
        // Arrange
        UrlModel url = CreateUrl(TargetUrlName);
        _sut.AddUrlGraph(FromUrlPageId, url, BatchPartId);
        _sut.AddUrlGraph(FromUrlPageId + 1, url, BatchPartId);

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(r => r.AddUrlGraph(It.IsAny<UrlGraphNode>()), Times.Exactly(2));
    }

    [Fact]
    public void AddUrlGraph_SameLinkInDifferentBatchParts_KeepsBothNodes()
    {
        // Arrange
        UrlModel url = CreateUrl(TargetUrlName);
        _sut.AddUrlGraph(FromUrlPageId, url, BatchPartId);
        _sut.AddUrlGraph(FromUrlPageId, url, BatchPartId + 1);

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(r => r.AddUrlGraph(It.IsAny<UrlGraphNode>()), Times.Exactly(2));
    }

    [Fact]
    public void AddUrlGraph_DifferentTargetsFromSamePage_KeepsBothNodes()
    {
        // Arrange
        _sut.AddUrlGraph(FromUrlPageId, CreateUrl(TargetUrlName), BatchPartId);
        _sut.AddUrlGraph(FromUrlPageId, CreateUrl(OtherUrlName), BatchPartId);

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(r => r.AddUrlGraph(It.IsAny<UrlGraphNode>()), Times.Exactly(2));
    }

    [Fact]
    public void CopyToRepository_CalledTwice_SecondCallAddsNothing()
    {
        // Arrange
        _sut.AddUrlGraph(FromUrlPageId, CreateUrl(TargetUrlName), BatchPartId);
        _sut.CopyToRepository();

        // Act
        _sut.CopyToRepository();

        // Assert
        _repository.Verify(r => r.AddUrlGraph(It.IsAny<UrlGraphNode>()), Times.Once);
    }

    private static UrlModel CreateUrl(string urlName)
    {
        return new UrlModel { UrlName = urlName };
    }
}
