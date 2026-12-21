using System.Buffers.Binary;
using System.Text;
using Imostra.Media.Dvd;

namespace Imostra.Tests;

// DVD-Video IFO files read (src/Media/Dvd/Ifo.cs, docs/plans/executed/27-PLAN-iso-and-dvd.md 3.6, 3.7), on a VIDEO_TS.IFO and a
// VTS_01_0.IFO made here byte by byte. The real discs in ...\1995-2000\iso were read with the same code while it was
// written (titles, chapters, times as their IFOs give them); nothing here needs them.
public class IfoTests
{
    const int S = 2048;

    sealed class Buf(int sectors)
    {
        public readonly byte[] B = new byte[sectors * S];
        public void U8(int at, int v) => B[at] = (byte)v;
        public void U16(int at, int v) => BinaryPrimitives.WriteUInt16BigEndian(B.AsSpan(at), (ushort)v);
        public void U32(int at, uint v) => BinaryPrimitives.WriteUInt32BigEndian(B.AsSpan(at), v);
        public void U64(int at, ulong v) => BinaryPrimitives.WriteUInt64BigEndian(B.AsSpan(at), v);
        public void Ascii(int at, string s) => Encoding.ASCII.GetBytes(s).CopyTo(B, at);
        public void Bytes(int at, params byte[] b) => b.CopyTo(B, at);
    }

    sealed record CellSpec(uint Category, byte[] Time, uint First, uint Last, int VobId, int CellId);

    static byte[] Time(int h, int m, int s, int frames, int rate) =>
        [Bcd(h), Bcd(m), Bcd(s), (byte)((rate == 25 ? 0x40 : 0xc0) | Bcd(frames))];

    static byte Bcd(int v) => (byte)((v / 10) << 4 | v % 10);

    /// <summary>A program chain at `at`: header, then commands, program map, cell playback and position info.</summary>
    static void Pgc(Buf b, int at, int[] map, CellSpec[] cells, ulong[] pre, ulong[] post, ulong[] cellCommands,
        int next = 0, int prev = 0, int goUp = 0, int still = 0)
    {
        b.U8(at + 2, map.Length);
        b.U8(at + 3, cells.Length);
        b.Bytes(at + 4, cells.Length > 0 ? cells[0].Time : [0, 0, 0, 0x40]);   // the chain's time: as its first cell
        b.U32(at + 8, 0x00000003);
        b.U16(at + 0x0c, 0x8000);            // sound stream 0 available
        b.U32(at + 0x1c, 0x80000000);        // subpicture stream 0 available
        b.U16(at + 0x9c, next);
        b.U16(at + 0x9e, prev);
        b.U16(at + 0xa0, goUp);
        b.U8(at + 0xa2, still);
        for (var i = 0; i < 16; i++) b.U32(at + 0xa4 + 4 * i, (uint)(0x108080 + i));
        var p = 0xec;
        var commands = pre.Length + post.Length + cellCommands.Length;
        if (commands > 0)
        {
            b.U16(at + 0xe4, p);
            b.U16(at + p, pre.Length);
            b.U16(at + p + 2, post.Length);
            b.U16(at + p + 4, cellCommands.Length);
            b.U16(at + p + 6, 8 + 8 * commands - 1);
            var c = at + p + 8;
            foreach (var cmd in pre.Concat(post).Concat(cellCommands)) { b.U64(c, cmd); c += 8; }
            p += 8 + 8 * commands;
        }
        if (map.Length > 0)
        {
            b.U16(at + 0xe6, p);
            for (var i = 0; i < map.Length; i++) b.U8(at + p + i, map[i]);
            p += (map.Length + 1) & ~1;
        }
        if (cells.Length > 0)
        {
            b.U16(at + 0xe8, p);
            for (var i = 0; i < cells.Length; i++)
            {
                var c = at + p + 24 * i;
                b.U32(c, cells[i].Category);
                b.Bytes(c + 4, cells[i].Time);
                b.U32(c + 8, cells[i].First);
                b.U32(c + 12, 0);
                b.U32(c + 16, cells[i].Last - 3);
                b.U32(c + 20, cells[i].Last);
            }
            p += 24 * cells.Length;
            b.U16(at + 0xea, p);
            for (var i = 0; i < cells.Length; i++)
            {
                b.U16(at + p + 4 * i, cells[i].VobId);
                b.U8(at + p + 4 * i + 3, cells[i].CellId);
            }
        }
    }

