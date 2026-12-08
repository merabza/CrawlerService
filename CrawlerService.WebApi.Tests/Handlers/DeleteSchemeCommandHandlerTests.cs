using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Handlers;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceShared.Contracts.Errors;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;
using SystemTools.SharedKernel;
using Xunit;

namespace CrawlerService.WebApi.Tests.Handlers;

public sealed class DeleteSchemeCommandHandlerTests
{
    private const string SchemeName = "https";
    private const int SchemeId = 3;

    private readonly List<string> _calls = [];
    private readonly Mock<ICrawlerRepository> _repository = new();
    private readonly DeleteSchemeCommandHandler _sut;
    private readonly Mock<IDbContextTransaction> _transaction = new();

    public DeleteSchemeCommandHandlerTests()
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

        _sut = new DeleteSchemeCommandHandler(_repository.Object);
    }

    [Fact]
    public async Task Handle_WhenSchemeNotFound_ReturnsSchemeWithNameNotFoundError()
    {
        // Act
        Result<bool> result = await _sut.Handle(new DeleteSchemeCommand(SchemeName), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(CrawlerServiceErrors.SchemeWithNameNotFound(SchemeName), result.Error);
    }

    [Fact]
    public async Task Handle_WhenSchemeNotFound_DoesNotOpenTransaction()
    {
        // Act
        await _sut.Handle(new DeleteSchemeCommand(SchemeName), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.GetTransaction(), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenSchemeExists_ReturnsSuccessWithTrue()
    {
        // Arrange
        SetupScheme();

        // Act
        Result<bool> result = await _sut.Handle(new DeleteSchemeCommand(SchemeName), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    [Fact]
    public async Task Handle_WhenSchemeExists_DeletesGraphNodesBeforeSchemeAndCommitsTransaction()
    {
        // Arrange
        SetupScheme();

        // Act
        await _sut.Handle(new DeleteSchemeCommand(SchemeName), CancellationToken.None);

        // Assert
        Assert.Equal(
        [
            nameof(ICrawlerRepository.GetTransaction), nameof(ICrawlerRepository.DeleteUrlGraphNodesBySchemeId),
            nameof(ICrawlerRepository.DeleteScheme), nameof(ICrawlerRepository.SaveChanges),
            nameof(IDbContextTransaction.CommitAsync), nameof(IDbContextTransaction.DisposeAsync)
        ], _calls);
    }

    [Fact]
    public async Task Handle_WhenSchemeExists_CommitsTransactionWithRequestCancellationToken()
    {
        // Arrange
        SetupScheme();
        using var cancellationTokenSource = new CancellationTokenSource();

        // Act
        await _sut.Handle(new DeleteSchemeCommand(SchemeName), cancellationTokenSource.Token);

        // Assert
        _transaction.Verify(t => t.CommitAsync(cancellationTokenSource.Token), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenDeletionFails_DisposesTransactionWithoutCommit()
    {
        // Arrange
        SchemeModel scheme = SetupScheme();
        _repository.Setup(r => r.DeleteScheme(scheme)).Throws(new InvalidOperationException("Delete failed"));

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _sut.Handle(new DeleteSchemeCommand(SchemeName), CancellationToken.None));

        // Assert
        _transaction.Verify(t => t.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        _transaction.Verify(t => t.DisposeAsync(), Times.Once);
    }

    private SchemeModel SetupScheme()
    {
        var scheme = new SchemeModel { SchId = SchemeId, SchName = SchemeName };
        _repository.Setup(r => r.GetSchemeByName(SchemeName)).Returns(scheme);
        _repository.Setup(r => r.DeleteUrlGraphNodesBySchemeId(SchemeId))
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.DeleteUrlGraphNodesBySchemeId)));
        _repository.Setup(r => r.DeleteScheme(scheme))
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.DeleteScheme)))
            .Returns(scheme);
        _repository.Setup(r => r.SaveChanges())
            .Callback(() => _calls.Add(nameof(ICrawlerRepository.SaveChanges)))
            .Returns(1);
        return scheme;
    }
}
