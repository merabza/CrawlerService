using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.RobotsTxt;
using CrawlerServiceRoot.Domain.UrlModels;
using HtmlAgilityPack;
using Microsoft.Extensions.Logging;

namespace CrawlerService.Application.Crawling.States;

public sealed partial class ParseOnePageState // : State
{
    public readonly List<string> ListOfUris = [];
    public readonly List<UriTerm> UriTerms = [];
    private readonly string _content;
    private readonly ILogger _logger;
    private readonly ParseOnePageParameters _par;
    private readonly UrlModel _url;
    private Uri? _currentUri;

    // ReSharper disable once ConvertToPrimaryConstructor
    public ParseOnePageState(ILogger logger, ParseOnePageParameters par, string content, UrlModel url)
        //: base(logger,
        //"Parse One Page")
    {
        _logger = logger;
        _par = par;
        _content = content;
        _url = url;
    }

    //შიგთავსი html დოკუმენტად გაანალიზდა (თუ html კვანძი ან მისამართი ვერ დადგინდა, ანალიზი არ ხდება)
    public bool IsHtmlDocumentParsed { get; private set; }

    //გვერდის ხარისხის მეტრიკები (null, თუ შიგთავსი html დოკუმენტად ვერ გაანალიზდა)
    public PageQualityAnalysis? QualityAnalysis { get; private set; }

    public void Execute()
    {
        _currentUri = UriFactory.GetUri(_url.UrlName);

        var htmlDoc = new HtmlDocument();
        htmlDoc.LoadHtml(_content);

        HtmlNode? nodeHtml = GetHtmlNode(htmlDoc.DocumentNode);
        if (nodeHtml == null)
        {
            return;
        }

        HtmlNode? nodeHead = nodeHtml.ChildNodes.FirstOrDefault(s => s.Name == "head");
        HtmlNode? nodeBase = nodeHead?.ChildNodes.FirstOrDefault(s => s.Name == "base");
        HtmlAttribute? attributeHref = nodeBase?.Attributes.FirstOrDefault(s => s.Name == "href");
        if (attributeHref != null && !string.IsNullOrEmpty(attributeHref.Value))
        {
            Uri? baseUri = UriFactory.GetUri(attributeHref.Value);
            //Linux-ზე ფარდობითი base href აბსოლუტურ file:// Uri-დ აღიქმება,
            //ასეთ შემთხვევაში მიმდინარე მისამართს უნდა მიეწებოს
            if (baseUri is not null && baseUri.IsAbsoluteUri && baseUri.Scheme != Uri.UriSchemeFile)
            {
                _currentUri = baseUri;
            }
            else if (_currentUri is not null)
            {
                _currentUri = UriFactory.GetUri(_currentUri, attributeHref.Value);
            }
        }

        if (_currentUri == null)
        {
            return;
        }

        IsHtmlDocumentParsed = true;

        QualityAnalysis = PageQualityAnalyzer.Analyze(nodeHtml, _par);

        ExtractAllLinks(htmlDoc.DocumentNode);

        string innerText = ExtractText(htmlDoc.DocumentNode);

        ParseParagraphs(innerText);
        //ეს ვარიანტი არ მუშაობს სწორად,
        //რადგან ზოგ შემთხვევაში ვერ ხვდება პარაგრაფების საზღვრებს და
        //შედეგად მიიღება რამდენიმე სიტყვა ერთად გადაბმული
        //ParseParagraphs(htmlDoc.DocumentNode.InnerText);
    }

    //HTML5 html ტეგის გამოტოვების უფლებას იძლევა (მაგალითად https://top.ge/ იწყება <!DOCTYPE html><head>-ით).
    //ასეთ დოკუმენტში head და body ზედა დონეზეა და html კვანძის როლს თავად დოკუმენტი ასრულებს
    private static HtmlNode? GetHtmlNode(HtmlNode documentNode)
    {
        HtmlNode? nodeHtml = documentNode.ChildNodes.FirstOrDefault(s => s.Name == "html");
        if (nodeHtml is not null)
        {
            return nodeHtml;
        }

        return documentNode.ChildNodes.Any(s => s.Name is "head" or "body") ? documentNode : null;
    }

