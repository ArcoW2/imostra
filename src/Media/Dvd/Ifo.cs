using System.Buffers.Binary;
using System.Text;

namespace Imostra.Media.Dvd;

/// <summary>A DVD time (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.6): hours, minutes, seconds and frames as the disc
/// keeps them (BCD), with its frame rate (25 or 30; 0 when the disc gives none).</summary>
readonly record struct DvdTime(int Hours, int Minutes, int Seconds, int Frames, int Rate)
{
    public TimeSpan Span => TimeSpan.FromSeconds(Hours * 3600 + Minutes * 60 + Seconds
        + (Rate == 25 ? Frames / 25.0 : Rate == 30 ? Frames / 29.97 : 0));

    /// <summary>From its four bytes: BCD hours, minutes, seconds, then the rate (top 2 bits: 1 is 25, 3 is 30) and
    /// the BCD frames.</summary>
    public static DvdTime Of(ReadOnlySpan<byte> b) => new(Bcd(b[0]), Bcd(b[1]), Bcd(b[2]), Bcd((byte)(b[3] & 0x3f)),
        (b[3] >> 6) switch { 1 => 25, 3 => 30, _ => 0 });

    static int Bcd(byte b) => (b >> 4) * 10 + (b & 0x0f);
}

enum VideoStandard { Ntsc, Pal, Other }

enum AudioCoding { Ac3, Mpeg1, Mpeg2, Lpcm, Dts, Other }

/// <summary>Video attributes: coding (1 MPEG-1, 2 MPEG-2), standard, shape (4:3 or 16:9), the picture's size, and the
/// flags as they are.</summary>
sealed record VideoAttributes(int Coding, VideoStandard Standard, bool Wide, int Width, int Height, bool Letterboxed,
    bool Film, bool PanScanAllowed, bool LetterboxAllowed, int Raw)
{
    public string Aspect => Wide ? "16:9" : "4:3";

    public static VideoAttributes Of(ReadOnlySpan<byte> b)
    {
        var standard = ((b[0] >> 4) & 3) switch { 0 => VideoStandard.Ntsc, 1 => VideoStandard.Pal, _ => VideoStandard.Other };
        var lines = standard == VideoStandard.Pal ? 576 : 480;
        var (width, height) = ((b[1] >> 2) & 3) switch
        {
            0 => (720, lines),
            1 => (704, lines),
            2 => (352, lines),
            _ => (352, lines / 2),
        };
        return new(((b[0] >> 6) & 3) + 1, standard, ((b[0] >> 2) & 3) == 3, width, height, (b[1] & 2) != 0,
            (b[1] & 1) != 0, (b[0] & 2) == 0, (b[0] & 1) == 0, (b[0] << 8) | b[1]);
    }
}

/// <summary>A sound stream's attributes: coding, channels, sample rate, language (two letters, null when the disc
/// gives none), quantization (LPCM: 0 16-bit, 1 20-bit, 2 24-bit; AC-3: dynamic range control) and the code
/// extension.</summary>
sealed record AudioAttributes(AudioCoding Coding, int Channels, int SampleRate, string? Language, int Quantization,
    int CodeExtension, bool MultichannelExtension)
{
    public static AudioAttributes Of(ReadOnlySpan<byte> b) => new(
        (b[0] >> 5) switch
        {
            0 => AudioCoding.Ac3,
            2 => AudioCoding.Mpeg1,
            3 => AudioCoding.Mpeg2,
            4 => AudioCoding.Lpcm,
            6 => AudioCoding.Dts,
            _ => AudioCoding.Other,
        },
        (b[1] & 7) + 1, ((b[1] >> 4) & 3) == 1 ? 96000 : 48000, Ifo.Language(b, (b[0] >> 2) & 3, 2), b[1] >> 6, b[5],
        (b[0] & 0x10) != 0);
}

