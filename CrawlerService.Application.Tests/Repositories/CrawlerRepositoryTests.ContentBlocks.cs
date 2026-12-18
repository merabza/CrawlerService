using System.Collections.Generic;
using System.Linq;
using CrawlerServiceRoot.Domain.HostContentBlocks;
using CrawlerServiceRoot.Domain.HostModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CrawlerService.Application.Tests.Repositories;

public sealed partial class CrawlerRepositoryTests
{
    [Fact]
    public void GetOrAddHostContentBlocks_SavedAndNewBlocks_ReturnsSavedOnesAndAddsNewOnesWithoutPages()
    {
        HostModel host = SeedHost("site.ge");
        HostModel otherHost = SeedHost("other.ge");
        Seed(new HostContentBlock { HostId = host.HostId, BlockHash = 10, PagesCount = 4 });
        Seed(new HostContentBlock { HostId = otherHost.HostId, BlockHash = 20, PagesCount = 7 });

        List<HostContentBlock> result = _repository.GetOrAddHostContentBlocks(host.HostId, [10, 20]);
        _repository.SaveChanges();

        Assert.Equal([(10L, 4), (20L, 0)],
            result.Select(b => (b.BlockHash, b.PagesCount)).OrderBy(b => b.BlockHash));
        Assert.Equal([(host.HostId, 10L, 4), (host.HostId, 20L, 0), (otherHost.HostId, 20L, 7)],
            _context.HostContentBlocks.AsNoTracking().OrderBy(b => b.HostId).ThenBy(b => b.BlockHash)
                .Select(b => new { b.HostId, b.BlockHash, b.PagesCount }).AsEnumerable()
                .Select(b => (b.HostId, b.BlockHash, b.PagesCount)));
    }

    [Fact]
    public void GetOrAddHostContentBlocks_BlockAddedBeforeSaving_ReturnsTheSameBlockAndAddsItOnce()
    {
        HostModel host = SeedHost("site.ge");

        HostContentBlock first = Assert.Single(_repository.GetOrAddHostContentBlocks(host.HostId, [10]));
        first.PagesCount++;
        HostContentBlock second = Assert.Single(_repository.GetOrAddHostContentBlocks(host.HostId, [10]));
        _repository.SaveChanges();

        Assert.Same(first, second);
        Assert.Equal(1, Assert.Single(_context.HostContentBlocks.AsNoTracking()).PagesCount);
    }

    [Fact]
    public void GetOrAddHostContentBlocks_ChangedSavedBlock_IsSavedWithTheChange()
    {
        HostModel host = SeedHost("site.ge");
        Seed(new HostContentBlock { HostId = host.HostId, BlockHash = 10, PagesCount = 4 });

        Assert.Single(_repository.GetOrAddHostContentBlocks(host.HostId, [10])).PagesCount++;
        _repository.SaveChanges();

        Assert.Equal(5, Assert.Single(_context.HostContentBlocks.AsNoTracking()).PagesCount);
    }

    [Fact]
    public void GetOrAddHostContentBlocks_NewBlock_CountsItAsChange()
    {
        HostModel host = SeedHost("site.ge");
        AddCountedChanges(MaxChangesCount - 1);

        _repository.GetOrAddHostContentBlocks(host.HostId, [10]);

        Assert.True(_repository.NeedSaveChanges());
    }

    [Fact]
    public void GetOrAddHostContentBlocks_SavedBlock_IsNotCountedAsChange()
    {
        HostModel host = SeedHost("site.ge");
        Seed(new HostContentBlock { HostId = host.HostId, BlockHash = 10, PagesCount = 4 });
        AddCountedChanges(MaxChangesCount - 1);

        _repository.GetOrAddHostContentBlocks(host.HostId, [10]);

        Assert.False(_repository.NeedSaveChanges());
    }

    [Fact]
    public void DeletePseudoFoldersByHostIds_ContentBlocksOfHost_DeletesOnlyThem()
    {
        HostModel host = SeedHost("site.ge");
        HostModel otherHost = SeedHost("other.ge");
        Seed(new HostContentBlock { HostId = host.HostId, BlockHash = 10, PagesCount = 4 });
        Seed(new HostContentBlock { HostId = otherHost.HostId, BlockHash = 10, PagesCount = 7 });

        _repository.DeletePseudoFoldersByHostIds([host.HostId]);

        Assert.Equal(otherHost.HostId, Assert.Single(_context.HostContentBlocks.AsNoTracking()).HostId);
    }
}