    private static string ExtractText(HtmlNode htmlDocDocumentNode)
    {
        HtmlNodeCollection textNodes = htmlDocDocumentNode.SelectNodes("//text()");
        if (textNodes is null)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        foreach (HtmlNode node in textNodes)
        {
            if (node.ParentNode?.Name is "script" or "style")
            {
                continue;
            }

            string text = WebUtility.HtmlDecode(node.InnerText).Trim();

            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (node.NextSibling is not null && node.NextSibling.Name == "b")
            {
                sb.Append(text);
                continue;
            }

            if (node.ParentNode?.Name is "b")
            {
                // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
                if (node.ParentNode.NextSibling != null)
                {
                    sb.Append(text);
                }
                else
                {
                    sb.AppendLine(text);
                }
            }
            else
            {
                sb.AppendLine(text);
            }
        }

        return sb.ToString();
    }

    private void ExtractAllLinks(HtmlNode htmlDocDocumentNode)
    {
        HtmlNodeCollection? links = htmlDocDocumentNode.SelectNodes("//a[@href]");
        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (links is null || links.Count == 0)
        {
            return;
        }

        foreach (HtmlNode link in links)
        {
            // Get the value of the HREF attribute
            string hrefValue = link.GetAttributeValue("href", string.Empty);
            ExtractUrl(hrefValue);
        }
    }

    private void ParseParagraphs(string content)
    {
        string text = WebUtility.HtmlDecode(content);
        //თუ ტექსტი საერთოდ არ შეიცავს ქართულ ასოებს, მაშინ არ გვაინტერესებს
        if (!text.Any(c => _par.Alphabet.Contains(c)))
        {
            return;
        }

        string[] paragraphs = NewLineSplitterRegex().Split(text);
        foreach (string paragraph in paragraphs)
        {
            string parTrim = paragraph.Trim();
            if (string.IsNullOrEmpty(parTrim))
            {
                continue;
            }

            //პარამეტრებზე უნდა გადავიდეს პარაგრაფების შესახებ ინფორმაციის შენახვის საჭიროება
            //UriTerms.Add(new UriTerm { TermType = ETermType.ParagraphStart});
            ParseStatements(parTrim);
            //პარამეტრებზე უნდა გადავიდეს პარაგრაფების შესახებ ინფორმაციის შენახვის საჭიროება
            //UriTerms.Add(new UriTerm { TermType = ETermType.ParagraphFinish});
        }
    }

    private void ParseStatements(string context)
    {
        //თუ კონტენტი ცარიელია, გასაანალიზებელიც არაფერია
        if (string.IsNullOrEmpty(context))
        {
            return;
        }

        //თუ ტექსტი საერთოდ არ შეიცავს ქართულ ასოებს, მაშინ არ გვაინტერესებს
        if (!ContainsAnyAlphabetSymbols(context))
        {
            return;
        }

        var re = new Regex(_par.SegmentFinisherPunctuationsRegex, RegexOptions.None, TimeSpan.FromSeconds(1));
        string[] strTestParts = re.Split(context);
        if (strTestParts.Length == 1)
        {
            AddStatementStart();
            ParsePunctuations(strTestParts[0]);
        }
        else
        {
            for (int i = 1; i < strTestParts.Length; i += 2)
            {
                AddStatementStart();
                ParsePunctuations(strTestParts[i - 1]);
                AddPunctuation(strTestParts[i]);
                AddStatementFinish();
            }

            if (strTestParts.Length % 2 != 1)
            {
                return;
            }

            string lastPart = strTestParts[^1];
            if (string.IsNullOrEmpty(lastPart))
            {
                return;
            }

            AddStatementStart();
            ParsePunctuations(lastPart);
        }

        AddStatementFinish();
    }