/// <summary>A subpicture stream's attributes: coding (0 is run-length), language, code extension.</summary>
sealed record SubpictureAttributes(int Coding, string? Language, int CodeExtension)
{
    public static SubpictureAttributes Of(ReadOnlySpan<byte> b) => new(b[0] >> 5, Ifo.Language(b, b[0] & 3, 2), b[5]);
}

/// <summary>A title of the disc (TT_SRPT): its title set (VTS) and its number there, its parts (chapters), angles,
/// playback type and parental mask, and the sector its title set starts at.</summary>
sealed record TitleEntry(int PlaybackType, int Angles, int Parts, int ParentalMask, int Vts, int VtsTitle, uint VtsSector);

/// <summary>A part of title (chapter): the program chain (PGC) and the program in it it starts at.</summary>
sealed record Part(int Pgc, int Program);

/// <summary>A cell: playback info (category bytes, time, sectors) and position info (VOB id, cell id).</summary>
sealed record Cell(int Category, DvdTime Time, uint FirstSector, uint FirstIlvuEnd, uint LastVobuStart, uint LastSector,
    int VobId, int CellId)
{
    /// <summary>Block mode (0 none, 1 first, 2 middle, 3 last cell of a block) and block type (1 angle block).</summary>
    public int BlockMode => (Category >> 30) & 3;
    public int BlockType => (Category >> 28) & 3;
    public bool Seamless => (Category & 0x08000000) != 0;
    public bool Interleaved => (Category & 0x04000000) != 0;
    public bool StcDiscontinuity => (Category & 0x02000000) != 0;
    public int StillTime => (Category >> 8) & 0xff;
    public int Command => Category & 0xff;
}

/// <summary>A program chain's commands, each 8 bytes as on the disc (big-endian in a ulong).</summary>
sealed record Commands(IReadOnlyList<ulong> Pre, IReadOnlyList<ulong> Post, IReadOnlyList<ulong> Cell)
{
    public static readonly Commands None = new([], [], []);
}

/// <summary>A program chain (PGC): its programs and cells, time, prohibited user operations, sound and subpicture
/// stream control, the next, previous and go-up chains (0: none), still time, playback mode, palette (16 entries,
/// 0x00YYCrCb), commands, the program map (each program's entry cell, from 1) and the cells.</summary>
sealed record Pgc(int Programs, int CellCount, DvdTime Time, uint ProhibitedOps, IReadOnlyList<ushort> AudioControl,
    IReadOnlyList<uint> SubpictureControl, int Next, int Previous, int GoUp, int StillTime, int PlaybackMode,
    IReadOnlyList<uint> Palette, Commands Commands, IReadOnlyList<int> ProgramMap, IReadOnlyList<Cell> Cells);

/// <summary>A PGC in a table: its category word (title: bit 31 entry, bits 30 to 24 the title; menu: bit 31 entry,
/// bits 27 to 24 the menu type) and the chain.</summary>
sealed record PgcEntry(uint Category, Pgc Pgc)
{
    public bool Entry => (Category & 0x80000000) != 0;
    public int Title => (int)((Category >> 24) & 0x7f);

    /// <summary>A menu's type: 2 title, 3 root, 4 subpicture, 5 audio, 6 angle, 7 part of title.</summary>
    public int MenuType => (int)((Category >> 24) & 0x0f);
}

/// <summary>A language unit of a menu table: its language, the menus it has (bits: 0x80 title, 0x80 root in a title
/// set, 0x40 subpicture, 0x20 audio, 0x10 angle, 0x08 part of title) and its chains.</summary>
sealed record MenuLanguage(string? Language, int Exists, IReadOnlyList<PgcEntry> Pgcs);

/// <summary>A cell's address in the VOBs (C_ADT): VOB id, cell id, first and last sector.</summary>
sealed record CellAddress(int VobId, int CellId, uint Start, uint Last);

/// <summary>A time map of a title's PGC: the unit in seconds and per unit the sector (bit 31: discontinuity).</summary>
sealed record TimeMap(int Unit, IReadOnlyList<uint> Entries);

