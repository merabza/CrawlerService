using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.RobotsTxt;
using CrawlerService.WebApi.CommandRequests;
using CrawlerService.WebApi.Mapping;
using CrawlerServiceRoot.Domain.TaskStartPoints;
using CrawlerServiceShared.Contracts;
using CrawlerServiceShared.Contracts.Errors;
using SystemTools.Application.Abstractions.Messaging;
using SystemTools.SharedKernel;

namespace CrawlerService.WebApi.Handlers;

internal sealed class AddStartPointCommandHandler(ICrawlerRepository repository)
    : ICommandHandler<AddStartPointCommand, TaskStartPointDto>
{
    public Task<Result<TaskStartPointDto>> Handle(AddStartPointCommand request, CancellationToken cancellationToken)
    {
        if (!UriFactory.IsValidStartPoint(request.StartPoint))
        {
            return Task.FromResult<Result<TaskStartPointDto>>(CrawlerServiceErrors.InvalidStartPoint(request.StartPoint));
        }

        TaskStartPoint added = repository.AddStartPoint(request.TaskId, request.StartPoint);
        repository.SaveChanges();
        return Task.FromResult<Result<TaskStartPointDto>>(added.ToDto());
    }
}
