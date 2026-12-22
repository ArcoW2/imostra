using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// The Convert dialog's requests (docs/plans/19-PLAN-convert.md 3.1, 3.7, 3.8; its page: src/web/convert.js and
/// convertdialog.js): the types Imostra writes, the destination checked (the folder, which files are there), and the run:
/// one picture after the other on an STA thread of its own, its progress asked by the dialog, Cancel after the picture
/// being written. Nothing here runs on the window's thread.
/// </summary>
static class ConvertOps
{
    /// <summary>The types Convert writes (HEIC only where Windows' encoder is), the settings' JPEG quality.</summary>
    public static async Task<JsonObject> Types()
    {
        var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
        var types = await Task.Run(() => Codecs.WriteTypes);
        var quality = values?["convertJpegQuality"] is JsonValue q && q.TryGetValue<double>(out var d) ? (int)Math.Clamp(d, 1, 100) : 90;
        return new JsonObject
        {
            ["types"] = new JsonArray([.. types.Select(t => (JsonNode)new JsonObject { ["name"] = t.Name, ["ext"] = t.Ext })]),
            ["quality"] = quality,
        };
    }

    // ---------- The destination checked (3.2, 3.7) ----------

    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Why a folder typed in Folder cannot be one, or null. A folder with a drive or share must be on one that
    /// is there and not be a file; one without (`web\small`) is taken inside each picture's own folder; a folder that
    /// is not there is fine (made on Convert).</summary>
    public static string? FolderProblem(string folder)
    {
        folder = folder.Trim();
        if (folder.Length == 0) return "no folder typed";
        var unc = folder.StartsWith(@"\\", StringComparison.Ordinal);
        var drive = folder.Length >= 2 && folder[1] == ':' && char.IsAsciiLetter(folder[0]);
        if (drive && (folder.Length == 2 || folder[2] != '\\')) return "a drive needs a \\ after it (D:\\...)";
        var rest = drive ? folder[3..] : unc ? folder[2..] : folder;
        if (rest.IndexOfAny(['<', '>', ':', '"', '|', '?', '*', '/']) is var bad and >= 0) return $"it holds {rest[bad]}";
        foreach (var part in rest.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (Reserved.Contains(part.Split('.')[0])) return $"{part} is a name Windows keeps for itself";
            if (part.EndsWith('.') && part is not "." and not ".." || part.EndsWith(' ')) return $"{part} ends with a dot or a space";
        }
        if (!drive && !unc) return null;
        if (unc && rest.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length < 2) return "a share needs \\\\server\\share";
        try
        {
            var root = Path.GetPathRoot(folder);
            if (root is null || !Directory.Exists(root)) return $"{root} is not there";
            if (File.Exists(folder.TrimEnd('\\'))) return "that is a file, not a folder";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ex.Message; }
        return null;
    }

