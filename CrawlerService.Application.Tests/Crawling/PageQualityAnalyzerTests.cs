using System.Linq;
using System.Text;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Crawling.Models;
using HtmlAgilityPack;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed class PageQualityAnalyzerTests
{
    private const string GeorgianAlphabet = "აბგდევზთიკლმნოპჟრსტუფქღყშჩცძწჭხჯჰ";
    private const int ContentBlockWords = 20;

    private static readonly ParseOnePageParameters Parameters =
        new(GeorgianAlphabet, @"(\.\.\.)|(\.)|(\?)|(!)", @"(\.)", @"(\s)");

    //---------- content blocks ----------

    [Fact]
    public void Analyze_LongGeorgianParagraphWithSentences_CountsItAsContent()
    {
        PageQualityMetrics metrics = Analyze($"<p>{Words(10)}. {Words(10, 10)}.</p>");

        Assert.Equal(new PageQualityMetrics(ContentBlockWords, 0, ContentBlockWords, ContentBlockWords, 2),
            metrics);
    }

    [Fact]
    public void Analyze_SeveralContentBlocks_SumsThem()
    {
        PageQualityMetrics metrics = Analyze($"<p>{Words(ContentBlockWords)}.</p><div>{Words(16, 30)}!</div>");

        Assert.Equal(36, metrics.ContentWordsCount);
        Assert.Equal(2, metrics.ContentSentencesCount);
    }

    [Fact]
    public void Analyze_BlockShorterThanMinimum_IsNotContent()
    {
        PageQualityMetrics metrics = Analyze($"<p>{Words(PageQualityAnalyzer.MinContentBlockWords - 1)}.</p>");

        Assert.Equal(PageQualityAnalyzer.MinContentBlockWords - 1, metrics.TotalWordsCount);
        Assert.Equal(0, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_BlockOfMinimumLength_IsContent()
    {
        PageQualityMetrics metrics = Analyze($"<p>{Words(PageQualityAnalyzer.MinContentBlockWords)}.</p>");

        Assert.Equal(PageQualityAnalyzer.MinContentBlockWords, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_BlockWithoutSentenceFinisher_IsNotContent()
    {
        PageQualityMetrics metrics = Analyze($"<p>{Words(ContentBlockWords)}</p>");

        Assert.Equal(ContentBlockWords, metrics.TotalWordsCount);
        Assert.Equal(0, metrics.ContentWordsCount);
        Assert.Equal(0, metrics.ContentSentencesCount);
    }

    [Theory]
    [InlineData("nav")]
    [InlineData("header")]
    [InlineData("footer")]
    [InlineData("aside")]
    [InlineData("form")]
    [InlineData("menu")]
    public void Analyze_ParagraphInsideBoilerplateElement_IsNotContent(string element)
    {
        PageQualityMetrics metrics = Analyze($"<{element}><div><p>{Words(ContentBlockWords)}.</p></div></{element}>");

        Assert.Equal(ContentBlockWords, metrics.TotalWordsCount);
        Assert.Equal(0, metrics.ContentWordsCount);
    }

    [Theory]
    [InlineData("navigation")]
    [InlineData("Banner")]
    [InlineData("contentinfo")]
    [InlineData("complementary")]
    public void Analyze_ParagraphInsideBoilerplateRole_IsNotContent(string role)
    {
        PageQualityMetrics metrics = Analyze($"<div role=\"{role}\"><p>{Words(ContentBlockWords)}.</p></div>");

        Assert.Equal(0, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_ParagraphAfterBoilerplateElement_IsContent()
    {
        PageQualityMetrics metrics =
            Analyze($"<div><nav>{Words(3)}</nav><p>{Words(ContentBlockWords, 10)}.</p></div>");

        Assert.Equal(ContentBlockWords + 3, metrics.TotalWordsCount);
        Assert.Equal(ContentBlockWords, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_BlockOfLinks_IsNotContentAndCountsLinkWords()
    {
        string links = string.Concat(Enumerable.Range(0, 10).Select(i => $"<a href=\"/{i}\">{Words(2, i * 2)}</a> "));

        PageQualityMetrics metrics = Analyze($"<div>{links}.</div>");

        Assert.Equal(ContentBlockWords, metrics.TotalWordsCount);
        Assert.Equal(ContentBlockWords, metrics.LinkWordsCount);
        Assert.Equal(0, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_ParagraphWithFewLinks_IsContent()
    {
        PageQualityMetrics metrics =
            Analyze($"<p>{Words(ContentBlockWords)} <a href=\"/x\">{Words(2, 40)}</a>.</p>");

        Assert.Equal(2, metrics.LinkWordsCount);
        Assert.Equal(ContentBlockWords + 2, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_MostlyForeignBlock_IsNotContent()
    {
        string english = string.Join(' ', Enumerable.Range(0, 10).Select(i => $"word{i}"));

        PageQualityMetrics metrics = Analyze($"<p>{Words(ContentBlockWords)} {english}.</p>");

        Assert.Equal(30, metrics.TotalWordsCount);
        Assert.Equal(0, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_BlockWithFewForeignWords_CountsOnlyGeorgianWordsAsContent()
    {
        PageQualityMetrics metrics = Analyze($"<p>{Words(ContentBlockWords)} Microsoft Windows.</p>");

        Assert.Equal(22, metrics.TotalWordsCount);
        Assert.Equal(ContentBlockWords, metrics.ContentWordsCount);
    }

    //---------- text extraction ----------

    [Fact]
    public void Analyze_InlineTagsInsideParagraph_KeepItOneBlock()
    {
        PageQualityMetrics metrics =
            Analyze($"<p>{Words(5)} <i>{Words(5, 5)}</i> <span>{Words(5, 10)}</span> <b>{Words(5, 15)}</b>.</p>");

        Assert.Equal(ContentBlockWords, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_TagInsideWord_DoesNotSplitTheWord()
    {
        PageQualityMetrics metrics = Analyze("<p>სიტ<b>ყვა</b> მეორე</p>");

        Assert.Equal(2, metrics.TotalWordsCount);
    }

    [Fact]
    public void Analyze_LineBreaksInsideParagraph_KeepItOneBlockAndSeparateWords()
    {
        PageQualityMetrics metrics = Analyze($"<p>{Words(10)}<br>{Words(10, 10)}.</p>");

        Assert.Equal(ContentBlockWords, metrics.ContentWordsCount);
    }

    [Fact]
    public void Analyze_ScriptStyleAndTitle_AreIgnored()
    {
        PageQualityMetrics metrics = Analyze("<html><head><title>სათაური</title></head><body>" +
                                             "<script>var ა = 1;</script><style>.ბ{}</style>" +
                                             "<noscript>ჩართეთ</noscript><button>ღილაკი</button></body></html>",
            false);

        Assert.Equal(new PageQualityMetrics(0, 0, 0, 0, 0), metrics);
    }

    [Fact]
    public void Analyze_HtmlEntities_AreDecoded()
    {
        PageQualityMetrics metrics = Analyze("<p>ერთი&nbsp;ორი&amp;სამი</p>");

        Assert.Equal(3, metrics.TotalWordsCount);
    }

    [Fact]
    public void Analyze_HyphenatedWord_IsOneWord()
    {
        PageQualityMetrics metrics = Analyze("<p>ვინმე-ვინმე და ის</p>");

        Assert.Equal(3, metrics.TotalWordsCount);
    }

    [Fact]
    public void Analyze_RepeatedWords_CountsUniqueWordsOnce()
    {
        string text = string.Join(' ', Enumerable.Repeat("ერთი ორი", 10));

        PageQualityMetrics metrics = Analyze($"<p>{text}.</p>");

        Assert.Equal(ContentBlockWords, metrics.ContentWordsCount);
        Assert.Equal(2, metrics.ContentUniqueWordsCount);
    }

    [Fact]
    public void Analyze_EllipsisAtSentenceEnd_IsOneSentence()
    {
        PageQualityMetrics metrics = Analyze($"<p>{Words(ContentBlockWords)}...</p>");

        Assert.Equal(1, metrics.ContentSentencesCount);
    }

    [Fact]
    public void Analyze_DeeplyNestedHtml_DoesNotOverflowTheStack()
    {
        const int depth = 3000;
        var sb = new StringBuilder();
        sb.Insert(0, "<div>", depth);
        sb.Append("<p>" + Words(ContentBlockWords) + ".</p>");
        sb.Insert(sb.Length, "</div>", depth);

        PageQualityMetrics metrics = Analyze(sb.ToString());

        Assert.Equal(ContentBlockWords, metrics.ContentWordsCount);
    }

    private static PageQualityMetrics Analyze(string body, bool wrapInHtml = true)
    {
        var htmlDoc = new HtmlDocument();
        htmlDoc.LoadHtml(wrapInHtml ? "<html><body>" + body + "</body></html>" : body);
        return PageQualityAnalyzer.Analyze(htmlDoc.DocumentNode.SelectSingleNode("//html")!, Parameters);
    }

    //count ცალი განსხვავებული ქართული სიტყვა, first-ე სიტყვიდან დაწყებული
    private static string Words(int count, int first = 0)
    {
        return string.Join(' ',
            Enumerable.Range(first, count).Select(i =>
                "სიტყვა" + GeorgianAlphabet[i % GeorgianAlphabet.Length] +
                GeorgianAlphabet[i / GeorgianAlphabet.Length]));
    }
}
