using System;
using System.Collections.Generic;
using System.Linq;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.Crawling.States;
using CrawlerServiceRoot.Domain.UrlModels;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling.States;

public sealed class ParseOnePageStateTests
{
    private const string PageUrl = "https://example.com/dir/page.html";
    private const string InvalidPageUrl = "not a url";
    private const string RelativeLinkBody = "<a href=\"rel.html\">ბმული</a>";
    private const string RelativeLinkResolvedAgainstPage = "https://example.com/dir/rel.html";
    private const string GeorgianAlphabet = "აბგდევზთიკლმნოპჟრსტუფქღყშჩცძწჭხჯჰ";
    private const string StatementStart = nameof(ETermType.StatementStart);
    private const string StatementFinish = nameof(ETermType.StatementFinish);

    private static readonly ParseOnePageParameters GeorgianParameters = CreateGeorgianParameters();

    private readonly Mock<ILogger> _logger = new();

    //---------- document and base address ----------

    [Fact]
    public void Execute_ContentWithoutHtmlNode_DoesNotAnalyzeContent()
    {
        // Act
        ParseOnePageState state = Parse("<div><p>ქართული ტექსტი</p><a href=\"/a.html\">ა</a></div>");

        // Assert
        Assert.False(state.IsHtmlDocumentParsed);
        Assert.Empty(state.ListOfUris);
        Assert.Empty(state.UriTerms);
        Assert.Null(state.QualityAnalysis);
    }

    [Fact]
    public void Execute_HtmlDocument_MarksDocumentAsParsed()
    {
        // Act
        ParseOnePageState state = Parse(Html("<p>ტექსტი</p>"));

        // Assert
        Assert.True(state.IsHtmlDocumentParsed);
    }

    [Fact]
    public void Execute_HtmlDocument_ComputesQualityMetricsFromBody()
    {
        // Act
        ParseOnePageState state = Parse(Html("<title>სათაური</title>", "<p>ქართული ტექსტი</p>" + Link("/a.html")));

        // Assert
        Assert.Equal(new PageQualityMetrics(3, 1, 0, 0, 0), state.QualityAnalysis?.ToMetrics(new HashSet<long>()));
    }

    [Fact]
    public void Execute_InvalidPageUrlWithoutBaseHref_DoesNotAnalyzeContent()
    {
        // Act
        ParseOnePageState state = Parse(Html("<p>ტექსტი</p>" + RelativeLinkBody), InvalidPageUrl);

        // Assert
        Assert.False(state.IsHtmlDocumentParsed);
        Assert.Empty(state.ListOfUris);
        Assert.Empty(state.UriTerms);
    }

