using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CrawlerService.Application.Tests.Runner;

//Answers every request with the canned response registered for its absolute address (404 for unknown addresses)
//and records the requested addresses
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly Action<string> _onRequest;

    private readonly Dictionary<string, Func<HttpResponseMessage>> _responseFactories =
        new(StringComparer.Ordinal);

    public FakeHttpMessageHandler(Action<string> onRequest)
    {
        _onRequest = onRequest;
    }

    public List<string> RequestedUris { get; } = [];

    public void Respond(string uri, Func<HttpResponseMessage> responseFactory)
    {
        _responseFactories[uri] = responseFactory;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        string uri = request.RequestUri?.AbsoluteUri ?? string.Empty;
        RequestedUris.Add(uri);
        _onRequest(uri);
        cancellationToken.ThrowIfCancellationRequested();
        Func<HttpResponseMessage> responseFactory = _responseFactories.GetValueOrDefault(uri, NotFound);
        return Task.FromResult(responseFactory());
    }

    private static HttpResponseMessage NotFound()
    {
        return FakeResponses.Status(HttpStatusCode.NotFound);
    }
}
