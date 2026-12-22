using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using Imostra.Frame;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// Videos and sounds for the page (docs/plans/21-PLAN-video-streaming.md 3.3): a small HTTP server on `localhost`, so a
/// player reads a file in ranges as it plays. WebView2's WebResourceRequested takes a response stream in whole, which
/// for a large video ends the process (0xE0000008); this server never hands WebView2 a stream. It serves only the files
/// a link was handed out for (Link), behind a random token per session; a share that does not answer gets 503 at once
/// (NetworkGuard). Reads are not queued through Reading: the player paces them, block by block.
/// </summary>
static class StreamServer
{
    // The page origins that may read a frame of a video into a canvas (plan 21 3.7): Imostra's own pages.
    static readonly HashSet<string> Origins = new(StringComparer.OrdinalIgnoreCase)
    {
        $"https://{WebFiles.Host}", $"https://{WebFiles.PaneHost}",
    };

    const int Block = 256 * 1024;
    const int Tries = 50;

    static readonly object gate = new();
    static string? root;   // http://localhost:<port>/<token>/
    static bool failed;
    static int lastId;
    static readonly ConcurrentDictionary<string, (string Path, string Type)> files = new();
    static readonly ConcurrentDictionary<string, string> ids = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The link a player plays a file at, `type` its content type; null when the server cannot start (the
    /// player then fails and shows its still). Starts the server with the first link asked. Touches no disk.</summary>
    public static string? Link(string path, string type)
    {
        if (Root() is not { } r) return null;
        var id = ids.GetOrAdd(path, _ => Interlocked.Increment(ref lastId).ToString(CultureInfo.InvariantCulture));
        files[id] = (path, type);
        return $"{r}{id}/{Uri.EscapeDataString(Path.GetFileName(path))}";
    }

    /// <summary>The link a player or picture reads a media server's item at (docs/plans/executed/22-PLAN-media-server.md 3.4): the
    /// server's own address is http on another machine, which a page of Imostra's (https) may not load (mixed content);
    /// this server passes the requests on, ranges included. Null when the server cannot start.</summary>
    public static string? Relay(string url, string type)
    {
        if (Root() is not { } r) return null;
        var id = ids.GetOrAdd(url, _ => Interlocked.Increment(ref lastId).ToString(CultureInfo.InvariantCulture));
        files[id] = (url, type);
        return $"{r}{id}/{Uri.EscapeDataString(Path.GetFileName(new Uri(url).AbsolutePath))}";
    }

    static readonly HttpClient relay = new() { Timeout = Timeout.InfiniteTimeSpan };

    // A media server's item passed on: the player's range asked of the server, its answer handed back as it comes.
    static async Task Pass(HttpListenerRequest request, HttpListenerResponse response, (string Path, string Type) file)
    {
        using var ask = new HttpRequestMessage(request.HttpMethod == "HEAD" ? HttpMethod.Head : HttpMethod.Get, file.Path);
        if (request.Headers["Range"] is { } range) ask.Headers.TryAddWithoutValidation("Range", range);
        using var answer = await relay.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead);
        response.StatusCode = (int)answer.StatusCode;
        response.ContentType = answer.Content.Headers.ContentType?.ToString() ?? file.Type;
        response.AddHeader("Accept-Ranges", "bytes");
        if (answer.Content.Headers.ContentRange is { } served) response.AddHeader("Content-Range", served.ToString());
        if (answer.Content.Headers.ContentLength is { } length) response.ContentLength64 = length;
        if (request.HttpMethod == "HEAD") return;
        await using var body = await answer.Content.ReadAsStreamAsync();
        await body.CopyToAsync(response.OutputStream, Block);
    }

    // The server started once, on a free port in the dynamic range.
    static string? Root()
    {
        lock (gate)
        {
            if (root is not null || failed) return root;
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
            for (var i = 0; i < Tries; i++)
            {
                var port = Random.Shared.Next(49152, 65536);
                var listener = new HttpListener();
                listener.Prefixes.Add($"http://localhost:{port}/");
                try { listener.Start(); }
                catch (HttpListenerException) { listener.Close(); continue; }
                root = $"http://localhost:{port}/{token}/";
                _ = Task.Run(() => Accept(listener, token));
                return root;
            }
            failed = true;
            return null;
        }
    }

