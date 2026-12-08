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

public sealed class AddStartPointCommandHandlerTests
{
    private const int TaskId = 5;
    private const int TspId = 9;
    private const string ValidStartPoint = "https://example.com/";
    private const string StartPointWithoutScheme = "example.com";

    private readonly Mock<ICrawlerRepository> _repository = new();
    private readonly AddStartPointCommandHandler _sut;

    public AddStartPointCommandHandlerTests()
    {
        _repository.Setup(r => r.AddStartPoint(TaskId, ValidStartPoint))
            .Returns(new TaskStartPoint { TspId = TspId, TaskId = TaskId, StartPoint = ValidStartPoint });

        _sut = new AddStartPointCommandHandler(_repository.Object);
    }

    [Fact]
    public async Task Handle_WhenStartPointHasNoScheme_ReturnsInvalidStartPointError()
    {
        // Act
        Result<TaskStartPointDto> result =
            await _sut.Handle(new AddStartPointCommand(TaskId, StartPointWithoutScheme), CancellationToken.None);

        // Assert
        Assert.True(result.IsFailure);
        Assert.Equal(CrawlerServiceErrors.InvalidStartPoint(StartPointWithoutScheme), result.Error);
    }

    [Fact]
    public async Task Handle_WhenStartPointHasNoScheme_DoesNotSaveIt()
    {
        // Act
        await _sut.Handle(new AddStartPointCommand(TaskId, StartPointWithoutScheme), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.AddStartPoint(It.IsAny<int>(), It.IsAny<string>()), Times.Never);
        _repository.Verify(r => r.SaveChanges(), Times.Never);
    }

    [Fact]
    public async Task Handle_WhenStartPointIsValid_SavesIt()
    {
        // Act
        await _sut.Handle(new AddStartPointCommand(TaskId, ValidStartPoint), CancellationToken.None);

        // Assert
        _repository.Verify(r => r.AddStartPoint(TaskId, ValidStartPoint), Times.Once);
        _repository.Verify(r => r.SaveChanges(), Times.Once);
    }

    [Fact]
    public async Task Handle_WhenStartPointIsValid_ReturnsAddedStartPoint()
    {
        // Act
        Result<TaskStartPointDto> result =
            await _sut.Handle(new AddStartPointCommand(TaskId, ValidStartPoint), CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(TspId, result.Value.TspId);
        Assert.Equal(ValidStartPoint, result.Value.StartPoint);
    }
}
