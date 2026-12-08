using System;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.Tests.Runner;
using CrawlerServiceRoot.Domain.TermTypes;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

//TrySaveTerm is tested directly because ParseOnePageState never yields paragraph terms
public sealed partial class BatchPartRunnerTests
{
    [Theory]
    [InlineData(ETermType.ParagraphStart, null, "<p>")]
    [InlineData(ETermType.ParagraphFinish, null, "</p>")]
    [InlineData(ETermType.StatementStart, null, "<s>")]
    [InlineData(ETermType.StatementFinish, null, "</s>")]
    [InlineData(ETermType.Word, RepeatedWord, RepeatedWord)]
    [InlineData(ETermType.ForeignWord, "word", "word")]
    [InlineData(ETermType.Punctuation, ",", ",")]
    public void TrySaveTerm_TermType_LinksTermTextToUrl(ETermType termType, string? termContext,
        string expectedTermText)
    {
        _ctx.CreateRunner().TrySaveTerm(_ctx.Repository.Object, termType, termContext, PageId, BatchPartId, 3);

        Assert.Equal(new TermByUrlRecord(PageId, expectedTermText, 3), Assert.Single(_ctx.Repository.AddedTermsByUrl));
    }

    [Fact]
    public void TrySaveTerm_WhitespaceContext_SavesNothing()
    {
        _ctx.CreateRunner().TrySaveTerm(_ctx.Repository.Object, ETermType.Word, "  ", PageId, BatchPartId, 0);

        _ctx.Repository.Mock.Verify(r => r.AddTerm(It.IsAny<string>(), It.IsAny<TermType>()), Times.Never);
        Assert.Empty(_ctx.Repository.AddedTermsByUrl);
    }

    [Fact]
    public void TrySaveTerm_UnknownTermType_ThrowsExceptionWithTermContext()
    {
        BatchPartRunner runner = _ctx.CreateRunner();

        var exception = Assert.Throws<Exception>(() =>
            runner.TrySaveTerm(_ctx.Repository.Object, (ETermType)99, "context", PageId, BatchPartId, 0));

        Assert.Equal("Error occurred executing TrySaveTerm for context", exception.Message);
        Assert.IsType<ArgumentOutOfRangeException>(exception.InnerException);
    }
}