    /// <summary>A PGC information table at `at`: per chain its category; the chains follow the table.</summary>
    static void PgcTable(Buf b, int at, params (uint Category, Action<int> Write)[] pgcs)
    {
        b.U16(at, pgcs.Length);
        var offset = 8 + 8 * pgcs.Length;
        for (var i = 0; i < pgcs.Length; i++)
        {
            b.U32(at + 8 + 8 * i, pgcs[i].Category);
            b.U32(at + 12 + 8 * i, (uint)offset);
            pgcs[i].Write(at + offset);
            offset += 0x200;   // room enough for the chains here
        }
        b.U32(at + 4, (uint)offset - 1);
    }

    static void CellTable(Buf b, int at, params (int Vob, int Cell, uint Start, uint Last)[] cells)
    {
        b.U16(at, cells.Max(c => c.Vob));
        b.U32(at + 4, (uint)(8 + 12 * cells.Length - 1));
        for (var i = 0; i < cells.Length; i++)
        {
            b.U16(at + 8 + 12 * i, cells[i].Vob);
            b.U8(at + 10 + 12 * i, cells[i].Cell);
            b.U32(at + 12 + 12 * i, cells[i].Start);
            b.U32(at + 16 + 12 * i, cells[i].Last);
        }
    }

    static void VobuTable(Buf b, int at, params uint[] sectors)
    {
        b.U32(at, (uint)(4 + 4 * sectors.Length - 1));
        for (var i = 0; i < sectors.Length; i++) b.U32(at + 4 + 4 * i, sectors[i]);
    }

    const uint AngleFirst = 0x50000000, AngleLast = 0xd0000000;   // block mode 1 / 3, block type 1 (angle)

    // Title 1: parts (PGC 1, program 1), (1, 2), (2, 1); PGC 1 has cells of 10 s, 20 s and 5 s, program 2 starting at
    // cell 3; PGC 2 an angle block of two 7 s cells. Title 2: PGC 3, one cell of 1:02:03 and 12 frames.
    static byte[] Vts()
    {
        var b = new Buf(9);
        b.Ascii(0, "DVDVIDEO-VTS");
        b.U16(0x20, 0x11);
        b.U32(0xc0, 40);
        b.U32(0xc4, 60);
        b.U32(0xc8, 1);
        b.U32(0xcc, 2);
        b.U32(0xd0, 4);
        b.U32(0xd4, 5);
        b.U32(0xd8, 7);
        b.U32(0xe0, 6);
        b.U32(0xe4, 8);   // no menu VOBU map (0xdc)
        // Menu domain: MPEG-2, NTSC, 4:3, 352 x 240.
        b.Bytes(0x100, 0x40, 0x0c);
        // Title domain: MPEG-2, PAL, 16:9, 720 x 576; AC-3 5.1 Dutch, LPCM 20-bit stereo English; a German subpicture.
        b.Bytes(0x200, 0x5c, 0x00);
        b.U16(0x202, 2);
        b.Bytes(0x204, 0x04, 0x05, (byte)'n', (byte)'l', 0, 0);
        b.Bytes(0x20c, 0x84, 0x41, (byte)'e', (byte)'n', 0, 0);
        b.U16(0x254, 1);
        b.Bytes(0x256, 0x01, 0, (byte)'d', (byte)'e', 0, 1);

        // VTS_PTT_SRPT (sector 1).
        var ptt = S;
        b.U16(ptt, 2);
        b.U32(ptt + 4, 31);
        b.U32(ptt + 8, 16);
        b.U32(ptt + 12, 28);
        b.U16(ptt + 16, 1); b.U16(ptt + 18, 1);
        b.U16(ptt + 20, 1); b.U16(ptt + 22, 2);
        b.U16(ptt + 24, 2); b.U16(ptt + 26, 1);
        b.U16(ptt + 28, 3); b.U16(ptt + 30, 1);

        // VTS_PGCIT (sectors 2 and 3).
        PgcTable(b, 2 * S,
            (0x81000000, at => Pgc(b, at, [1, 3],
                [new(0, Time(0, 0, 10, 0, 25), 0, 99, 1, 1), new(0, Time(0, 0, 20, 0, 25), 100, 299, 1, 2),
                    new(0x00000201, Time(0, 0, 5, 0, 25), 300, 349, 1, 3)],
                [0x7100000300000000], [0x3002000000010000], [0x2004000000000000], next: 2)),
            (0x01000000, at => Pgc(b, at, [1],
                [new(AngleFirst, Time(0, 0, 7, 0, 25), 350, 399, 2, 1), new(AngleLast, Time(0, 0, 7, 0, 25), 400, 449, 2, 2)],
                [], [], [], prev: 1)),
            (0x82000000, at => Pgc(b, at, [1], [new(0, Time(1, 2, 3, 12, 25), 450, 9999, 3, 1)], [], [], [])));

        // VTSM_PGCI_UT (sector 4): one language unit, English, with a root menu that is a still.
        var ut = 4 * S;
        b.U16(ut, 1);
        b.Ascii(ut + 8, "en");
        b.U8(ut + 11, 0x80);
        b.U32(ut + 12, 16);
        PgcTable(b, ut + 16, (0x83000000, at => Pgc(b, at, [1], [new(0, Time(0, 0, 0, 10, 25), 0, 4, 1, 1)],
            [0x3002000000010000, 0x0001000000000000], [], [], still: 255)));
        b.U32(ut + 4, 16 + 8 + 8 + 0x200 - 1);

        // VTS_TMAPTI (sector 5): one map, 1 s a unit.
        var tm = 5 * S;
        b.U16(tm, 1);
        b.U32(tm + 8, 12);
        b.U8(tm + 12, 1);
        b.U16(tm + 14, 3);
        b.U32(tm + 16, 0);
        b.U32(tm + 20, 10);
        b.U32(tm + 24, 0x80000020);

        CellTable(b, 6 * S, (1, 1, 0, 99), (1, 2, 100, 299));
        CellTable(b, 7 * S, (1, 1, 0, 4));
        VobuTable(b, 8 * S, 0, 40, 77);
        return b.B;
    }