/// <summary>Attributes of a domain's VOBs: video, sound streams, subpicture streams.</summary>
sealed record Attributes(VideoAttributes Video, IReadOnlyList<AudioAttributes> Audio,
    IReadOnlyList<SubpictureAttributes> Subpictures);

/// <summary>The video manager (VIDEO_TS.IFO).</summary>
sealed record Vmgi(int Version, int TitleSets, string Provider, uint MenuVobSector, Pgc? FirstPlay,
    IReadOnlyList<TitleEntry> Titles, IReadOnlyList<MenuLanguage> Menus, Attributes MenuAttributes,
    IReadOnlyList<CellAddress> MenuCells, IReadOnlyList<uint> MenuVobus);

/// <summary>A title set (VTS_xx_0.IFO).</summary>
sealed record Vtsi(int Version, uint MenuVobSector, uint TitleVobSector, Attributes MenuAttributes,
    Attributes TitleAttributes, IReadOnlyList<IReadOnlyList<Part>> Parts, IReadOnlyList<PgcEntry> Pgcs,
    IReadOnlyList<MenuLanguage> Menus, IReadOnlyList<TimeMap> TimeMaps, IReadOnlyList<CellAddress> MenuCells,
    IReadOnlyList<uint> MenuVobus, IReadOnlyList<CellAddress> Cells, IReadOnlyList<uint> Vobus);

/// <summary>A title as played: its number on the disc (from 1), title set, time, chapters' start times and angles.</summary>
sealed record DvdTitle(int Number, int Vts, int VtsTitle, TimeSpan Duration, IReadOnlyList<TimeSpan> Chapters, int Angles);

/// <summary>
/// DVD-Video IFO files read (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.6, 3.7): the video manager (VIDEO_TS.IFO) and the
/// title sets (VTS_xx_0.IFO), bytes in, records out. Tables are found by their sector (2048 bytes) in the file; a table
/// that is missing or does not fit gives an empty list, a file that is no IFO null.
/// </summary>
static class Ifo
{
    const int Sector = 2048;

    /// <summary>The video manager, or null when the bytes are no VIDEO_TS.IFO.</summary>
    public static Vmgi? ReadVmg(byte[] ifo)
    {
        try
        {
            if (ifo.Length < 0x400 || Encoding.ASCII.GetString(ifo, 0, 12) != "DVDVIDEO-VMG") return null;
            var firstPlay = (int)U32(ifo, 0x84);
            return new Vmgi(
                U16(ifo, 0x20),
                U16(ifo, 0x3e),
                Encoding.ASCII.GetString(ifo, 0x40, 32).TrimEnd('\0', ' '),
                U32(ifo, 0xc0),
                firstPlay > 0 ? Safe(() => ReadPgc(ifo, firstPlay)) : null,
                Safe(() => TitleTable(ifo, (int)U32(ifo, 0xc4) * Sector)) ?? [],
                Safe(() => MenuTable(ifo, (int)U32(ifo, 0xc8) * Sector)) ?? [],
                AttributesAt(ifo, 0x100),
                Safe(() => CellTable(ifo, (int)U32(ifo, 0xd8) * Sector)) ?? [],
                Safe(() => VobuTable(ifo, (int)U32(ifo, 0xdc) * Sector)) ?? []);
        }
        catch (Exception) { return null; }
    }

