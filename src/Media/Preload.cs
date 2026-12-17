using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// Pictures read ahead into memory when folders are shown (docs/plans/executed/07-PLAN-preload.md): the active pane's folder
/// first, then the other panes', each from its focused picture outward, from one background thread; each read is done
/// by its source's pool at the lowest rank, after everything else there is for that source
/// (docs/plans/executed/06-PLAN-reading-priorities.md). Full screen and the preview take a picture from here when it is in (<see cref="TryGet"/>).
/// The pages tell what the panes show (<see cref="Pane"/>, <see cref="Panes"/>) and what was seen (<see cref="Seen"/>).
/// </summary>
static class Preload
{
    public static readonly PreloadCache Cache = new();

    static bool onLocal = true, onNetwork = true, onRemovable = true;

    /// <summary>The settings (Library.Configure, at start and after every change).</summary>
    public static void Configure(JsonNode? values)
    {
        Cache.Budget = (long)(Math.Clamp(values?["preloadMB"]?.GetValue<double>() ?? 512, 0, 2048) * 1024 * 1024);
        onLocal = values?["preloadLocal"]?.GetValue<bool>() != false;
        onNetwork = values?["preloadNetwork"]?.GetValue<bool>() != false;
        onRemovable = values?["preloadRemovable"]?.GetValue<bool>() != false;
        if (Cache.Used > Cache.Budget) Cache.Clear();
        Wake();
    }

    // ---------- What the panes show ----------

    sealed record PaneState(string Folder, string[] Ids, string? Focus);

    static readonly object gate = new();
    static readonly Dictionary<string, PaneState> panes = [];
    static readonly List<string> recent = [];   // pane ids, the one active most recently first

    /// <summary>A list pane's folder, its media files in its order, and its focused item.</summary>
    public static void Pane(string pane, string folder, string[] ids, string? focus)
    {
        lock (gate)
        {
            panes[pane] = new PaneState(folder, ids, focus);
            if (!recent.Contains(pane)) recent.Add(pane);
        }
        Cache.Use(folder);
        Wake();
    }

    /// <summary>The list panes there are, and the active pane (a list pane, or another one: then the order stays).</summary>
    public static void Panes(string? active, IReadOnlyCollection<string> shown)
    {
        lock (gate)
        {
            foreach (var p in panes.Keys.Where(p => !shown.Contains(p)).ToList()) panes.Remove(p);
            recent.RemoveAll(p => !shown.Contains(p));
            failed.Clear();   // tried again: a share may be back
            if (active is not null && shown.Contains(active))
            {
                recent.Remove(active);
                recent.Insert(0, active);
            }
        }
        Wake();
    }

    /// <summary>The ranks of the folders shown: 0 the active pane's, then the others by how recently their pane was active.</summary>
    internal static Dictionary<string, int> Ranks()
    {
        lock (gate)
        {
            var ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var rank = 0;
            foreach (var p in recent)
                if (panes.TryGetValue(p, out var s) && !ranks.ContainsKey(s.Folder)) ranks[s.Folder] = rank++;
            return ranks;
        }
    }

    static string? ActiveFolder()
    {
        lock (gate) return recent.Select(p => panes.GetValueOrDefault(p)?.Folder).FirstOrDefault(f => f is not null);
    }

    /// <summary>A picture shown full screen or in the preview.</summary>
    public static void Seen(string path)
    {
        Cache.Seen(path);
        Cache.Use(PreloadCache.FolderOf(path));
        Wake();   // a seen picture may make room
    }

    // ---------- Served ----------

