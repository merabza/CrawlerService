using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.RobotsTxt;
using CrawlerService.WebApi.CommandRequests;
using CrawlerServiceRoot.Domain.TaskStartPoints;
using CrawlerServiceShared.Contracts.Errors;
using SystemTools.Application.Abstractions.Messaging;
using SystemTools.SharedKernel;

namespace CrawlerService.WebApi.Handlers;

internal sealed class UpdateStartPointCommandHandler(ICrawlerRepository repository)
    : ICommandHandler<UpdateStartPointCommand, bool>
{
    public Task<Result<bool>> Handle(UpdateStartPointCommand request, CancellationToken cancellationToken)
    {
        if (!UriFactory.IsValidStartPoint(request.StartPoint.StartPoint))
        {
            return Task.FromResult<Result<bool>>(CrawlerServiceErrors.InvalidStartPoint(request.StartPoint.StartPoint));
        }

        repository.UpdateStartPoint(new TaskStartPoint
        {
            TspId = request.StartPoint.TspId,
            TaskId = request.StartPoint.TaskId,
            StartPoint = request.StartPoint.StartPoint
        });
        repository.SaveChanges();
        return Task.FromResult<Result<bool>>(true);
    }
}
