using System.Collections.Concurrent;
using Imostra.Media.Disc;

namespace Imostra.Media.Dvd;

/// <summary>
/// A DVD (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.5, 3.6): a disc image or a folder whose VIDEO_TS holds VIDEO_TS.IFO (or,
/// without IFOs, the VOBs of its titles: Loose). Its
/// files read (from the folder, or in place from the image), its titles from the IFOs, and a title's video as one
/// stream: its cells, in order, out of the title set's VOBs (VTS_xx_1.VOB on, one stream of sectors). Off the window's
/// thread: everything here reads the disk or a share.
/// </summary>
static class Disc
{
    const int Sector = 2048;

    /// <summary>The name of a title's video under a DVD (`D:\x\a.iso\VIDEO_TS\TITLE_02.VOB`): no file on the disc, read
    /// by OpenTitle; the stream server and the page take it as any VOB.</summary>
    public static string TitlePath(string dvd, int title) => Path.Combine(dvd.TrimEnd('\\'), "VIDEO_TS", $"TITLE_{title:00}.VOB");

    /// <summary>The DVD and the title of a TitlePath; null for any other path.</summary>
    public static (string Dvd, int Title)? OfTitlePath(string path)
    {
        var name = Path.GetFileName(path);
        if (!name.StartsWith("TITLE_", StringComparison.OrdinalIgnoreCase) || !name.EndsWith(".VOB", StringComparison.OrdinalIgnoreCase)
            || !int.TryParse(name.AsSpan(6, name.Length - 10), out var title)) return null;
        var folder = Path.GetDirectoryName(path);
        if (folder is null || !Path.GetFileName(folder).Equals("VIDEO_TS", StringComparison.OrdinalIgnoreCase)) return null;
        return (Path.GetDirectoryName(folder)!, title);
    }

    /// <summary>The name of a run of sectors of a DVD's VOBs as one video (`SEG_01M_5_5714.VOB`, 3.7): of the video
    /// manager's menus (set 0), a title set's menus (M) or its titles (T); read by OpenVirtual. A sound other than the
    /// first (its stream on the disc, from 0) is named after it (`SEG_01T_0_1370063_A1.VOB`, SoundOf).</summary>
    public static string SegmentPath(string dvd, int set, bool menu, uint first, uint last, int sound = 0) =>
        Path.Combine(dvd.TrimEnd('\\'), "VIDEO_TS", $"SEG_{set:00}{(menu ? 'M' : 'T')}_{first}_{last}{(sound > 0 ? $"_A{sound}" : "")}.VOB");

    /// <summary>The sound stream a SegmentPath names (0 when it names none).</summary>
    public static int SoundOf(string path)
    {
        var parts = Path.GetFileNameWithoutExtension(path).Split('_');
        return parts.Length == 5 && parts[0] == "SEG" && parts[4].Length > 1 && parts[4][0] == 'A' && int.TryParse(parts[4].AsSpan(1), out var a) ? a : 0;
    }

    /// <summary>A TitlePath or SegmentPath read; null for any other path.</summary>
    public static Stream? OpenVirtual(string path)
    {
        if (OfTitlePath(path) is var (d, title)) return OpenTitle(d, title);
        var name = Path.GetFileNameWithoutExtension(path);
        var parts = name.Split('_');
        if (parts.Length is not (4 or 5) || parts[0] != "SEG" || parts[1].Length != 3 || !int.TryParse(parts[1].AsSpan(0, 2), out var set)
            || !uint.TryParse(parts[2], out var first) || !uint.TryParse(parts[3], out var last) || last < first) return null;
        var folder = Path.GetDirectoryName(path);
        if (folder is null) return null;
        var dvd = Path.GetDirectoryName(folder)!;
        var vobs = new List<Stream>();
        if (parts[1][2] == 'M') { if (Open(dvd, set == 0 ? "VIDEO_TS.VOB" : $"VTS_{set:00}_0.VOB") is { } m) vobs.Add(m); }
        else for (var n = 1; n <= 9 && Open(dvd, $"VTS_{set:00}_{n}.VOB") is { } s; n++) vobs.Add(s);
        if (vobs.Count == 0) return null;
        var all = new Joined(vobs.Select(v => (v, 0L, v.Length)).ToList());
        var from = (long)first * Sector;
        var to = Math.Min(((long)last + 1) * Sector, all.Length);
        if (to <= from) { all.Dispose(); return null; }
        return new Joined([(all, from, to - from)]);
    }

