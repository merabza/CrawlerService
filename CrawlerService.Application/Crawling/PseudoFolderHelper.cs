using System;
using System.Collections.Generic;
using CrawlerService.Application.RobotsTxt;
using CrawlerServiceRoot.Domain.PseudoFolders;

namespace CrawlerService.Application.Crawling;

internal static class PseudoFolderHelper
{
    private const string RootFolderPath = "/";

    //აბრუნებს იმ ფსევდოფოლდერების ბილიკებს, რომლებშიც ბმული დევს, ძირიდან ყველაზე ღრმამდე.
    //ბმული დევს თავისი ბილიკის ბოლო "/"-მდე ნაწილში, "/"-ით დამთავრებული ბმული კი მშობელ ფოლდერში:
    //"/a/b/c.html" -> "/", "/a/", "/a/b/";  "/a/b/" -> "/", "/a/";  "/" -> "/"
    public static List<string> GetContainingFolderPaths(string urlName)
    {
        Uri? uri = UriFactory.GetUri(urlName);
        if (uri is null)
        {
            return [];
        }

        string absolutePath = uri.AbsolutePath;
        string path = absolutePath.EndsWith('/') ? absolutePath[..^1] : absolutePath;
        string containingFolderPath = path[..(path.LastIndexOf('/') + 1)];

        List<string> folderPaths = [RootFolderPath];
        for (int i = 1; i < containingFolderPath.Length; i++)
        {
            if (containingFolderPath[i] == '/')
            {
                folderPaths.Add(ToFolderPath(containingFolderPath[..(i + 1)]));
            }
        }

        return folderPaths;
    }

    private static string ToFolderPath(string escapedFolderPath)
    {
        return Uri.UnescapeDataString(escapedFolderPath).Truncate(PseudoFolderConstants.FolderPathLength) ??
               escapedFolderPath;
    }
}