    /// <summary>A picture read ahead, still as it is on disk: the file itself (`side` 0), or the JPEG made at `side`
    /// for a type the browser cannot show. A file changed since is dropped.</summary>
    public static PreloadCache.Pic? TryGet(string path, int side)
    {
        var pic = Cache.Get(path);
        if (pic is null || pic.Side != side) return null;
        // Its drive pulled out or its share gone (3.8): what was read stays shown; the panes show the folder striped.
        if (!Availability.RootThere(path)) return pic;
        try
        {
            var info = new FileInfo(path);
            if (info.Exists && info.Length == pic.Length && Library.Stamp(path, info.LastWriteTimeUtc.Ticks) == pic.Changed) return pic;   // a RAW's sidecar too
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        Cache.Remove(path);
        Wake();
        return null;
    }

    /// <summary>A file renamed or deleted (Library.Renamed, Deleted): its picture goes.</summary>
    public static void Forget(string path) => Cache.Remove(path);

    /// <summary>Windows short of memory (Library.LowMemory): all but the active folder's pictures not yet seen.</summary>
    public static void LowMemory() => Cache.LetGo(ActiveFolder());

    public static JsonObject Status() => new() { ["bytes"] = Cache.Used, ["pictures"] = Cache.Count, ["folders"] = Cache.Folders, ["budget"] = Cache.Budget };

    // ---------- Reading ahead (3.3) ----------

    static readonly AutoResetEvent wake = new(false);
    static Thread? reader;
    static readonly HashSet<string> failed = new(StringComparer.OrdinalIgnoreCase);   // not readable: not tried again until the panes change

    static void Wake()
    {
        if (Cache.Budget <= 0) return;
        if (reader is null)
            lock (gate)
                if (reader is null)
                {
                    reader = new Thread(Run) { IsBackground = true, Name = "preload", Priority = ThreadPriority.BelowNormal };
                    reader.Start();
                }
        wake.Set();
    }

    static void Run()
    {
        while (true)
        {
            wake.WaitOne(5000);
            try { ReadAhead(); }
            catch (Exception ex) { System.Diagnostics.Trace.WriteLine($"preload: {ex.Message}"); }
        }
    }

    // Reads pictures until there is nothing left to read or no room for the next one.
    static void ReadAhead()
    {
        var side = ScreenSide();
        while (Cache.Budget > 0 && Next() is { } job)
        {
            // After everything else of its source (plan 06): thumbnails, the tree, full screen, the preview.
            PreloadCache.Pic? pic;
            try { pic = Reading.Run(job.Path, "preload", Reading.Kind.ReadAhead, () => Ranks().ContainsKey(job.Folder) ? Read(job.Path, side) : null).GetAwaiter().GetResult(); }
            catch (Exception ex) when (ex is OperationCanceledException) { continue; }
            var ranks = Ranks();
            if (!ranks.ContainsKey(job.Folder)) continue;   // the pane went elsewhere meanwhile
            if (pic is null) { lock (gate) failed.Add(job.Path); continue; }
            if (!Cache.Put(pic, ranks)) return;   // no room (now): until something changes
        }
    }

    sealed record Job(string Path, string Folder);

    // The next picture to read: the panes' folders in their rank order, in each from the focused picture outward
    // (next, previous, next but one, ...); none when all is read or the next does not fit.
    static Job? Next()
    {
        List<PaneState> order;
        lock (gate) order = recent.Select(p => panes.GetValueOrDefault(p)).OfType<PaneState>().ToList();
        var ranks = Ranks();
        var done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in order)
        {
            if (!done.Add(s.Folder) || !Allowed(s.Folder)) continue;
            // A share that does not answer is passed over at once (the guard's quick check, then marked down for a
            // while), not asked a file's size first: that waited Windows' whole timeout and held up every folder after.
            if (NetworkGuard.IsNetwork(s.Folder) && !NetworkGuard.Reachable(s.Folder).GetAwaiter().GetResult()) continue;
            foreach (var path in Outward(s.Ids, s.Focus))
            {
                if (Cache.Has(path)) continue;
                var kind = MediaTypes.Of(path);
                if (kind is not (MediaTypes.Kind.Image or MediaTypes.Kind.Raw)) continue;
                lock (gate) if (failed.Contains(path)) continue;
                long length;
                try { length = new FileInfo(path).Length; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { continue; }
                // No room for it: nothing more of this folder, nor of the ones after it.
                if (!Cache.CanFit(length, s.Folder, ranks)) return null;
                return new Job(path, s.Folder);
            }
        }
        return null;
    }

    /// <summary>The items from the focused one outward: it, the next, the previous, the next but one, ...</summary>
    internal static IEnumerable<string> Outward(string[] ids, string? focus)
    {
        var at = focus is null ? 0 : Math.Max(0, Array.FindIndex(ids, id => id.Equals(focus, StringComparison.OrdinalIgnoreCase)));
        if (ids.Length == 0) yield break;
        yield return ids[at];
        for (var d = 1; at + d < ids.Length || at - d >= 0; d++)
        {
            if (at + d < ids.Length) yield return ids[at + d];
            if (at - d >= 0) yield return ids[at - d];
        }
    }

    // A folder on a kind of drive the settings preload.
    static bool Allowed(string folder)
    {
        if (NetworkGuard.IsNetwork(folder)) return onNetwork;
        try
        {
            var type = new DriveInfo(Path.GetPathRoot(folder)!).DriveType;
            return type is DriveType.Removable or DriveType.CDRom ? onRemovable : type == DriveType.Network ? onNetwork : onLocal;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException) { return onLocal; }
    }

    // The side full screen asks the host's pictures at (FullScreenForm: its screen's size): the largest screen's.
    static int ScreenSide()
    {
        var side = Screen.AllScreens.Select(s => Math.Max(s.Bounds.Width, s.Bounds.Height)).DefaultIfEmpty(1920).Max();
        return Math.Clamp(side, 256, 8192);
    }

    // A file read: as it is when the browser shows its type, else Windows' picture of it at the screen's side.
    static PreloadCache.Pic? Read(string path, int side)
    {
        if (NetworkGuard.IsNetwork(path) && !NetworkGuard.Reachable(path).GetAwaiter().GetResult()) return null;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            var (length, changed) = (info.Length, Library.Stamp(path, info.LastWriteTimeUtc.Ticks));
            if (MediaServer.BrowserTypes.TryGetValue(MediaTypes.FormatOf(path), out var type)
                && !(type.StartsWith("image/", StringComparison.Ordinal) && RawOrientation.TurnedBySidecar(path)))   // plan 13 3.11
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
                var data = new byte[file.Length];
                file.ReadExactly(data);
                return new PreloadCache.Pic { Path = path, Data = data, Type = type, Length = length, Changed = changed };
            }
            var picture = Reading.Decode<(byte[] Data, string Ext)?>(() =>   // on its pool's worker: an STA thread
            {
                using var bitmap = RawOrientation.Make(path, side);   // a RAW turned by its sidecar (plan 13 3.6)
                return bitmap is null ? null : Thumbnails.Encode(bitmap);
            });
            if (picture is not { } p) return null;
            return new PreloadCache.Pic { Path = path, Data = p.Data, Type = p.Ext == ".png" ? "image/png" : "image/jpeg", Side = side,
                Length = length, Changed = changed };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
