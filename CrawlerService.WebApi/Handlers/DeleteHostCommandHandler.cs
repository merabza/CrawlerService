using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.WebApi.CommandRequests;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceShared.Contracts.Errors;
using Microsoft.EntityFrameworkCore.Storage;
using SystemTools.Application.Abstractions.Messaging;
using SystemTools.SharedKernel;

namespace CrawlerService.WebApi.Handlers;

internal sealed class DeleteHostCommandHandler(ICrawlerRepository repository) : ICommandHandler<DeleteHostCommand, bool>
{
    public async Task<Result<bool>> Handle(DeleteHostCommand request, CancellationToken cancellationToken)
    {
        HostModel? host = repository.GetHostByName(request.Name);
        if (host is null)
        {
            return CrawlerServiceErrors.HostWithNameNotFound(request.Name);
        }

        //თუ Commit-მდე რომელიმე ნაბიჯი ჩავარდა, using-ის dispose ტრანზაქციას უკან აბრუნებს
        // ReSharper disable once using
        await using IDbContextTransaction transaction = repository.GetTransaction();

        //ჯერ გრაფის კვანძები, რომლებიც ამ ჰოსტის Urls-ებზე მიუთითებენ, მხოლოდ ამის შემდეგ ჰოსტი
        repository.DeleteUrlGraphNodesByHostId(host.HostId);
        repository.DeleteHost(host);
        repository.SaveChanges();

        await transaction.CommitAsync(cancellationToken);

        return true;
    }
}
