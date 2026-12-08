using System;
using System.Collections.Generic;
using System.Linq;
using CrawlerService.Application.Repositories;
using CrawlerServiceDbPart.Db;
using CrawlerServiceRoot.Application.Abstractions;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.HostsByBatches;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Repositories;

//The repository works on the real CrawlerDbContext backed by an in-memory SQLite database, so the EF Core
//queries are translated to SQL and executed. Test data is saved with a separate context (see Seed), so the
//repository's context starts every test without tracked entities, like a fresh request scope.
public sealed partial class CrawlerRepositoryTests : IDisposable
{
    //Mirrors CrawlerRepository.MaxChangesCount: NeedSaveChanges becomes true at this number of counted changes
    private const int MaxChangesCount = 100000;

    private const string SaveErrorMessage =
        "Error occurred executing SaveChangesWithTransaction. See inner exception for details.";

    private const string SaveErrorLogMessage = "Error occurred executing SaveChangesWithTransaction.";

    private static readonly DateTime FirstCreated = new(2026, 1, 10, 8, 0, 0, DateTimeKind.Local);
    private static readonly DateTime SecondCreated = new(2026, 1, 11, 8, 0, 0, DateTimeKind.Local);
    private static readonly DateTime ThirdCreated = new(2026, 1, 12, 8, 0, 0, DateTimeKind.Local);

    private readonly SqliteConnection _connection;
    private readonly CrawlerDbContext _context;
    private readonly CrawlerRepository _repository;

    public CrawlerRepositoryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        _context = CreateContext();
        _context.Database.EnsureCreated();
        _repository = new CrawlerRepository(_context, NullLogger<CrawlerRepository>.Instance);
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public void NeedSaveChanges_NoCountedChanges_ReturnsFalse()
    {
        bool result = _repository.NeedSaveChanges();

        Assert.False(result);
    }

    [Fact]
    public void NeedSaveChanges_OneChangeBelowLimit_ReturnsFalse()
    {
        AddCountedChanges(MaxChangesCount - 1);

        bool result = _repository.NeedSaveChanges();

        Assert.False(result);
    }

    [Fact]
    public void NeedSaveChanges_ChangesReachLimit_ReturnsTrue()
    {
        AddCountedChanges(MaxChangesCount);

        bool result = _repository.NeedSaveChanges();

        Assert.True(result);
    }

    [Fact]
    public void SaveChanges_PendingHost_PersistsHostAndReturnsAffectedRowsCount()
    {
        _repository.CheckAddHostName("site.ge");

        int result = _repository.SaveChanges();

        Assert.Equal(1, result);
        Assert.Equal("site.ge", Assert.Single(HostNamesInDatabase()));
    }

    [Fact]
    public void SaveChanges_ChangesReachLimit_ResetsChangesCounter()
    {
        AddCountedChanges(MaxChangesCount);
        _context.ChangeTracker.Clear();

        _repository.SaveChanges();

        Assert.False(_repository.NeedSaveChanges());
    }

    [Fact]
    public void SaveChangesWithTransaction_PendingHost_CommitsHostAndReturnsAffectedRowsCount()
    {
        _repository.CheckAddHostName("site.ge");

        int result = _repository.SaveChangesWithTransaction();

        Assert.Equal(1, result);
        Assert.Null(_context.Database.CurrentTransaction);
        Assert.Equal("site.ge", Assert.Single(HostNamesInDatabase()));
    }

    [Fact]
    public void SaveChangesWithTransaction_ChangesReachLimit_ResetsChangesCounter()
    {
        AddCountedChanges(MaxChangesCount);
        _context.ChangeTracker.Clear();

        _repository.SaveChangesWithTransaction();

        Assert.False(_repository.NeedSaveChanges());
    }

    [Fact]
    public void SaveChangesWithTransaction_DuplicateHosts_ThrowsWrappedErrorAndSavesNothing()
    {
        _repository.CheckAddHostName("first.ge");
        _repository.CheckAddHostName("site.ge");
        //the first host is not saved yet, so the same name is added once more and breaks the unique index
        _repository.CheckAddHostName("site.ge");

        Exception exception = Assert.Throws<Exception>(() => _repository.SaveChangesWithTransaction());

        Assert.Equal(SaveErrorMessage, exception.Message);
        Exception innerException = Assert.IsType<Exception>(exception.InnerException);
        Assert.Equal(SaveErrorMessage, innerException.Message);
        Assert.IsType<DbUpdateException>(innerException.InnerException);
        Assert.Null(_context.Database.CurrentTransaction);
        Assert.Empty(HostNamesInDatabase());
    }

