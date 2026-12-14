using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Imostra.Media;

/// <summary>
/// The dates Windows' property store does not write, overwritten where they stand (docs/plans/16-PLAN-change-date-taken.md
/// 3.7): the file keeps its size and layout and nothing is encoded again. EXIF (a JPEG's APP1, TIFF, TIFF-based RAWs,
/// a Minolta MRW's TIFF block): DateTime, DateTimeOriginal, DateTimeDigitized, 19 characters and a NUL each. XMP (a
/// JPEG's packet, a TIFF's, a sidecar file): the dates of <see cref="XmpNames"/>, written in the form they had, so the
/// length stays. MP4 and MOV: the creation and modification times of `mvhd`, each `tkhd` and `mdhd`. The GPS date and
/// time is never touched (the GPS IFD is not walked). Read first (<see cref="Read"/>), then <see cref="Write"/> sets
/// each date to its old value moved, so a field written in between (by the property store) is not moved twice.
/// </summary>
static class DateWriter
{
    /// <summary>One date in a file: its key (where it is, stable while the file's structure is), its text (EXIF, XMP) or
    /// its seconds since 1904-01-01 UTC (MP4).</summary>
    public sealed record Field(string Key, string? Text, ulong Seconds);

    /// <summary>The EXIF tags written: DateTime (the last edit), DateTimeOriginal (the date taken), DateTimeDigitized.</summary>
    public const int DateTime = 0x0132, DateTimeOriginal = 0x9003, DateTimeDigitized = 0x9004;

    /// <summary>The XMP dates written, by their name without the prefix (xmp:CreateDate, xmp:ModifyDate,
    /// photoshop:DateCreated, exif:DateTimeOriginal, exif:DateTimeDigitized).</summary>
    public static readonly string[] XmpNames = ["CreateDate", "ModifyDate", "DateCreated", "DateTimeOriginal", "DateTimeDigitized"];

    const int ExifIfd = 0x8769, XmpTag = 0x02BC;
    const long MaxMoov = 256L << 20;   // a moov box larger than this is not read [chosen, not measured]

    // Where a date stands now.
    sealed record Spot(string Key, long Offset, int Length, string? Text, ulong Seconds);