    /// <summary>A title set, or null when the bytes are no VTS_xx_0.IFO.</summary>
    public static Vtsi? ReadVts(byte[] ifo)
    {
        try
        {
            if (ifo.Length < 0x400 || Encoding.ASCII.GetString(ifo, 0, 12) != "DVDVIDEO-VTS") return null;
            return new Vtsi(
                U16(ifo, 0x20),
                U32(ifo, 0xc0),
                U32(ifo, 0xc4),
                AttributesAt(ifo, 0x100),
                AttributesAt(ifo, 0x200),
                Safe(() => PartTable(ifo, (int)U32(ifo, 0xc8) * Sector)) ?? [],
                Safe(() => PgcTable(ifo, (int)U32(ifo, 0xcc) * Sector)) ?? [],
                Safe(() => MenuTable(ifo, (int)U32(ifo, 0xd0) * Sector)) ?? [],
                Safe(() => TimeMaps(ifo, (int)U32(ifo, 0xd4) * Sector)) ?? [],
                Safe(() => CellTable(ifo, (int)U32(ifo, 0xd8) * Sector)) ?? [],
                Safe(() => VobuTable(ifo, (int)U32(ifo, 0xdc) * Sector)) ?? [],
                Safe(() => CellTable(ifo, (int)U32(ifo, 0xe0) * Sector)) ?? [],
                Safe(() => VobuTable(ifo, (int)U32(ifo, 0xe4) * Sector)) ?? []);
        }
        catch (Exception) { return null; }
    }

    /// <summary>The disc's titles in its order, each with its time and its chapters' start times, from the cells of
    /// the chains its parts are in (an angle block counted once). `vts` gives a title set by number (null when it
    /// cannot be read); a title whose set is missing is left out.</summary>
    public static IReadOnlyList<DvdTitle> Titles(Vmgi vmg, Func<int, Vtsi?> vts)
    {
        var sets = new Dictionary<int, Vtsi?>();
        var titles = new List<DvdTitle>();
        for (var i = 0; i < vmg.Titles.Count; i++)
        {
            var t = vmg.Titles[i];
            if (!sets.TryGetValue(t.Vts, out var set)) sets[t.Vts] = set = vts(t.Vts);
            if (set == null || t.VtsTitle < 1 || t.VtsTitle > set.Parts.Count) continue;
            var chains = new List<int>();   // the chains in the order the parts first reach them
            var chapters = new List<TimeSpan>();
            var before = TimeSpan.Zero;     // the time of the chains before the current one
            foreach (var part in set.Parts[t.VtsTitle - 1])
            {
                if (part.Pgc < 1 || part.Pgc > set.Pgcs.Count) continue;
                var pgc = set.Pgcs[part.Pgc - 1].Pgc;
                if (!chains.Contains(part.Pgc))
                {
                    if (chains.Count > 0) before += CellTime(set.Pgcs[chains[^1] - 1].Pgc, int.MaxValue);
                    chains.Add(part.Pgc);
                }
                var entry = part.Program >= 1 && part.Program <= pgc.ProgramMap.Count ? pgc.ProgramMap[part.Program - 1] : 1;
                chapters.Add(before + CellTime(pgc, entry - 1));
            }
            if (chains.Count == 0) continue;
            var duration = before + CellTime(set.Pgcs[chains[^1] - 1].Pgc, int.MaxValue);
            titles.Add(new DvdTitle(i + 1, t.Vts, t.VtsTitle, duration, chapters, t.Angles));
        }
        return titles;
    }

    /// <summary>The longest title; null when there is none.</summary>
    public static DvdTitle? MainTitle(IReadOnlyList<DvdTitle> titles) => titles.MaxBy(t => t.Duration);

    /// <summary>The time of a chain's first `count` cells, the cells of an angle block but its first left out.</summary>
    static TimeSpan CellTime(Pgc pgc, int count)
    {
        var time = TimeSpan.Zero;
        for (var c = 0; c < Math.Min(count, pgc.Cells.Count); c++)
        {
            var cell = pgc.Cells[c];
            if (cell.BlockType == 1 && cell.BlockMode > 1) continue;
            time += cell.Time.Span;
        }
        return time;
    }

    static T? Safe<T>(Func<T> f) where T : class
    {
        try { return f(); }
        catch (Exception) { return null; }
    }