    static byte[] Vmg()
    {
        var b = new Buf(5);
        b.Ascii(0, "DVDVIDEO-VMG");
        b.U16(0x20, 0x11);
        b.U16(0x3e, 2);
        b.Ascii(0x40, "TEST PROVIDER");
        b.U32(0x84, 0x400);
        b.U32(0xc0, 5);
        b.U32(0xc4, 1);
        b.U32(0xc8, 2);
        b.U32(0xd8, 3);
        b.U32(0xdc, 4);
        b.Bytes(0x100, 0x50, 0x00);   // MPEG-2, PAL, 4:3
        b.U16(0x102, 1);
        b.Bytes(0x104, 0x40, 0x01, 0, 0, 0, 0);   // MPEG-1 sound, stereo, no language
        Pgc(b, 0x400, [], [], [0x7100000300000000, 0x3006000700c00000], [], []);

        var tt = S;
        b.U16(tt, 3);
        b.U32(tt + 4, 8 + 36 - 1);
        b.Bytes(tt + 8, 0x3c, 2, 0, 3, 0, 0, 1, 1, 0, 0, 0, 19);
        b.Bytes(tt + 20, 0x3c, 1, 0, 1, 0, 0, 1, 2, 0, 0, 0, 19);
        b.Bytes(tt + 32, 0x3c, 1, 0, 1, 0, 0, 2, 1, 0, 0, 0x10, 0);   // its title set is missing

        var ut = 2 * S;
        b.U16(ut, 1);
        b.Ascii(ut + 8, "nl");
        b.U8(ut + 11, 0x80);
        b.U32(ut + 12, 16);
        PgcTable(b, ut + 16, (0x82000000, at => Pgc(b, at, [1], [new(0, Time(0, 0, 0, 10, 25), 0, 4, 1, 1)],
            [0x0001000000000000], [], [])));

        CellTable(b, 3 * S, (1, 1, 0, 4));
        VobuTable(b, 4 * S, 0);
        return b.B;
    }

