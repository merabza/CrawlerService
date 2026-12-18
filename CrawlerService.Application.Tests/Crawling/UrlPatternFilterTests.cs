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

    [Theory]
    [InlineData("en")]
    [InlineData("eng")]
    [InlineData("ru")]
    [InlineData("rus")]
    [InlineData("de")]
    [InlineData("fr")]
    [InlineData("es")]
    [InlineData("it")]
    [InlineData("tr")]
    [InlineData("az")]
    [InlineData("hy")]
    [InlineData("am")]
    [InlineData("uk")]
    [InlineData("ua")]
    [InlineData("pl")]
    [InlineData("zh")]
    [InlineData("ar")]
    [InlineData("fa")]
    [InlineData("he")]
    [InlineData("ja")]
    [InlineData("ko")]
    [InlineData("nl")]
    [InlineData("pt")]
    [InlineData("el")]
    [InlineData("ro")]
    [InlineData("bg")]
    [InlineData("cs")]
    [InlineData("sv")]
    [InlineData("lt")]
    [InlineData("lv")]
    [InlineData("et")]
    [InlineData("kk")]
    [InlineData("uz")]
    [InlineData("be")]
    [InlineData("en-us")]
    [InlineData("en-gb")]
    [InlineData("ru-ru")]
    public void IsBlocked_ForeignLanguageFirstSegment_ReturnsTrue(string languageCode)
    {
        Assert.True(UrlPatternFilter.IsBlocked($"https://site.ge/{languageCode}/news/1"));
    }

    [Theory]
    [InlineData("lang")]
    [InlineData("language")]
    [InlineData("hl")]
    [InlineData("locale")]
    public void IsBlocked_ForeignLanguageParameter_ReturnsTrue(string key)
    {
        Assert.True(UrlPatternFilter.IsBlocked($"https://site.ge/news/1?{key}=en"));
    }

    [Theory]
    [InlineData("ka")]
    [InlineData("ge")]
    [InlineData("geo")]
    [InlineData("kat")]
    [InlineData("ka-ge")]
    [InlineData("KA_GE")]
    public void IsBlocked_GeorgianLanguageParameter_ReturnsFalse(string languageCode)
    {
        Assert.False(UrlPatternFilter.IsBlocked($"https://site.ge/news/1?lang={languageCode}"));
    }

    [Theory]
    [InlineData("https://site.ge/news/1?lang")]
    [InlineData("https://site.ge/news/1?a=1&&lang")]
    [InlineData("https://site.ge/news/1?=en")]
    public void IsBlocked_LanguageParameterWithoutValue_ReturnsFalse(string pageAddress)
    {
        Assert.False(UrlPatternFilter.IsBlocked(pageAddress));
    }

    [Theory]
    [InlineData("login")]
    [InlineData("logout")]
    [InlineData("signin")]
    [InlineData("sign-in")]
    [InlineData("signup")]
    [InlineData("sign-up")]
    [InlineData("register")]
    [InlineData("registration")]
    [InlineData("cart")]
    [InlineData("basket")]
    [InlineData("checkout")]
    [InlineData("account")]
    [InlineData("my-account")]
    [InlineData("search")]
    [InlineData("print")]
    [InlineData("calendar")]
    [InlineData("wp-login.php")]
    [InlineData("wp-admin")]
    public void IsBlocked_BlockedPathSegment_ReturnsTrue(string segment)
    {
        Assert.True(UrlPatternFilter.IsBlocked($"https://site.ge/a/{segment}/b"));
    }

    [Theory]
    [InlineData("s")]
    [InlineData("q")]
    [InlineData("search")]
    [InlineData("sort")]
    [InlineData("order")]
    [InlineData("orderby")]
    [InlineData("filter")]
    [InlineData("print")]
    [InlineData("replytocom")]
    [InlineData("share")]
    [InlineData("add-to-cart")]
    [InlineData("add_to_cart")]
    public void IsBlocked_BlockedQueryKey_ReturnsTrue(string key)
    {
        Assert.True(UrlPatternFilter.IsBlocked($"https://site.ge/a?x=1&{key}=2"));
    }
}
