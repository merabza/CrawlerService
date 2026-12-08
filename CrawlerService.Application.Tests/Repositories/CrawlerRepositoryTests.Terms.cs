using System.Collections.Generic;
using System.Linq;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.Terms;
using CrawlerServiceRoot.Domain.TermsByUrls;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CrawlerService.Application.Tests.Repositories;

public sealed partial class CrawlerRepositoryTests
{
    [Fact]
    public void CheckAddTermType_StoredType_ReturnsStoredTypeWithoutAddingNew()
    {
        TermType stored = SeedTermType("word");
        SeedTermType("number");

        TermType result = _repository.CheckAddTermType("word");

        Assert.Equal(stored.TtId, result.TtId);
        Assert.Equal(EntityState.Unchanged, _context.Entry(result).State);
    }

    [Fact]
    public void CheckAddTermType_NewType_AddsType()
    {
        SeedTermType("number");

        TermType result = _repository.CheckAddTermType("word");

        Assert.Equal("word", result.TtKey);
        Assert.Equal(EntityState.Added, _context.Entry(result).State);
    }

    [Fact]
    public void GetTerm_StoredText_ReturnsTerm()
    {
        TermType termType = SeedTermType("word");
        SeedTerm(termType, "ab");
        Term stored = SeedTerm(termType, "cd");

        Term? result = _repository.GetTerm("cd");

        Assert.NotNull(result);
        Assert.Equal(stored.TrmId, result.TrmId);
    }

    [Fact]
    public void GetTerm_UnknownText_ReturnsNull()
    {
        SeedTerm(SeedTermType("word"), "ab");

        Term? result = _repository.GetTerm("cd");

        Assert.Null(result);
    }

    [Fact]
    public void AddTerm_NewTerm_AddsTermWithGivenTextAndType()
    {
        TermType termType = _repository.CheckAddTermType("word");

        Term result = _repository.AddTerm("ab", termType);
        _repository.SaveChanges();

        Term stored = _context.Terms.AsNoTracking().Single();
        Assert.Equal(result.TrmId, stored.TrmId);
        Assert.Equal("ab", stored.TermText);
        Assert.Equal(termType.TtId, stored.TermTypeId);
    }

