using CrawlerService.Application.Crawling;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed class UrlPatternFilterTests
{
    [Theory]
    [InlineData("https://site.ge/login")]
    [InlineData("https://site.ge/user/Login/")]
    [InlineData("https://site.ge/shop/cart")]
    [InlineData("https://site.ge/checkout?step=2")]
    [InlineData("https://site.ge/search/%E1%83%90")]
    [InlineData("https://site.ge/news/1/print")]
    [InlineData("https://site.ge/wp-login.php")]
    [InlineData("https://site.ge/wp-admin/edit.php")]
    [InlineData("https://site.ge/?s=%E1%83%90")]
    [InlineData("https://site.ge/news?sort=date")]
    [InlineData("https://site.ge/news?page=2&orderby=title")]
    [InlineData("https://site.ge/post/1?replytocom=55")]
    [InlineData("https://site.ge/products?filter")]
    [InlineData("https://site.ge/en/news/1")]
    [InlineData("https://site.ge/RU/")]
    [InlineData("https://site.ge/en-us/about")]
    [InlineData("https://site.ge/news/1?lang=en")]
    [InlineData("https://site.ge/news/1?hl=RU")]
    public void IsBlocked_UselessOrForeignLanguagePage_ReturnsTrue(string pageAddress)
    {
        Assert.True(UrlPatternFilter.IsBlocked(pageAddress));
    }

    [Theory]
    [InlineData("https://site.ge/")]
    [InlineData("https://site.ge/news/2024/article.html")]
    [InlineData("https://site.ge/news?page=2")]
    [InlineData("https://site.ge/tag/politics")]
    [InlineData("https://site.ge/?p=123")]
    [InlineData("https://site.ge/news/en/1")]
    [InlineData("https://site.ge/english-lessons")]
    [InlineData("https://site.ge/searching-for-truth")]
    [InlineData("https://site.ge/news/1?lang=ka")]
    [InlineData("https://site.ge/news/1?lang=GE")]
    [InlineData("https://site.ge/news/1?lang=")]
    [InlineData("https://site.ge/ka/news/1")]
    [InlineData("not an address")]
    public void IsBlocked_OrdinaryPage_ReturnsFalse(string pageAddress)
    {
        Assert.False(UrlPatternFilter.IsBlocked(pageAddress));
    }
}