    [Fact]
    public void VmgTablesAreRead()
    {
        var vmg = Ifo.ReadVmg(Vmg())!;
        Assert.Equal(0x11, vmg.Version);
        Assert.Equal(2, vmg.TitleSets);
        Assert.Equal("TEST PROVIDER", vmg.Provider);
        Assert.Equal(5u, vmg.MenuVobSector);
        Assert.Equal([0x7100000300000000UL, 0x3006000700c00000UL], vmg.FirstPlay!.Commands.Pre);
        Assert.Empty(vmg.FirstPlay.Cells);

        Assert.Equal(3, vmg.Titles.Count);
        Assert.Equal(new TitleEntry(0x3c, 2, 3, 0, 1, 1, 19), vmg.Titles[0]);
        Assert.Equal(2, vmg.Titles[1].VtsTitle);
        Assert.Equal(0x1000u, vmg.Titles[2].VtsSector);

        var menu = Assert.Single(vmg.Menus);
        Assert.Equal("nl", menu.Language);
        Assert.Equal(0x80, menu.Exists);
        var title = Assert.Single(menu.Pgcs);
        Assert.True(title.Entry);
        Assert.Equal(2, title.MenuType);

        Assert.False(vmg.MenuAttributes.Video.Wide);
        Assert.Equal(VideoStandard.Pal, vmg.MenuAttributes.Video.Standard);
        var audio = Assert.Single(vmg.MenuAttributes.Audio);
        Assert.Equal(AudioCoding.Mpeg1, audio.Coding);
        Assert.Null(audio.Language);
        Assert.Equal(new CellAddress(1, 1, 0, 4), Assert.Single(vmg.MenuCells));
        Assert.Equal([0u], vmg.MenuVobus);
    }

    [Fact]
    public void VtsAttributesAreRead()
    {
        var vts = Ifo.ReadVts(Vts())!;
        Assert.Equal(40u, vts.MenuVobSector);
        Assert.Equal(60u, vts.TitleVobSector);

        var menu = vts.MenuAttributes.Video;
        Assert.Equal((2, VideoStandard.Ntsc, "4:3", 352, 240), (menu.Coding, menu.Standard, menu.Aspect, menu.Width, menu.Height));
        var video = vts.TitleAttributes.Video;
        Assert.Equal((2, VideoStandard.Pal, "16:9", 720, 576), (video.Coding, video.Standard, video.Aspect, video.Width, video.Height));

        Assert.Equal(2, vts.TitleAttributes.Audio.Count);
        var ac3 = vts.TitleAttributes.Audio[0];
        Assert.Equal((AudioCoding.Ac3, 6, 48000, "nl"), (ac3.Coding, ac3.Channels, ac3.SampleRate, ac3.Language));
        var lpcm = vts.TitleAttributes.Audio[1];
        Assert.Equal((AudioCoding.Lpcm, 2, "en", 1), (lpcm.Coding, lpcm.Channels, lpcm.Language, lpcm.Quantization));
        var sub = Assert.Single(vts.TitleAttributes.Subpictures);
        Assert.Equal(("de", 1), (sub.Language, sub.CodeExtension));
    }

    [Fact]
    public void VtsChainsAreRead()
    {
        var vts = Ifo.ReadVts(Vts())!;
        Assert.Equal(2, vts.Parts.Count);
        Assert.Equal([new Part(1, 1), new Part(1, 2), new Part(2, 1)], vts.Parts[0]);
        Assert.Equal([new Part(3, 1)], vts.Parts[1]);

        Assert.Equal(3, vts.Pgcs.Count);
        Assert.True(vts.Pgcs[0].Entry);
        Assert.Equal(1, vts.Pgcs[0].Title);
        Assert.False(vts.Pgcs[1].Entry);
        Assert.Equal(2, vts.Pgcs[2].Title);

        var pgc = vts.Pgcs[0].Pgc;
        Assert.Equal((2, 3), (pgc.Programs, pgc.CellCount));
        Assert.Equal(new DvdTime(0, 0, 10, 0, 25), pgc.Time);
        Assert.Equal(3u, pgc.ProhibitedOps);
        Assert.Equal(0x8000, pgc.AudioControl[0]);
        Assert.Equal(0x80000000u, pgc.SubpictureControl[0]);
        Assert.Equal((2, 0, 0), (pgc.Next, pgc.Previous, pgc.GoUp));
        Assert.Equal(0x10808fu, pgc.Palette[15]);
        Assert.Equal([0x7100000300000000UL], pgc.Commands.Pre);
        Assert.Equal([0x3002000000010000UL], pgc.Commands.Post);
        Assert.Equal([0x2004000000000000UL], pgc.Commands.Cell);
        Assert.Equal([1, 3], pgc.ProgramMap);

        var cell = pgc.Cells[2];
        Assert.Equal((300u, 0u, 346u, 349u), (cell.FirstSector, cell.FirstIlvuEnd, cell.LastVobuStart, cell.LastSector));
        Assert.Equal((1, 3), (cell.VobId, cell.CellId));
        Assert.Equal((2, 1), (cell.StillTime, cell.Command));
        Assert.Equal((1, 1), (vts.Pgcs[1].Pgc.Cells[0].BlockMode, vts.Pgcs[1].Pgc.Cells[0].BlockType));
        Assert.Equal(3, vts.Pgcs[1].Pgc.Cells[1].BlockMode);
    }