    /// <summary>{ folder?, dests: [path] } -> { folderProblem, exists: [bool] }, off the window's thread.</summary>
    public static Task<JsonObject> Check(JsonObject msg) => Task.Run(() =>
    {
        var folder = msg["folder"] is JsonValue f && f.TryGetValue<string>(out var s) ? s : null;
        var dests = msg["dests"]?.AsArray().Select(n => n?.GetValue<string>() ?? "").ToList() ?? [];
        var exists = new JsonArray();
        foreach (var d in dests)
        {
            bool there;
            try { there = d.Length > 0 && File.Exists(d); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { there = false; }
            exists.Add(there);
        }
        return new JsonObject { ["folderProblem"] = folder is null ? null : FolderProblem(folder), ["exists"] = exists };
    });

    // ---------- The run (3.8) ----------

    sealed class Run
    {
        public int Total, Done;
        public volatile string? Current;
        public volatile bool Finished;
        public readonly CancellationTokenSource Cancel = new();
        public readonly ConcurrentQueue<JsonObject> Results = new();
    }

    static readonly ConcurrentDictionary<string, Run> runs = new();

    /// <summary>A name not there yet: `name (2).jpg`, `name (3).jpg`, ...</summary>
    internal static string Numbered(string dest)
    {
        var folder = Path.GetDirectoryName(dest) ?? "";
        var stem = Path.GetFileNameWithoutExtension(dest);
        var ext = Path.GetExtension(dest);
        for (var n = 2; ; n++)
        {
            var next = Path.Combine(folder, $"{stem} ({n}){ext}");
            if (!File.Exists(next)) return next;
        }
    }

    /// <summary>{ jobs: [{ source, dest, ifThere: replace | skip | number }], how } -> { run }: started, its progress asked
    /// with <see cref="Progress"/>.</summary>
    public static JsonObject Start(AppHost app, JsonObject msg)
    {
        var how = Converting.How.From(msg["how"] as JsonObject ?? new JsonObject());
        var jobs = msg["jobs"]?.AsArray().OfType<JsonObject>().Select(j => (
            Source: j["source"]?.GetValue<string>() ?? "",
            Dest: j["dest"]?.GetValue<string>() ?? "",
            IfThere: j["ifThere"]?.GetValue<string>() ?? "skip")).Where(j => j.Source.Length > 0 && j.Dest.Length > 0).ToList() ?? [];
        var id = Guid.NewGuid().ToString("N");
        var run = new Run { Total = jobs.Count };
        runs[id] = run;
        // Sound and video (docs/plans/executed/30-PLAN-convert-sound-video.md 3.5): by ffmpeg, not on an STA thread.
        if (msg["how"]?["media"] is JsonObject) _ = Task.Run(() => GoMedia(app, run, jobs, MediaConverting.From((JsonObject)msg["how"]!)));
        else _ = Go(app, run, jobs, how);
        return new JsonObject { ["run"] = id };
    }

    // Each file in turn, its progress by the time written against its length; Stop also stops the file being written
    // (removed, nothing left of it).
    static void GoMedia(AppHost app, Run run, List<(string Source, string Dest, string IfThere)> jobs, MediaConverting.How how)
    {
        var replaced = new List<string>();
        try
        {
            foreach (var (source, dest0, ifThere) in jobs)
            {
                if (run.Cancel.IsCancellationRequested) break;
                var name = Path.GetFileName(source.TrimEnd('\\'));
                run.Current = name;
                var result = new JsonObject { ["source"] = source };
                try
                {
                    var dest = dest0;
                    var there = File.Exists(dest);
                    if (there && ifThere == "number") { dest = Numbered(dest); there = false; }
                    if (there && ifThere == "skip") result["skipped"] = $"{Path.GetFileName(dest)} is there already";
                    else
                    {
                        var done = MediaConverting.Write(new Converting.Job(source, dest, there && ifThere == "replace"), how,
                            p => run.Current = $"{name}: {(int)(p * 100)} %", run.Cancel.Token);
                        result["written"] = new JsonArray([.. done.Written.Select(w => (JsonNode)w)]);
                        if (there && done.Error is null) { result["replaced"] = true; replaced.Add(dest); }
                        if (done.Note is not null) result["note"] = done.Note;
                        if (done.Error is not null) result["error"] = done.Error;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
                {
                    result["error"] = ex.Message;
                }
                run.Results.Enqueue(result);
                Interlocked.Increment(ref run.Done);
            }
        }
        finally
        {
            run.Current = null;
            run.Finished = true;
            if (replaced.Count > 0)
            {
                foreach (var r in replaced) MediaServer.Bump(r);
                var changed = new JsonObject { ["event"] = "mediaChanged", ["ids"] = new JsonArray([.. replaced.Select(r => (JsonNode)r)]) };
                foreach (var w in app.Windows.ToList()) w.BeginInvoke(() => w.Tell((JsonObject)changed.DeepClone()));
            }
        }
    }

    static async Task Go(AppHost app, Run run, List<(string Source, string Dest, string IfThere)> jobs, Converting.How how)
    {
        var replaced = new List<string>();
        try
        {
            // A media server's pictures fetched first, to files in the temporary folder that are read in their place
            // (docs/plans/executed/22-PLAN-media-server.md 3.4); the results still name the item.
            var local = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var (source, _, _) in jobs)
            {
                if (run.Cancel.IsCancellationRequested) break;
                if (local.ContainsKey(source) || MediaServers.Of(source) is null) continue;
                run.Current = "fetching from the media server";
                local[source] = await MediaServers.LocalCopy(source, run.Cancel.Token);
            }
            string? Read(string source) => local.TryGetValue(source, out var file) ? file : source;
            // The place names first, as Nominatim allows (one a second; Places.Find waits), kept for the run (3.6).
            var places = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            if (how.Place is not null && how.Information != "none")
            {
                var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
                var online = Places.Online(values);
                foreach (var (source0, _, _) in jobs)
                {
                    if (run.Cancel.IsCancellationRequested) break;
                    if (Read(source0) is not { } source || places.ContainsKey(source)) continue;
                    run.Current = $"place name of {Path.GetFileName(source)}";
                    var at = await Task.Run(() => Converting.Position(source));
                    places[source] = at is { } p ? await Places.Find(p.Lat, p.Lon, online) : null;
                }
            }
            await StaWorker.Once("convert", () =>
            {
                foreach (var (source, dest0, ifThere) in jobs)
                {
                    if (run.Cancel.IsCancellationRequested) break;
                    run.Current = Path.GetFileName(source);
                    var result = new JsonObject { ["source"] = source };
                    try
                    {
                        var dest = dest0;
                        var there = File.Exists(dest);
                        if (there && ifThere == "number") { dest = Numbered(dest); there = false; }
                        if (Read(source) is not { } file) result["error"] = "the media server did not give the picture";
                        else if (there && ifThere == "skip") result["skipped"] = $"{Path.GetFileName(dest)} is there already";
                        else
                        {
                            var done = Converting.Write(new Converting.Job(file, dest, there && ifThere == "replace"), how,
                                s => places.GetValueOrDefault(s));
                            result["written"] = new JsonArray([.. done.Written.Select(w => (JsonNode)w)]);
                            if (there && done.Error is null) { result["replaced"] = true; replaced.Add(dest); }
                            if (done.Note is not null) result["note"] = done.Note;
                            if (done.Error is not null) result["error"] = done.Error;
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
                    {
                        result["error"] = ex.Message;
                    }
                    run.Results.Enqueue(result);
                    Interlocked.Increment(ref run.Done);
                }
                return true;
            });
        }
        finally
        {
            run.Current = null;
            run.Finished = true;
            // A file replaced: its thumbnails and previews again, in every window (as a turn does).
            if (replaced.Count > 0)
            {
                foreach (var r in replaced) MediaServer.Bump(r);
                var changed = new JsonObject { ["event"] = "mediaChanged", ["ids"] = new JsonArray([.. replaced.Select(r => (JsonNode)r)]) };
                foreach (var w in app.Windows.ToList()) w.BeginInvoke(() => w.Tell((JsonObject)changed.DeepClone()));
            }
        }
    }

    /// <summary>{ run } -> { total, done, current, finished, results: [what each picture gave since the last ask] }; a
    /// finished run is forgotten once its last results are given.</summary>
    public static JsonObject Progress(JsonObject msg)
    {
        var id = msg["run"]?.GetValue<string>() ?? "";
        if (!runs.TryGetValue(id, out var run)) return new JsonObject { ["finished"] = true, ["gone"] = true };
        var finished = run.Finished;
        var results = new JsonArray();
        while (run.Results.TryDequeue(out var r)) results.Add(r);
        if (finished) runs.TryRemove(id, out _);
        return new JsonObject
        {
            ["total"] = run.Total, ["done"] = run.Done, ["current"] = run.Current, ["finished"] = finished,
            ["cancelled"] = run.Cancel.IsCancellationRequested, ["results"] = results,
        };
    }

    /// <summary>{ run }: stopped after the picture being written.</summary>
    public static void Stop(JsonObject msg)
    {
        if (runs.TryGetValue(msg["run"]?.GetValue<string>() ?? "", out var run)) run.Cancel.Cancel();
    }

    // ---------- The conversion preview (3.12) ----------

    // A preview made: what the browser shows (the bytes themselves when it shows the type, else a PNG of them) and the
    // bytes as they would be written, for full screen. The last few kept, by key.
    sealed record Shown(byte[] Show, string ShowType, byte[] Data, string Ext);
    static readonly ConcurrentDictionary<string, Shown> shown = new();
    static readonly ConcurrentQueue<string> shownOrder = new();
    const int ShownKept = 6;   // previews kept for the page to load [chosen, not measured]
    static readonly SemaphoreSlim previewOne = new(1, 1);
    static int previewAsked;

    static readonly Dictionary<string, string> BrowserShows = new()
    {
        ["JPEG"] = "image/jpeg", ["PNG"] = "image/png", ["GIF"] = "image/gif", ["WebP"] = "image/webp", ["AVIF"] = "image/avif", ["BMP"] = "image/bmp",
    };

    /// <summary>{ source, how, part: developed | preview } -> { url, key, width, height, type, quality, own, lossless, bytes,
    /// description?, descriptionNote? } or { why }; { stale } when a newer preview was asked meanwhile (only the newest is
    /// made). Made off the window's thread, one at a time, in memory: nothing written.</summary>
    public static async Task<JsonObject> Preview(JsonObject msg)
    {
        var asked = Interlocked.Increment(ref previewAsked);
        await previewOne.WaitAsync();
        try
        {
            if (asked != Volatile.Read(ref previewAsked)) return new JsonObject { ["stale"] = true };
            var source = msg["source"]?.GetValue<string>() ?? "";
            // A media server's picture: from its file fetched (docs/plans/executed/22-PLAN-media-server.md 3.4).
            if (MediaServers.Of(source) is not null)
                source = await MediaServers.LocalCopy(source) ?? "";
            if (source.Length == 0) return new JsonObject { ["why"] = "the media server did not give the picture" };
            var how = Converting.How.From(msg["how"] as JsonObject ?? new JsonObject());
            var preview = RawOrientation.IsRaw(source) && (how.Raw == "preview" || how.Raw == "both" && msg["part"]?.GetValue<string>() == "preview");
            return await StaWorker.Once("convert preview", () =>
            {
                var (made, why) = Converting.Make(source, how, preview);
                if (made is null) return new JsonObject { ["why"] = why ?? "it cannot be converted" };
                var ext = Converting.ExtOf(made.Type);
                byte[] show;
                string showType;
                if (BrowserShows.TryGetValue(made.Type, out var t)) (show, showType) = (made.Data, t);
                else
                {
                    using var back = new ImageMagick.MagickImage(made.Data);
                    (show, showType) = (back.ToByteArray(ImageMagick.MagickFormat.Png), "image/png");
                }
                var key = Guid.NewGuid().ToString("N");
                shown[key] = new Shown(show, showType, made.Data, ext);
                shownOrder.Enqueue(key);
                while (shownOrder.Count > ShownKept && shownOrder.TryDequeue(out var old)) shown.TryRemove(old, out _);
                var answer = new JsonObject
                {
                    ["key"] = key, ["url"] = $"https://{WebFiles.Host}{MediaServer.Prefix}converted?k={key}",
                    ["width"] = made.Width, ["height"] = made.Height, ["type"] = made.Type, ["quality"] = made.Quality,
                    ["own"] = made.OwnQuality, ["lossless"] = made.Lossless, ["bytes"] = made.Data.Length,
                };
                // The description as it will be written with the place name (a name kept only: the preview goes online
                // for nothing).
                if (how.Place is { } place && how.Information != "none")
                {
                    var name = Converting.Position(source) is { } p ? Places.Find(p.Lat, p.Lon, online: false).GetAwaiter().GetResult() : null;
                    if (name is null) answer["descriptionNote"] = "no place name known for it yet (looked up on Convert when going online is allowed)";
                    else
                    {
                        var field = place.Field switch { "title" => "System.Title", "subject" => "System.Subject", _ => "System.Comment" };
                        var now = how.Where == "sidecar" && File.Exists(RawOrientation.SidecarOf(source))
                            ? Sidecar.Read(source, anyFile: true).GetValueOrDefault(field)?.ToString() : Converting.FieldText(source, field);
                        answer["description"] = Converting.WithPlace(now, name, place.Mode);
                    }
                }
                return answer;
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ImageMagick.MagickException or InvalidOperationException)
        {
            return new JsonObject { ["why"] = ex.Message };
        }
        finally { previewOne.Release(); }
    }

    /// <summary>A preview for the browser (MediaServer, `converted?k=`): its bytes and type, or null.</summary>
    public static (byte[] Data, string Type)? Served(string key) => shown.TryGetValue(key, out var s) ? (s.Show, s.ShowType) : null;

    /// <summary>A preview as the file it would be, in a temporary folder of its own (for full screen, which shows files):
    /// its path, or null when it is gone.</summary>
    public static string? PreviewFile(string key, string name)
    {
        if (!shown.TryGetValue(key, out var s)) return null;
        var folder = Path.Combine(Path.GetTempPath(), "imostra-convert-preview");
        Directory.CreateDirectory(folder);
        foreach (var old in Directory.GetFiles(folder))
            try { File.Delete(old); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var safe = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        var path = Path.Combine(folder, Path.GetFileNameWithoutExtension(safe) + s.Ext);
        File.WriteAllBytes(path, s.Data);
        return path;
    }
}
