using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using CrawlerService.Application.Crawling.Models;
using HtmlAgilityPack;

namespace CrawlerService.Application.Crawling;

//გვერდის ტექსტი ბლოკებად (პარაგრაფი, სიის ელემენტი, ცხრილის უჯრა...) იყოფა და ითვლება, რამდენი სიტყვაა
//შინაარსის ბლოკებში. შინაარსის ბლოკი ნავიგაციაში, სათაურში, ფუტერში, ფორმაში ან გვერდით პანელში არ დევს,
//აქვს მინიმუმ MinContentBlockWords ქართული სიტყვა, სიტყვების უმეტესობა ქართულია, ბმულები ცოტა აქვს და
//შეიცავს წინადადების დამამთავრებელ ნიშანს
internal sealed partial class PageQualityAnalyzer
{
    internal const int MinContentBlockWords = 15;
    internal const double MinContentBlockAlphabetShare = 0.7;
    internal const double MaxContentBlockLinkShare = 0.3;

    //ელემენტები, რომელთა ტექსტიც საერთოდ არ ითვლება
    private static readonly HashSet<string> SkippedElements =
    [
        "script", "style", "noscript", "template", "svg", "head", "title", "select", "button", "textarea", "iframe"
    ];

    //ელემენტები, რომელთა ტექსტიც ითვლება, მაგრამ შინაარსად არასოდეს ჩაითვლება
    private static readonly HashSet<string> BoilerplateElements = ["nav", "header", "footer", "aside", "form", "menu"];

