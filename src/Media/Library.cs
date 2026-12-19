using System.Globalization;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// The media store as Imostra uses it (docs/plans/01-PLAN-foundation.md 3.7 - 3.9): which store a file's entry is in
/// (the central one, a folder's own), read once and found again, thumbnails and property values from memory, the
/// store or the file, and every write gathered and done in batches by one writer thread. Used off the window's thread
/// only (3.13).
/// </summary>
static class Library
{
    public enum Place { Central, Folder }

    // ---------- Settings (Configure, from settings.json) ----------

    public static Place Mode { get; private set; } = Place.Central;
    public static long StoreBytes { get; private set; } = 1024L * 1024 * 1024;
    public static TimeSpan Grace { get; private set; } = TimeSpan.FromDays(14);

    static string? dataDir;

    /// <summary>The settings as they are now (AppHost.ConfigureCache, at start and after every change).</summary>
    public static void Configure(string dataDirectory, JsonNode? values)
    {
        dataDir = dataDirectory;
        Reading.Configure(dataDirectory);
        Mode = values?["mediaStore"]?.GetValue<string>() == "folder" ? Place.Folder : Place.Central;
        StoreBytes = (long)(Math.Clamp(values?["mediaStoreMB"]?.GetValue<double>() ?? 1024, 64, 65536) * 1024 * 1024);
        Grace = TimeSpan.FromDays(Math.Clamp(values?["mediaGoneDays"]?.GetValue<double>() ?? 14, 0, 365));
        Thumbs.Budget = (long)(Math.Clamp(values?["mediaThumbMemoryMB"]?.GetValue<double>() ?? 128, 8, 4096) * 1024 * 1024);
        Infos.Budget = (long)(Math.Clamp(values?["mediaInfoMemoryMB"]?.GetValue<double>() ?? 32, 4, 1024) * 1024 * 1024);
        Preload.Configure(values);
        MapTiles.Configure(values);
        DupeFolders.Configure(values);
    }

    // ---------- The stores ----------

    static MediaStore? central;
    static readonly object centralGate = new();

    public static string CentralFile(string data) => Path.Combine(data, "Media", "media.db");

    public static MediaStore Central
    {
        get
        {
            lock (centralGate) return central ??= MediaStore.OpenCentral(CentralFile(dataDir ?? AppHost.DataDir));
        }
    }

    // Folders' stores opened, by folder; null: none there (or it cannot be opened). Closed again when many are open.
    static readonly Dictionary<string, (MediaStore? Store, long Used)> folders = new(StringComparer.OrdinalIgnoreCase);
    static readonly object foldersGate = new();
    const int FoldersOpen = 64;

    /// <summary>Folders whose store could not be written (Mode Folder): they use the central one.</summary>
    public static int FellBack => fellBack.Count;
    static readonly ConcurrentDictionary<string, byte> fellBack = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A folder's store, or null when it has none (and, with Mode Folder, none can be made there). With Mode
    /// Central a folder's store is only read, never written (3.7); with Mode Folder it is written when it can be.</summary>
    static MediaStore? FolderStore(string folder, bool create)
    {
        lock (foldersGate)
        {
            if (folders.TryGetValue(folder, out var open) && (open.Store is not null || !create))
            {
                folders[folder] = (open.Store, Environment.TickCount64);
                return open.Store;
            }
            var write = Mode == Place.Folder && !fellBack.ContainsKey(folder);
            var store = MediaStore.OpenFolder(folder, write, create && write);
            if (store is null && write && (create || File.Exists(Path.Combine(folder, MediaStore.FolderFile))))
            {
                fellBack[folder] = 0;   // cannot be written: the central store instead
                store = MediaStore.OpenFolder(folder, false, false);
            }
            if (open.Store is not null && open.Store != store) open.Store.Dispose();
            folders[folder] = (store, Environment.TickCount64);
            if (folders.Count > FoldersOpen)
                foreach (var old in folders.OrderBy(f => f.Value.Used).Take(folders.Count - FoldersOpen).ToList())
                {
                    old.Value.Store?.Dispose();
                    folders.Remove(old.Key);
                }
            return store;
        }
    }