    //ეს ფუნქცია ამოწმებს შეიცავს თუ არა ჩვენი ანბანის ასოებს
    //ჩვენს შემთხვევაში ეს არის ქართული ანბანის ასოები
    private bool ContainsAnyAlphabetSymbols(string context)
    {
        return context.Any(c => _par.Alphabet.Contains(c));
    }

    private void AddStatementFinish()
    {
        UriTerms.Add(new UriTerm(ETermType.StatementFinish));
    }

    private void AddStatementStart()
    {
        UriTerms.Add(new UriTerm(ETermType.StatementStart));
    }

    private void ParsePunctuations(string context)
    {
        if (string.IsNullOrEmpty(context))
        {
            return;
        }

        var re = new Regex(_par.PunctuationsRegex, RegexOptions.None,
            TimeSpan.FromSeconds(1)); //ყველა პუნქტუაციის ნიშანი
        string[] strTestParts = re.Split(context);

        if (strTestParts.Length == 1)
        {
            ParseWords(strTestParts[0]);
        }
        else
        {
            for (int i = 1; i < strTestParts.Length; i += 2)
            {
                ParseWords(strTestParts[i - 1]);
                AddPunctuation(strTestParts[i]);
            }

            if (strTestParts.Length % 2 != 1)
            {
                return;
            }

            ParseWords(strTestParts[^1]);
        }
    }

    private void AddPunctuation(string pText)
    {
        UriTerms.Add(new UriTerm(ETermType.Punctuation, pText));
    }

    private void ParseWords(string context)
    {
        //ცარელა სტრიქონს არ განვიხილავთ
        if (string.IsNullOrEmpty(context))
        {
            return;
        }

        //ყველა ის პუნქტუაციის ნიშანი, რომელიც არ შეიძლება აღიქმებოდეს სიტყვის ნაწილად
        var re = new Regex(_par.WordDelimiterRegex, RegexOptions.None, TimeSpan.FromSeconds(1));
        string[] strTestParts = re.Split(context);
        if (strTestParts.Length < 3)
        {
            AddWord(strTestParts[0]);
        }
        else
        {
            for (int i = 0; i < strTestParts.Length; i += 3)
            {
                AddWord(strTestParts[i]);
            }
        }
        //AddWord(strTestParts[^1]);
    }

    private void AddWord(string word)
    {
        /*word.Contains("ახლა")*/

        //ესე დროებით გავაკეთე, რომ არ შემეშალოს ხელი სხვა ანომალიების აღმოჩენაში
        //შემდგომში აკრძალული ან დასაშვები სიმბოლოების სია უნდა გაკეთდეს და მას უნდა დავეყრდნოთ
        string trimmedWord = word.Trim('\x200B');
        trimmedWord = trimmedWord.Trim('\x200C');

        //ესეც დროებითია სიტყვის თავში დასმული ვარსკვლავი აღნიშნავს სქოლიოს. მომავალში ისე უნდა გავაკეთო,
        //რომ სქოლიო გამოვიცნო და აქ ვარსკვლავიანი სწიტყვა აღარ უნდა მოვიდეს
        //trimmedWord = trimmedWord.TrimStart('*');

        //ცარელა სიტყვის შენახვა არ გვჭირდება
        if (string.IsNullOrEmpty(trimmedWord))
        {
            return;
        }

        //თუ ტექსტი საერთოდ არ შეიცავს ქართულ ასოებს, მაშინ არ გვაინტერესებს
        UriTerms.Add(ContainsAnyAlphabetSymbols(trimmedWord)
            ? new UriTerm(ETermType.Word, trimmedWord)
            : new UriTerm(ETermType.ForeignWord, trimmedWord));
    }