    [Fact]
    public void Execute_AbsoluteBaseHref_ResolvesLinksAgainstBaseHref()
    {
        // Arrange
        string[] expected = ["https://base.org/x/rel.html"];

        // Act
        ParseOnePageState state = Parse(Html("<base href=\"https://base.org/x/\">", RelativeLinkBody));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_DoctypeBeforeHtmlNode_ReadsBaseHrefFromHtmlHead()
    {
        // Arrange
        string[] expected = ["https://base.org/x/rel.html"];

        // Act
        ParseOnePageState state =
            Parse("<!DOCTYPE html>" + Html("<base href=\"https://base.org/x/\">", RelativeLinkBody));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_DocumentWithoutHtmlTag_ExtractsLinks()
    {
        // Arrange
        string[] expected = [RelativeLinkResolvedAgainstPage];

        // Act
        ParseOnePageState state = Parse(HtmlWithoutHtmlTag("<title>სათაური</title>", RelativeLinkBody));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_DocumentWithoutHtmlTag_ExtractsWords()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ერთი"), Word("ორი"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(HtmlWithoutHtmlTag(string.Empty, "<p>ერთი ორი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_DocumentWithoutHtmlTag_ReadsBaseHrefFromHead()
    {
        // Arrange
        string[] expected = ["https://base.org/x/rel.html"];

        // Act
        ParseOnePageState state =
            Parse(HtmlWithoutHtmlTag("<base href=\"https://base.org/x/\">", RelativeLinkBody));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_BodyWithoutHtmlAndHeadTags_ExtractsLinks()
    {
        // Arrange
        string[] expected = [RelativeLinkResolvedAgainstPage];

        // Act
        ParseOnePageState state = Parse("<!DOCTYPE html><body>" + RelativeLinkBody + "</body>");

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_RelativeBaseHref_ResolvesBaseHrefAgainstPageUrl()
    {
        // Arrange
        string[] expected = ["https://example.com/sub/rel.html"];

        // Act
        ParseOnePageState state = Parse(Html("<base href=\"/sub/\">", RelativeLinkBody));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_InvalidPageUrlWithAbsoluteBaseHref_MarksDocumentAsParsed()
    {
        // Act
        ParseOnePageState state = Parse(Html("<base href=\"https://base.org/x/\">", RelativeLinkBody), InvalidPageUrl);

        // Assert
        Assert.True(state.IsHtmlDocumentParsed);
    }

    [Fact]
    public void Execute_InvalidPageUrlWithAbsoluteBaseHref_ResolvesLinksAgainstBaseHref()
    {
        // Arrange
        string[] expected = ["https://base.org/x/rel.html"];

        // Act
        ParseOnePageState state = Parse(Html("<base href=\"https://base.org/x/\">", RelativeLinkBody), InvalidPageUrl);

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_InvalidPageUrlWithRelativeBaseHref_DoesNotAnalyzeContent()
    {
        // Act
        ParseOnePageState state = Parse(Html("<base href=\"/sub/\">", RelativeLinkBody), InvalidPageUrl);

        // Assert
        Assert.False(state.IsHtmlDocumentParsed);
        Assert.Empty(state.ListOfUris);
    }

    [Fact]
    public void Execute_UnresolvableBaseHref_DoesNotAnalyzeContent()
    {
        // Act
        ParseOnePageState state = Parse(Html("<base href=\"http://\">", RelativeLinkBody));

        // Assert
        Assert.False(state.IsHtmlDocumentParsed);
        Assert.Empty(state.ListOfUris);
    }

    [Theory]
    [InlineData("<base href=\"\">")]
    [InlineData("<base target=\"_blank\">")]
    [InlineData("<title>სათაური</title>")]
    [InlineData("")]
    public void Execute_HeadWithoutUsableBaseHref_ResolvesLinksAgainstPageUrl(string headContent)
    {
        // Arrange
        string[] expected = [RelativeLinkResolvedAgainstPage];

        // Act
        ParseOnePageState state = Parse(Html(headContent, RelativeLinkBody));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_HtmlWithoutHead_ResolvesLinksAgainstPageUrl()
    {
        // Arrange
        string[] expected = [RelativeLinkResolvedAgainstPage];

        // Act
        ParseOnePageState state = Parse(Html(RelativeLinkBody));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_BaseHrefOutsideHead_IsIgnored()
    {
        // Arrange
        string[] expected = [RelativeLinkResolvedAgainstPage];

        // Act
        ParseOnePageState state = Parse(Html("<base href=\"https://base.org/x/\">" + RelativeLinkBody));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    //---------- links ----------

    [Theory]
    [InlineData("sub/a.html", "https://example.com/dir/sub/a.html")]
    [InlineData("/root.html", "https://example.com/root.html")]
    [InlineData("../up.html", "https://example.com/up.html")]
    [InlineData("?id=5", "https://example.com/dir/page.html?id=5")]
    [InlineData("//cdn.example.org/lib/app.js", "https://cdn.example.org/lib/app.js")]
    [InlineData("", PageUrl)]
    public void Execute_RelativeLink_IsResolvedAgainstPageUrl(string href, string expectedAddress)
    {
        // Arrange
        string[] expected = [expectedAddress];

        // Act
        ParseOnePageState state = Parse(Html(Link(href)));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Theory]
    [InlineData("http://other.com/a.html")]
    [InlineData("https://other.com/a.html")]
    [InlineData("https://example.ge/სიახლეები/გვერდი.html")]
    public void Execute_AbsoluteHttpLink_IsKeptAsIs(string href)
    {
        // Arrange
        string[] expected = [href];

        // Act
        ParseOnePageState state = Parse(Html(Link(href)));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Theory]
    [InlineData("https://other.com/p.html#section", "https://other.com/p.html")]
    [InlineData("https://other.com/p?id=5", "https://other.com/p?id=5")]
    [InlineData("https://other.com/p?b=2&a=1&b=2", "https://other.com/p?b=2&a=1")]
    [InlineData("http://other.com/q?x=1;x=1;y=2", "http://other.com/q?x=1;y=2")]
    [InlineData("https://other.com/p?a=1&&b=2&", "https://other.com/p?a=1&b=2")]
    [InlineData("https://other.com/p?", "https://other.com/p?")]
    [InlineData("https://other.com/p?a=1&b=2#part", "https://other.com/p?a=1&b=2")]
    public void Execute_LinkWithQueryOrFragment_IsNormalized(string href, string expectedAddress)
    {
        // Act
        ParseOnePageState state = Parse(Html(Link(href)));

        // Assert
        Assert.Equal(expectedAddress, Assert.Single(state.ListOfUris));
    }

    [Theory]
    [InlineData("'https://other.com/q.html'")]
    [InlineData(" https://other.com/q.html ")]
    [InlineData("https://other.com/q.html>")]
    [InlineData("https://other.com/q.html#")]
    public void Execute_HrefWrappedInNoiseCharacters_IsTrimmed(string href)
    {
        // Arrange
        string[] expected = ["https://other.com/q.html"];

        // Act
        ParseOnePageState state = Parse(Html(Link(href)));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Fact]
    public void Execute_HrefWrappedInDoubleQuotes_IsTrimmed()
    {
        // Arrange
        string[] expected = ["https://other.com/q.html"];

        // Act
        ParseOnePageState state = Parse(Html("<a href='\"https://other.com/q.html\"'>ბმული</a>"));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    [Theory]
    [InlineData("mailto:info@example.com")]
    [InlineData("MAILTO:info@example.com")]
    [InlineData("#top")]
    [InlineData("ftp://example.com/file.txt")]
    [InlineData("javascript:void(0)")]
    [InlineData("tel:+995555123456")]
    [InlineData("file:///C:/docs/file.txt")]
    [InlineData("http://")]
    [InlineData("https://example.com/a//b.html")]
    public void Execute_NotCrawlableLink_IsSkipped(string href)
    {
        // Act
        ParseOnePageState state = Parse(Html(Link(href)));

        // Assert
        Assert.Empty(state.ListOfUris);
    }

    [Fact]
    public void Execute_NotCrawlableLinks_AreSkippedWithoutLogging()
    {
        // Arrange
        string body = Link("mailto:info@example.com") + Link("#top") + Link("ftp://example.com/file.txt") +
                      Link("file:///C:/docs/file.txt") + Link("http://") + Link("https://example.com/a//b.html");

        // Act
        Parse(Html(body));

        // Assert
        _logger.VerifyNoOtherCalls();
    }

    [Fact]
    public void Execute_AnchorWithoutHref_IsIgnored()
    {
        // Act
        ParseOnePageState state = Parse(Html("<a name=\"top\">ტექსტი</a>"));

        // Assert
        Assert.Empty(state.ListOfUris);
    }

    [Fact]
    public void Execute_SeveralLinks_AreAddedInDocumentOrder()
    {
        // Arrange
        string[] expected =
            ["https://example.com/dir/b.html", "https://other.com/a.html", "https://example.com/dir/b.html"];

        // Act
        ParseOnePageState state =
            Parse(Html(Link("b.html") + "<p>" + Link("https://other.com/a.html") + "</p>" + Link("b.html")));

        // Assert
        Assert.Equal(expected, state.ListOfUris);
    }

    //---------- terms ----------

    [Fact]
    public void Execute_GeorgianText_ProducesOneStatementWithWords()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ერთი"), Word("ორი"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ერთი ორი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_SentenceFinisherInsideText_SplitsStatements()
    {
        // Arrange
        string[] expected =
        [
            StatementStart, Word("ერთი"), Word("ორი"), Punctuation("."), StatementFinish, StatementStart,
            Word("სამი"), StatementFinish
        ];

        // Act
        ParseOnePageState state = Parse(Html("<p>ერთი ორი. სამი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_TextEndingWithSentenceFinisher_DoesNotOpenEmptyStatement()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ერთი"), Punctuation("."), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ერთი.</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_EverySentenceFinisher_ClosesStatement()
    {
        // Arrange
        string[] expected =
        [
            StatementStart, Word("ერთი"), Punctuation("!"), StatementFinish,
            StatementStart, Word("ორი"), Punctuation("?"), StatementFinish,
            StatementStart, Word("სამი"), Punctuation("..."), StatementFinish,
            StatementStart, Word("ოთხი"), Punctuation("?!"), StatementFinish,
            StatementStart, Word("ხუთი"), Punctuation(";"), StatementFinish,
            StatementStart, Word("ექვსი"), StatementFinish
        ];

        // Act
        ParseOnePageState state = Parse(Html("<p>ერთი! ორი? სამი... ოთხი?! ხუთი; ექვსი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_PunctuationInsideStatement_IsEmittedBetweenWords()
    {
        // Arrange
        string[] expected =
        [
            StatementStart, Word("ქართულ"), Punctuation("-"), Word("ინგლისური"), Punctuation("„"),
            Word("ციტატა"), Punctuation("“"), Punctuation(","), Punctuation("("), Word("ფრჩხილი"),
            Punctuation(")"), StatementFinish
        ];

        // Act
        ParseOnePageState state = Parse(Html("<p>ქართულ-ინგლისური „ციტატა“, (ფრჩხილი)</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_TextStartingWithSentenceFinisher_EmitsStatementWithPunctuationOnly()
    {
        // Arrange
        string[] expected =
        [
            StatementStart, Punctuation("."), StatementFinish, StatementStart, Word("ერთი"), StatementFinish
        ];

        // Act
        ParseOnePageState state = Parse(Html("<p>. ერთი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_ConsecutivePunctuationMarks_EmitsEveryMark()
    {
        // Arrange
        string[] expected =
            [StatementStart, Word("ა"), Punctuation(","), Punctuation(","), Word("ბ"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ა,,ბ</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_LatinWordInGeorgianText_IsForeignWord()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ქართული"), ForeignWord("Hello"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ქართული Hello</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_WordMixingGeorgianAndOtherCharacters_IsGeorgianWord()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ტექსტი2026"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ტექსტი2026</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_ParagraphWithoutGeorgianLetters_IsSkipped()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ქართული"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>Hello world.</p><p>ქართული</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_PageWithoutGeorgianLetters_ProducesNoTerms()
    {
        // Act
        ParseOnePageState state = Parse(Html("<p>Hello world.</p><p>Second paragraph</p>"));

        // Assert
        Assert.Empty(state.UriTerms);
    }

    [Fact]
    public void Execute_SeparateBlockElements_ProduceSeparateStatements()
    {
        // Arrange
        string[] expected =
            [StatementStart, Word("ერთი"), StatementFinish, StatementStart, Word("ორი"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ერთი</p><div>ორი</div>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_ScriptText_IsIgnored()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ტექსტი"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<script>var s = \"სკრიპტი\";</script><p>ტექსტი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_StyleText_IsIgnored()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ტექსტი"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<style>p::after { content: \"სტილი\"; }</style><p>ტექსტი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_WordEndingInBoldTag_IsJoinedAndEndsParagraph()
    {
        // Arrange
        string[] expected =
            [StatementStart, Word("სიტყვა"), StatementFinish, StatementStart, Word("ორი"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>სიტ<b>ყვა</b></p><p>ორი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_BoldTagFollowedByText_IsJoinedWithFollowingText()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ქართული"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p><b>ქარ</b>თული</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_WhitespaceOnlyTextAfterBoldTag_DoesNotBreakWord()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ქართული"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ქა<b>რთ</b> <i>ული</i></p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_ZeroWidthCharactersAroundWord_AreTrimmed()
    {
        // Arrange
        string[] expected = [StatementStart, Word("სიტყვა"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>&#x200B;სიტყვა&#x200C;</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_ZeroWidthSpaceOnlyWord_IsSkipped()
    {
        // Arrange
        string[] expected = [StatementStart, Word("ერთი"), Word("ორი"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ერთი &#x200B; ორი</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_HtmlEntities_AreDecoded()
    {
        // Arrange
        string[] expected =
            [StatementStart, Punctuation("„"), Word("ციტატა"), Punctuation("“"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>&bdquo;ციტატა&ldquo;</p>"));

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_DocumentWithoutTextNodes_ProducesNoTerms()
    {
        // Act
        ParseOnePageState state = Parse("<html><body><img src=\"a.png\"></body></html>", PageUrl,
            CreateLatinParameters());

        // Assert
        Assert.Empty(state.UriTerms);
    }

    [Fact]
    public void Execute_SegmentFinisherRegexWithNestedGroups_StopsAfterLastFinisherPair()
    {
        // Arrange
        var parameters = new ParseOnePageParameters(GeorgianAlphabet, @"((\.))",
            GeorgianParameters.PunctuationsRegex, GeorgianParameters.WordDelimiterRegex);
        string[] expected =
        [
            StatementStart, Word("ა"), Punctuation("."), StatementFinish, StatementStart, Punctuation("."),
            Punctuation("ბ"), StatementFinish
        ];

        // Act
        ParseOnePageState state = Parse(Html("<p>ა.ბ</p>"), PageUrl, parameters);

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_PunctuationRegexWithNestedGroups_StopsAfterLastPunctuationPair()
    {
        // Arrange
        var parameters = new ParseOnePageParameters(GeorgianAlphabet,
            GeorgianParameters.SegmentFinisherPunctuationsRegex, "((,))", GeorgianParameters.WordDelimiterRegex);
        string[] expected = [StatementStart, Word("ა"), Punctuation(","), Punctuation("ბ"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ა,ბ</p>"), PageUrl, parameters);

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    [Fact]
    public void Execute_WordDelimiterRegexWithOneCaptureGroup_ReadsOnlyEveryThirdSplitPart()
    {
        // Arrange
        var parameters = new ParseOnePageParameters(GeorgianAlphabet,
            GeorgianParameters.SegmentFinisherPunctuationsRegex, GeorgianParameters.PunctuationsRegex, @"(\s)");
        string[] expected = [StatementStart, Word("ა"), StatementFinish];

        // Act
        ParseOnePageState state = Parse(Html("<p>ა ბ</p>"), PageUrl, parameters);

        // Assert
        Assert.Equal(expected, Terms(state));
    }

    //---------- helpers ----------

    private ParseOnePageState Parse(string content, string urlName = PageUrl,
        ParseOnePageParameters? parameters = null)
    {
        var state = new ParseOnePageState(_logger.Object, parameters ?? GeorgianParameters, content,
            new UrlModel { UrlName = urlName });
        state.Execute();
        return state;
    }

    private static string Html(string body)
    {
        return "<html><body>" + body + "</body></html>";
    }

    private static string Html(string head, string body)
    {
        return "<html><head>" + head + "</head><body>" + body + "</body></html>";
    }

    //HTML5 allows omitting the html start tag; the page of https://top.ge/ is built like this
    private static string HtmlWithoutHtmlTag(string head, string body)
    {
        return "<!DOCTYPE html>\n<head>" + head + "</head>\n<body>" + body + "</body>\n</html>";
    }

    private static string Link(string href)
    {
        return "<a href=\"" + href + "\">ბმული</a>";
    }

    private static string[] Terms(ParseOnePageState state)
    {
        return
        [
            .. state.UriTerms.Select(t =>
                t.Context is null ? t.TermType.ToString() : t.TermType.ToString() + ":" + t.Context)
        ];
    }

    private static string Word(string text)
    {
        return nameof(ETermType.Word) + ":" + text;
    }

    private static string ForeignWord(string text)
    {
        return nameof(ETermType.ForeignWord) + ":" + text;
    }

    private static string Punctuation(string text)
    {
        return nameof(ETermType.Punctuation) + ":" + text;
    }

    //the same values as the "CrawlerParameters" section of CrawlerService/appsettings.json
    private static ParseOnePageParameters CreateGeorgianParameters()
    {
        var crawlerParameters = new CrawlerParameters
        {
            Alphabet = GeorgianAlphabet,
            Punctuations = new Dictionary<string, PunctuationModel>
            {
                ["Ellipsis"] = Mark("...", @"\.\.\.", 0, true, false),
                ["Question and Exclamation mark"] = Mark("?!", @"\?!", 1, true, false),
                ["Hyphen"] = Mark("-", @"\-", 2, false, true),
                ["Dash"] = Mark("−", null, 3, false, true),
                ["Low line"] = Mark("_", null, 4, false, true),
                ["Exclamation mark"] = Mark("!", null, 5, true, false),
                ["Comma"] = Mark(",", null, 6, false, false),
                ["Dot"] = Mark(".", @"\.", 7, true, false),
                ["Colon"] = Mark(":", null, 8, false, false),
                ["Semicolon"] = Mark(";", null, 9, true, false),
                ["Question mark"] = Mark("?", @"\?", 10, true, false),
                ["Double quotes"] = Mark("\"", null, 11, false, false),
                ["Double quotes open"] = Mark("„", null, 12, false, false),
                ["Double quotes close"] = Mark("“", null, 13, false, false),
                ["Quote open"] = Mark("‘", null, 14, false, false),
                ["Quote close"] = Mark("’", null, 15, false, false),
                ["Double quotes odd"] = Mark("”", null, 16, false, false),
                ["Double quotes more odd"] = Mark("¨", null, 17, false, false),
                ["Apostrophe"] = Mark("`", null, 18, false, false),
                ["Tilda"] = Mark("~", null, 19, false, false),
                ["Slash"] = Mark("/", null, 20, false, false),
                ["Backslash"] = Mark(@"\", @"\\", 21, false, false),
                ["Open square bracket"] = Mark("[", @"\[", 22, false, false),
                ["Close square bracket"] = Mark("]", @"\]", 23, false, false),
                ["Open bracket"] = Mark("(", @"\(", 24, false, false),
                ["Close bracket"] = Mark(")", @"\)", 25, false, false),
                ["Open curly bracket"] = Mark("(", @"\{", 26, false, false),
                ["Close curly bracket"] = Mark(")", @"\}", 27, false, false),
                ["left-pointing double angle quotation mark"] = Mark("«", null, 28, false, false),
                ["right-pointing double angle quotation mark"] = Mark("»", null, 29, false, false),
                ["Asterisk"] = Mark("*", @"\*", 30, false, false),
                ["Extracted fragment"] = Mark("<…>", null, 31, false, false),
                ["Middle dot"] = Mark("·", null, 32, false, false),
                ["Bullet"] = Mark("•", null, 33, false, false),
                ["Black circle"] = Mark("●", null, 33, false, false),
                ["Horizontal ellipsis"] = Mark("…", null, 34, false, false)
            }
        };
        return ParseOnePageParameters.Create(crawlerParameters) ??
               throw new InvalidOperationException("Georgian parse parameters could not be created");
    }

    private static ParseOnePageParameters CreateLatinParameters()
    {
        var crawlerParameters = new CrawlerParameters
        {
            Alphabet = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ",
            Punctuations = new Dictionary<string, PunctuationModel>
            {
                ["Dot"] = Mark(".", @"\.", 0, true, false), ["Comma"] = Mark(",", null, 1, false, false)
            }
        };
        return ParseOnePageParameters.Create(crawlerParameters) ??
               throw new InvalidOperationException("Latin parse parameters could not be created");
    }

    private static PunctuationModel Mark(string punctuation, string? regexPattern, int sortId,
        bool sentenceFinisher, bool canBePartOfWord)
    {
        return new PunctuationModel
        {
            PctPunctuation = punctuation,
            PctRegexPattern = regexPattern,
            PctSortId = sortId,
            PctSentenceFinisher = sentenceFinisher,
            PctCanBePartOfWord = canBePartOfWord
        };
    }
}