    /// <summary>The dates the file has, or why it cannot be read (a kind of file this writer does not know).</summary>
    public static (List<Field> Fields, string? Error) Read(string path)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var (spots, error) = Scan(f);
            return (spots.Select(s => new Field(s.Key, s.Text, s.Seconds)).ToList(), error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ([], ex.Message); }
    }

    /// <summary>Each date of `before` that `which` takes set to its old value moved: an EXIF or XMP date (a clock
    /// reading) by `wall`, an XMP date in UTC (Z) and an MP4 time by `instant`. Every write read back. Null, or why
    /// not (nothing written then, or what was written up to it).</summary>
    public static string? Write(string path, IReadOnlyList<Field> before, TimeSpan wall, TimeSpan instant, Func<string, bool> which)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
            var (spots, error) = Scan(f);
            if (error is not null) return error;
            var old = before.ToDictionary(b => b.Key);
            var expected = new Dictionary<string, Spot>();
            foreach (var s in spots)
            {
                if (!which(s.Key) || !old.TryGetValue(s.Key, out var was)) continue;
                byte[]? bytes;
                if (s.Text is not null)
                {
                    var text = was.Text is null ? null : s.Key.StartsWith("exif:", StringComparison.Ordinal) ? ExifMoved(was.Text, wall) : XmpMoved(was.Text, wall, instant);
                    if (text is null || Encoding.ASCII.GetByteCount(text) != s.Length) continue;
                    bytes = Encoding.ASCII.GetBytes(text);
                    expected[s.Key] = s with { Text = text };
                }
                else
                {
                    if (was.Seconds == 0) continue;   // not set
                    var seconds = (long)was.Seconds + (long)Math.Round(instant.TotalSeconds);
                    if (seconds <= 0 || s.Length == 4 && seconds > uint.MaxValue) return $"{s.Key}: the new time does not fit";
                    bytes = new byte[s.Length];
                    for (var k = 0; k < s.Length; k++) bytes[s.Length - 1 - k] = (byte)((ulong)seconds >> (8 * k));
                    expected[s.Key] = s with { Seconds = (ulong)seconds };
                }
                f.Position = s.Offset;
                f.Write(bytes);
            }
            f.Flush(true);
            // Read back.
            var (again, _) = Scan(f);
            foreach (var s in again)
                if (expected.TryGetValue(s.Key, out var e) && (e.Text != s.Text || e.Seconds != s.Seconds))
                    return $"{s.Key}: read back as {s.Text ?? s.Seconds.ToString(CultureInfo.InvariantCulture)}";
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
    }

    // ---------- Moving a value ----------

    /// <summary>An EXIF date (yyyy:MM:dd HH:mm:ss) moved; null when it is none (blank, zeros).</summary>
    internal static string? ExifMoved(string text, TimeSpan by) =>
        System.DateTime.TryParseExact(text, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? (d + by).ToString("yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture) : null;

    static readonly Regex XmpDate = new(@"^(\d{4})-(\d{2})-(\d{2})(?:T(\d{2}):(\d{2})(?::(\d{2}))?(\.\d+)?)?(Z|[+-]\d{2}:\d{2})?$", RegexOptions.CultureInvariant);

    /// <summary>An XMP date moved, in the form it had (with or without the time, the seconds, a fraction, a zone); a
    /// time in UTC (Z) by `instant`, else by `wall`. Null when it is none.</summary>
    internal static string? XmpMoved(string text, TimeSpan wall, TimeSpan instant)
    {
        var m = XmpDate.Match(text);
        if (!m.Success) return null;
        int N(int g) => m.Groups[g].Success ? int.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture) : 0;
        System.DateTime d;
        try { d = new System.DateTime(N(1), N(2), N(3), N(4), N(5), N(6)); }
        catch (ArgumentOutOfRangeException) { return null; }
        d += m.Groups[8].Value == "Z" ? instant : wall;
        var s = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (m.Groups[4].Success) s += d.ToString("'T'HH:mm", CultureInfo.InvariantCulture);
        if (m.Groups[6].Success) s += d.ToString(":ss", CultureInfo.InvariantCulture);
        return s + m.Groups[7].Value + m.Groups[8].Value;
    }

    // ---------- Finding the dates ----------

    static (List<Spot>, string?) Scan(FileStream f)
    {
        var spots = new List<Spot>();
        var head = At(f, 0, 16);
        if (head.Length < 12) return (spots, "too short to hold dates");
        // JPEG: its segments, up to the picture's data.
        if (head[0] == 0xFF && head[1] == 0xD8)
        {
            long pos = 2;
            while (pos + 4 <= f.Length)
            {
                var m = At(f, pos, 4);
                if (m[0] != 0xFF) break;
                if (m[1] is 0xD8 or 0x01 || m[1] is >= 0xD0 and <= 0xD7) { pos += 2; continue; }
                if (m[1] is 0xDA or 0xD9) break;
                var len = m[2] << 8 | m[3];
                if (m[1] == 0xE1)
                {
                    var sig = At(f, pos + 4, 29);
                    if (Starts(sig, "Exif\0\0")) Tiff(f, pos + 10, pos + 2 + len, spots);
                    else if (Starts(sig, "http://ns.adobe.com/xap/1.0/\0")) Xmp(f, pos + 4 + 29, pos + 2 + len, spots, "xmp:");
                }
                pos += 2 + len;
            }
            return (spots, null);
        }
        // TIFF and the RAWs built on it (NEF, CR2, ARW, DNG, PEF: II*, MM*; ORF: IIRO, IIRS; RW2: IIU).
        if (head[0] == head[1] && head[0] is (byte)'I' or (byte)'M' && IsTiffMagic(head))
        {
            Tiff(f, 0, f.Length, spots);
            return (spots, null);
        }
        // Minolta MRW: blocks, one of them (TTW) a TIFF.
        if (Starts(head, "\0MRM"))
        {
            long end = 8 + Be32(head, 4), pos = 8;
            while (pos + 8 <= Math.Min(end, f.Length))
            {
                var b = At(f, pos, 8);
                var size = Be32(b, 4);
                if (Starts(b, "\0TTW")) { Tiff(f, pos + 8, pos + 8 + size, spots); break; }
                pos += 8 + size;
            }
            return (spots, null);
        }
        // An XMP sidecar or packet on its own.
        if (Starts(head, "<?xpacket") || Starts(head, "<x:xmpmeta") || Starts(head, "<?xml") || head[0] == 0xEF && head[1] == 0xBB)
        {
            Xmp(f, 0, f.Length, spots, "xmp:");
            return (spots, null);
        }
        // MP4, MOV: their boxes.
        var type = Encoding.ASCII.GetString(head, 4, 4);
        if (type is "ftyp" or "moov" or "mdat" or "free" or "wide" or "skip" or "pnot")
        {
            Mp4(f, spots);
            return (spots, null);
        }
        return (spots, "Imostra cannot write the dates of this kind of file");
    }

    static bool IsTiffMagic(byte[] h) => h[0] == 'I' ? h[2] == 42 && h[3] == 0 || h[2] == 'R' && h[3] == 'O' || h[2] == 'R' && h[3] == 'S' || h[2] == 'U' && h[3] == 0
        : h[2] == 0 && h[3] == 42;

    // A TIFF from `start` (its offsets count from there) to `end`: IFD0 and the IFDs after it, the EXIF IFD of IFD0.
    static void Tiff(FileStream f, long start, long end, List<Spot> spots)
    {
        var h = At(f, start, 8);
        if (h.Length < 8) return;
        var le = h[0] == 'I';
        uint U32(byte[] b, int i) => le ? (uint)(b[i] | b[i + 1] << 8 | b[i + 2] << 16 | b[i + 3] << 24) : Be32(b, i);
        int U16(byte[] b, int i) => le ? b[i] | b[i + 1] << 8 : b[i] << 8 | b[i + 1];
        var seen = new HashSet<long>();
        void Ifd(long at, string name, bool top)
        {
            if (at <= 0 || start + at + 2 > end || !seen.Add(at)) return;
            var n = U16(At(f, start + at, 2), 0);
            if (n is 0 or > 1000) return;
            var entries = At(f, start + at + 2, n * 12 + 4);
            if (entries.Length < n * 12) return;
            long exif = 0;
            for (var k = 0; k < n; k++)
            {
                var e = k * 12;
                int tag = U16(entries, e), kind = U16(entries, e + 2);
                var count = U32(entries, e + 4);
                var value = U32(entries, e + 8);
                if (tag is DateTime or DateTimeOriginal or DateTimeDigitized && kind == 2 && count == 20 && start + value + 20 <= end)
                {
                    var text = Encoding.ASCII.GetString(At(f, start + value, 19));
                    spots.Add(new Spot($"exif:{name}:{tag:x4}", start + value, 19, text, 0));
                }
                else if (tag == ExifIfd && top) exif = value;
                else if (tag == XmpTag && top && kind is 1 or 7 && count > 4 && start + value + count <= end)
                    Xmp(f, start + value, start + value + count, spots, $"tiffxmp:{name}:");
            }
            if (exif > 0) Ifd(exif, "exif", false);
            if (top && entries.Length >= n * 12 + 4 && name.StartsWith("ifd", StringComparison.Ordinal) && seen.Count < 16)
                Ifd(U32(entries, n * 12), $"ifd{int.Parse(name[3..], CultureInfo.InvariantCulture) + 1}", true);
        }
        Ifd(U32(h, 4), "ifd0", true);
    }

    static readonly Regex XmpValue = new(
        @"(?<a>\b\w+:(?<n>" + string.Join("|", XmpNames) + @")\s*=\s*"")(?<v>[^""]*)""|(?<a><\w+:(?<n>" + string.Join("|", XmpNames) + @")>)(?<v>[^<]*)<",
        RegexOptions.CultureInvariant);

    // An XMP packet from `start` to `end` (UTF-8): each date of XmpNames, keyed by its name and how many came before it.
    static void Xmp(FileStream f, long start, long end, List<Spot> spots, string prefix)
    {
        if (end - start > 8 << 20) return;
        var bytes = At(f, start, (int)(end - start));
        var text = Encoding.Latin1.GetString(bytes);   // byte for byte: offsets stay those of the file
        var count = new Dictionary<string, int>();
        foreach (Match m in XmpValue.Matches(text))
        {
            var name = m.Groups["n"].Value;
            count[name] = count.GetValueOrDefault(name) + 1;
            var v = m.Groups["v"];
            if (v.Length > 0 && v.Value.Trim().Length == v.Length) spots.Add(new Spot($"{prefix}{name}#{count[name]}", start + v.Index, v.Length, v.Value, 0));
        }
    }

    // MP4, MOV: the moov box's mvhd, and each trak's tkhd and its mdia's mdhd.
    static void Mp4(FileStream f, List<Spot> spots)
    {
        long pos = 0;
        while (pos + 8 <= f.Length)
        {
            var h = At(f, pos, 16);
            long size = Be32(h, 0), header = 8;
            if (size == 1 && h.Length >= 16) { size = (long)Be64(h, 8); header = 16; }
            else if (size == 0) size = f.Length - pos;
            if (size < header) return;
            if (Encoding.ASCII.GetString(h, 4, 4) == "moov")
            {
                if (size > MaxMoov) return;
                var moov = At(f, pos, (int)size);
                var traks = 0;
                foreach (var (type, at, len) in Boxes(moov, (int)header, moov.Length))
                    if (type == "mvhd") Times(moov, at, pos, "mp4:mvhd", spots);
                    else if (type == "trak")
                    {
                        traks++;
                        foreach (var (t2, at2, len2) in Boxes(moov, at + 8, at + len))
                            if (t2 == "tkhd") Times(moov, at2, pos, $"mp4:trak{traks}:tkhd", spots);
                            else if (t2 == "mdia")
                                foreach (var (t3, at3, _) in Boxes(moov, at2 + 8, at2 + len2))
                                    if (t3 == "mdhd") Times(moov, at3, pos, $"mp4:trak{traks}:mdhd", spots);
                    }
                return;
            }
            pos += size;
        }
    }

    // The boxes inside `b` from `from` to `to`: type, where it starts, its size.
    static IEnumerable<(string Type, int At, int Size)> Boxes(byte[] b, int from, int to)
    {
        var p = from;
        while (p + 8 <= to)
        {
            var size = (long)Be32(b, p);
            if (size < 8 || p + size > to) yield break;
            yield return (Encoding.ASCII.GetString(b, p + 4, 4), p, (int)size);
            p += (int)size;
        }
    }

    // A full box's creation and modification time (version 0: 32 bits each, 1: 64 bits), at `at` in `b`, `base_` the
    // file offset of `b`.
    static void Times(byte[] b, int at, long base_, string key, List<Spot> spots)
    {
        if (at + 12 > b.Length) return;
        var width = b[at + 8] == 1 ? 8 : 4;
        var p = at + 12;
        if (p + 2 * width > b.Length) return;
        ulong Get(int i) => width == 8 ? Be64(b, i) : Be32(b, i);
        spots.Add(new Spot($"{key}:c", base_ + p, width, null, Get(p)));
        spots.Add(new Spot($"{key}:m", base_ + p + width, width, null, Get(p + width)));
    }

    // ---------- Bytes ----------

    static byte[] At(FileStream f, long offset, int count)
    {
        if (offset < 0 || offset >= f.Length) return [];
        var b = new byte[(int)Math.Min(count, f.Length - offset)];
        f.Position = offset;
        f.ReadExactly(b);
        return b;
    }

    static bool Starts(byte[] b, string s) => b.Length >= s.Length && s.Select((c, i) => b[i] == (byte)c).All(x => x);
    static uint Be32(byte[] b, int i) => (uint)(b[i] << 24 | b[i + 1] << 16 | b[i + 2] << 8 | b[i + 3]);
    static ulong Be64(byte[] b, int i) => (ulong)Be32(b, i) << 32 | Be32(b, i + 4);
}