    private void ExtractUrl(string uriCandidate)
    {
        // ელექტრონული ფოსტის მისამართების შენახვა არ გვჭირდება
        // ასევე არ გვჭირდება ისეთი ლინკების შენახვა, რომელიც მხოლოდ ფრაგმენტს აღნიშნავს
        if (uriCandidate.StartsWith("mailto:", StringComparison.Ordinal) || uriCandidate.StartsWith('#'))
        {
            return;
        }

        string? strUri = uriCandidate.Trim('"', '\'', '#', ' ', '>');
        try
        {
            Uri? newUri = UriFactory.GetUri(strUri);
            //Linux-ზე "/"-ით დაწყებული ფარდობითი მისამართი აბსოლუტურ file:// Uri-დ აღიქმება,
            //ამიტომ file სქემის მისამართი ფარდობითის მსგავსად უნდა დამუშავდეს
            if (newUri == null || !newUri.IsAbsoluteUri || newUri.Scheme == Uri.UriSchemeFile)
            {
                if (_currentUri is null)
                {
                    return;
                }

                Uri? tempUri = UriFactory.GetUri(_currentUri, strUri);
                if (tempUri == null)
                {
                    return;
                }

                strUri = GetAbsoluteUri(tempUri);
                if (strUri == null)
                {
                    return;
                }

                newUri = UriFactory.GetUri(strUri);
            }

            if (newUri == null)
            {
                return;
            }

            if (newUri.Scheme != Uri.UriSchemeHttp && newUri.Scheme != Uri.UriSchemeHttps)
            {
                return;
            }

            if (newUri.LocalPath.Contains("//"))
            {
                return;
            }

            //if (newUri.Host != CurrentUri.Host && KeepSameServer == true)
            //  continue;
            //newUri.Depth = uri.Depth + 1;
            //Loger.Instance.LogMessage(newUri.Query.Count().ToString());

            // foo://example.com:8042/over/there?name=ferret#nose
            //  \_/   \______________/\_________/ \_________/ \__/
            //   |           |            |            |        |
            //scheme     authority       path        query   fragment
            //   |   _____________________|__
            //  / \ /                        \
            //  urn:example:animal:ferret:nose
            //string strUri = NewUri.AbsoluteUri;
            //Uri AbsUri = new Uri(strUri);
            string startQuery = newUri.Query;
            if (!string.IsNullOrEmpty(startQuery))
            {
                //თუ მისამართი შეიცავს ქვერის ნაწილს
                string newQuery = NormalizeQuery(startQuery, '&');
                newQuery = NormalizeQuery(newQuery, ';');
                //ფრაგმენტი არა გვჭირდება +AbsUri.Fragment;
                strUri = newUri.Scheme + "://" + newUri.Authority + newUri.LocalPath + newQuery;

                //თუ მისამართი შეიცავს ქვერის ნაწილს ვინახავთ ქვერის გამოყენებით
                //და მერე კიდევ ქვერის გარეშეც ერთი სტრიქონის მერე
            }
            else
            {
                //თუ მისამართი არ შეიცავს ქვერის ნაწილს
                //ფრაგმენტი არა გვჭირდება +AbsUri.Fragment;
                strUri = newUri.Scheme + "://" + newUri.Authority + newUri.LocalPath;
            }

            AddUriUri(strUri);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "An error occurred while extracting URL: {Message}", ex.Message);
        }
    }

    private void AddUriUri(string strUri)
    {
        ListOfUris.Add(strUri);
    }

    private static string? GetAbsoluteUri(Uri tempUri)
    {
        string? strToRet = null;
        try
        {
            strToRet = tempUri.AbsoluteUri;
        }
        catch (UriFormatException)
        {
            // Intentionally left blank: Ignore invalid URI format exceptions
        }

        return strToRet;
    }

    private static string NormalizeQuery(string startQuery, char delimiter)
    {
        char[] delimiters = [delimiter];
        if (startQuery.Length <= 1)
        {
            return startQuery;
        }

        string[] parts = [.. startQuery[1..].Split(delimiters, StringSplitOptions.RemoveEmptyEntries).Distinct()];
        var newQuery = new StringBuilder();
        bool isLeastOneAdded = false;
        foreach (string p in parts)
        {
            if (isLeastOneAdded)
            {
                newQuery.Append(delimiter);
            }

            newQuery.Append(p);
            isLeastOneAdded = true;
        }

        return "?" + newQuery;
    }

    [GeneratedRegex("\r\n|\r|\n")]
    private static partial Regex NewLineSplitterRegex();
}
