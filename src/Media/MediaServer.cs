using System.Text.RegularExpressions;
using Imostra.Frame;
using Imostra.Frame.Shell;
using Microsoft.Web.WebView2.Core;

namespace Imostra.Media;

/// <summary>
/// Thumbnails and pictures served to the page by URL (docs/plans/01-PLAN-foundation.md 3.10), under
/// https://imostra.example/~media/: the page gets keys and sizes, the browser loads, caches and lets go of the images
/// itself. Every request is answered off the window's thread (3.13): its data read in the background, the answer
/// handed back on the window's thread, as WebView2 wants it.
/// </summary>
static partial class MediaServer
{
    public const string Prefix = "/~media/";

    /// <summary>The URL of a file's thumbnail at `px`, with its size; a null URL when Windows has none for it. Makes it
    /// when it is not known (on an STA thread).</summary>
    public static Thumbnails.Thumb Thumb(string path, int px)
    {
        var t = Library.Thumb(path, px);
        if (t?.Data is null) return new Thumbnails.Thumb(null, 0, 0);
        return new Thumbnails.Thumb(ThumbUrl(path, px), t.Width, t.Height);
    }

    public static string ThumbUrl(string path, int px)
    {
        long changed = 0;
        try { changed = Library.Stamp(path, File.GetLastWriteTimeUtc(path).Ticks); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        return ThumbUrl(path, px, changed);
    }

    /// <summary>The same with the file's date as known already (the pane's listing), so nothing asks the disk: `k` only
    /// tells the browser's cache a changed file apart.</summary>
    public static string ThumbUrl(string path, int px, long changed) =>
        $"https://{WebFiles.Host}{Prefix}thumb?s={px}&k={changed}{Turned(path)}&p={Uri.EscapeDataString(path)}";

    // A file turned (docs/plans/executed/13-PLAN-rotate.md 3.8): its addresses change, so the browser does not show the old
    // picture from its cache (with its dates kept, its date says nothing).
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> turns = new(StringComparer.OrdinalIgnoreCase);
    public static void Bump(string path) => turns.AddOrUpdate(path, 1, (_, n) => n + 1);
    static string Turned(string path) => turns.TryGetValue(path, out var n) ? $"&v={n}" : "";

    /// <summary>The URL of a file itself (full screen): the browser shows what it can (JPEG, PNG, GIF, WebP, AVIF, BMP,
    /// SVG, MP4, WebM); other types are decoded by Windows at the size asked.</summary>
    public static string FileUrl(string path, int width, int height) =>
        $"https://{WebFiles.Host}{Prefix}file?w={width}&h={height}{Turned(path)}&p={Uri.EscapeDataString(path)}";

    /// <summary>Types the browser shows itself, with their content type.</summary>
    public static readonly Dictionary<string, string> BrowserTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".jpe"] = "image/jpeg", [".jfif"] = "image/jpeg",
        [".png"] = "image/png", [".gif"] = "image/gif", [".webp"] = "image/webp", [".avif"] = "image/avif",
        [".bmp"] = "image/bmp", [".ico"] = "image/x-icon", [".svg"] = "image/svg+xml",
        [".mp4"] = "video/mp4", [".m4v"] = "video/mp4", [".mov"] = "video/mp4", [".webm"] = "video/webm",
        [".ogv"] = "video/ogg", [".mkv"] = "video/webm",
    };

    /// <summary>Answers a request under <see cref="Prefix"/>; false when it is not one.</summary>
    public static bool TryServe(CoreWebView2 core, CoreWebView2WebResourceRequestedEventArgs e, Uri uri)
    {
        if (Parse(uri) is not ({ } kind, { } query)) return false;
        var path = query.GetValueOrDefault("p") ?? "";
        var range = e.Request.Headers.Contains("Range") ? e.Request.Headers.GetHeader("Range") : null;
        var ui = SynchronizationContext.Current;
        var deferral = e.GetDeferral();
        _ = Task.Run(async () =>
        {
            Answer answer;
            try
            {
                answer = kind switch
                {
                    "thumb" => await ThumbAnswer(path, int.TryParse(query.GetValueOrDefault("s"), out var px) ? px : 192),
                    "file" => await FileAnswer(path, range, Int(query, "w"), Int(query, "h")),
                    "tile" => await TileAnswer(Int(query, "z"), Int(query, "x"), Int(query, "y")),
                    // Convert's preview, from memory (docs/plans/19-PLAN-convert.md 3.12).
                    "converted" => ConvertOps.Served(query.GetValueOrDefault("k") ?? "") is { } c
                        ? new Answer(new MemoryStream(c.Data, false), 200, "OK", $"Content-Type: {c.Type}") : Answer.NotFound,
                    _ => Answer.NotFound,
                };
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                answer = Answer.NotFound;
            }
            void Complete()
            {
                try
                {
                    e.Response = core.Environment.CreateWebResourceResponse(answer.Body, answer.Status, answer.Reason, answer.Headers);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
                finally { deferral.Complete(); }
            }
            if (ui is null) Complete(); else ui.Post(_ => Complete(), null);
        });
        return true;
    }

    static int Int(Dictionary<string, string> q, string name) => int.TryParse(q.GetValueOrDefault(name), out var v) ? v : 0;

    sealed record Answer(Stream? Body, int Status, string Reason, string Headers)
    {
        public static readonly Answer NotFound = new(null, 404, "Not Found", "");
    }

    static async Task<Answer> ThumbAnswer(string path, int px)
    {
        if (!Thumbnails.Sizes.Contains(px)) px = Thumbnails.Sizes[1];
        // Made a moment ago: in memory. Otherwise read from the store, or made (an STA thread).
        var t = await Reading.Run(path, "page", Reading.Kind.InView, () => Library.Thumb(path, px));
        if (t?.Data is null) return Answer.NotFound;
        return new Answer(new MemoryStream(t.Data, false), 200, "OK", $"Content-Type: {t.Type}\nCache-Control: max-age=31536000, immutable");
    }

    // A map tile (docs/plans/executed/09-PLAN-map.md 3.8): from the tile store, or fetched when allowed; none: the shipped map
    // shows through.
    static async Task<Answer> TileAnswer(int z, int x, int y) =>
        await MapTiles.Tile(z, x, y) is { } data ? new Answer(new MemoryStream(data, false), 200, "OK", "Content-Type: image/png") : Answer.NotFound;

    static async Task<Answer> FileAnswer(string path, string? range, int width, int height)
    {
        if (!Path.IsPathFullyQualified(path)) return Answer.NotFound;
        // Read ahead (plan 07) is asked before the file is: its drive pulled out or its share gone, what was read is
        // still shown (docs/plans/executed/07-PLAN-preload.md 3.8).
        async Task<bool> There() => await NetworkGuard.Reachable(path) && File.Exists(path);
        // A picture its sidecar turns (plan 13 3.11): as the others below, Windows' picture of it turned.
        if (BrowserTypes.TryGetValue(Path.GetExtension(path), out var type) && !(type.StartsWith("image/", StringComparison.Ordinal)
            && await Task.Run(() => RawOrientation.TurnedBySidecar(path))))
        {
            // Read ahead (plan 07): from memory.
            if (range is null && Preload.TryGet(path, 0) is { } kept)
                return new Answer(new MemoryStream(kept.Data, false), 200, "OK", $"Content-Type: {type}\nAccept-Ranges: bytes\nContent-Length: {kept.Data.Length}");
            if (!await There()) return Answer.NotFound;
            // A picture: read whole here, in the background, so WebView2 does not read it from a share itself through
            // the body stream (not checked on which thread it does). A video is read in ranges, as it plays.
            if (range is null && type.StartsWith("image/", StringComparison.Ordinal))
            {
                var data = await Reading.Run(path, "full screen", Reading.Kind.FullScreen, () => File.ReadAllBytes(path));
                return new Answer(new MemoryStream(data, false), 200, "OK", $"Content-Type: {type}\nAccept-Ranges: bytes\nContent-Length: {data.Length}");
            }
            return Ranged(path, type, range);
        }
        // Not shown by the browser (HEIC, TIFF, RAW, ...): Windows' picture of it at the size of the screen.
        var side = Math.Clamp(Math.Max(width, height), 256, 8192);
        if (Preload.TryGet(path, side) is { } made) return new Answer(new MemoryStream(made.Data, false), 200, "OK", $"Content-Type: {made.Type}");
        if (!await There()) return Answer.NotFound;
        var picture = await Reading.Run<(byte[] Data, string Ext)?>(path, "full screen", Reading.Kind.FullScreen, () => Reading.Decode(() =>
        {
            using var bitmap = RawOrientation.Make(path, side);   // a RAW turned by its sidecar (plan 13 3.6)
            return bitmap is null ? ((byte[], string)?)null : Thumbnails.Encode(bitmap);
        }));
        if (picture is not { } p) return Answer.NotFound;
        return new Answer(new MemoryStream(p.Data, false), 200, "OK", $"Content-Type: {(p.Ext == ".png" ? "image/png" : "image/jpeg")}");
    }

    // The file, or the part of it a Range header asks (a video seeking).
    static Answer Ranged(string path, string type, string? range)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, FileOptions.Asynchronous);
        var length = file.Length;
        if (range is not null && RangeHeader().Match(range) is { Success: true } m)
        {
            var start = m.Groups[1].Value.Length > 0 ? long.Parse(m.Groups[1].Value) : Math.Max(0, length - long.Parse(m.Groups[2].Value));
            var end = m.Groups[1].Value.Length > 0 && m.Groups[2].Value.Length > 0 ? long.Parse(m.Groups[2].Value) : length - 1;
            end = Math.Min(end, length - 1);
            if (start >= length || start > end)
            {
                file.Dispose();
                return new Answer(null, 416, "Range Not Satisfiable", $"Content-Range: bytes */{length}");
            }
            return new Answer(new Part(file, start, end - start + 1), 206, "Partial Content",
                $"Content-Type: {type}\nAccept-Ranges: bytes\nContent-Range: bytes {start}-{end}/{length}\nContent-Length: {end - start + 1}");
        }
        return new Answer(file, 200, "OK", $"Content-Type: {type}\nAccept-Ranges: bytes\nContent-Length: {length}");
    }

    [GeneratedRegex(@"^bytes=(\d*)-(\d*)$")]
    private static partial Regex RangeHeader();

    /// <summary>What a request under <see cref="Prefix"/> asks: its kind (thumb, file) and its query; nulls when it is
    /// not one.</summary>
    internal static (string? Kind, Dictionary<string, string>? Query) Parse(Uri uri)
    {
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        if (!path.StartsWith(Prefix, StringComparison.Ordinal)) return (null, null);
        return (path[Prefix.Length..], Query(uri.Query));
    }

    static Dictionary<string, string> Query(string query)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = part.IndexOf('=');
            if (i > 0) map[part[..i]] = Uri.UnescapeDataString(part[(i + 1)..]);
        }
        return map;
    }

    /// <summary>A part of a file, as a stream of its own (a range answer).</summary>
    sealed class Part(FileStream file, long start, long count) : Stream
    {
        long read;
        bool positioned;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => count;
        public override long Position { get => read; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int size)
        {
            if (!positioned) { file.Seek(start, SeekOrigin.Begin); positioned = true; }
            var n = file.Read(buffer, offset, (int)Math.Min(size, count - read));
            read += n;
            return n;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int size) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) file.Dispose();
            base.Dispose(disposing);
        }
    }
}