    [Fact]
    public void SaveChangesWithTransaction_SaveFails_KeepsChangesCounter()
    {
        AddCountedChanges(MaxChangesCount);
        _context.ChangeTracker.Clear();
        _repository.CheckAddHostName("site.ge");
        _repository.CheckAddHostName("site.ge");

        Assert.Throws<Exception>(() => _repository.SaveChangesWithTransaction());

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void SaveChangesWithTransaction_SaveSucceeds_CommitsAndDisposesTransaction()
    {
        Mock<IDbContextTransaction> transaction = new();
        Mock<ICrawlerServiceApplicationDbContext> context = new();
        context.Setup(c => c.BeginTransaction()).Returns(transaction.Object);
        context.Setup(c => c.SaveChanges()).Returns(7);
        CrawlerRepository repository = new(context.Object, NullLogger<CrawlerRepository>.Instance);

        int result = repository.SaveChangesWithTransaction();

        Assert.Equal(7, result);
        transaction.Verify(t => t.Commit(), Times.Once);
        transaction.Verify(t => t.Rollback(), Times.Never);
        transaction.Verify(t => t.Dispose(), Times.Once);
    }

    [Fact]
    public void SaveChangesWithTransaction_SaveThrows_RollsBackAndDisposesTransaction()
    {
        Mock<IDbContextTransaction> transaction = new();
        Mock<ICrawlerServiceApplicationDbContext> context = new();
        context.Setup(c => c.BeginTransaction()).Returns(transaction.Object);
        context.Setup(c => c.SaveChanges()).Throws(new InvalidOperationException("save failed"));
        CrawlerRepository repository = new(context.Object, NullLogger<CrawlerRepository>.Instance);

        Assert.Throws<Exception>(() => repository.SaveChangesWithTransaction());

        transaction.Verify(t => t.Rollback(), Times.Once);
        transaction.Verify(t => t.Commit(), Times.Never);
        transaction.Verify(t => t.Dispose(), Times.Once);
    }

    [Fact]
    public void SaveChangesWithTransaction_SaveThrows_LogsOriginalAndWrappedErrors()
    {
        InvalidOperationException saveError = new("save failed");
        Mock<ICrawlerServiceApplicationDbContext> context = new();
        context.Setup(c => c.BeginTransaction()).Returns(Mock.Of<IDbContextTransaction>());
        context.Setup(c => c.SaveChanges()).Throws(saveError);
        Mock<ILogger<CrawlerRepository>> logger = new();
        CrawlerRepository repository = new(context.Object, logger.Object);

        Exception exception = Assert.Throws<Exception>(() => repository.SaveChangesWithTransaction());

        Exception wrappedError = Assert.IsType<Exception>(exception.InnerException);
        Assert.Same(saveError, wrappedError.InnerException);
        VerifyErrorLogged(logger, saveError);
        VerifyErrorLogged(logger, wrappedError);
    }

    [Fact]
    public void SaveChangesWithTransaction_BeginTransactionThrows_ThrowsWrappedOriginalError()
    {
        InvalidOperationException beginError = new("begin failed");
        Mock<ICrawlerServiceApplicationDbContext> context = new();
        context.Setup(c => c.BeginTransaction()).Throws(beginError);
        Mock<ILogger<CrawlerRepository>> logger = new();
        CrawlerRepository repository = new(context.Object, logger.Object);

        Exception exception = Assert.Throws<Exception>(() => repository.SaveChangesWithTransaction());

        Assert.Equal(SaveErrorMessage, exception.Message);
        Assert.Same(beginError, exception.InnerException);
        context.Verify(c => c.SaveChanges(), Times.Never);
        VerifyErrorLogged(logger, beginError);
    }

    [Fact]
    public void GetTransaction_NoActiveTransaction_BeginsContextTransaction()
    {
        using IDbContextTransaction transaction = _repository.GetTransaction();

        Assert.NotNull(transaction);
        Assert.Same(transaction, _context.Database.CurrentTransaction);
    }

    [Fact]
    public void ClearChangeTracker_TrackedEntities_StopsTrackingAllEntities()
    {
        _repository.CheckAddHostName("site.ge");
        _repository.CheckAddSchemeName("https");

        _repository.ClearChangeTracker();

        Assert.Empty(_context.ChangeTracker.Entries());
    }

    private static void VerifyErrorLogged(Mock<ILogger<CrawlerRepository>> logger, Exception exception)
    {
        logger.Verify(
            l => l.Log(LogLevel.Error, It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state != null && state.ToString() == SaveErrorLogMessage), exception,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
    }

    private CrawlerDbContext CreateContext()
    {
        DbContextOptions<CrawlerDbContext> options =
            new DbContextOptionsBuilder<CrawlerDbContext>().UseSqlite(_connection).Options;
        return new CrawlerDbContext(options);
    }

    //Saves the entity with a separate context, so the repository's context does not track it
    private T Seed<T>(T entity) where T : class
    {
        using CrawlerDbContext seedContext = CreateContext();
        seedContext.Add(entity);
        seedContext.SaveChanges();
        return entity;
    }

    private HostModel SeedHost(string hostName)
    {
        return Seed(new HostModel { HostName = hostName });
    }

    private SchemeModel SeedScheme(string schemeName)
    {
        return Seed(new SchemeModel { SchName = schemeName });
    }

    private ExtensionModel SeedExtension(string extensionName)
    {
        return Seed(new ExtensionModel { ExtName = extensionName });
    }

    private Batch SeedBatch(string batchName)
    {
        return Seed(new Batch { BatchName = batchName });
    }

    private BatchPart SeedBatchPart(Batch batch, DateTime created, DateTime? finished)
    {
        return Seed(new BatchPart { BatchId = batch.BatchId, Created = created, Finished = finished });
    }

    private HostByBatch SeedHostByBatch(Batch batch, SchemeModel scheme, HostModel host)
    {
        return Seed(new HostByBatch { BatchId = batch.BatchId, SchemeId = scheme.SchId, HostId = host.HostId });
    }

    private UrlModel SeedUrl(string urlName, HostModel host, ExtensionModel extension, SchemeModel scheme,
        bool isAllowed)
    {
        return Seed(new UrlModel
        {
            UrlName = urlName,
            UrlHashCode = urlName.Length,
            HostId = host.HostId,
            ExtensionId = extension.ExtId,
            SchemeId = scheme.SchId,
            IsAllowed = isAllowed
        });
    }

    private UrlModel SeedUrlInFolder(string urlName, HostModel host, ExtensionModel extension, SchemeModel scheme,
        PseudoFolder pseudoFolder)
    {
        return Seed(new UrlModel
        {
            UrlName = urlName,
            UrlHashCode = urlName.Length,
            HostId = host.HostId,
            ExtensionId = extension.ExtId,
            SchemeId = scheme.SchId,
            IsAllowed = true,
            PseudoFolderId = pseudoFolder.PfId,
            WordsCount = 5
        });
    }

    private PseudoFolder SeedPseudoFolder(string folderPath, HostModel host, SchemeModel scheme, long wordsCount)
    {
        return Seed(new PseudoFolder
        {
            FolderPath = folderPath,
            FolderHashCode = folderPath.Length,
            HostId = host.HostId,
            SchemeId = scheme.SchId,
            WordsCount = wordsCount
        });
    }

    private ContentAnalysis SeedContentAnalysis(BatchPart batchPart, UrlModel url)
    {
        return Seed(new ContentAnalysis
        {
            BatchPartId = batchPart.BpId, UrlId = url.UrlId, ResponseStatusCode = 200, Finish = FirstCreated
        });
    }

    private UrlGraphNode SeedUrlGraphNode(BatchPart batchPart, UrlModel fromUrl, UrlModel gotUrl)
    {
        return Seed(new UrlGraphNode
        {
            BatchPartId = batchPart.BpId, FromUrlId = fromUrl.UrlId, GotUrlId = gotUrl.UrlId
        });
    }

    //Counted changes are accumulated with AddUrlGraph on one node instance, which the context tracks only once
    private void AddCountedChanges(int count)
    {
        UrlGraphNode node = new();
        for (int i = 0; i < count; i++)
        {
            _repository.AddUrlGraph(node);
        }
    }

    private List<string> HostNamesInDatabase()
    {
        return [.. _context.Hosts.AsNoTracking().Select(h => h.HostName).OrderBy(n => n)];
    }
}
