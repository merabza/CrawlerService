using System;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.Terms;
using CrawlerServiceRoot.Domain.TermsByUrls;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed partial class BatchPartRunnerTests
{
    private const string RepeatedWord = "სიტყვა";

    [Fact]
    public async Task RunBatchPart_CollectTextsPage_SavesTermsInPageOrder()
    {
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        TermByUrlRecord[] expectedTerms =
        [
            new(PageId, "<s>", 0), new(PageId, FirstWord, 1), new(PageId, SecondWord, 2), new(PageId, ".", 3),
            new(PageId, "</s>", 4)
        ];
        Assert.Equal(expectedTerms, _ctx.Repository.AddedTermsByUrl);
    }

    [Fact]
    public async Task RunBatchPart_CollectTextsPage_ClearsTermsTailAfterLastPosition()
    {
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Repository.Mock.Verify(r => r.ClearTermsTail(BatchPartId, PageId, PageTermsCount), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_CountWordsPage_SavesNoTerms()
    {
        AllowAllRobotsInBase();
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CountWords, SavedPage());

        _ctx.Repository.Mock.Verify(r => r.AddTerm(It.IsAny<string>(), It.IsAny<TermType>()), Times.Never);
        _ctx.Repository.Mock.Verify(r => r.ClearTermsTail(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_NewTermTypes_DoNotLookUpTermsInBase()
    {
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Repository.Mock.Verify(r => r.GetTerm(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RunBatchPart_SavedTermTypes_LookUpTermsInBase()
    {
        SaveAllTermTypes();
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Repository.Mock.Verify(r => r.GetTerm(FirstWord), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_TermInBase_IsNotAddedAgain()
    {
        SaveAllTermTypes();
        SaveTerm(FirstWord, ETermType.Word);
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.DoesNotContain(_ctx.Repository.AddedTerms, t => t.TermText == FirstWord);
    }

    [Fact]
    public async Task RunBatchPart_TermInBase_IsLinkedToPage()
    {
        SaveAllTermTypes();
        SaveTerm(FirstWord, ETermType.Word);
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Contains(new TermByUrlRecord(PageId, FirstWord, 1), _ctx.Repository.AddedTermsByUrl);
    }

    [Fact]
    public async Task RunBatchPart_TermAlreadyLinkedAtPosition_EditsExistingLink()
    {
        SaveAllTermTypes();
        Term term = SaveTerm(FirstWord, ETermType.Word);
        var termByUrl = new TermByUrl { TbuId = 70, BatchPartId = BatchPartId, UrlId = PageId, Position = 1 };
        _ctx.Repository.SavedTermsByUrls[(PageId, 1)] = termByUrl;
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Repository.Mock.Verify(r => r.EditTermByUrl(termByUrl, term), Times.Once);
        Assert.DoesNotContain(_ctx.Repository.AddedTermsByUrl, t => t.Position == 1);
    }

    [Fact]
    public async Task RunBatchPart_RepeatedWord_AddsTermOnce()
    {
        SaveAllTermTypes();
        _ctx.Http.Respond(PageUrl,
            () => FakeResponses.Ok($"<html><body><p>{RepeatedWord} {RepeatedWord}</p></body></html>"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Single(_ctx.Repository.AddedTerms, t => t.TermText == RepeatedWord);
    }

    [Fact]
    public async Task RunBatchPart_RepeatedWord_IsLinkedAtEveryPosition()
    {
        SaveAllTermTypes();
        _ctx.Http.Respond(PageUrl,
            () => FakeResponses.Ok($"<html><body><p>{RepeatedWord} {RepeatedWord}</p></body></html>"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal([1, 2],
            _ctx.Repository.AddedTermsByUrl.Where(t => t.TermText == RepeatedWord).Select(t => t.Position));
    }

    [Fact]
    public async Task RunBatchPart_TermTypes_AreResolvedOncePerType()
    {
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Repository.Mock.Verify(r => r.CheckAddTermType(nameof(ETermType.Word)), Times.Once);
    }

    [Fact]
    public async Task RunBatchPart_WhitespaceTerm_IsSkippedButKeepsItsPosition()
    {
        //with a space as punctuation the page yields the terms <s>, გამარჯობა, " ", მსოფლიო, ".", </s>
        _ctx.ParseParameters.PunctuationsRegex = "( )";
        RespondHtml(PageUrl);

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal([0, 1, 3, 4, 5], _ctx.Repository.AddedTermsByUrl.Select(t => t.Position));
    }

    [Fact]
    public async Task RunBatchPart_TermSavingFails_CreatesNoAnalysisRecord()
    {
        RespondHtml(PageUrl);
        _ctx.Repository.Mock.Setup(r => r.AddTerm(FirstWord, It.IsAny<TermType>()))
            .Throws(new InvalidOperationException("Term table is locked"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.DoesNotContain(_ctx.Repository.AnalysisRecords, r => r.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task RunBatchPart_TermSavingFails_CreatesUnprocessableContentRecord()
    {
        RespondHtml(PageUrl);
        _ctx.Repository.Mock.Setup(r => r.AddTerm(FirstWord, It.IsAny<TermType>()))
            .Throws(new InvalidOperationException("Term table is locked"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        Assert.Equal(new AnalysisRecord(BatchPartId, PageId, HttpStatusCode.UnprocessableContent),
            Assert.Single(_ctx.Repository.AnalysisRecords));
    }

    [Fact]
    public async Task RunBatchPart_TermSavingFails_LogsTermError()
    {
        RespondHtml(PageUrl);
        _ctx.Repository.Mock.Setup(r => r.AddTerm(FirstWord, It.IsAny<TermType>()))
            .Throws(new InvalidOperationException("Term table is locked"));

        await RunPortionAsync(ECrawlMode.CollectTexts, SavedPage());

        _ctx.Logger.VerifyLogged(LogLevel.Error, $"Error occurred executing TrySaveTerm for {FirstWord}",
            Times.Once());
    }

    private void SaveAllTermTypes()
    {
        foreach (ETermType termType in Enum.GetValues<ETermType>())
        {
            string termTypeKey = termType.ToString();
            _ctx.Repository.TermTypes[termTypeKey] = new TermType { TtId = 100 + (int)termType, TtKey = termTypeKey };
        }
    }

    private Term SaveTerm(string termText, ETermType termType)
    {
        var term = new Term
        {
            TrmId = 200, TermText = termText, TermTypeNavigation = _ctx.Repository.TermTypes[termType.ToString()]
        };
        _ctx.Repository.SavedTerms[termText] = term;
        return term;
    }
}
