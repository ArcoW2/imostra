using System.Buffers.Binary;
using System.Collections.Concurrent;
using Imostra.Media.Disc;

namespace Imostra.Media.Bluray;

/// <summary>
/// A Blu-ray (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.11, 3.12): a disc image or a folder whose BDMV holds index.bdmv. Its
/// files read (from the folder, or in place from the image); its index (first playback, top menu, titles), its movie
/// objects (the HDMV program) and its playlists. Off the window's thread: everything here reads the disk or a share.
/// </summary>
static class Bd
{
    /// <summary>The Blu-ray a path names: the folder or image itself, or the one holding it when the path is its BDMV.</summary>
    public static string Root(string path)
    {
        var trimmed = path.TrimEnd('\\');
        return Path.GetFileName(trimmed).Equals("BDMV", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(trimmed) is { Length: > 0 } up
            ? up : path;
    }

    /// <summary>Whether a path is a Blu-ray (or its BDMV): a folder or image (`.iso`) whose BDMV holds index.bdmv.</summary>
    public static bool Is(string path) => Find(Root(path), "index.bdmv") is { } found && found;

    // Whether the BDMV holds a file of that name (`PLAYLIST\00000.mpls`); null when the disc cannot be read.
    static bool? Find(string bd, string name)
    {
        try
        {
            if (DiscImages.Opens(Path.GetExtension(bd)) && File.Exists(bd))
                return DiscImages.Of(bd)?.Find(@"BDMV\" + name) is { Folder: false };
            return File.Exists(Path.Combine(bd, "BDMV", name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>The path of a clip's stream (`D:\x\a.iso\BDMV\STREAM\00001.m2ts`): a file in the folder, or one inside
    /// the image, which the stream server reads in place.</summary>
    public static string ClipPath(string bd, string clip) => Path.Combine(bd.TrimEnd('\\'), "BDMV", "STREAM", clip + ".m2ts");

    /// <summary>A file under the BDMV (`STREAM\00001.m2ts`) as a seekable stream; null when it is not there.</summary>
    public static Stream? Open(string bd, string name)
    {
        try
        {
            if (DiscImages.Opens(Path.GetExtension(bd)) && File.Exists(bd))
                return DiscImages.Of(bd) is { } image && image.Find(@"BDMV\" + name) is { Folder: false } e ? image.OpenRead(e) : null;
            var file = Path.Combine(bd, "BDMV", name);
            return File.Exists(file) ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, true) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    static byte[]? ReadAll(string bd, string name)
    {
        using var s = Open(bd, name);
        if (s is null) return null;
        var b = new byte[s.Length];
        s.ReadExactly(b);
        return b;
    }

    // ---------- What the disc says ----------

    /// <summary>An entry of the index: an HDMV movie object (`Object`) or a BD-J one (`Java`, not played here).</summary>
    public sealed record Entry(bool Java, int Object);

    /// <summary>A play item: its clip (`00001`), in and out times (45 kHz), its still (0 none, 1 `StillTime` seconds, 2
    /// until a button is run).</summary>
    public sealed record Item(string Clip, uint In, uint Out, int StillMode, int StillTime);

    /// <summary>A mark: its type (1 a chapter's entry), its play item, its time (45 kHz).</summary>
    public sealed record Mark(int Type, int Item, uint Time);

    public sealed record Playlist(IReadOnlyList<Item> Items, IReadOnlyList<Mark> Marks)
    {
        /// <summary>Its length in seconds: its play items' together.</summary>
        public double Seconds => Items.Sum(i => (i.Out - (double)i.In) / 45000);
    }

    /// <summary>A movie object: its navigation commands, 12 bytes each.</summary>
    public sealed record MovieObject(IReadOnlyList<Command> Commands);

    /// <summary>The disc read: first playback, top menu, the titles (from 1), the movie objects, the playlists by number.</summary>
    public sealed record Info(Entry? FirstPlayback, Entry? TopMenu, IReadOnlyList<Entry> Titles, IReadOnlyList<MovieObject> Objects,
        IReadOnlyDictionary<int, Playlist> Playlists);

    static readonly ConcurrentDictionary<string, (DateTime Stamp, Info Info)> infos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The disc's index, objects and playlists read (kept while the disc is unchanged); null when it is no
    /// Blu-ray or cannot be read.</summary>
    public static Info? Read(string bd)
    {
        DateTime stamp;
        try { stamp = File.Exists(bd) ? File.GetLastWriteTimeUtc(bd) : Directory.GetLastWriteTimeUtc(bd); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        if (infos.TryGetValue(bd, out var known) && known.Stamp == stamp) return known.Info;
        try
        {
            if (ReadAll(bd, "index.bdmv") is not { } index || ReadAll(bd, "MovieObject.bdmv") is not { } objects) return null;
            var (first, top, titles) = Index(index);
            var playlists = new Dictionary<int, Playlist>();
            for (var n = 0; n < 2000; n++)
            {
                var name = $@"PLAYLIST\{n:00000}.mpls";
                if (Find(bd, name) != true) continue;
                if (ReadAll(bd, name) is { } b && Mpls(b) is { } pl) playlists[n] = pl;
            }
            var info = new Info(first, top, titles, Objects(objects), playlists);
            infos[bd] = (stamp, info);
            return info;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException) { return null; }
    }

    static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));
    static ushort U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));

    // index.bdmv ("INDX"): at 8 where the indexes start; there its length, first playback and top menu (12 bytes each),
    // the number of titles and the titles (12 bytes each). An entry's first 2 bits: 1 HDMV, 2 BD-J; an HDMV entry's
    // object at 6.
    internal static (Entry? First, Entry? Top, IReadOnlyList<Entry> Titles) Index(byte[] b)
    {
        if (b.Length < 16 || b[0] != 'I' || b[1] != 'N' || b[2] != 'D' || b[3] != 'X') throw new ArgumentException("no index.bdmv");
        var at = (int)U32(b, 8) + 4;
        Entry? One(int p) => (b[p] >> 6) switch { 1 => new Entry(false, U16(b, p + 6)), 2 => new Entry(true, -1), _ => null };
        var first = One(at);
        var top = One(at + 12);
        var count = U16(b, at + 24);
        var titles = new List<Entry>();
        for (var i = 0; i < count; i++) titles.Add(One(at + 26 + 12 * i) ?? new Entry(true, -1));
        return (first, top, titles);
    }

    // MovieObject.bdmv ("MOBJ"): at 40 its length, 4 bytes reserved, the number of objects; each object its flags (2),
    // its number of commands (2) and the commands.
    internal static IReadOnlyList<MovieObject> Objects(byte[] b)
    {
        if (b.Length < 50 || b[0] != 'M' || b[1] != 'O' || b[2] != 'B' || b[3] != 'J') throw new ArgumentException("no MovieObject.bdmv");
        var count = U16(b, 48);
        var at = 50;
        var list = new List<MovieObject>();
        for (var i = 0; i < count; i++)
        {
            var n = U16(b, at + 2);
            at += 4;
            var commands = new List<Command>();
            for (var k = 0; k < n; k++, at += 12) commands.Add(new Command(U32(b, at), U32(b, at + 4), U32(b, at + 8)));
            list.Add(new MovieObject(commands));
        }
        return list;
    }

    // A playlist ("MPLS"): at 8 where its play items start, at 12 where its marks do. Play items: the list's length (4),
    // 2 reserved, the number of items, the number of sub-paths, then each item: its length (2), the clip's name (5), its
    // codec ("M2TS"), flags (2), its STC id (1), in and out (4 each), UO mask (8), random access (1), still mode (1),
    // still time (2). Marks: the list's length (4), their number (2), 14 bytes each: reserved, type, play item (2), time
    // (4), the stream's PID (2), duration (4).
    internal static Playlist? Mpls(byte[] b)
    {
        if (b.Length < 20 || b[0] != 'M' || b[1] != 'P' || b[2] != 'L' || b[3] != 'S') return null;
        var at = (int)U32(b, 8);
        var marksAt = (int)U32(b, 12);
        var count = U16(b, at + 6);
        var p = at + 10;
        var items = new List<Item>();
        for (var i = 0; i < count; i++)
        {
            var length = U16(b, p);
            var clip = System.Text.Encoding.ASCII.GetString(b, p + 2, 5);
            items.Add(new Item(clip, U32(b, p + 14), U32(b, p + 18), b[p + 31], U16(b, p + 32)));
            p += 2 + length;
        }
        var marks = new List<Mark>();
        var n = U16(b, marksAt + 4);
        for (var i = 0; i < n; i++)
        {
            var m = marksAt + 6 + 14 * i;
            marks.Add(new Mark(b[m + 1], U16(b, m + 2), U32(b, m + 4)));
        }
        return new Playlist(items, marks);
    }
}
