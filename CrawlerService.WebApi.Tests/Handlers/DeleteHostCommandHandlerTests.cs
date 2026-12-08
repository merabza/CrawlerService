using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Handlers;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceShared.Contracts.Errors;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;
using SystemTools.SharedKernel;
using Xunit;

namespace CrawlerService.WebApi.Tests.Handlers;

public sealed class DeleteHostCommandHandlerTests
{
    private const string HostName = "example.com";
    private const int HostId = 12;

    private readonly List<string> _calls = [];
    private readonly Mock<ICrawlerRepository> _repository = new();
    private readonly DeleteHostCommandHandler _sut;
    private readonly Mock<IDbContextTransaction> _transaction = new();

    public DeleteHostCommandHandlerTests()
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

        _sut = new DeleteHostCommandHandler(_repository.Object);
    }

    [Fact]
    public async Task Handle_WhenHostNotFound_ReturnsHostWithNameNotFoundError()
    {
        // Act
        Result<bool> result = await _sut.Handle(new DeleteHostCommand(HostName), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(CrawlerServiceErrors.HostWithNameNotFound(HostName), result.Error);
    }

    [Fact]
    public async Task Handle_WhenHostNotFound_DoesNotOpenTransaction()
    {
        // Act
        await _sut.Handle(new DeleteHostCommand(HostName), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.GetTransaction(), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenHostExists_ReturnsSuccessWithTrue()
    {
        // Arrange
        SetupHost();

        // Act
        Result<bool> result = await _sut.Handle(new DeleteHostCommand(HostName), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task Handle_WhenHostExists_DeletesGraphNodesBeforeHostAndCommitsTransaction()
    {
        // Arrange
        SetupHost();

        // Act
        await _sut.Handle(new DeleteHostCommand(HostName), CancellationToken.None);

        // Assert
        Assert.Equal(
        [
            nameof(ICrawlerRepository.GetTransaction), nameof(ICrawlerRepository.DeleteUrlGraphNodesByHostId),
            nameof(ICrawlerRepository.DeleteHost), nameof(ICrawlerRepository.SaveChanges),
            nameof(IDbContextTransaction.CommitAsync), nameof(IDbContextTransaction.DisposeAsync)
        ], _calls);
    }

    [Fact]
    public async Task Handle_WhenHostExists_CommitsTransactionWithRequestCancellationToken()
    {
        // Arrange
        SetupHost();
        using var cancellationTokenSource = new CancellationTokenSource();

        // Act
        await _sut.Handle(new DeleteHostCommand(HostName), cancellationTokenSource.Token);

        // Assert
        _transaction.Verify(t => t.CommitAsync(cancellationTokenSource.Token), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenDeletionFails_DisposesTransactionWithoutCommit()
    {
        // Arrange
        HostModel host = SetupHost();
        _repository.Setup(r => r.DeleteHost(host)).Throws(new InvalidOperationException("Delete failed"));

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.Handle(new DeleteHostCommand(HostName), CancellationToken.None));

        // Assert
        _transaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        _transaction.Verify(t => t.DisposeAsync(), Times.Once);
    }

    private HostModel SetupHost()
    {
        var host = new HostModel { HostId = HostId, HostName = HostName };
        _repository.Setup(r => r.GetHostByName(HostName)).Returns(host);
        _repository.Setup(r => r.DeleteUrlGraphNodesByHostId(HostId))
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.DeleteUrlGraphNodesByHostId)));
        _repository.Setup(r => r.DeleteHost(host))
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.DeleteHost)))
            .Returns(host);
        _repository.Setup(r => r.SaveChanges())
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.SaveChanges)))
            .Returns(1);
        return host;
    }
}
