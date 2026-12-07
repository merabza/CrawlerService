using System.Threading;
using System.Threading.Tasks;
using CrawlerService.Application.Repositories;
using CrawlerService.WebApi.CommandRequests;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceShared.Contracts.Errors;
using Microsoft.EntityFrameworkCore.Storage;
using SystemTools.Application.Abstractions.Messaging;
using SystemTools.SharedKernel;

namespace CrawlerService.WebApi.Handlers;

internal sealed class DeleteSchemeCommandHandler(ICrawlerRepository repository)
    : ICommandHandler<DeleteSchemeCommand, bool>
{
    public async Task<Result<bool>> Handle(DeleteSchemeCommand request, CancellationToken cancellationToken)
    {
        SchemeModel? scheme = repository.GetSchemeByName(request.Name);
        if (scheme is null)
        {
            return CrawlerServiceErrors.SchemeWithNameNotFound(request.Name);
        }

        //თუ Commit-მდე რომელიმე ნაბიჯი ჩავარდა, using-ის dispose ტრანზაქციას უკან აბრუნებს
        // ReSharper disable once using
        await using IDbContextTransaction transaction = repository.GetTransaction();

        //ჯერ გრაფის კვანძები, რომლებიც ამ სქემის Urls-ებზე მიუთითებენ, მხოლოდ ამის შემდეგ სქემა
        repository.DeleteUrlGraphNodesBySchemeId(scheme.SchId);
        repository.DeleteScheme(scheme);
        repository.SaveChanges();

        await transaction.CommitAsync(cancellationToken);

        return true;
    }
}