    /// <summary>Whether a path is a SegmentPath: its sound is the one SoundOf names (the first when it names none).</summary>
    public static bool IsSegment(string path) =>
        Path.GetFileName(path).StartsWith("SEG_", StringComparison.OrdinalIgnoreCase) && path.EndsWith(".VOB", StringComparison.OrdinalIgnoreCase);

    /// <summary>The DVD a path names: the folder or image itself, or the one holding it when the path is its VIDEO_TS
    /// (a VIDEO_TS folder plays as its DVD, 3.5).</summary>
    public static string Root(string path)
    {
        var trimmed = path.TrimEnd('\\');
        return Path.GetFileName(trimmed).Equals("VIDEO_TS", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(trimmed) is { Length: > 0 } up
            ? up : path;
    }

    /// <summary>Whether a path is a DVD (or its VIDEO_TS): a folder or image (`.iso`) whose VIDEO_TS holds VIDEO_TS.IFO,
    /// or without IFOs the VOBs of a first title set (VTS_01_1.VOB, Loose).</summary>
    public static bool Is(string path)
    {
        var dvd = Root(path);
        return Has(dvd, "VIDEO_TS.IFO") || Has(dvd, "VTS_01_1.VOB");
    }

    // Whether the DVD's VIDEO_TS holds a file of that name.
    static bool Has(string dvd, string name)
    {
        try
        {
            if (DiscImages.Opens(Path.GetExtension(dvd)) && File.Exists(dvd))
                return DiscImages.Of(dvd)?.Find(@"VIDEO_TS\" + name) is { Folder: false };
            return File.Exists(Path.Combine(dvd, "VIDEO_TS", name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    /// <summary>A DVD without IFOs (only VOBs, 3.6): each title set's titles (VTS_xx_1.VOB on) as one run, the sets in
    /// their order (from 01, up to the first one missing); its menus are not played (without IFOs there are no
    /// buttons' commands). Empty when there are none.</summary>
    public static IReadOnlyList<string> Loose(string dvd)
    {
        var runs = new List<string>();
        for (var set = 1; set <= 99 && Has(dvd, $"VTS_{set:00}_1.VOB"); set++) runs.Add(SegmentPath(dvd, set, false, 0, uint.MaxValue));
        return runs;
    }

    /// <summary>A file of the DVD's VIDEO_TS (`VTS_01_1.VOB`) as a seekable stream; null when it is not there.</summary>
    public static Stream? Open(string dvd, string name)
    {
        try
        {
            if (DiscImages.Opens(Path.GetExtension(dvd)) && File.Exists(dvd))
                return DiscImages.Of(dvd) is { } image && image.Find(@"VIDEO_TS\" + name) is { Folder: false } e ? image.OpenRead(e) : null;
            var file = Path.Combine(dvd, "VIDEO_TS", name);
            return File.Exists(file) ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, true) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    static byte[]? ReadAll(string dvd, string name)
    {
        using var s = Open(dvd, name);
        if (s is null) return null;
        var b = new byte[s.Length];
        s.ReadExactly(b);
        return b;
    }

    /// <summary>What a DVD's IFOs say: the video manager, its title sets (by number, null where unreadable) and its
    /// titles in the disc's order.</summary>
    public sealed record Info(Vmgi Vmg, IReadOnlyDictionary<int, Vtsi?> Sets, IReadOnlyList<DvdTitle> Titles);

    static readonly ConcurrentDictionary<string, (DateTime Stamp, Info Info)> infos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The DVD's IFOs read (kept while the DVD is unchanged); null when it is no DVD.</summary>
    public static Info? Read(string dvd)
    {
        DateTime stamp;
        try { stamp = File.Exists(dvd) ? File.GetLastWriteTimeUtc(dvd) : Directory.GetLastWriteTimeUtc(dvd); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        if (infos.TryGetValue(dvd, out var known) && known.Stamp == stamp) return known.Info;
        try
        {
            if (ReadAll(dvd, "VIDEO_TS.IFO") is not { } vmgBytes || Ifo.ReadVmg(vmgBytes) is not { } vmg) return null;
            var sets = new Dictionary<int, Vtsi?>();
            Vtsi? Set(int n)
            {
                if (!sets.TryGetValue(n, out var set))
                    sets[n] = set = ReadAll(dvd, $"VTS_{n:00}_0.IFO") is { } b ? Ifo.ReadVts(b) : null;
                return set;
            }
            for (var n = 1; n <= vmg.TitleSets; n++) Set(n);
            var info = new Info(vmg, sets, Ifo.Titles(vmg, Set));
            infos[dvd] = (stamp, info);
            return info;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    /// <summary>The cells a title plays, in order: the chains its parts are in, each chain's cells, of an angle block
    /// its first cell only.</summary>
    public static IReadOnlyList<Cell> TitleCells(Info info, DvdTitle title)
    {
        if (info.Sets.GetValueOrDefault(title.Vts) is not { } set || title.VtsTitle < 1 || title.VtsTitle > set.Parts.Count) return [];
        var chains = new List<int>();
        foreach (var part in set.Parts[title.VtsTitle - 1])
            if (part.Pgc >= 1 && part.Pgc <= set.Pgcs.Count && !chains.Contains(part.Pgc)) chains.Add(part.Pgc);
        return chains.SelectMany(c => set.Pgcs[c - 1].Pgc.Cells.Where(cell => !(cell.BlockType == 1 && cell.BlockMode > 1))).ToList();
    }

    /// <summary>A title's video as one seekable stream (its cells' sectors out of the title set's VOBs); null when the
    /// DVD or the title cannot be read.</summary>
    public static Stream? OpenTitle(string dvd, int number)
    {
        if (Read(dvd) is not { } info || info.Titles.FirstOrDefault(t => t.Number == number) is not { } title) return null;
        var vobs = new List<Stream>();
        for (var n = 1; n <= 9 && Open(dvd, $"VTS_{title.Vts:00}_{n}.VOB") is { } s; n++) vobs.Add(s);
        if (vobs.Count == 0) return null;
        var set = new Joined(vobs.Select(v => (v, 0L, v.Length)).ToList());
        var ranges = new List<(Stream, long, long)>();
        foreach (var cell in TitleCells(info, title))
        {
            var from = (long)cell.FirstSector * Sector;
            var to = Math.Min(((long)cell.LastSector + 1) * Sector, set.Length);
            if (to <= from) continue;
            if (ranges.Count > 0 && ranges[^1].Item2 + ranges[^1].Item3 == from) ranges[^1] = (set, ranges[^1].Item2, ranges[^1].Item3 + to - from);
            else ranges.Add((set, from, to - from));
        }
        return ranges.Count == 0 ? null : new Joined(ranges);
    }

    /// <summary>Stretches of streams read as one seekable stream; disposing it disposes the streams.</summary>
    internal sealed class Joined(IReadOnlyList<(Stream Stream, long Offset, long Length)> parts) : Stream
    {
        readonly long[] starts = Starts(parts);
        long position;

        static long[] Starts(IReadOnlyList<(Stream, long, long Length)> parts)
        {
            var s = new long[parts.Count + 1];
            for (var i = 0; i < parts.Count; i++) s[i + 1] = s[i] + parts[i].Length;
            return s;
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => starts[^1];
        public override long Position { get => position; set => position = Math.Clamp(value, 0, Length); }

        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => position + offset,
            _ => Length + offset,
        };

        // The part the position is in and the place in its stream; null at the end.
        (Stream Stream, long At, int Left)? Where(int count)
        {
            if (position >= Length) return null;
            var i = Array.BinarySearch(starts, position);
            if (i < 0) i = ~i - 1;
            while (i < parts.Count && starts[i + 1] <= position) i++;
            var (stream, offset, _) = parts[i];
            return (stream, offset + position - starts[i], (int)Math.Min(count, starts[i + 1] - position));
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> span)
        {
            if (Where(span.Length) is not var (stream, at, left)) return 0;
            stream.Position = at;
            var n = stream.Read(span[..left]);
            position += n;
            return n;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
            ReadAsync(buffer.AsMemory(offset, count), token).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> into, CancellationToken token = default)
        {
            if (Where(into.Length) is not var (stream, at, left)) return 0;
            stream.Position = at;
            var n = await stream.ReadAsync(into[..left], token);
            position += n;
            return n;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) foreach (var s in parts.Select(p => p.Stream).Distinct()) s.Dispose();
            base.Dispose(disposing);
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
