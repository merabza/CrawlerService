using System.Collections.Generic;
using CrawlerService.Application.Repositories;
using CrawlerServiceRoot.Domain.UrlGraphNodes;
using CrawlerServiceRoot.Domain.UrlModels;

namespace CrawlerService.Application.Crawling;

public sealed class UrlGraphDeDuplicator
{
    private readonly ICrawlerRepository _repository;

    //კვანძის გასაღებია (Batch part, საიდან, რა ბმული) — ისევე, როგორც ბაზის უნიკალურ ინდექსში
    private readonly Dictionary<(int BatchPartId, int FromUrlId, string UrlName), UrlGraphNode> _urlGraphNodes = [];

    // ReSharper disable once ConvertToPrimaryConstructor
    public UrlGraphDeDuplicator(ICrawlerRepository repository)
    {
        _repository = repository;
    }

    public void AddUrlGraph(int fromUrlPageId, UrlModel url, int batchPartId)
    {
        if (fromUrlPageId == 0 || batchPartId == 0)
        {
            return;
        }

        _urlGraphNodes.TryAdd((batchPartId, fromUrlPageId, url.UrlName),
            new UrlGraphNode { FromUrlId = fromUrlPageId, GotUrlNavigation = url, BatchPartId = batchPartId });
    }

    public void CopyToRepository()
    {
        foreach (UrlGraphNode urlGraphNode in _urlGraphNodes.Values) //.Distinct()
            //foreach (UrlGraphNode urlGraphNode in _urlGraphNodes
            //  .GroupBy(ugn => new {ugn.BatchPartId, ugn.FromUrlId, ugn.GotUrlId}).Select(group => group.First()))
        {
            _repository.AddUrlGraph(urlGraphNode);
        }

        _urlGraphNodes.Clear();
    }
}
