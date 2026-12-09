using System;
using System.IO;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.RobotsTxt;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlModels;

namespace CrawlerService.Application.Crawling;

public static class UrlNameHelper
{
    //pre-check-ისთვის: მითითებულ batch part-ში ეს გვერდი უკვე გაანალიზებულია თუ არა.
    public static bool IsPageAlreadyAnalyzed(ICrawlerRepository crawlerRepository, int batchPartId, string pageAddress)
    {
        int? urlId = GetUrlId(crawlerRepository, pageAddress);
        if (urlId is null)
        {
            return false;
        }

        return crawlerRepository.GetContentAnalysis(batchPartId, urlId.Value) is not null;
    }

    private static int? GetUrlId(ICrawlerRepository crawlerRepository, string urName)
    {
        Uri? myUri = UriFactory.GetUri(urName);
        if (myUri is null)
        {
            return null;
        }

        string? host = myUri.Host.Truncate(HostModelConstants.HostNameLength);
        if (string.IsNullOrWhiteSpace(host))
        {
            //host = "InvalidHostName";
            return null;
        }

        string absolutePath = myUri.AbsolutePath;

        string? extension = Path.GetExtension(absolutePath).Truncate(ExtensionModelsConstants.ExtensionNameLength);
        if (string.IsNullOrWhiteSpace(extension))
        {
            //extension = "NoExtension";
            return null;
        }

        string? scheme = myUri.Scheme.Truncate(SchemeModelsConstants.SchemeNameLength);
        if (string.IsNullOrWhiteSpace(scheme))
        {
            //scheme = "InvalidSchemeName";
            return null;
        }

        int hostModelId = crawlerRepository.GetHostId(host);
        int extensionId = crawlerRepository.GetExtensionId(extension);
        int schemeInt = crawlerRepository.GetSchemeId(scheme);

        Uri? checkedUrlResult = ToCheckedUrlName(urName);
        if (checkedUrlResult is null)
        {
            //Invalid Uri
            return null;
        }

        int urlHashCode = checkedUrlResult.AbsoluteUri.GetDeterministicHashCode();

        //UrlModel? url = _procData.GetUrlByHashCode(urlHashCode);

        if (hostModelId == 0 || extensionId == 0 || schemeInt == 0)
        {
            return null;
        }

        UrlModel? url = crawlerRepository.GetUrl(hostModelId, extensionId, schemeInt, urlHashCode,
            checkedUrlResult.AbsoluteUri);

        return url?.UrlId;
    }

    //URL-ის სტრიქონიდან აგებს იმავე "checked" სახელს, რასაც GetUrlData იყენებს —
    //რომ pre-check-ისა და გაშვების დროს URL-ის რეზოლუცია ემთხვეოდეს.
    internal static Uri? ToCheckedUrlName(string rawUrl)
    {
        //ბაზაში AbsoluteUri ინახება. ის უკვე ნორმალიზებულია: ASCII-ს გარეთა სიმბოლოები კოდირდება, კოდები
        //დიდი ასოებით იწერება (ა, %e1%83%90 და %E1%83%90 სამივე %E1%83%90 ხდება), ზედმეტად კოდირებული ASCII
        //ასოები კი იხსნება. სრული დეკოდირება აქ არ ვარგა: "+", %2F, %3F, %26, %2B და არა-UTF-8 კოდები
        //დეკოდირებით მნიშვნელობას იცვლის და ბმული სხვა მისამართად იქცევა
        Uri? uri = UriFactory.GetUri(rawUrl);

        //ქართული ასო კოდირებით 9 სიმბოლოა (%E1%83%XX), ამიტომ სვეტზე გრძელი ბმული გამოტოვდეს:
        //მისი შენახვის მცდელობა SaveChanges-ს ჩაშლიდა და ქრაულინგს გააჩერებდა
        return uri is null || uri.AbsoluteUri.Length > UrlModelConstants.UrlNameLength ? null : uri;
    }
}