    /// <summary>Every store closed and forgotten (the tests; another data folder).</summary>
    internal static void Close()
    {
        Writer.Flush();
        lock (foldersGate)
        {
            foreach (var (_, open) in folders) open.Store?.Dispose();
            folders.Clear();
        }
        fellBack.Clear();
        lock (centralGate)
        {
            central?.Dispose();
            central = null;
        }
        LowMemory();
    }

    /// <summary>The stores to look in for a file, in order, and the one its new data goes to. `create`: a folder's store
    /// is made when there is none (Mode Folder; only for what is written about a file, never for a folder only read).</summary>
    internal static (List<MediaStore> Read, MediaStore Write) StoresFor(string path, bool create = false)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        var own = FolderStore(folder, create && Mode == Place.Folder);
        var read = new List<MediaStore>(2);
        if (Mode == Place.Folder)
        {
            if (own is not null) read.Add(own);
            read.Add(Central);
            return (read, own is { ReadOnly: false } ? own : Central);
        }
        read.Add(Central);
        if (own is not null) read.Add(own);
        return (read, Central);
    }

    /// <summary>A file's entry as it is now (same size and date changed, the current reader): in which store, and
    /// whether it must be copied to the store new data goes to (found in a folder's store with Mode Central, 3.7).
    /// Null: not known, the file must be read.</summary>
    internal static (MediaStore Store, MediaStore.Entry Entry)? Known(string path, long size, long changed)
    {
        var (read, _) = StoresFor(path);
        foreach (var store in read)
        {
            var e = store.Find(path);
            if (e is not null && e.Fits(size, changed)) return (store, e);
        }
        return null;
    }

    /// <summary>A file not known by its path, found by its fingerprint: an entry of the same size and fingerprint whose
    /// file is no longer there (moved outside Imostra's sight, 3.7.1) takes the new path. Its store and entry, or null.</summary>
    internal static (MediaStore Store, MediaStore.Entry Entry)? Moved(string path, long size, long changed, string print)
    {
        var (read, write) = StoresFor(path);
        foreach (var store in read)
            foreach (var e in store.FindByPrint(size, print))
            {
                var old = store.InFolder ? Path.Combine(Path.GetDirectoryName(store.File)!, e.Path) : e.Path;
                if (string.Equals(old, path, StringComparison.OrdinalIgnoreCase) || File.Exists(old)) continue;
                if (store == write)
                {
                    Writer.Do(store, s => s.Repath(e.Id, path));
                    return (store, e with { Path = path, Changed = changed });
                }
                return (store, e);
            }
        return null;
    }

    /// <summary>A fingerprint of a file's content: its size and a hash of its first and last 64 KB (3.7.1).</summary>
    public static string? Print(string path)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            const int part = 64 * 1024;
            var length = f.Length;
            var buffer = new byte[length <= 2 * part ? length : 2 * part];
            if (length <= 2 * part) f.ReadExactly(buffer);
            else
            {
                f.ReadExactly(buffer, 0, part);
                f.Seek(-part, SeekOrigin.End);
                f.ReadExactly(buffer, part, part);
            }
            return Convert.ToHexString(SHA256.HashData(buffer), 0, 16).ToLowerInvariant();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---------- Memory (3.8) ----------

    public static readonly Lru<string, MediaStore.Thumb> Thumbs = new(t => (t.Data?.Length ?? 0) + 96);
    public static readonly Lru<string, Dictionary<string, (string? Shown, double? Raw, bool Date)>> Infos =
        new(m => 64 + m.Sum(p => 48 + p.Key.Length * 2 + (p.Value.Shown?.Length ?? 0) * 2));

    /// <summary>Windows runs short of memory: both caches let go of everything.</summary>
    public static void LowMemory()
    {
        Thumbs.Clear();
        Infos.Clear();
        Preload.LowMemory();
    }

    /// <summary>The date a file's pictures and values depend on: its own, or its .xmp sidecar's when that is later (the
    /// sidecar may turn it, docs/plans/executed/13-PLAN-rotate.md 3.6, 3.11: a RAW's, or any picture's), so the stores see a
    /// sidecar's change too.</summary>
    internal static long Stamp(string path, long fileTicks)
    {
        try
        {
            var sidecar = File.GetLastWriteTimeUtc(RawOrientation.SidecarOf(path));
            return sidecar.Year > 1601 ? Math.Max(fileTicks, sidecar.Ticks) : fileTicks;   // 1601: no sidecar
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return fileTicks; }
    }

    internal static string MemoryKey(string path, long size, long changed, int px = 0) =>
        $"{path.ToLowerInvariant()}|{size}|{changed}|{px}";

    // ---------- Thumbnails ----------

    /// <summary>A file's thumbnail at `px` (one of Thumbnails.Sizes): from memory, a store, else made from the file
    /// (Windows' thumbnail handlers, as Foldex) and kept. Null data: Windows has none for it. Off the window's thread;
    /// making one needs an STA thread.</summary>
    public static MediaStore.Thumb? Thumb(string path, int px)
    {
        // A media server's picture (docs/plans/executed/22-PLAN-media-server.md 3.3): made from what the server serves, kept by
        // the item's lasting key in the central store.
        if (MediaServers.Of(path) is { } served) return ServerThumb(served, px);
        // A file inside a container (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.3): made once a session, kept in memory.
        if (Contained.Is(path)) return ContainedThumb(path, px);
        // A DVD (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.5): a frame of its main title. Only asked of a folder or image the
        // page found a DVD.
        if (MediaTypes.Of(path) == MediaTypes.Kind.None && Bluray.Bd.Is(path)) return BdThumb(path, px);
        if (MediaTypes.Of(path) == MediaTypes.Kind.None && Dvd.Disc.Is(path)) return DvdThumb(path, px);
        var info = new FileInfo(path);
        if (!info.Exists) return Availability.RootThere(path) ? null : KeptThumb(path, px);
        var (size, changed) = (info.Length, Stamp(path, info.LastWriteTimeUtc.Ticks));
        var mem = MemoryKey(path, size, changed, px);
        if (Thumbs.Get(mem) is { } hit) return hit;
        var known = Known(path, size, changed);
        string? print = null;
        if (known is null && (print = Print(path)) is not null) known = Moved(path, size, changed, print);
        if (known is { } k && k.Store.GetThumb(k.Entry.Id, px) is { } stored)
        {
            Thumbs.Put(mem, stored);
            Keep(path, size, changed, k, s => s.PutThumb(s.Find(path)!.Id, px, stored));
            return stored;
        }
        var made = Make(path, px);
        // None made for an own extension: not kept, so it is made once its kind is found (docs/plans/executed/23-PLAN-open-from-explorer.md 3.2).
        if (made.Data is null && MediaTypes.List.Own.ContainsKey(Path.GetExtension(path))) return made;
        Thumbs.Put(mem, made);
        Writer.Do(StoresFor(path, true).Write, s =>
        {
            var id = s.Upsert(path, size, changed, print ?? known?.Entry.Print);
            s.PutThumb(id, px, made);
        });
        return made;
    }

    // ---------- A file inside a container (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.3) ----------

    // A DVD's main title framed as a video is (its cells out of the VOBs, read in place in an image).
    // Its main menu, where the disc's program first stops (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.5): a moving menu framed
    // as a video is (4 to 6 seconds in, a shorter one near its middle), a still menu its picture; a disc without a
    // menu its main title.
    static MediaStore.Thumb? DvdThumb(string path, int px)
    {
        var mem = MemoryKey(path, 0, 0, px);
        if (Thumbs.Get(mem) is { } kept) return kept;
        // Its VIDEO_TS: the DVD's; a DVD without IFOs: its first title set's titles.
        var dvd = Dvd.Disc.Root(path);
        var info = Dvd.Disc.Read(dvd);
        var menu = info is not null && new Dvd.Vm(dvd, info).Start() is { Menu: true } m ? m : null;
        Stream? stream = null;
        if (menu?.Frame is null)
        {
            stream = menu is not null ? Dvd.Disc.OpenVirtual(menu.Path)
                : info is null ? Dvd.Disc.Loose(dvd) is { Count: > 0 } runs ? Dvd.Disc.OpenVirtual(runs[0]) : null
                : Dvd.Ifo.MainTitle(info.Titles) is { } main ? Dvd.Disc.OpenTitle(dvd, main.Number) : null;
            if (stream is null) return null;
        }
        Interlocked.Increment(ref reads);
        MediaStore.Thumb made;
        using (stream)
            made = Reading.Decode(() =>
            {
                using var bitmap = stream is null ? Scaled(menu!.Frame!, px) : VideoFrame.Make(stream, "dvd.vob", px);
                if (bitmap is null) return new MediaStore.Thumb("", 0, 0, null);
                var (data, ext) = Frame.Shell.Thumbnails.Encode(bitmap);
                return new MediaStore.Thumb(ext == ".png" ? "image/png" : "image/jpeg", bitmap.Width, bitmap.Height, data);
            });
        Thumbs.Put(mem, made);
        return made;
    }

    // A Blu-ray (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.11): where its program first stops when that is a menu (a still
    // menu's picture, a moving menu's clip framed as a video is), else its longest playlist's first clip.
    static MediaStore.Thumb? BdThumb(string path, int px)
    {
        var mem = MemoryKey(path, 0, 0, px);
        if (Thumbs.Get(mem) is { } kept) return kept;
        var bd = Bluray.Bd.Root(path);
        if (Bluray.Bd.Read(bd) is not { } info) return null;
        var first = info.FirstPlayback is { Java: true } || info.TopMenu is { Java: true } ? null : new Bluray.Hdmv(bd, info).Start();
        var menu = first is { Menu: true } ? first : null;
        Stream? stream = null;
        if (menu?.Frame is null)
        {
            var clip = menu is not null ? Path.GetFileNameWithoutExtension(menu.Path)
                : info.Playlists.Values.OrderByDescending(p => p.Seconds).FirstOrDefault()?.Items.FirstOrDefault()?.Clip;
            if (clip is null || (stream = Bluray.Bd.Open(bd, $@"STREAM\{clip}.m2ts")) is null) return null;
        }
        Interlocked.Increment(ref reads);
        MediaStore.Thumb made;
        using (stream)
            made = Reading.Decode(() =>
            {
                using var bitmap = stream is null ? Scaled(menu!.Frame!, px) : VideoFrame.Make(stream, "bd.m2ts", px);
                if (bitmap is null) return new MediaStore.Thumb("", 0, 0, null);
                var (data, ext) = Frame.Shell.Thumbnails.Encode(bitmap);
                return new MediaStore.Thumb(ext == ".png" ? "image/png" : "image/jpeg", bitmap.Width, bitmap.Height, data);
            });
        Thumbs.Put(mem, made);
        return made;
    }

    // A still menu's picture at most `px` on its longer side.
    static Bitmap Scaled(byte[] jpeg, int px)
    {
        using var source = new Bitmap(new MemoryStream(jpeg));
        var f = Math.Min(1.0, (double)px / Math.Max(source.Width, source.Height));
        var result = new Bitmap(Math.Max(1, (int)(source.Width * f)), Math.Max(1, (int)(source.Height * f)));
        using var g = Graphics.FromImage(result);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(source, 0, 0, result.Width, result.Height);
        return result;
    }

    // A video inside a disc image: its frame read in place (a VOB is a gigabyte); anything else from its copy.
    static MediaStore.Thumb? ContainedThumb(string path, int px)
    {
        var mem = MemoryKey(path, 0, 0, px);
        if (Thumbs.Get(mem) is { } kept) return kept;
        MediaStore.Thumb made;
        if (MediaTypes.Of(path) == MediaTypes.Kind.Video && Contained.OpenRead(path) is { } stream)
        {
            Interlocked.Increment(ref reads);
            using (stream)
                made = Reading.Decode(() =>
                {
                    using var bitmap = VideoFrame.Make(stream, path, px);
                    if (bitmap is null) return new MediaStore.Thumb("", 0, 0, null);
                    var (data, ext) = Frame.Shell.Thumbnails.Encode(bitmap);
                    return new MediaStore.Thumb(ext == ".png" ? "image/png" : "image/jpeg", bitmap.Width, bitmap.Height, data);
                });
        }
        else if (Contained.LocalNow(path) is { } copy) made = Make(copy, px);
        else return null;
        Thumbs.Put(mem, made);
        return made;
    }

    // ---------- A media server's pictures (docs/plans/executed/22-PLAN-media-server.md 3.3) ----------

    // The central store's entry of a server item as the server gives it now (its size; it has no date), or null.
    static MediaStore.Entry? ServerEntry(MediaServers.Item item) =>
        item.Key is { } key && Central.Find(key) is { } e && e.Fits(item.Size ?? 0, 0) ? e : null;

    // A server picture fetched once for all that is asked of it meanwhile (its thumbnails at each size, its details).
    static readonly ConcurrentDictionary<string, Lazy<MediaServers.Read?>> serverReads = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A server picture read: fetched (once, however many ask), its thumbnails and details kept in memory and in
    /// the central store under its key. Null when the server did not give it: nothing kept, so it is asked again.</summary>
    static MediaServers.Read? ServerRead(MediaServers.Item item)
    {
        var key = item.Key ?? item.Url ?? "";
        var lazy = serverReads.GetOrAdd(key, _ => new Lazy<MediaServers.Read?>(() => MediaServers.Details(item)));
        try
        {
            var read = lazy.Value;
            if (read is null || item.Key is null) return read;
            var size = item.Size ?? 0;
            foreach (var (px, thumb) in read.Thumbs) Thumbs.Put(MemoryKey(item.Key, size, 0, px), thumb);
            Infos.Put(MemoryKey(item.Key, size, 0), read.Props);
            Interlocked.Increment(ref reads);
            Writer.Do(Central, s =>
            {
                var id = s.Upsert(item.Key, size, 0, null);
                foreach (var (px, thumb) in read.Thumbs) s.PutThumb(id, px, thumb);
                foreach (var (name, (shown, raw, date)) in read.Props) s.PutProp(id, name, shown, raw, date);
            });
            return read;
        }
        finally { serverReads.TryRemove(new KeyValuePair<string, Lazy<MediaServers.Read?>>(key, lazy)); }
    }

    static MediaStore.Thumb? ServerThumb(MediaServers.Item item, int px)
    {
        var key = item.Key ?? item.Url ?? "";
        var mem = MemoryKey(key, item.Size ?? 0, 0, px);
        if (Thumbs.Get(mem) is { } kept) return kept;
        if (ServerEntry(item) is { } e && Central.GetThumb(e.Id, px) is { } stored)
        {
            Thumbs.Put(mem, stored);
            Writer.Do(Central, s => s.Touch(e.Id));
            return stored;
        }
        return ServerRead(item)?.Thumbs.GetValueOrDefault(px);
    }

    /// <summary>A server picture's values of `names`: its own details as kept (memory, the central store), else what
    /// the server says of it (its date and size) while they are not read; nothing is fetched for them here (its
    /// thumbnail's fetch reads them).</summary>
    static JsonObject ServerProps(MediaServers.Item item, IReadOnlyList<string> names)
    {
        var have = item.Key is { } key ? Infos.Get(MemoryKey(key, item.Size ?? 0, 0)) : null;
        if (have is null && ServerEntry(item) is { } e && Central.GetProps(e.Id) is { Count: > 0 } stored)
        {
            have = stored;
            Infos.Put(MemoryKey(item.Key!, item.Size ?? 0, 0), have);
        }
        have ??= MediaServers.ServerDetails(item);
        var o = new JsonObject();
        foreach (var name in names)
        {
            if (!have.TryGetValue(name, out var v) || v.Shown is null && v.Raw is null) continue;
            o[name] = v.Date ? new JsonArray(v.Shown, v.Raw, true) : new JsonArray(v.Shown, v.Raw);
        }
        return o;
    }

    // Its drive pulled out or its share gone (docs/plans/executed/07-PLAN-preload.md 3.8): the thumbnail as the store has it for
    // that path, so the panes and full screen still show it; nothing written.
    static MediaStore.Thumb? KeptThumb(string path, int px)
    {
        foreach (var store in StoresFor(path).Read)
            if (store.Find(path) is { } e && store.GetThumb(e.Id, px) is { } kept) return kept;
        return null;
    }

    // An entry found: used now; copied into the store new data goes to when it was found elsewhere (a folder's store
    // with Mode Central: all data goes to the central store, 3.7).
    static void Keep(string path, long size, long changed, (MediaStore Store, MediaStore.Entry Entry) k, Action<MediaStore> copy)
    {
        var write = StoresFor(path, true).Write;
        if (k.Store == write) { Writer.Do(write, s => s.Touch(k.Entry.Id)); return; }
        Writer.Do(write, s =>
        {
            s.Upsert(path, size, changed, k.Entry.Print);
            copy(s);
        });
    }

    /// <summary>How many times a file was read for a thumbnail or properties (the tests; the host's log of reads, 3.11).</summary>
    public static int Reads => Volatile.Read(ref reads);
    static int reads;

    /// <summary>Made by Windows at `px`: JPEG, PNG with transparency; no data when Windows has no thumbnail for it.</summary>
    static MediaStore.Thumb Make(string path, int px)
    {
        Interlocked.Increment(ref reads);
        return Reading.Decode(() =>
        {
            using var bitmap = RawOrientation.Make(path, px);   // a RAW turned by its sidecar (docs/plans/executed/13-PLAN-rotate.md 3.6)
            if (bitmap is null) return new MediaStore.Thumb("", 0, 0, null);
            var (data, ext) = Frame.Shell.Thumbnails.Encode(bitmap);
            return new MediaStore.Thumb(ext == ".png" ? "image/png" : "image/jpeg", bitmap.Width, bitmap.Height, data);
        });
    }

    // ---------- Property values ----------

    /// <summary>The values of `names` for each of `ids`, as ShellProps.Values gives them ({ id: { name: [shown, raw,
    /// date?] } }): what a store or memory has, the rest read from the files and kept, a property without a value
    /// too (so it is not read again). Folders and what is not a file on disk are read as before, not kept. On an STA
    /// thread.</summary>
    public static JsonObject Props(IReadOnlyList<string> ids, IReadOnlyList<string> names)
    {
        var result = OwnProps(ids, names);
        Sidecar.Overlay(result, ids, names);   // a RAW's sidecar's values over its own (docs/plans/executed/14-PLAN-raw-sidecar.md 3.4)
        return result;
    }

    // The files' own values, kept in the stores.
    static JsonObject OwnProps(IReadOnlyList<string> ids, IReadOnlyList<string> names)
    {
        var result = new JsonObject();
        var missing = new List<string>();
        var known = new Dictionary<string, (long Size, long Changed, (MediaStore, MediaStore.Entry)? Entry)>(StringComparer.OrdinalIgnoreCase);
        var haves = new Dictionary<string, Dictionary<string, (string? Shown, double? Raw, bool Date)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            if (MediaServers.Of(id) is { } served)   // a media server's item (docs/plans/executed/22-PLAN-media-server.md 3.3)
            {
                result[id] = ServerProps(served, names);
                continue;
            }
            FileInfo info;
            try { info = new FileInfo(id); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { missing.Add(id); continue; }
            if (!Path.IsPathFullyQualified(id) || !info.Exists) { missing.Add(id); continue; }
            var (size, changed) = (info.Length, Stamp(id, info.LastWriteTimeUtc.Ticks));
            var mem = MemoryKey(id, size, changed);
            var have = Infos.Get(mem);
            (MediaStore, MediaStore.Entry)? entry = null;
            if (have is null && Known(id, size, changed) is { } k)
            {
                entry = k;
                have = k.Store.GetProps(k.Entry.Id);
                Infos.Put(mem, have);
            }
            known[id] = (size, changed, entry);
            if (have is not null && names.All(have.ContainsKey))
            {
                result[id] = Shown(have, names);
                continue;
            }
            if (have is not null) haves[id] = have;
            missing.Add(id);
        }
        if (missing.Count == 0) return result;
        Interlocked.Add(ref reads, missing.Count);
        // Only what is not known is read from the files: the names one of them lacks (a file not known lacks them all).
        var need = names.Where(n => missing.Any(id => haves.GetValueOrDefault(id)?.ContainsKey(n) != true)).ToList();
        // Windows' properties through its property system; Imostra's own (the fraction of a second taken) read apart.
        var shellNames = need.Where(n => n != SubSec.Name).ToList();
        var read = shellNames.Count > 0 ? ShellProps.Values(missing, shellNames) : new JsonObject();
        foreach (var id in missing)
        {
            var values = read[id] as JsonObject ?? [];
            if (shellNames.Count < need.Count && SubSec.Fraction(id) is { } fraction)
                values[SubSec.Name] = new JsonArray(fraction.ToString(CultureInfo.InvariantCulture), fraction);
            var have = new Dictionary<string, (string? Shown, double? Raw, bool Date)>(haves.GetValueOrDefault(id) ?? [], StringComparer.Ordinal);
            foreach (var name in need)
                have[name] = values[name] is JsonArray a ? (a[0]?.GetValue<string>(), a[1]?.GetValue<double>(), a.Count > 2) : (null, null, false);
            result[id] = Shown(have, names);
            if (!known.TryGetValue(id, out var k)) continue;   // not a file on disk: not kept
            var mem = MemoryKey(id, k.Size, k.Changed);
            foreach (var (name, value) in Infos.Get(mem) ?? []) have.TryAdd(name, value);
            Infos.Put(mem, have);
            var (size, changed) = (k.Size, k.Changed);
            Writer.Do(StoresFor(id, true).Write, s =>
            {
                var fileId = s.Upsert(id, size, changed, null);
                foreach (var name in need)
                {
                    var (shown, raw, date) = have[name];
                    s.PutProp(fileId, name, shown, raw, date);
                }
            });
        }
        return result;
    }

    /// <summary>Values read elsewhere from a file's own properties (the information panel, InfoEdit.Read), kept as
    /// Props keeps what it reads: in memory and in the store, so they are not read from the file again.</summary>
    public static void Learn(string path, IReadOnlyDictionary<string, (string? Shown, double? Raw, bool Date)> values)
    {
        if (values.Count == 0 || !Path.IsPathFullyQualified(path)) return;
        FileInfo info;
        try { info = new FileInfo(path); if (!info.Exists) return; }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException) { return; }
        var (size, changed) = (info.Length, Stamp(path, info.LastWriteTimeUtc.Ticks));
        var mem = MemoryKey(path, size, changed);
        var have = new Dictionary<string, (string? Shown, double? Raw, bool Date)>(Infos.Get(mem) ?? [], StringComparer.Ordinal);
        foreach (var (name, value) in values) have[name] = value;
        Infos.Put(mem, have);
        var kept = values.ToList();
        Writer.Do(StoresFor(path, true).Write, s =>
        {
            var fileId = s.Upsert(path, size, changed, null);
            foreach (var (name, (shown, raw, date)) in kept) s.PutProp(fileId, name, shown, raw, date);
        });
    }

    static JsonObject Shown(Dictionary<string, (string? Shown, double? Raw, bool Date)> have, IReadOnlyList<string> names)
    {
        var o = new JsonObject();
        foreach (var name in names)
        {
            var (shown, raw, date) = have[name];
            if (shown is null && raw is null) continue;   // no value
            o[name] = date ? new JsonArray(shown, raw, true) : new JsonArray(shown, raw);
        }
        return o;
    }

    // ---------- Changes on disk (the folder cache's watchers, 3.9) ----------

    /// <summary>The folder cache tells the store of every change and every folder read (3.9).</summary>
    public static void Watch()
    {
        FolderCache.MediaChanged = (kind, path, old) =>
        {
            if (kind == WatcherChangeTypes.Renamed && old is not null) Renamed(old, path);
            else if (kind == WatcherChangeTypes.Deleted) Deleted(path);
            // Created and Changed: read when a pane shows it (its size or date changed: the entry no longer fits).
            foreach (var p in old is null ? [path] : new[] { path, old })
                if (Path.GetExtension(p).Equals(".xmp", StringComparison.OrdinalIgnoreCase)) SidecarChanged(p);
        };
        FolderCache.MediaListed = Listed;
        Writer.Log = message => System.Diagnostics.Trace.WriteLine(message);
    }

    /// <summary>A file renamed or moved: its entry follows, nothing is read.</summary>
    public static void Renamed(string from, string to)
    {
        Thumbs.RemoveWhere(k => k.StartsWith(from.ToLowerInvariant() + "|", StringComparison.Ordinal));
        Preload.Forget(from);
        var (_, a) = StoresFor(from);
        var (_, b) = StoresFor(to);
        if (a == b) { Writer.Do(a, s => s.Move(from, to)); return; }
        Writer.Do(a, s => s.MarkGone(from));   // another folder's store: read again there (3.7.1)
    }

    /// <summary>A file's information written (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.7): its values in memory and
    /// its entry go, so it is read again; with its dates kept its size and date may be the same as before.</summary>
    public static void InfoWritten(string path)
    {
        var key = path.ToLowerInvariant() + "|";
        Infos.RemoveWhere(k => k.StartsWith(key, StringComparison.Ordinal));
        Thumbs.RemoveWhere(k => k.StartsWith(key, StringComparison.Ordinal));   // a RAW turned by its sidecar keeps its size and date
        Preload.Forget(path);
        Writer.Do(StoresFor(path).Write, s => s.MarkGone(path));
    }

    /// <summary>A sidecar (.xmp) made, changed, renamed or removed, by Imostra or another program
    /// (docs/plans/executed/13-PLAN-rotate.md 3.6): the pictures of its name may stand another way now. Their pictures in
    /// memory go, their addresses change, and full screen shows them again. In the background (the folder watch).</summary>
    static void SidecarChanged(string xmp)
    {
        var folder = Path.GetDirectoryName(xmp);
        var stem = Path.GetFileNameWithoutExtension(xmp);
        if (folder is null) return;
        string[] pictures;
        try
        {
            pictures = Directory.EnumerateFiles(folder, stem + ".*")
                .Where(p => Path.GetFileNameWithoutExtension(p).Equals(stem, StringComparison.OrdinalIgnoreCase)
                    && MediaTypes.Of(p) is MediaTypes.Kind.Image or MediaTypes.Kind.Raw)
                .ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return; }
        foreach (var p in pictures)
        {
            InfoWritten(p);
            MediaServer.Bump(p);
        }
        if (pictures.Length > 0) MediaOps.SidecarChanged(pictures);
    }

    /// <summary>A file deleted: its entry marked gone, dropped after the grace time.</summary>
    public static void Deleted(string path)
    {
        Preload.Forget(path);
        Writer.Do(StoresFor(path).Write, s => s.MarkGone(path));
    }

    /// <summary>A folder read whole: the entries of files not in it marked gone.</summary>
    public static void Listed(string folder, IReadOnlySet<string> names)
    {
        if (!Path.IsPathFullyQualified(folder)) return;
        var (_, write) = StoresFor(Path.Combine(folder, "x"));
        Writer.Do(write, s => s.MarkGoneExcept(folder, names));
        // A folder left without media loses its own store (Mode Folder, one Imostra may write).
        if (write.InFolder && !names.Any(n => MediaTypes.IsMedia(n) && n != MediaStore.FolderFile)) DropFolderStore(folder);
    }

    static void DropFolderStore(string folder)
    {
        lock (foldersGate)
        {
            if (folders.Remove(folder, out var open)) open.Store?.Dispose();
            try { File.Delete(Path.Combine(folder, MediaStore.FolderFile)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    // ---------- Maintenance (3.9) ----------

    /// <summary>Gone entries dropped after the grace time, the central store held under its size, space given back.
    /// In the background, while idle (AppHost's timer).</summary>
    public static void Maintain()
    {
        if (dataDir is null) return;
        var grace = Grace;
        var limit = StoreBytes;
        Writer.Do(Central, s =>
        {
            var dropped = s.DropGone(grace);
            if (dropped > 0) s.Compact();
        });
        Writer.After(Central, s => s.Trim(limit));
        lock (foldersGate)
            foreach (var (_, open) in folders)
                if (open.Store is { ReadOnly: false } f) Writer.Do(f, s => { if (s.DropGone(grace) > 0) s.Compact(); });
    }

    /// <summary>For Settings > Media > Media store: the central store's counts, and the folders that fell back.</summary>
    public static JsonObject Status()
    {
        var c = Central.Count();
        return new JsonObject
        {
            ["files"] = c.Files, ["thumbs"] = c.Thumbs, ["gone"] = c.Gone, ["bytes"] = c.Bytes,
            ["fellBack"] = FellBack, ["file"] = Central.File,
            ["thumbMemory"] = Thumbs.Bytes, ["infoMemory"] = Infos.Bytes, ["preload"] = Preload.Status(), ["map"] = MapTiles.Status(),
            ["reading"] = Reading.Status(),
        };
    }

    /// <summary>The status as last counted (<see cref="Count"/>, in the background): what the window's thread shows.</summary>
    public static JsonObject? LastStatus { get; private set; }

    public static void Count()
    {
        if (dataDir is null) return;
        try { LastStatus = Status(); }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or ObjectDisposedException) { }
    }

    public static void Empty()
    {
        LowMemory();
        Writer.Do(Central, s => s.Empty());
    }
}