    static ushort U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at));
    static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at));

    internal static string? Language(ReadOnlySpan<byte> b, int type, int at)
    {
        if (type != 1 || b[at] < 0x20 || b[at] > 0x7e || b[at + 1] < 0x20 || b[at + 1] > 0x7e) return null;
        return Encoding.ASCII.GetString(b.Slice(at, 2));
    }

    /// <summary>Video at `at`, the number of sound streams at +2, their attributes (8 bytes each, 8 at most) at +4, the
    /// number of subpicture streams at +0x54 and theirs (6 bytes each, 32 at most) at +0x56.</summary>
    static Attributes AttributesAt(byte[] ifo, int at)
    {
        var video = VideoAttributes.Of(ifo.AsSpan(at, 2));
        var audio = new List<AudioAttributes>();
        for (var i = 0; i < Math.Min((int)U16(ifo, at + 2), 8); i++) audio.Add(AudioAttributes.Of(ifo.AsSpan(at + 4 + 8 * i, 8)));
        var subs = new List<SubpictureAttributes>();
        var maxSubs = at == 0x100 ? 1 : 32;   // a menu domain has one subpicture stream
        for (var i = 0; i < Math.Min((int)U16(ifo, at + 0x54), maxSubs); i++)
            subs.Add(SubpictureAttributes.Of(ifo.AsSpan(at + 0x56 + 6 * i, 6)));
        return new Attributes(video, audio, subs);
    }

    static List<TitleEntry> TitleTable(byte[] ifo, int at)
    {
        var list = new List<TitleEntry>();
        if (at <= 0) return list;
        var count = U16(ifo, at);
        for (var i = 0; i < count; i++)
        {
            var e = at + 8 + 12 * i;
            list.Add(new TitleEntry(ifo[e], ifo[e + 1], U16(ifo, e + 2), U16(ifo, e + 4), ifo[e + 6], ifo[e + 7], U32(ifo, e + 8)));
        }
        return list;
    }

    static List<IReadOnlyList<Part>> PartTable(byte[] ifo, int at)
    {
        var list = new List<IReadOnlyList<Part>>();
        if (at <= 0) return list;
        var count = U16(ifo, at);
        var end = (int)U32(ifo, at + 4) + 1;   // the table's last byte, from its start
        var offsets = new int[count];
        for (var i = 0; i < count; i++) offsets[i] = (int)U32(ifo, at + 8 + 4 * i);
        for (var i = 0; i < count; i++)
        {
            var stop = i + 1 < count ? offsets[i + 1] : end;
            var parts = new List<Part>();
            for (var p = offsets[i]; p + 4 <= stop; p += 4) parts.Add(new Part(U16(ifo, at + p), U16(ifo, at + p + 2)));
            list.Add(parts);
        }
        return list;
    }

    /// <summary>A PGC information table (VTS_PGCIT, or a menu language unit): the count, then per chain its category
    /// and its offset from the table's start.</summary>
    static List<PgcEntry> PgcTable(byte[] ifo, int at)
    {
        var list = new List<PgcEntry>();
        if (at <= 0) return list;
        var count = U16(ifo, at);
        for (var i = 0; i < count; i++)
        {
            var category = U32(ifo, at + 8 + 8 * i);
            var offset = (int)U32(ifo, at + 8 + 8 * i + 4);
            list.Add(new PgcEntry(category, ReadPgc(ifo, at + offset)));
        }
        return list;
    }

    static List<MenuLanguage> MenuTable(byte[] ifo, int at)
    {
        var list = new List<MenuLanguage>();
        if (at <= 0) return list;
        var count = U16(ifo, at);
        for (var i = 0; i < count; i++)
        {
            var e = at + 8 + 8 * i;
            var language = Language(ifo, 1, e);
            list.Add(new MenuLanguage(language, ifo[e + 3], PgcTable(ifo, at + (int)U32(ifo, e + 4))));
        }
        return list;
    }

    /// <summary>A program chain at byte `at` of the file.</summary>
    static Pgc ReadPgc(byte[] ifo, int at)
    {
        var programs = ifo[at + 2];
        var cells = ifo[at + 3];
        var audio = new ushort[8];
        for (var i = 0; i < 8; i++) audio[i] = U16(ifo, at + 0x0c + 2 * i);
        var subs = new uint[32];
        for (var i = 0; i < 32; i++) subs[i] = U32(ifo, at + 0x1c + 4 * i);
        var palette = new uint[16];
        for (var i = 0; i < 16; i++) palette[i] = U32(ifo, at + 0xa4 + 4 * i);
        var commandsAt = U16(ifo, at + 0xe4);
        var mapAt = U16(ifo, at + 0xe6);
        var playbackAt = U16(ifo, at + 0xe8);
        var positionAt = U16(ifo, at + 0xea);

        var commands = Commands.None;
        if (commandsAt > 0)
        {
            var c = at + commandsAt;
            int pre = U16(ifo, c), post = U16(ifo, c + 2), cell = U16(ifo, c + 4);
            var all = new ulong[pre + post + cell];
            for (var i = 0; i < all.Length; i++) all[i] = BinaryPrimitives.ReadUInt64BigEndian(ifo.AsSpan(c + 8 + 8 * i));
            commands = new Commands(all[..pre], all[pre..(pre + post)], all[(pre + post)..]);
        }

        var map = new int[mapAt > 0 ? programs : 0];
        for (var i = 0; i < map.Length; i++) map[i] = ifo[at + mapAt + i];

        var list = new List<Cell>();
        if (playbackAt > 0)
            for (var i = 0; i < cells; i++)
            {
                var p = at + playbackAt + 24 * i;
                var q = at + positionAt + 4 * i;
                var hasPosition = positionAt > 0;
                list.Add(new Cell((int)U32(ifo, p), DvdTime.Of(ifo.AsSpan(p + 4, 4)), U32(ifo, p + 8), U32(ifo, p + 12),
                    U32(ifo, p + 16), U32(ifo, p + 20), hasPosition ? U16(ifo, q) : 0, hasPosition ? ifo[q + 3] : 0));
            }

        return new Pgc(programs, cells, DvdTime.Of(ifo.AsSpan(at + 4, 4)), U32(ifo, at + 8), audio, subs,
            U16(ifo, at + 0x9c), U16(ifo, at + 0x9e), U16(ifo, at + 0xa0), ifo[at + 0xa2], ifo[at + 0xa3], palette,
            commands, map, list);
    }

    static List<TimeMap> TimeMaps(byte[] ifo, int at)
    {
        var list = new List<TimeMap>();
        if (at <= 0) return list;
        var count = U16(ifo, at);
        for (var i = 0; i < count; i++)
        {
            var m = at + (int)U32(ifo, at + 8 + 4 * i);
            var entries = new uint[U16(ifo, m + 2)];
            for (var e = 0; e < entries.Length; e++) entries[e] = U32(ifo, m + 4 + 4 * e);
            list.Add(new TimeMap(ifo[m], entries));
        }
        return list;
    }

    static List<CellAddress> CellTable(byte[] ifo, int at)
    {
        var list = new List<CellAddress>();
        if (at <= 0) return list;
        var count = ((int)U32(ifo, at + 4) + 1 - 8) / 12;
        for (var i = 0; i < count; i++)
        {
            var e = at + 8 + 12 * i;
            list.Add(new CellAddress(U16(ifo, e), ifo[e + 2], U32(ifo, e + 4), U32(ifo, e + 8)));
        }
        return list;
    }

    static List<uint> VobuTable(byte[] ifo, int at)
    {
        var list = new List<uint>();
        if (at <= 0) return list;
        var count = ((int)U32(ifo, at) + 1 - 4) / 4;
        for (var i = 0; i < count; i++) list.Add(U32(ifo, at + 4 + 4 * i));
        return list;
    }
}
