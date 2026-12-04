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
        _ = Go(app, run, jobs, how);
        return new JsonObject { ["run"] = id };
    }

    static async Task Go(AppHost app, Run run, List<(string Source, string Dest, string IfThere)> jobs, Converting.How how)
    {
        var replaced = new List<string>();
        try
        {
            // The place names first, as Nominatim allows (one a second; Places.Find waits), kept for the run (3.6).
            var places = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            if (how.Place is not null && how.Information != "none")
            {
                var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
                var online = Places.Online(values);
                foreach (var (source, _, _) in jobs)
                {
                    if (run.Cancel.IsCancellationRequested) break;
                    if (places.ContainsKey(source)) continue;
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
                        if (there && ifThere == "skip") result["skipped"] = $"{Path.GetFileName(dest)} is there already";
                        else
                        {
                            var done = Converting.Write(new Converting.Job(source, dest, there && ifThere == "replace"), how,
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
}
