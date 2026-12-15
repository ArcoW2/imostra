using System.Diagnostics;
using System.Net;
using Imostra.Media;

namespace Imostra.Tests;

// The stream server for videos and sounds (docs/plans/21-PLAN-video-streaming.md 3.3, 3.8).
public class StreamServerTests
{
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(30) };

    static async Task<HttpResponseMessage> Get(string url, string? range = null, string? origin = null, HttpCompletionOption option = HttpCompletionOption.ResponseContentRead)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (range is not null) request.Headers.TryAddWithoutValidation("Range", range);
        if (origin is not null) request.Headers.TryAddWithoutValidation("Origin", origin);
        return await http.SendAsync(request, option);
    }

    static string TempFile(int size)
    {
        var path = Path.Combine(Path.GetTempPath(), "imostra-stream-" + Guid.NewGuid().ToString("N") + ".mp4");
        File.WriteAllBytes(path, Enumerable.Range(0, size).Select(i => (byte)(i % 251)).ToArray());
        return path;
    }

    [Theory]
    [InlineData(null, 200, 0L, 999L)]
    [InlineData("bytes=10-19", 206, 10L, 19L)]
    [InlineData("bytes=990-", 206, 990L, 999L)]
    [InlineData("bytes=-5", 206, 995L, 999L)]
    [InlineData("bytes=-5000", 206, 0L, 999L)]
    [InlineData("bytes=900-5000", 206, 900L, 999L)]
    [InlineData("bytes=0-1,5-6", 206, 0L, 1L)]
    [InlineData("bytes=1000-", 416, 0L, 0L)]
    [InlineData("bytes=20-10", 416, 0L, 0L)]
    [InlineData("bytes=-0", 416, 0L, 0L)]
    [InlineData("bytes=x-", 200, 0L, 999L)]
    [InlineData("items=0-1", 200, 0L, 999L)]
    public void ARangeHeaderIsRead(string? header, int status, long from, long to) =>
        Assert.Equal((status, from, to), StreamServer.Range(header, 1000));

    [Fact]
    public async Task ServesTheFileAndItsRanges()
    {
        var path = TempFile(1000);
        try
        {
            var link = StreamServer.Link(path, "video/mp4")!;
            Assert.StartsWith("http://localhost:", link);
            var bytes = File.ReadAllBytes(path);

            using (var whole = await Get(link))
            {
                Assert.Equal(HttpStatusCode.OK, whole.StatusCode);
                Assert.Equal("video/mp4", whole.Content.Headers.ContentType?.MediaType);
                Assert.Equal(bytes, await whole.Content.ReadAsByteArrayAsync());
            }
            using (var part = await Get(link, "bytes=10-19"))
            {
                Assert.Equal(HttpStatusCode.PartialContent, part.StatusCode);
                Assert.Equal("bytes 10-19/1000", part.Content.Headers.GetValues("Content-Range").Single());
                Assert.Equal(bytes[10..20], await part.Content.ReadAsByteArrayAsync());
            }
            using (var last = await Get(link, "bytes=-5"))
                Assert.Equal(bytes[995..], await last.Content.ReadAsByteArrayAsync());
            using (var outside = await Get(link, "bytes=1000-"))
            {
                Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, outside.StatusCode);
                Assert.Equal("bytes */1000", outside.Content.Headers.GetValues("Content-Range").Single());
            }
            // The same file keeps its link.
            Assert.Equal(link, StreamServer.Link(path, "video/mp4"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task OnlyFilesHandedOutBehindTheTokenAreServed()
    {
        var path = TempFile(10);
        try
        {
            var link = new Uri(StreamServer.Link(path, "video/mp4")!);
            var parts = link.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);   // token, id, name
            var origin = link.GetLeftPart(UriPartial.Authority);
            using (var wrongToken = await Get($"{origin}/{new string('0', parts[0].Length)}/{parts[1]}/{parts[2]}"))
                Assert.Equal(HttpStatusCode.NotFound, wrongToken.StatusCode);
            using (var notHandedOut = await Get($"{origin}/{parts[0]}/999999/x.mp4"))
                Assert.Equal(HttpStatusCode.NotFound, notHandedOut.StatusCode);
            using (var noId = await Get($"{origin}/{parts[0]}/"))
                Assert.Equal(HttpStatusCode.NotFound, noId.StatusCode);
            using (var root = await Get($"{origin}/"))
                Assert.Equal(HttpStatusCode.NotFound, root.StatusCode);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task OnlyImostrasOwnPagesMayReadAFrame()
    {
        var path = TempFile(10);
        try
        {
            var link = StreamServer.Link(path, "video/mp4")!;
            using (var own = await Get(link, origin: "https://imostra.example"))
                Assert.Equal("https://imostra.example", own.Headers.GetValues("Access-Control-Allow-Origin").Single());
            using (var pane = await Get(link, origin: "https://imostra-panes.example"))
                Assert.Equal("https://imostra-panes.example", pane.Headers.GetValues("Access-Control-Allow-Origin").Single());
            using (var other = await Get(link, origin: "https://elsewhere.example"))
                Assert.False(other.Headers.Contains("Access-Control-Allow-Origin"));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task AShareThatDoesNotAnswerGets503AtOnce()
    {
        var link = StreamServer.Link(@"\\imostra-stream-test.invalid\share\a.mp4", "video/mp4")!;
        using (var first = await Get(link))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, first.StatusCode);
        var clock = Stopwatch.StartNew();
        using (var again = await Get(link))
            Assert.Equal(HttpStatusCode.ServiceUnavailable, again.StatusCode);
        Assert.True(clock.ElapsedMilliseconds < 500, $"took {clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task AFileGoneGets404()
    {
        var path = TempFile(10);
        var link = StreamServer.Link(path, "video/mp4")!;
        File.Delete(path);
        using var gone = await Get(link);
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task ADroppedRequestLeavesTheServerServing()
    {
        var path = TempFile(32 * 1024 * 1024);
        try
        {
            var link = StreamServer.Link(path, "video/mp4")!;
            for (var i = 0; i < 3; i++)
            {
                using var dropped = await Get(link, "bytes=0-", option: HttpCompletionOption.ResponseHeadersRead);
                Assert.Equal(HttpStatusCode.PartialContent, dropped.StatusCode);
                await using var body = await dropped.Content.ReadAsStreamAsync();
                var some = new byte[1024];
                await body.ReadExactlyAsync(some);
            }   // disposed with most of the file unread: the player gave it up
            using var next = await Get(link, "bytes=0-9");
            Assert.Equal(HttpStatusCode.PartialContent, next.StatusCode);
            Assert.Equal(10, (await next.Content.ReadAsByteArrayAsync()).Length);
        }
        finally { File.Delete(path); }
    }
}