    [Fact]
    public void AddTerm_NewTerm_CountsOneChange()
    {
        TermType termType = SeedTermType("word");
        AddCountedChanges(MaxChangesCount - 1);

        _repository.AddTerm("ab", termType);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void AddTermByUrl_NewEntry_AddsEntryWithGivenValues()
    {
        TermsData data = SeedTermsData();
        Term term = _context.Terms.Single(t => t.TrmId == data.Term.TrmId);

        _repository.AddTermByUrl(data.Part.BpId, data.Url.UrlId, term, 3);
        _repository.SaveChanges();

        TermByUrl stored = _context.TermsByUrls.AsNoTracking().Single();
        Assert.Equal(data.Part.BpId, stored.BatchPartId);
        Assert.Equal(data.Url.UrlId, stored.UrlId);
        Assert.Equal(term.TrmId, stored.TermId);
        Assert.Equal(3, stored.Position);
    }

    [Fact]
    public void AddTermByUrl_NewEntry_CountsOneChange()
    {
        TermsData data = SeedTermsData();
        AddCountedChanges(MaxChangesCount - 1);

        _repository.AddTermByUrl(data.Part.BpId, data.Url.UrlId, data.Term, 3);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void GeTermByUrlEntry_MatchingEntry_ReturnsIt()
    {
        TermsData data = SeedTermsData();
        SeedPartiallyMatchingTermsByUrl(data);
        TermByUrl stored = SeedTermByUrl(data.Part, data.Url, data.Term, 2);

        TermByUrl? result = _repository.GeTermByUrlEntry(data.Part.BpId, data.Url.UrlId, 2);

        Assert.NotNull(result);
        Assert.Equal(stored.TbuId, result.TbuId);
    }

    [Fact]
    public void GeTermByUrlEntry_OnlyPartiallyMatchingEntries_ReturnsNull()
    {
        TermsData data = SeedTermsData();
        SeedPartiallyMatchingTermsByUrl(data);

        TermByUrl? result = _repository.GeTermByUrlEntry(data.Part.BpId, data.Url.UrlId, 2);

        Assert.Null(result);
    }

    [Fact]
    public void ClearTermsTail_StoredEntries_RemovesEntriesOfUrlInPartFromPosition()
    {
        TermsData data = SeedTermsData();
        TermByUrl position0 = SeedTermByUrl(data.Part, data.Url, data.Term, 0);
        TermByUrl position1 = SeedTermByUrl(data.Part, data.Url, data.Term, 1);
        SeedTermByUrl(data.Part, data.Url, data.Term, 2);
        SeedTermByUrl(data.Part, data.Url, data.Term, 3);
        TermByUrl otherUrlEntry = SeedTermByUrl(data.Part, data.OtherUrl, data.Term, 2);
        TermByUrl otherPartEntry = SeedTermByUrl(data.OtherPart, data.Url, data.Term, 2);

        _repository.ClearTermsTail(data.Part.BpId, data.Url.UrlId, 2);
        _repository.SaveChanges();

        List<int> expected = [position0.TbuId, position1.TbuId, otherUrlEntry.TbuId, otherPartEntry.TbuId];
        Assert.Equal(expected, _context.TermsByUrls.AsNoTracking().OrderBy(t => t.TbuId).Select(t => t.TbuId));
    }

    [Fact]
    public void EditTermByUrl_DetachedEntry_PersistsNewTerm()
    {
        TermsData data = SeedTermsData();
        TermByUrl entry = SeedTermByUrl(data.Part, data.Url, data.Term, 0);

        _repository.EditTermByUrl(entry, data.OtherTerm);
        _repository.SaveChanges();

        Assert.Same(data.OtherTerm, entry.TermNavigation);
        Assert.Equal(data.OtherTerm.TrmId, _context.TermsByUrls.AsNoTracking().Single().TermId);
    }

    [Fact]
    public void EditTermByUrl_Entry_CountsOneChange()
    {
        TermsData data = SeedTermsData();
        TermByUrl entry = SeedTermByUrl(data.Part, data.Url, data.Term, 0);
        AddCountedChanges(MaxChangesCount - 1);

        _repository.EditTermByUrl(entry, data.OtherTerm);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void GetTermsCount_StoredTerms_ReturnsTheirNumber()
    {
        TermType termType = SeedTermType("word");
        SeedTerm(termType, "ab");
        SeedTerm(termType, "cd");
        SeedTerm(termType, "ef");

        long result = _repository.GetTermsCount();

        Assert.Equal(3, result);
    }

    private TermType SeedTermType(string termTypeKey)
    {
        return Seed(new TermType { TtKey = termTypeKey });
    }

    private Term SeedTerm(TermType termType, string termText)
    {
        return Seed(new Term { TermText = termText, TermTypeId = termType.TtId });
    }

    private TermByUrl SeedTermByUrl(BatchPart batchPart, UrlModel url, Term term, int position)
    {
        return Seed(new TermByUrl
        {
            BatchPartId = batchPart.BpId, UrlId = url.UrlId, TermId = term.TrmId, Position = position
        });
    }

    //Every stored entry differs from (Part, Url, position 2) in exactly one value
    private void SeedPartiallyMatchingTermsByUrl(TermsData data)
    {
        SeedTermByUrl(data.OtherPart, data.Url, data.Term, 2);
        SeedTermByUrl(data.Part, data.OtherUrl, data.Term, 2);
        SeedTermByUrl(data.Part, data.Url, data.Term, 3);
    }

    private TermsData SeedTermsData()
    {
        TwoBatchesData batches = SeedTwoBatches();
        TermType termType = SeedTermType("word");
        return new TermsData
        {
            Part = batches.Part,
            OtherPart = batches.OtherPartOfBatch,
            Url = SeedUrl("/url", batches.Host, batches.Extension, batches.Scheme, true),
            OtherUrl = SeedUrl("/other-url", batches.Host, batches.Extension, batches.Scheme, true),
            Term = SeedTerm(termType, "ab"),
            OtherTerm = SeedTerm(termType, "cd")
        };
    }

    private sealed class TermsData
    {
        public required BatchPart Part { get; init; }
        public required BatchPart OtherPart { get; init; }
        public required UrlModel Url { get; init; }
        public required UrlModel OtherUrl { get; init; }
        public required Term Term { get; init; }
        public required Term OtherTerm { get; init; }
    }
}
