using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using Imostra.Frame;

namespace Imostra.Media;

/// <summary>
/// The map's tiles (docs/plans/executed/09-PLAN-map.md 3.8): served to full screen's map from the tile store in the data
/// folder (Map\tiles\z\x\y.png); a tile not kept is asked of OpenStreetMap's tile servers only when Imostra may go
/// online and "Map detail from the internet" is on, as their usage policy asks: the tiles on the screen only, the app
/// named, at most two at a time, each kept and not asked again. The store has a size (a setting); when it is over,
/// the tiles used longest ago go first, but never those of the Netherlands down to <see cref="KeptZoom"/>, so that
/// stays offline in a reasonable quality; Empty removes everything. Off the window's thread.
/// </summary>
static class MapTiles
{
    /// <summary>The Netherlands' tiles kept whatever the size, down to this zoom level [chosen, not measured].</summary>
    public const int KeptZoom = 12;
    // The Netherlands, by its bounds (longitude and latitude).
    const double NlWest = 3.36, NlEast = 7.23, NlSouth = 50.75, NlNorth = 53.56;

    public static bool Online { get; private set; }
    public static long Budget { get; private set; } = 512L * 1024 * 1024;

    static string Root => Path.Combine(AppHost.DataDir, "Map", "tiles");
    static readonly SemaphoreSlim two = new(2, 2);   // the usage policy: at most two downloads at a time
    static readonly ConcurrentDictionary<string, Task<byte[]?>> fetching = new();
    static readonly Lazy<HttpClient> http = new(() =>
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Imostra", "1.0"));   // the app named, nothing of the user
        return c;
    });
    static long bytes = -1, count;   // the store's size and tiles, counted once in the background, then kept up to date
    static readonly object gate = new();

    /// <summary>The settings as they are now (Library.Configure).</summary>
    public static void Configure(JsonNode? values)
    {
        Online = Places.Online(values is null ? null : new JsonObject
        {
            ["placesOnline"] = values["mapOnline"] is JsonValue m && m.TryGetValue<bool>(out var on) ? on : true,
            ["allowOnline"] = values["allowOnline"]?.DeepClone(),
        });
        Budget = (long)(Math.Clamp(values?["mapCacheMB"] is JsonValue v && v.TryGetValue<double>(out var mb) ? mb : 512, 64, 65536) * 1024 * 1024);
        // At the start and after a change of the size: held under it now, not only after the next tile fetched (which
        // offline never comes).
        _ = Task.Run(Trim);
    }

    static string FileOf(int z, int x, int y) => Path.Combine(Root, z.ToString(), x.ToString(), y + ".png");

    /// <summary>A tile: kept, or fetched when allowed (and kept); null when there is none (offline, not allowed, failed).</summary>
    public static async Task<byte[]?> Tile(int z, int x, int y)
    {
        if (z < 0 || z > 19 || x < 0 || y < 0 || x >= 1 << z || y >= 1 << z) return null;
        var file = FileOf(z, x, y);
        try
        {
            if (File.Exists(file))
            {
                var data = await File.ReadAllBytesAsync(file);
                try { File.SetLastWriteTimeUtc(file, DateTime.UtcNow); } catch (IOException) { }   // used now: the last to go
                return data;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        if (!Online) return null;
        return await fetching.GetOrAdd(file, _ => Fetch(z, x, y, file)).ContinueWith(t =>
        {
            fetching.TryRemove(file, out _);
            return t.Result;
        });
    }

    static async Task<byte[]?> Fetch(int z, int x, int y, string file)
    {
        await two.WaitAsync();
        try
        {
            using var answer = await http.Value.GetAsync($"https://tile.openstreetmap.org/{z}/{x}/{y}.png");
            if (!answer.IsSuccessStatusCode) return null;
            var data = await answer.Content.ReadAsByteArrayAsync();
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllBytesAsync(file, data);
            lock (gate) if (bytes >= 0) { bytes += data.Length; count++; }
            _ = Task.Run(Trim);
            return data;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException) { return null; }
        finally { two.Release(); }
    }

    /// <summary>Whether a tile is one of the Netherlands' kept ones (never let go for the size).</summary>
    internal static bool Kept(int z, int x, int y)
    {
        if (z > KeptZoom) return false;
        var (x0, y0) = TileOf(NlWest, NlNorth, z);
        var (x1, y1) = TileOf(NlEast, NlSouth, z);
        return x >= x0 && x <= x1 && y >= y0 && y <= y1;
    }

    /// <summary>The tile at a longitude and latitude, at zoom `z` (Web Mercator, as OpenStreetMap's).</summary>
    internal static (int X, int Y) TileOf(double lon, double lat, int z)
    {
        var n = 1 << z;
        var x = (int)Math.Floor((lon + 180) / 360 * n);
        var r = lat * Math.PI / 180;
        var y = (int)Math.Floor((1 - Math.Log(Math.Tan(r) + 1 / Math.Cos(r)) / Math.PI) / 2 * n);
        return (Math.Clamp(x, 0, n - 1), Math.Clamp(y, 0, n - 1));
    }

    /// <summary>How many tiles the Netherlands has down to <see cref="KeptZoom"/>.</summary>
    internal static long KeptCount()
    {
        long count = 0;
        for (var z = 0; z <= KeptZoom; z++)
        {
            var (x0, y0) = TileOf(NlWest, NlNorth, z);
            var (x1, y1) = TileOf(NlEast, NlSouth, z);
            count += (long)(x1 - x0 + 1) * (y1 - y0 + 1);
        }
        return count;
    }

    static IEnumerable<(FileInfo File, int Z, int X, int Y)> Files(string root)
    {
        if (!Directory.Exists(root)) yield break;
        foreach (var f in new DirectoryInfo(root).EnumerateFiles("*.png", SearchOption.AllDirectories))
        {
            var x = f.Directory;
            if (x?.Parent is not { } zDir || !int.TryParse(Path.GetFileNameWithoutExtension(f.Name), out var ty)
                || !int.TryParse(x.Name, out var tx) || !int.TryParse(zDir.Name, out var tz)) continue;
            yield return (f, tz, tx, ty);
        }
    }

    static readonly SemaphoreSlim trimming = new(1, 1);

    /// <summary>The store held under its size: the tiles used longest ago go first, the Netherlands' kept ones never.</summary>
    public static void Trim()
    {
        if (!trimming.Wait(0)) return;
        try
        {
            lock (gate) if (bytes >= 0 && bytes <= Budget) return;
            var (total, left) = Trim(Root, Budget);
            lock (gate) { bytes = total; count = left; }
        }
        finally { trimming.Release(); }
    }

    /// <summary>A store in `root` held under `budget` bytes: the tiles used longest ago go first, the Netherlands'
    /// kept ones never (so it can stay over). Its size and tiles after.</summary>
    internal static (long Bytes, long Tiles) Trim(string root, long budget)
    {
        var all = Files(root).ToList();
        var total = all.Sum(f => f.File.Length);
        long left = all.Count;
        foreach (var t in all.Where(t => !Kept(t.Z, t.X, t.Y)).OrderBy(t => t.File.LastWriteTimeUtc))
        {
            if (total <= budget) break;
            var size = t.File.Length;
            try { t.File.Delete(); total -= size; left--; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return (total, left);
    }

    /// <summary>Everything in the store removed (Settings > Media > Map > Empty).</summary>
    public static void Empty()
    {
        try { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        lock (gate) { bytes = 0; count = 0; }
    }

    /// <summary>For the settings' status line: the store's size and tiles (counted in the background).</summary>
    public static JsonObject Status()
    {
        lock (gate) if (bytes >= 0) return new JsonObject { ["bytes"] = bytes, ["tiles"] = count, ["online"] = Online };
        long size = 0, n = 0;
        foreach (var t in Files(Root)) { size += t.File.Length; n++; }
        lock (gate) { bytes = size; count = n; }
        return new JsonObject { ["bytes"] = size, ["tiles"] = n, ["online"] = Online };
    }
}
