using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;

namespace CrawlerService.Application.Tests.Runner;

//Http content with a media type whose body throws when it is read
internal sealed class UnreadableContent : HttpContent
{
    public UnreadableContent(string mediaType)
    {
        Headers.ContentType = new MediaTypeHeaderValue(mediaType);
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        throw new InvalidOperationException("The body of this content must not be read");
    }

    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
