using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.SchemeModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CrawlerService.Application.Tests.Repositories;

public sealed partial class CrawlerRepositoryTests
{
    [Fact]
    public void CheckAddHostName_StoredHost_ReturnsStoredHostWithoutAddingNew()
    {
        HostModel stored = SeedHost("site.ge");
        SeedHost("other.ge");

        HostModel result = _repository.CheckAddHostName("site.ge");

        Assert.Equal(stored.HostId, result.HostId);
        Assert.Equal(EntityState.Unchanged, _context.Entry(result).State);
    }

    [Fact]
    public void CheckAddHostName_NewHost_AddsHost()
    {
        SeedHost("other.ge");

        HostModel result = _repository.CheckAddHostName("site.ge");

        Assert.Equal("site.ge", result.HostName);
        Assert.Equal(EntityState.Added, _context.Entry(result).State);
    }

    [Fact]
    public void CheckAddHostName_NewHost_CountsOneChange()
    {
        AddCountedChanges(MaxChangesCount - 1);

        _repository.CheckAddHostName("site.ge");

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void CheckAddHostName_StoredHost_DoesNotCountChange()
    {
        SeedHost("site.ge");
        AddCountedChanges(MaxChangesCount - 1);

        _repository.CheckAddHostName("site.ge");

        Assert.False(_repository.NeedSaveChanges());
    }

    [Fact]
    public void CheckAddExtensionName_StoredExtension_ReturnsStoredExtensionWithoutAddingNew()
    {
        ExtensionModel stored = SeedExtension(".html");
        SeedExtension(".php");

        ExtensionModel result = _repository.CheckAddExtensionName(".html");

        Assert.Equal(stored.ExtId, result.ExtId);
        Assert.Equal(EntityState.Unchanged, _context.Entry(result).State);
    }

    [Fact]
    public void CheckAddExtensionName_NewExtension_AddsExtension()
    {
        SeedExtension(".php");

        ExtensionModel result = _repository.CheckAddExtensionName(".html");

        Assert.Equal(".html", result.ExtName);
        Assert.Equal(EntityState.Added, _context.Entry(result).State);
    }

    [Fact]
    public void CheckAddExtensionName_UnsavedExtensionInOtherCase_ReturnsItWithoutAddingNew()
    {
        ExtensionModel pending = _repository.CheckAddExtensionName(".TLOfficial");

        ExtensionModel result = _repository.CheckAddExtensionName(".tlofficial");

        Assert.Same(pending, result);
        Assert.Single(_context.Extensions.Local);
    }

    [Fact]
    public void CheckAddExtensionName_NewExtension_CountsOneChange()
    {
        AddCountedChanges(MaxChangesCount - 1);

        _repository.CheckAddExtensionName(".html");

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void CheckAddExtensionName_StoredExtension_DoesNotCountChange()
    {
        SeedExtension(".html");
        AddCountedChanges(MaxChangesCount - 1);

        _repository.CheckAddExtensionName(".html");

        Assert.False(_repository.NeedSaveChanges());
    }

    [Fact]
    public void CheckAddSchemeName_StoredScheme_ReturnsStoredSchemeWithoutAddingNew()
    {
        SchemeModel stored = SeedScheme("https");
        SeedScheme("http");

        SchemeModel result = _repository.CheckAddSchemeName("https");

        Assert.Equal(stored.SchId, result.SchId);
        Assert.Equal(EntityState.Unchanged, _context.Entry(result).State);
    }

    [Fact]
    public void CheckAddSchemeName_NewScheme_AddsScheme()
    {
        SeedScheme("http");

        SchemeModel result = _repository.CheckAddSchemeName("https");

        Assert.Equal("https", result.SchName);
        Assert.Equal(EntityState.Added, _context.Entry(result).State);
    }

    [Fact]
    public void CheckAddSchemeName_NewScheme_CountsOneChange()
    {
        AddCountedChanges(MaxChangesCount - 1);

        _repository.CheckAddSchemeName("https");

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void CheckAddSchemeName_StoredScheme_DoesNotCountChange()
    {
        SeedScheme("https");
        AddCountedChanges(MaxChangesCount - 1);

        _repository.CheckAddSchemeName("https");

        Assert.False(_repository.NeedSaveChanges());
    }

    [Fact]
    public void GetHostId_StoredHost_ReturnsItsId()
    {
        SeedHost("other.ge");
        HostModel stored = SeedHost("site.ge");

        int result = _repository.GetHostId("site.ge");

        Assert.Equal(stored.HostId, result);
    }

    [Fact]
    public void GetHostId_UnknownHost_ReturnsZero()
    {
        SeedHost("other.ge");

        int result = _repository.GetHostId("site.ge");

        Assert.Equal(0, result);
    }

    [Fact]
    public void GetExtensionId_StoredExtension_ReturnsItsId()
    {
        SeedExtension(".php");
        ExtensionModel stored = SeedExtension(".html");

        int result = _repository.GetExtensionId(".html");

        Assert.Equal(stored.ExtId, result);
    }

    [Fact]
    public void GetExtensionId_UnknownExtension_ReturnsZero()
    {
        SeedExtension(".php");

        int result = _repository.GetExtensionId(".html");

        Assert.Equal(0, result);
    }

    [Fact]
    public void GetSchemeId_StoredScheme_ReturnsItsId()
    {
        SeedScheme("http");
        SchemeModel stored = SeedScheme("https");

        int result = _repository.GetSchemeId("https");

        Assert.Equal(stored.SchId, result);
    }

    [Fact]
    public void GetSchemeId_UnknownScheme_ReturnsZero()
    {
        SeedScheme("http");

        int result = _repository.GetSchemeId("https");

        Assert.Equal(0, result);
    }
}
