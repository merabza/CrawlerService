using System;
using System.Collections.Generic;

namespace CrawlerService.Application.Crawling;

//ბმულები, რომლებზეც კორპუსისთვის გამოსადეგი ტექსტი არ იქნება: შესვლა, კალათა, ძებნა, დალაგება-ფილტრი,
//ბეჭდვის ვერსია და სხვა ენაზე გადართული გვერდები. ასეთი ბმული ინახება, მაგრამ არ მოიქაჩება
internal static class UrlPatternFilter
{
    private static readonly HashSet<string> BlockedPathSegments =
    [
        with(StringComparer.OrdinalIgnoreCase), "login", "logout", "signin", "sign-in", "signup", "sign-up",
        "register", "registration", "cart", "basket", "checkout", "account", "my-account", "search", "print",
        "calendar", "wp-login.php", "wp-admin"
    ];

    private static readonly HashSet<string> BlockedQueryKeys =
    [
        with(StringComparer.OrdinalIgnoreCase), "s", "q", "search", "sort", "order", "orderby", "filter",
        "print", "replytocom", "share", "add-to-cart", "add_to_cart"
    ];

    //ენის გადამრთველის პარამეტრები (?lang=en)
    private static readonly HashSet<string> LanguageQueryKeys =
        [with(StringComparer.OrdinalIgnoreCase), "lang", "language", "hl", "locale"];

    private static readonly HashSet<string> GeorgianLanguageCodes =
        [with(StringComparer.OrdinalIgnoreCase), "ka", "ge", "geo", "kat", "ka-ge", "ka_ge"];

    //პირველი სეგმენტი, რომელიც გვერდის სხვა ენაზე გადართულ ვერსიას ნიშნავს (/en/, /ru/...)
    private static readonly HashSet<string> ForeignLanguageSegments =
    [
        with(StringComparer.OrdinalIgnoreCase), "en", "eng", "ru", "rus", "de", "fr", "es", "it", "tr", "az",
        "hy", "am", "uk", "ua", "pl", "zh", "ar", "fa", "he", "ja", "ko", "nl", "pt", "el", "ro", "bg", "cs",
        "sv", "lt", "lv", "et", "kk", "uz", "be", "en-us", "en-gb", "ru-ru"
    ];

    public static bool IsBlocked(string urlName)
    {
        if (!Uri.TryCreate(urlName, UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        string[] segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length > 0 && ForeignLanguageSegments.Contains(segments[0]))
        {
            return true;
        }

        foreach (string segment in segments)
        {
            if (BlockedPathSegments.Contains(segment))
            {
                return true;
            }
        }

        foreach (string pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int eqIndex = pair.IndexOf('=', StringComparison.Ordinal);
            string key = eqIndex < 0 ? pair : pair[..eqIndex];
            string value = eqIndex < 0 ? string.Empty : pair[(eqIndex + 1)..];

            if (BlockedQueryKeys.Contains(key))
            {
                return true;
            }

            if (LanguageQueryKeys.Contains(key) && value.Length > 0 && !GeorgianLanguageCodes.Contains(value))
            {
                return true;
            }
        }

        return false;
    }
}
