using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace CrawlerService.Application.Tests.Actions;

//Answers every request with the same status code (without content) and remembers the requested addresses
internal sealed class FakeHttpMessageHandler : HttpMessageHandler
{
    private readonly HttpStatusCode _statusCode;

    public FakeHttpMessageHandler(HttpStatusCode statusCode)
    {
        _statusCode = statusCode;
    }

    public List<Uri?> RequestedUris { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        RequestedUris.Add(request.RequestUri);
        return Task.FromResult(CreateResponse(request));
    }

    private HttpResponseMessage CreateResponse(HttpRequestMessage request)
    {
        return new HttpResponseMessage(_statusCode) { RequestMessage = request };
    }
}
