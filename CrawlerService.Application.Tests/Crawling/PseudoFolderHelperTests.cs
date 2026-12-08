using System.Collections.Generic;
using CrawlerService.Application.Crawling;
using CrawlerServiceRoot.Domain.PseudoFolders;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed class PseudoFolderHelperTests
{
    private const string RootFolder = "/";
    private const string SiteRoot = "https://example.com/";

    [Theory]
    [InlineData("not a url")]
    [InlineData("")]
    [InlineData("/a/b/page.html")]
    [InlineData("file:///C:/a/b/page.html")]
    public void GetContainingFolderPaths_UnparsableUrl_ReturnsNoFolders(string address)
    {
        // Act
        List<string> result = PseudoFolderHelper.GetContainingFolderPaths(address);

        // Assert
        Assert.Empty(result);
    }

    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("https://example.com")]
    [InlineData("https://example.com/index.html")]
    [InlineData("https://example.com/a/")]
    [InlineData("mailto:")]
    [InlineData("news:")]
    public void GetContainingFolderPaths_AddressWithoutSubfolder_ReturnsOnlyRootFolder(string address)
    {
        // Arrange
        string[] expected = [RootFolder];

        // Act
        List<string> result = PseudoFolderHelper.GetContainingFolderPaths(address);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetContainingFolderPaths_NestedPage_ReturnsFoldersFromRootToDeepest()
    {
        // Arrange
        string[] expected = [RootFolder, "/a/", "/a/b/"];

        // Act
        List<string> result = PseudoFolderHelper.GetContainingFolderPaths(SiteRoot + "a/b/c.html");

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetContainingFolderPaths_UrlEndingWithSlash_LiesInParentFolder()
    {
        // Arrange
        string[] expected = [RootFolder, "/a/"];

        // Act
        List<string> result = PseudoFolderHelper.GetContainingFolderPaths(SiteRoot + "a/b/");

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetContainingFolderPaths_QueryAndFragmentWithSlashes_DoNotAddFolders()
    {
        // Arrange
        string[] expected = [RootFolder, "/a/"];

        // Act
        List<string> result = PseudoFolderHelper.GetContainingFolderPaths(SiteRoot + "a/b.html?path=x/y#c/d");

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetContainingFolderPaths_EscapedFolderNames_ReturnsUnescapedFolderPaths()
    {
        // Arrange
        string[] expected = [RootFolder, "/აბ/", "/აბ/my docs/"];

        // Act
        List<string> result =
            PseudoFolderHelper.GetContainingFolderPaths(SiteRoot + "%E1%83%90%E1%83%91/my%20docs/page.html");

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetContainingFolderPaths_GeorgianFolderName_ReturnsUnescapedFolderPath()
    {
        // Arrange
        string[] expected = [RootFolder, "/სიახლეები/"];

        // Act
        List<string> result = PseudoFolderHelper.GetContainingFolderPaths("https://example.ge/სიახლეები/გვერდი.html");

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetContainingFolderPaths_FolderPathLongerThanLimit_TruncatesFolderPath()
    {
        // Arrange
        string longFolderName = new('a', PseudoFolderConstants.FolderPathLength + 100);
        string truncatedFolderPath = RootFolder + new string('a', PseudoFolderConstants.FolderPathLength - 2) + "…";
        string[] expected = [RootFolder, truncatedFolderPath];

        // Act
        List<string> result = PseudoFolderHelper.GetContainingFolderPaths(SiteRoot + longFolderName + "/page.html");

        // Assert
        Assert.Equal(expected, result);
    }
}