    private static readonly HashSet<string> BoilerplateRoles =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "navigation", "banner", "contentinfo", "complementary", "menu", "menubar", "search"
    ];

    //ელემენტები, რომლებიც ტექსტის ბლოკის საზღვარს ქმნიან
    private static readonly HashSet<string> BlockElements =
    [
        "address", "article", "blockquote", "body", "caption", "dd", "details", "dialog", "div", "dl", "dt",
        "fieldset", "figcaption", "figure", "h1", "h2", "h3", "h4", "h5", "h6", "hr", "html", "li", "main", "ol", "p",
        "pre", "section", "summary", "table", "tbody", "td", "tfoot", "th", "thead", "tr", "ul"
    ];

    private readonly string _alphabet;
    private readonly StringBuilder _blockLinkText = new();
    private readonly StringBuilder _blockText = new();
    private readonly List<ContentBlock> _contentBlocks = [];
    private readonly Regex _sentenceFinisherRegex;
    private int _boilerplateDepth;
    private int _linkDepth;
    private int _linkWordsCount;
    private int _totalWordsCount;

    private PageQualityAnalyzer(ParseOnePageParameters par)
    {
        _alphabet = par.Alphabet;
        _sentenceFinisherRegex = new Regex(par.SegmentFinisherPunctuationsRegex, RegexOptions.None,
            TimeSpan.FromSeconds(1));
    }

    public static PageQualityAnalysis Analyze(HtmlNode htmlNode, ParseOnePageParameters par)
    {
        var analyzer = new PageQualityAnalyzer(par);
        analyzer.Walk(htmlNode);
        return new PageQualityAnalysis(analyzer._totalWordsCount, analyzer._linkWordsCount, analyzer._contentBlocks);
    }

    //ხე იტერაციულად გაივლება, რომ ძალიან ღრმა html-მა სტეკი არ გადაავსოს
    private void Walk(HtmlNode root)
    {
        var stack = new Stack<WalkFrame>();
        stack.Push(new WalkFrame(root, false, false, false, false));

        while (stack.Count > 0)
        {
            WalkFrame frame = stack.Pop();
            if (frame.IsExit)
            {
                ExitElement(frame);
                continue;
            }

            HtmlNode node = frame.Node;
            switch (node.NodeType)
            {
                case HtmlNodeType.Text:
                    AppendText(WebUtility.HtmlDecode(node.InnerText));
                    continue;
                case HtmlNodeType.Comment:
                    continue;
                case HtmlNodeType.Element when node.Name == "br":
                    AppendText(" ");
                    continue;
                case HtmlNodeType.Element when SkippedElements.Contains(node.Name):
                    continue;
                case HtmlNodeType.Element:
                    EnterElement(node, stack);
                    continue;
                default:
                    PushChildren(node, stack);
                    continue;
            }
        }

        FlushBlock();
    }

    private void EnterElement(HtmlNode node, Stack<WalkFrame> stack)
    {
        bool isBoilerplate = BoilerplateElements.Contains(node.Name) ||
                             BoilerplateRoles.Contains(node.GetAttributeValue("role", string.Empty).Trim());
        bool isBlock = isBoilerplate || BlockElements.Contains(node.Name);
        bool isLink = node.Name == "a";

        if (isBlock)
        {
            FlushBlock();
        }

        if (isBoilerplate)
        {
            _boilerplateDepth++;
        }

        if (isLink)
        {
            _linkDepth++;
            //ბმულების ტექსტი ცალკე გროვდება, ამიტომ მეზობელი ბმულების სიტყვები ერთმანეთს არ უნდა მიეწებოს
            _blockLinkText.Append(' ');
        }

        stack.Push(new WalkFrame(node, true, isBlock, isBoilerplate, isLink));
        PushChildren(node, stack);
    }

    private void ExitElement(WalkFrame frame)
    {
        if (frame.IsBlock)
        {
            FlushBlock();
        }

        if (frame.IsBoilerplate)
        {
            _boilerplateDepth--;
        }

        if (frame.IsLink)
        {
            _linkDepth--;
        }
    }

    private static void PushChildren(HtmlNode node, Stack<WalkFrame> stack)
    {
        for (int i = node.ChildNodes.Count - 1; i >= 0; i--)
        {
            stack.Push(new WalkFrame(node.ChildNodes[i], false, false, false, false));
        }
    }

    private void AppendText(string text)
    {
        _blockText.Append(text);
        if (_linkDepth > 0)
        {
            _blockLinkText.Append(text);
        }
    }

    private void FlushBlock()
    {
        string text = _blockText.ToString();
        string linkText = _blockLinkText.ToString();
        _blockText.Clear();
        _blockLinkText.Clear();

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        List<string> words = [.. WordRegex().Matches(text).Select(m => m.Value)];
        //ერთმანეთზე მიწებებული ბმულები ბლოკის ტექსტში ერთ სიტყვად ითვლება, ბმულების ტექსტში კი - ცალ-ცალკე
        int linkWordsCount = Math.Min(WordRegex().Count(linkText), words.Count);
        _totalWordsCount += words.Count;
        _linkWordsCount += linkWordsCount;

        if (_boilerplateDepth > 0)
        {
            return;
        }

        List<string> alphabetWords = [.. words.Where(ContainsAlphabetSymbols)];
        if (alphabetWords.Count < MinContentBlockWords ||
            alphabetWords.Count < MinContentBlockAlphabetShare * words.Count ||
            linkWordsCount > MaxContentBlockLinkShare * words.Count)
        {
            return;
        }

        int sentencesCount = _sentenceFinisherRegex.Count(text);
        if (sentencesCount == 0)
        {
            return;
        }

        //ბლოკის ჰეში მისი ყველა სიტყვიდან ითვლება, ასოების ზომისა და სიტყვებს შორის სიმბოლოების გარეშე
        _contentBlocks.Add(new ContentBlock(GetBlockHash(words), [.. alphabetWords.Select(w => w.ToUpperInvariant())],
            sentencesCount));
    }

    //FNV-1a 64 ბიტიანი ჰეში: string.GetHashCode პროცესიდან პროცესამდე იცვლება, ბაზაში კი მუდმივი ჰეში ინახება
    internal static long GetBlockHash(IEnumerable<string> words)
    {
        const ulong offsetBasis = 14695981039346656037;
        const ulong prime = 1099511628211;

        ulong hash = offsetBasis;
        foreach (char c in string.Join(' ', words).ToUpperInvariant())
        {
            hash = (hash ^ c) * prime;
        }

        return unchecked((long)hash);
    }

    private bool ContainsAlphabetSymbols(string word)
    {
        return word.Any(c => _alphabet.Contains(c));
    }

    //სიტყვა არის ასოების, ნიშნების (diacritics) და ციფრების მიმდევრობა, შიგნით შეიძლება იყოს დეფისი ან აპოსტროფი
    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+(?:['’\-][\p{L}\p{M}\p{N}]+)*", RegexOptions.None, 1000)]
    private static partial Regex WordRegex();

    private sealed record WalkFrame(HtmlNode Node, bool IsExit, bool IsBlock, bool IsBoilerplate, bool IsLink);
}
