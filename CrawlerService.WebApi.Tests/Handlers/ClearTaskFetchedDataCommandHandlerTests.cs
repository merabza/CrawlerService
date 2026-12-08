using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Handlers;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.TaskModels;
using CrawlerServiceShared.Contracts.Errors;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;
using SystemTools.SharedKernel;
using Xunit;

namespace CrawlerService.WebApi.Tests.Handlers;

public sealed class ClearTaskFetchedDataCommandHandlerTests
{
    private const string TaskName = "news-task";
    private const int BatchId = 21;

    private readonly List<string> _calls = [];
    private readonly List<int> _exclusiveHostIds = [4, 9];
    private readonly Mock<ICrawlerRepository> _repository = new();
    private readonly ClearTaskFetchedDataCommandHandler _sut;
    private readonly Mock<IDbContextTransaction> _transaction = new();

    public ClearTaskFetchedDataCommandHandlerTests()
    {
        _repository.Setup(r => r.GetTransaction())
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.GetTransaction)))
            .Returns(_transaction.Object);
        _transaction.Setup(t => t.CommitAsync(It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add(nameof(IDbContextTransaction.CommitAsync)))
            .Returns(Task.CompletedTask);
        _transaction.Setup(t => t.DisposeAsync())
            .Callback(() => _calls.Add(nameof(IDbContextTransaction.DisposeAsync)))
            .Returns(ValueTask.CompletedTask);

        _sut = new ClearTaskFetchedDataCommandHandler(_repository.Object);
    }

    [Fact]
    public async Task Handle_WhenTaskNotFound_ReturnsTaskWithNameNotFoundError()
    {
        // Act
        Result<bool> result = await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(CrawlerServiceErrors.TaskWithNameNotFound(TaskName), result.Error);
    }

    [Fact]
    public async Task Handle_WhenTaskNotFound_DoesNotLookForTaskBatch()
    {
        // Act
        await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.GetBatchByName(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenTaskHasNoBatch_ReturnsSuccessWithTrue()
    {
        // Arrange
        SetupTask();

        // Act
        Result<bool> result = await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task Handle_WhenTaskHasNoBatch_DoesNotOpenTransaction()
    {
        // Arrange
        SetupTask();

        // Act
        await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.GetTransaction(), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenTaskBatchExists_ReturnsSuccessWithTrue()
    {
        // Arrange
        SetupTask();
        SetupBatch();

        // Act
        Result<bool> result = await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task Handle_WhenTaskBatchExists_TakesExclusiveHostsBeforeDeletingBatchAndCommitsAtTheEnd()
    {
        // Arrange
        SetupTask();
        SetupBatch();

        // Act
        await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None);

        // Assert
        Assert.Equal(
        [
            nameof(ICrawlerRepository.GetTransaction), nameof(ICrawlerRepository.GetBatchExclusiveHostIds),
            nameof(ICrawlerRepository.DeleteBatch), nameof(ICrawlerRepository.SaveChanges),
            nameof(ICrawlerRepository.DeleteUrlsByHostIds), nameof(ICrawlerRepository.DeletePseudoFoldersByHostIds),
            nameof(IDbContextTransaction.CommitAsync), nameof(IDbContextTransaction.DisposeAsync)
        ], _calls);
    }

    [Fact]
    public async Task Handle_WhenTaskBatchExists_DeletesUrlsOfExclusiveHosts()
    {
        // Arrange
        SetupTask();
        SetupBatch();

        // Act
        await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.DeleteUrlsByHostIds(_exclusiveHostIds), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenTaskBatchExists_DeletesPseudoFoldersOfExclusiveHosts()
    {
        // Arrange
        SetupTask();
        SetupBatch();

        // Act
        await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.DeletePseudoFoldersByHostIds(_exclusiveHostIds), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenTaskBatchExists_CommitsTransactionWithRequestCancellationToken()
    {
        // Arrange
        SetupTask();
        SetupBatch();
        using var cancellationTokenSource = new CancellationTokenSource();

        // Act
        await _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), cancellationTokenSource.Token);

        // Assert
        _transaction.Verify(t => t.CommitAsync(cancellationTokenSource.Token), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenDeletionFails_DisposesTransactionWithoutCommit()
    {
        // Arrange
        SetupTask();
        Batch batch = SetupBatch();
        _repository.Setup(r => r.DeleteBatch(batch)).Throws(new InvalidOperationException("Delete failed"));

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.Handle(new ClearTaskFetchedDataCommand(TaskName), CancellationToken.None));

        // Assert
        _transaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        _transaction.Verify(t => t.DisposeAsync(), Times.Once);
    }

    private void SetupTask()
    {
        _repository.Setup(r => r.GetTaskByName(TaskName)).Returns(new TaskModel { TaskId = 5, TaskName = TaskName });
    }

    private Batch SetupBatch()
    {
        var batch = new Batch { BatchId = BatchId, BatchName = TaskName };
        _repository.Setup(r => r.GetBatchByName(TaskName)).Returns(batch);
        _repository.Setup(r => r.GetBatchExclusiveHostIds(BatchId))
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.GetBatchExclusiveHostIds)))
            .Returns(_exclusiveHostIds);
        _repository.Setup(r => r.DeleteBatch(batch))
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.DeleteBatch)))
            .Returns(batch);
        _repository.Setup(r => r.SaveChanges())
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.SaveChanges)))
            .Returns(1);
        _repository.Setup(r => r.DeleteUrlsByHostIds(_exclusiveHostIds))
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.DeleteUrlsByHostIds)))
            .Returns(3);
        _repository.Setup(r => r.DeletePseudoFoldersByHostIds(_exclusiveHostIds))
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.DeletePseudoFoldersByHostIds)));
        return batch;
    }
}