    [Fact]
    public void VtsMenusMapsAndAddressesAreRead()
    {
        var vts = Ifo.ReadVts(Vts())!;
        var unit = Assert.Single(vts.Menus);
        Assert.Equal(("en", 0x80), (unit.Language, unit.Exists));
        var root = Assert.Single(unit.Pgcs);
        Assert.Equal((true, 3, 255), (root.Entry, root.MenuType, root.Pgc.StillTime));
        Assert.Equal([0x3002000000010000UL, 0x0001000000000000UL], root.Pgc.Commands.Pre);

        var map = Assert.Single(vts.TimeMaps);
        Assert.Equal(1, map.Unit);
        Assert.Equal([0u, 10u, 0x80000020u], map.Entries);

        Assert.Equal([new CellAddress(1, 1, 0, 99), new CellAddress(1, 2, 100, 299)], vts.Cells);
        Assert.Equal([new CellAddress(1, 1, 0, 4)], vts.MenuCells);
        Assert.Equal([0u, 40u, 77u], vts.Vobus);
        Assert.Empty(vts.MenuVobus);
    }

    [Fact]
    public void TitlesHaveTimesChaptersAndAMainTitle()
    {
        var vmg = Ifo.ReadVmg(Vmg())!;
        var vts = Ifo.ReadVts(Vts());
        var titles = Ifo.Titles(vmg, n => n == 1 ? vts : null);
        Assert.Equal(2, titles.Count);   // the third title's set is missing

        var first = titles[0];
        Assert.Equal((1, 1, 1, 2), (first.Number, first.Vts, first.VtsTitle, first.Angles));
        Assert.Equal(TimeSpan.FromSeconds(42), first.Duration);   // 10 + 20 + 5, then the angle block once (7)
        Assert.Equal([TimeSpan.Zero, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(35)], first.Chapters);

        var second = titles[1];
        Assert.Equal(TimeSpan.FromSeconds(3723) + TimeSpan.FromSeconds(12 / 25.0), second.Duration);
        Assert.Equal([TimeSpan.Zero], second.Chapters);
        Assert.Same(second, Ifo.MainTitle(titles));
        Assert.Null(Ifo.MainTitle([]));
    }

    [Fact]
    public void TimesKeepTheirFrameRate()
    {
        Assert.Equal(new DvdTime(1, 2, 3, 12, 25), DvdTime.Of(Time(1, 2, 3, 12, 25)));
        Assert.Equal(30, DvdTime.Of(Time(0, 0, 1, 15, 30)).Rate);
        Assert.InRange(DvdTime.Of(Time(0, 0, 1, 15, 30)).Span.TotalSeconds, 1.5, 1.51);   // 15 frames at 29.97
    }

    [Fact]
    public void WrongOrCutFilesGiveNullOrEmptyTables()
    {
        Assert.Null(Ifo.ReadVmg(Vts()));
        Assert.Null(Ifo.ReadVts(Vmg()));
        Assert.Null(Ifo.ReadVts(new byte[10]));
        var cut = Vts()[..(2 * S + 700)];   // the PGC table runs past the end; the menus and the rest are gone
        var vts = Ifo.ReadVts(cut)!;
        Assert.Equal(2, vts.Parts.Count);
        Assert.Empty(vts.Pgcs);
        Assert.Empty(vts.Menus);
        Assert.Empty(vts.TimeMaps);
        Assert.Empty(vts.Cells);
    }
}
