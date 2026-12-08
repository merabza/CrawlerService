using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Handlers;
using CrawlerServiceRoot.Domain.TaskStartPoints;
using CrawlerServiceShared.Contracts;
using CrawlerServiceShared.Contracts.Errors;
using Moq;
using SystemTools.SharedKernel;
using Xunit;

namespace CrawlerService.WebApi.Tests.Handlers;

public sealed class UpdateStartPointCommandHandlerTests
{
    private const int TaskId = 5;
    private const int TspId = 9;
    private const string ValidStartPoint = "https://example.com/";
    private const string StartPointWithoutScheme = "example.com";

    private readonly Mock<ICrawlerRepository> _repository = new();
    private readonly UpdateStartPointCommandHandler _sut;

    public UpdateStartPointCommandHandlerTests()
    {
        _sut = new UpdateStartPointCommandHandler(_repository.Object);
    }

    [Fact]
    public async Task Handle_WhenNewStartPointHasNoScheme_ReturnsInvalidStartPointError()
    {
        // Act
        Result<bool> result = await _sut.Handle(CreateCommand(StartPointWithoutScheme), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(CrawlerServiceErrors.InvalidStartPoint(StartPointWithoutScheme), result.Error);
    }

    [Fact]
    public async Task Handle_WhenNewStartPointHasNoScheme_DoesNotSaveIt()
    {
        // Act
        await _sut.Handle(CreateCommand(StartPointWithoutScheme), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.UpdateStartPoint(It.IsAny<TaskStartPoint>()), Times.Never);
        _repository.Verify(r => r.SaveChanges(), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenNewStartPointIsValid_SavesIt()
    {
        // Act
        await _sut.Handle(CreateCommand(ValidStartPoint), CancellationToken.None);

        // Assert
        _repository.Verify(
            r => r.UpdateStartPoint(It.Is<TaskStartPoint>(sp =>
                sp.TspId == TspId && sp.TaskId == TaskId && sp.StartPoint == ValidStartPoint)), Times.Once);
        _repository.Verify(r => r.SaveChanges(), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenNewStartPointIsValid_ReturnsSuccessWithTrue()
    {
        // Act
        Result<bool> result = await _sut.Handle(CreateCommand(ValidStartPoint), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.True(result.Value);
    }

    private static UpdateStartPointCommand CreateCommand(string startPoint)
    {
        return new UpdateStartPointCommand(
            new TaskStartPointDto { TspId = TspId, TaskId = TaskId, StartPoint = startPoint });
    }
}
