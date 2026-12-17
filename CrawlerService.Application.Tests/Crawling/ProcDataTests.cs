using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CrawlerService.Application.Crawling;
using CrawlerService.Application.RobotsTxt;
using CrawlerService.Application.RobotsTxt.Enums;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.Terms;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlModels;
using Xunit;

namespace CrawlerService.Application.Tests.Crawling;

public sealed class ProcDataTests
{
    //mirrors the private ProcData.MaxCacheRecordCount
    private const int MaxCacheRecordCount = 10000;

    private const int HostId = 3;
    private const string SchemeName = "https";
    private const string ExtensionName = ".html";
    private const string HostName = "example.ge";
    private const string FolderAddress = "https://example.ge/news/";
    private const string TermTypeKey = "Word";
    private const string TermText = "სიტყვა";

    private readonly ProcData _sut = new();

    [Fact]
    public void GetUrlByName_UnknownName_ReturnsNull()
    {
        // Act
        UrlModel? result = _sut.GetUrlByName(CreateUrl(42).UrlName);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void AddUrl_NewUrl_IsReturnedByName()
    {
        // Arrange
        UrlModel url = CreateUrl(42);

        // Act
        _sut.AddUrl(url);

        // Assert
        Assert.Same(url, _sut.GetUrlByName(url.UrlName));
    }

    [Fact]
    public void AddUrl_UrlWithCachedName_ReplacesCachedUrl()
    {
        // Arrange
        UrlModel newUrl = CreateUrl(42);
        _sut.AddUrl(CreateUrl(42));

        // Act
        _sut.AddUrl(newUrl);

        // Assert
        Assert.Same(newUrl, _sut.GetUrlByName(newUrl.UrlName));
    }

    [Fact]
    public void AddUrl_UrlsWithSameHashCode_KeepsBothUrls()
    {
        // Arrange
        UrlModel firstUrl = CreateUrl(42);
        UrlModel secondUrl = new() { UrlName = "https://example.ge/other.html", UrlHashCode = firstUrl.UrlHashCode };

        // Act
        _sut.AddUrl(firstUrl);
        _sut.AddUrl(secondUrl);

        // Assert
        Assert.Same(firstUrl, _sut.GetUrlByName(firstUrl.UrlName));
        Assert.Same(secondUrl, _sut.GetUrlByName(secondUrl.UrlName));
    }

    [Fact]
    public void GetSchemeByName_UnknownScheme_ReturnsNull()
    {
        // Act
        SchemeModel? result = _sut.GetSchemeByName(SchemeName);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void AddScheme_NewScheme_IsReturnedByName()
    {
        // Arrange
        var scheme = new SchemeModel { SchName = SchemeName };

        // Act
        _sut.AddScheme(scheme);

        // Assert
        Assert.Same(scheme, _sut.GetSchemeByName(SchemeName));
    }

    [Fact]
    public void AddScheme_SchemeWithCachedName_KeepsFirstScheme()
    {
        // Arrange
        var firstScheme = new SchemeModel { SchName = SchemeName };
        _sut.AddScheme(firstScheme);

        // Act
        _sut.AddScheme(new SchemeModel { SchName = SchemeName });

        // Assert
        Assert.Same(firstScheme, _sut.GetSchemeByName(SchemeName));
    }

    [Fact]
    public void GetExtensionByName_UnknownExtension_ReturnsNull()
    {
        // Act
        ExtensionModel? result = _sut.GetExtensionByName(ExtensionName);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void AddExtension_NewExtension_IsReturnedByName()
    {
        // Arrange
        var extension = new ExtensionModel { ExtName = ExtensionName };

        // Act
        _sut.AddExtension(extension);

        // Assert
        Assert.Same(extension, _sut.GetExtensionByName(ExtensionName));
    }

    [Fact]
    public void AddExtension_ExtensionWithCachedName_KeepsFirstExtension()
    {
        // Arrange
        var firstExtension = new ExtensionModel { ExtName = ExtensionName };
        _sut.AddExtension(firstExtension);

        // Act
        _sut.AddExtension(new ExtensionModel { ExtName = ExtensionName });

        // Assert
        Assert.Same(firstExtension, _sut.GetExtensionByName(ExtensionName));
    }

    [Fact]
    public void GetExtensionByName_NameInOtherCase_ReturnsCachedExtension()
    {
        // Arrange
        var extension = new ExtensionModel { ExtName = ".TLOfficial" };
        _sut.AddExtension(extension);

        // Act
        ExtensionModel? result = _sut.GetExtensionByName(".tlofficial");

        // Assert
        Assert.Same(extension, result);
    }

    [Fact]
    public void GetHostByName_UnknownHost_ReturnsNull()
    {
        // Act
        HostModel? result = _sut.GetHostByName(HostName);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void AddHost_NewHost_IsReturnedByName()
    {
        // Arrange
        var host = new HostModel { HostName = HostName };

        // Act
        _sut.AddHost(host);

        // Assert
        Assert.Same(host, _sut.GetHostByName(HostName));
    }

    [Fact]
    public void AddHost_HostWithCachedName_KeepsFirstHost()
    {
        // Arrange
        var firstHost = new HostModel { HostName = HostName };
        _sut.AddHost(firstHost);

        // Act
        _sut.AddHost(new HostModel { HostName = HostName });

        // Assert
        Assert.Same(firstHost, _sut.GetHostByName(HostName));
    }

    [Fact]
    public void GetPseudoFolderByAddress_UnknownAddress_ReturnsNull()
    {
        // Act
        PseudoFolder? result = _sut.GetPseudoFolderByAddress(FolderAddress);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void AddPseudoFolder_NewFolder_IsReturnedByAddress()
    {
        // Arrange
        var pseudoFolder = new PseudoFolder { FolderPath = "/news/" };

        // Act
        _sut.AddPseudoFolder(FolderAddress, pseudoFolder);

        // Assert
        Assert.Same(pseudoFolder, _sut.GetPseudoFolderByAddress(FolderAddress));
    }

    [Fact]
    public void AddPseudoFolder_FolderWithCachedAddress_KeepsFirstFolder()
    {
        // Arrange
        var firstPseudoFolder = new PseudoFolder { FolderPath = "/news/" };
        _sut.AddPseudoFolder(FolderAddress, firstPseudoFolder);

        // Act
        _sut.AddPseudoFolder(FolderAddress, new PseudoFolder { FolderPath = "/news/" });

        // Assert
        Assert.Same(firstPseudoFolder, _sut.GetPseudoFolderByAddress(FolderAddress));
    }

    [Fact]
    public void GetTermTypeByKey_UnknownKey_ReturnsNull()
    {
        // Act
        TermType? result = _sut.GetTermTypeByKey(TermTypeKey);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void AddTermType_NewTermType_IsReturnedByKey()
    {
        // Arrange
        var termType = new TermType { TtKey = TermTypeKey };

        // Act
        _sut.AddTermType(termType);

        // Assert
        Assert.Same(termType, _sut.GetTermTypeByKey(TermTypeKey));
    }

    [Fact]
    public void AddTermType_TermTypeWithCachedKey_KeepsFirstTermType()
    {
        // Arrange
        var firstTermType = new TermType { TtKey = TermTypeKey };
        _sut.AddTermType(firstTermType);

        // Act
        _sut.AddTermType(new TermType { TtKey = TermTypeKey });

        // Assert
        Assert.Same(firstTermType, _sut.GetTermTypeByKey(TermTypeKey));
    }

    [Fact]
    public void GetTermByName_UnknownTerm_ReturnsNull()
    {
        // Act
        Term? result = _sut.GetTermByName(TermText);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void AddTerm_NewTerm_IsReturnedByText()
    {
        // Arrange
        var term = new Term { TermText = TermText };

        // Act
        _sut.AddTerm(term);

        // Assert
        Assert.Same(term, _sut.GetTermByName(TermText));
    }

    [Fact]
    public void AddTerm_TermWithCachedText_KeepsFirstTerm()
    {
        // Arrange
        var firstTerm = new Term { TermText = TermText };
        _sut.AddTerm(firstTerm);

        // Act
        _sut.AddTerm(new Term { TermText = TermText });

        // Assert
        Assert.Same(firstTerm, _sut.GetTermByName(TermText));
    }

    [Fact]
    public void GetRobots_HostNotCached_ReturnsNull()
    {
        // Act
        Robots? result = _sut.GetRobots(HostId);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void SetRobotsCache_NewHost_CachesRobots()
    {
        // Arrange
        Robots robots = CreateRobots();

        // Act
        _sut.SetRobotsCache(HostId, robots);

        // Assert
        Assert.Same(robots, _sut.GetRobots(HostId));
    }

    [Fact]
    public void SetRobotsCache_HostAlreadyCached_ReplacesRobots()
    {
        // Arrange
        Robots newRobots = CreateRobots();
        _sut.SetRobotsCache(HostId, CreateRobots());

        // Act
        _sut.SetRobotsCache(HostId, newRobots);

        // Assert
        Assert.Same(newRobots, _sut.GetRobots(HostId));
    }

    [Fact]
    public void SetRobotsCache_NullForHostWithRobots_ReplacesRobotsWithNull()
    {
        // Arrange
        _sut.SetRobotsCache(HostId, CreateRobots());

        // Act
        _sut.SetRobotsCache(HostId, null);

        // Assert
        Assert.Null(_sut.GetRobots(HostId));
    }

    [Fact]
    public void IsHostCachedInRobotsDictionary_HostNotCached_ReturnsFalse()
    {
        // Act
        bool result = _sut.IsHostCachedInRobotsDictionary(HostId);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void IsHostCachedInRobotsDictionary_HostCachedWithRobots_ReturnsTrue()
    {
        // Arrange
        _sut.SetRobotsCache(HostId, CreateRobots());

        // Act
        bool result = _sut.IsHostCachedInRobotsDictionary(HostId);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void IsHostCachedInRobotsDictionary_HostCachedWithoutRobotsTxt_ReturnsTrue()
    {
        // Arrange
        _sut.SetRobotsCache(HostId, null);

        // Act
        bool result = _sut.IsHostCachedInRobotsDictionary(HostId);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void IsHostCachedInRobotsDictionary_OtherHostCached_ReturnsFalse()
    {
        // Arrange
        _sut.SetRobotsCache(HostId + 1, CreateRobots());

        // Act
        bool result = _sut.IsHostCachedInRobotsDictionary(HostId);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public void GetNewStateId_FirstCall_ReturnsOne()
    {
        // Act
        int result = _sut.GetNewStateId();

        // Assert
        Assert.Equal(1, result);
    }

    [Fact]
    public void GetNewStateId_RepeatedCalls_ReturnsConsecutiveIds()
    {
        // Arrange
        _sut.GetNewStateId();
        _sut.GetNewStateId();

        // Act
        int result = _sut.GetNewStateId();

        // Assert
        Assert.Equal(3, result);
    }

    [Fact]
    public void GetNewStateId_ConcurrentCalls_ReturnsUniqueIds()
    {
        // Arrange
        const int callsCount = 1000;
        var stateIds = new ConcurrentBag<int>();

        // Act
        Parallel.For(0, callsCount, _ => stateIds.Add(_sut.GetNewStateId()));

        // Assert
        Assert.Equal(Enumerable.Range(1, callsCount), stateIds.Order());
    }

    [Fact]
    public void NeedsToReduceCache_EmptyCaches_ReturnsFalse()
    {
        // Act
        bool result = _sut.NeedsToReduceCache();

        // Assert
        Assert.False(result);
    }

    [Theory]
    [InlineData(nameof(ProcData.AddUrl))]
    [InlineData(nameof(ProcData.AddTerm))]
    [InlineData(nameof(ProcData.AddPseudoFolder))]
    public void NeedsToReduceCache_CheckedCacheAtLimit_ReturnsFalse(string cacheName)
    {
        // Arrange
        FillCache(cacheName, MaxCacheRecordCount);

        // Act
        bool result = _sut.NeedsToReduceCache();

        // Assert
        Assert.False(result);
    }

    [Theory]
    [InlineData(nameof(ProcData.AddUrl))]
    [InlineData(nameof(ProcData.AddTerm))]
    [InlineData(nameof(ProcData.AddPseudoFolder))]
    public void NeedsToReduceCache_CheckedCacheOverLimit_ReturnsTrue(string cacheName)
    {
        // Arrange
        FillCache(cacheName, MaxCacheRecordCount + 1);

        // Act
        bool result = _sut.NeedsToReduceCache();

        // Assert
        Assert.True(result);
    }

    [Theory]
    [InlineData(nameof(ProcData.AddScheme))]
    [InlineData(nameof(ProcData.AddExtension))]
    [InlineData(nameof(ProcData.AddHost))]
    [InlineData(nameof(ProcData.AddTermType))]
    public void NeedsToReduceCache_UncheckedCacheOverLimit_ReturnsFalse(string cacheName)
    {
        // Arrange
        FillCache(cacheName, MaxCacheRecordCount + 1);

        // Act
        bool result = _sut.NeedsToReduceCache();

        // Assert
        Assert.False(result);
    }

    [Theory]
    [InlineData(nameof(ProcData.AddUrl))]
    [InlineData(nameof(ProcData.AddScheme))]
    [InlineData(nameof(ProcData.AddExtension))]
    [InlineData(nameof(ProcData.AddHost))]
    [InlineData(nameof(ProcData.AddTermType))]
    [InlineData(nameof(ProcData.AddTerm))]
    [InlineData(nameof(ProcData.AddPseudoFolder))]
    public void ReduceCache_CacheOverLimit_ClearsCache(string cacheName)
    {
        // Arrange
        FillCache(cacheName, MaxCacheRecordCount + 1);

        // Act
        _sut.ReduceCache();

        // Assert
        Assert.False(IsFirstRecordCached(cacheName));
    }

    [Theory]
    [InlineData(nameof(ProcData.AddUrl))]
    [InlineData(nameof(ProcData.AddScheme))]
    [InlineData(nameof(ProcData.AddExtension))]
    [InlineData(nameof(ProcData.AddHost))]
    [InlineData(nameof(ProcData.AddTermType))]
    [InlineData(nameof(ProcData.AddTerm))]
    [InlineData(nameof(ProcData.AddPseudoFolder))]
    public void ReduceCache_CacheAtLimit_KeepsCache(string cacheName)
    {
        // Arrange
        FillCache(cacheName, MaxCacheRecordCount);

        // Act
        _sut.ReduceCache();

        // Assert
        Assert.True(IsFirstRecordCached(cacheName));
    }

    [Fact]
    public void ReduceCache_AfterClearingOverfilledCache_NoLongerNeedsToReduceCache()
    {
        // Arrange
        FillCache(nameof(ProcData.AddUrl), MaxCacheRecordCount + 1);

        // Act
        _sut.ReduceCache();

        // Assert
        Assert.False(_sut.NeedsToReduceCache());
    }

    private void FillCache(string cacheName, int recordsCount)
    {
        for (int i = 0; i < recordsCount; i++)
        {
            AddRecord(cacheName, i);
        }
    }

    private void AddRecord(string cacheName, int index)
    {
        string key = Key(index);
        switch (cacheName)
        {
            case nameof(ProcData.AddUrl):
                _sut.AddUrl(CreateUrl(index));
                break;
            case nameof(ProcData.AddScheme):
                _sut.AddScheme(new SchemeModel { SchName = key });
                break;
            case nameof(ProcData.AddExtension):
                _sut.AddExtension(new ExtensionModel { ExtName = key });
                break;
            case nameof(ProcData.AddHost):
                _sut.AddHost(new HostModel { HostName = key });
                break;
            case nameof(ProcData.AddTermType):
                _sut.AddTermType(new TermType { TtKey = key });
                break;
            case nameof(ProcData.AddTerm):
                _sut.AddTerm(new Term { TermText = key });
                break;
            case nameof(ProcData.AddPseudoFolder):
                _sut.AddPseudoFolder(key, new PseudoFolder { FolderPath = key });
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(cacheName), cacheName, "Unknown cache");
        }
    }

    private bool IsFirstRecordCached(string cacheName)
    {
        string key = Key(0);
        return cacheName switch
        {
            nameof(ProcData.AddUrl) => _sut.GetUrlByName(CreateUrl(0).UrlName) is not null,
            nameof(ProcData.AddScheme) => _sut.GetSchemeByName(key) is not null,
            nameof(ProcData.AddExtension) => _sut.GetExtensionByName(key) is not null,
            nameof(ProcData.AddHost) => _sut.GetHostByName(key) is not null,
            nameof(ProcData.AddTermType) => _sut.GetTermTypeByKey(key) is not null,
            nameof(ProcData.AddTerm) => _sut.GetTermByName(key) is not null,
            nameof(ProcData.AddPseudoFolder) => _sut.GetPseudoFolderByAddress(key) is not null,
            _ => throw new ArgumentOutOfRangeException(nameof(cacheName), cacheName, "Unknown cache")
        };
    }

    private static string Key(int index)
    {
        return "record" + index.ToString(CultureInfo.InvariantCulture);
    }

    private static UrlModel CreateUrl(int hashCode)
    {
        return new UrlModel
        {
            UrlName = "https://example.ge/page" + hashCode.ToString(CultureInfo.InvariantCulture) + ".html",
            UrlHashCode = hashCode
        };
    }

    private static Robots CreateRobots()
    {
        return new Robots([], [], [], [], false, false, false, AllowRuleImplementation.MoreSpecific);
    }
}
