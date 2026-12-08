using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.UrlModels;
using Moq;

namespace CrawlerService.Application.Tests.Actions;

//Repository mock with the setups the real crawling code needs for short runs: created batches are returned as is,
//no host start urls, empty url portions, and saved hosts/extensions/schemes/pseudo folders/urls
internal static class CrawlerRepositoryMockFactory
{
    public const int SavedUrlId = 21;

    public static Mock<ICrawlerRepository> Create()
    {
        var repository = new Mock<ICrawlerRepository>();
        repository.Setup(r => r.CreateBatch(It.IsAny<Batch>())).Returns((Batch newBatch) => newBatch);
        repository.Setup(r => r.GetHostStartUrlNamesByBatch(It.IsAny<Batch>())).Returns(() => []);
        repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        repository.Setup(r => r.GetOnePortionUrlsByWordsRating(It.IsAny<int>(), It.IsAny<int>())).Returns(() => []);
        repository.Setup(r => r.CheckAddHostName(It.IsAny<string>())).Returns((string hostName) =>
            new HostModel { HostId = CrawlerTestData.HostId, HostName = hostName });
        repository.Setup(r => r.CheckAddExtensionName(It.IsAny<string>())).Returns((string extensionName) =>
            new ExtensionModel { ExtId = CrawlerTestData.ExtensionId, ExtName = extensionName });
        repository.Setup(r => r.CheckAddSchemeName(It.IsAny<string>())).Returns((string schemeName) =>
            new SchemeModel { SchId = CrawlerTestData.SchemeId, SchName = schemeName });
        repository
            .Setup(r => r.AddPseudoFolder(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HostModel>(),
                It.IsAny<SchemeModel>(), It.IsAny<PseudoFolder?>())).Returns(
                (string folderPath, int folderHashCode, HostModel host, SchemeModel scheme, PseudoFolder? parent) =>
                    new PseudoFolder
                    {
                        FolderPath = folderPath,
                        FolderHashCode = folderHashCode,
                        HostId = host.HostId,
                        SchemeId = scheme.SchId,
                        HostNavigation = host,
                        SchemeNavigation = scheme,
                        ParentPseudoFolderNavigation = parent
                    });
        repository
            .Setup(r => r.AddUrl(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HostModel>(),
                It.IsAny<ExtensionModel>(), It.IsAny<SchemeModel>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<PseudoFolder?>())).Returns((string urName, int urlHashCode, HostModel host,
                ExtensionModel extension, SchemeModel scheme, bool isSiteMap, bool isAllowed,
                PseudoFolder? pseudoFolder) => new UrlModel
            {
                UrlId = SavedUrlId,
                UrlName = urName,
                UrlHashCode = urlHashCode,
                HostId = host.HostId,
                ExtensionId = extension.ExtId,
                SchemeId = scheme.SchId,
                IsSiteMap = isSiteMap,
                IsAllowed = isAllowed,
                PseudoFolderNavigation = pseudoFolder,
                HostNavigation = host,
                ExtensionNavigation = extension,
                SchemeNavigation = scheme
            });
        return repository;
    }

    //Every part gets one url in its first portion; the next (empty) portion finishes the part
    public static void SetupOneUrlInEveryPart(this Mock<ICrawlerRepository> repository)
    {
        int loadedPortionsCount = 0;
        repository.Setup(r => r.GetOnePortionUrls(It.IsAny<int>(), It.IsAny<int>())).Returns(() =>
        {
            loadedPortionsCount++;
            return loadedPortionsCount % 2 == 1
                ? [CrawlerTestData.CreateUrl(SavedUrlId, CrawlerTestData.StartPoint)]
                : [];
        });
    }
}
