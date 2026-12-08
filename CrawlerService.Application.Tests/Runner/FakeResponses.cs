using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace CrawlerService.Application.Tests.Runner;

//Builders of the canned responses served by FakeHttpMessageHandler
internal static class FakeResponses
{
    public const string HtmlMediaType = "text/html";

    public static HttpResponseMessage Ok(string content, string? mediaType = HtmlMediaType)
    {
        return Ok(Encoding.UTF8.GetBytes(content), mediaType);
    }

    public static HttpResponseMessage Gzipped(string content, string mediaType)
    {
        return Ok(Compress(content), mediaType);
    }

    public static HttpResponseMessage Status(HttpStatusCode statusCode)
    {
        return new HttpResponseMessage(statusCode);
    }

    public static HttpResponseMessage Redirect(HttpStatusCode statusCode, params string[] locations)
    {
        var response = new HttpResponseMessage(statusCode);
        response.Headers.TryAddWithoutValidation("Location", locations);
        return response;
    }

    //successful response whose body throws when read: proves that the runner did not read it
    public static HttpResponseMessage Unreadable(string mediaType)
    {
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnreadableContent(mediaType) };
    }

    private static HttpResponseMessage Ok(byte[] content, string? mediaType)
    {
        var byteArrayContent = new ByteArrayContent(content);
        byteArrayContent.Headers.ContentType = mediaType is null ? null : new MediaTypeHeaderValue(mediaType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = byteArrayContent };
    }

    private static byte[] Compress(string content)
    {
        using var compressed = new MemoryStream();
        using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(content));
        }

        return compressed.ToArray();
    }
}