    static async Task Accept(HttpListener listener, string token)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await listener.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            _ = Task.Run(() => Answer(context, token));
        }
    }

    static async Task Answer(HttpListenerContext context, string token)
    {
        var response = context.Response;
        var done = false;
        try
        {
            await Serve(context.Request, response, token);
            done = true;
        }
        // A player drops a request all the time while seeking; a file gone meanwhile. Nothing to tell.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
        finally
        {
            try { if (done) response.Close(); else response.Abort(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
        }
    }

    static async Task Serve(HttpListenerRequest request, HttpListenerResponse response, string token)
    {
        var parts = request.Url!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts[0] != token || !files.TryGetValue(parts[1], out var file)) { response.StatusCode = 404; return; }
        if (request.HttpMethod is not ("GET" or "HEAD")) { response.StatusCode = 405; return; }
        if (request.Headers["Origin"] is { } origin && Origins.Contains(origin))
        {
            response.AddHeader("Access-Control-Allow-Origin", origin);
            response.AddHeader("Vary", "Origin");
        }
        // An .mts or .m2ts repacked while it plays (docs/plans/executed/22-PLAN-media-server.md 3.6).
        if (request.QueryString["mts"] is { } op)
        {
            if (NetworkGuard.IsNetwork(file.Path) && !await NetworkGuard.Reachable(file.Path)) { response.StatusCode = 503; return; }
            var path = file.Path;
            var http = path.StartsWith("http", StringComparison.OrdinalIgnoreCase);
            // An .mts or .m2ts with H.264: repacked as it is (plan 22). One with an MPEG-2 picture (a Blu-ray's,
            // docs/plans/executed/27-PLAN-iso-and-dvd.md 3.10) and every other video the page cannot play goes through
            // ffmpeg (docs/plans/executed/28-PLAN-ffmpeg.md 3.2, 3.3).
            if (Path.GetExtension(path).ToLowerInvariant() is ".mts" or ".m2ts" && (http || !await Mts.MtsFile.IsMpeg2(path)))
            {
                await Mts.MtsFile.Serve(path, op, request, response);
                return;
            }
            // A VOB, read in place when it is inside a disc image; a DVD's title or run of cells (Disc.TitlePath,
            // SegmentPath) out of its VOBs as one stream, with the sound the DVD's program chose (27 3.6, 3.7).
            Func<Ff.Input> open = http ? () => Ff.Input.Of(path)
                : () => Ff.Input.Of(Dvd.Disc.OpenVirtual(path) ?? Contained.OpenRead(path) ?? File.OpenRead(path));
            var sound = Dvd.Disc.IsSegment(path) ? Dvd.Disc.SoundOf(path) : -1;
            await Ff.Transcoded.Serve(path, open, op, request, response, sound);
            return;
        }
        if (file.Path.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            try { await Pass(request, response, file); }
            catch (HttpRequestException) { response.StatusCode = 502; }
            return;
        }
        if (NetworkGuard.IsNetwork(file.Path) && !await NetworkGuard.Reachable(file.Path)) { response.StatusCode = 503; return; }
        Stream stream;
        // A MIDI file (docs/plans/executed/29-PLAN-midi.md 3.3): made sound with the SoundFont and served as a WAV; `?midi=check`
        // answers whether there is a SoundFont, so the page asks for one when there is none.
        if (Midi.Is(file.Path))
        {
            var soundFont = await Task.Run(Midi.SoundFont);
            if (request.QueryString["midi"] == "check")
            {
                // { ready, problem }: no SoundFont where the setting says; or why the SoundFont or the file cannot be read.
                var problem = soundFont is null ? null : await Midi.Problem(file.Path, soundFont);
                var body = System.Text.Encoding.UTF8.GetBytes(new System.Text.Json.Nodes.JsonObject { ["ready"] = soundFont is not null, ["problem"] = problem }.ToJsonString());
                response.ContentType = "application/json";
                response.ContentLength64 = body.Length;
                await response.OutputStream.WriteAsync(body);
                return;
            }
            if (soundFont is null) { response.StatusCode = 503; return; }
            // Served while it is made: only the SoundFont and the file are waited for (their length gives the WAV's).
            try
            {
                var sound = await Task.Run(() => Midi.Start(file.Path, soundFont));
                await sound.Ready;
                stream = sound.Open();
            }
            catch (Exception ex) when (Midi.Unreadable(ex))
            {
                response.StatusCode = 502;
                return;
            }
        }
        else try
        {
            // A file inside a container (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.3): in a disc image read in place, in an
            // archive from its copy.
            if (Contained.Is(file.Path))
                stream = Contained.OpenRead(file.Path) ?? (await Contained.Local(file.Path) is { } copy
                    ? new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, true)
                    : throw new IOException("not extracted"));
            else stream = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { response.StatusCode = 404; return; }
        await using (stream)
        {
            var total = stream.Length;
            response.AddHeader("Accept-Ranges", "bytes");
            var (status, from, to) = Range(request.Headers["Range"], total);
            response.StatusCode = status;
            if (status == 416) { response.AddHeader("Content-Range", $"bytes */{total}"); return; }
            response.ContentType = file.Type;
            if (status == 206) response.AddHeader("Content-Range", $"bytes {from}-{to}/{total}");
            response.ContentLength64 = to - from + 1;
            if (request.HttpMethod == "HEAD") return;
            stream.Position = from;
            var buffer = new byte[Block];
            for (var left = to - from + 1; left > 0;)
            {
                var n = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)));
                if (n == 0) break;
                await response.OutputStream.WriteAsync(buffer.AsMemory(0, n));
                left -= n;
            }
        }
    }

    /// <summary>What a Range header asks of a file of `total` bytes: 200 (no range, or one not understood: the whole
    /// file), 206 with the first and last byte (`bytes=a-b`, `bytes=a-`, `bytes=-n`; of several ranges the first), or 416
    /// (outside the file).</summary>
    internal static (int Status, long From, long To) Range(string? header, long total)
    {
        var whole = (200, 0L, total - 1);
        if (header is null || !header.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return whole;
        var ends = header[6..].Split(',')[0].Trim().Split('-');
        if (ends.Length != 2) return whole;
        static bool Number(string s, out long v) => long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v);
        long from, to;
        if (ends[0].Length == 0)
        {
            if (!Number(ends[1], out var last)) return whole;
            if (last == 0) return (416, 0, 0);
            from = Math.Max(0, total - last);
            to = total - 1;
        }
        else
        {
            if (!Number(ends[0], out from)) return whole;
            if (ends[1].Length == 0) to = total - 1;
            else if (Number(ends[1], out to)) to = Math.Min(to, total - 1);
            else return whole;
        }
        return from >= total || to < from ? (416, 0, 0) : (206, from, to);
    }
}
