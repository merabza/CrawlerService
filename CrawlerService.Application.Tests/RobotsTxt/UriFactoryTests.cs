using CrawlerService.Application.RobotsTxt;
using Xunit;

namespace CrawlerService.Application.Tests.RobotsTxt;

public sealed class UriFactoryTests
{
    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://example.com/news/")]
    [InlineData("HTTPS://EXAMPLE.COM/page.html")]
    public void IsValidStartPoint_HttpOrHttpsAddress_ReturnsTrue(string startPoint)
    {
        // Act
        bool result = UriFactory.IsValidStartPoint(startPoint);

        // Assert
        Assert.True(result);
    }

    [Theory]
    [InlineData("example.com")]
    [InlineData("www.example.com/news/")]
    [InlineData("ftp://example.com/")]
    [InlineData("mailto:info@example.com")]
    [InlineData("file:///C:/sites/index.html")]
    [InlineData("/news/")]
    [InlineData("")]
    [InlineData(null)]
    public void IsValidStartPoint_NotHttpOrHttpsAddress_ReturnsFalse(string? startPoint)
    {
        // Act
        bool result = UriFactory.IsValidStartPoint(startPoint);

        // Assert
        Assert.False(result);
    }
}
