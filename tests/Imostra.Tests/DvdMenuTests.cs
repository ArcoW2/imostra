using Imostra.Media.Dvd;
using Xunit;

namespace Imostra.Tests;

/// <summary>A DVD's menu (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7): the buttons of a PCI, a subpicture decoded, the
/// virtual machine's commands.</summary>
public class DvdMenuTests
{
    [Fact]
    public void APcisButtonsComeWithTheirPlaceNeighboursAndCommand()
    {
        var pci = new byte[0x3d4];
        pci[0x61] = 1;                  // all new highlight information
        pci[0x71] = 2;                  // two buttons
        pci[0x74] = 2;                  // the second selected when shown
        void Button(int i, int x0, int y0, int x1, int y1, int up, int down, ulong command)
        {
            var b = 0x8e + 18 * i;
            pci[b] = (byte)(1 << 6 | x0 >> 4); pci[b + 1] = (byte)((x0 & 15) << 4 | x1 >> 8); pci[b + 2] = (byte)x1;
            pci[b + 3] = (byte)(y0 >> 4); pci[b + 4] = (byte)((y0 & 15) << 4 | y1 >> 8); pci[b + 5] = (byte)y1;
            pci[b + 6] = (byte)up; pci[b + 7] = (byte)down; pci[b + 8] = (byte)up; pci[b + 9] = (byte)down;
            for (var k = 0; k < 8; k++) pci[b + 10 + k] = (byte)(command >> (56 - 8 * k));
        }
        Button(0, 431, 136, 513, 225, 2, 2, 0x3006000C00C00000);
        Button(1, 542, 410, 624, 499, 1, 1, 0x3005000100010000);

        var hl = Nav.Pci(pci)!;

        Assert.Equal(2, hl.Buttons.Count);
        Assert.Equal(2, hl.ForceSelect);
        var first = hl.Buttons[0];
        Assert.Equal((1, 431, 136, 513, 225, 1, 2, 2), (first.N, first.X0, first.Y0, first.X1, first.Y1, first.Colour, first.Up, first.Down));
        Assert.Equal(0x3005000100010000UL, hl.Buttons[1].Command);
        pci[0x61] = 0;
        Assert.Null(Nav.Pci(pci));
    }

    [Fact]
    public void ASubpictureIsDecodedFromItsRuns()
    {
        // A 4 x 2 picture: the top line 2 x code 1, 2 x code 2 (4-bit runs: nnCC); the bottom line code 3 to its end
        // (a 16-bit run of 0).
        var spu = new List<byte> { 0, 0, 0, 0 };
        var top = spu.Count;
        spu.Add(0x9a);
        var bottom = spu.Count;
        spu.AddRange([0x00, 0x03]);     // 16 bits: run 0 (to the line's end), code 3
        var dcsq = spu.Count;
        spu.AddRange([0, 0, (byte)(dcsq >> 8), (byte)dcsq]);
        spu.AddRange([0x03, 0x32, 0x10]);                           // colours
        spu.AddRange([0x04, 0xff, 0xf0]);                           // contrasts: code 0 clear
        spu.AddRange([0x05, 0x00, 0xa0, 0x0d, 0x01, 0x40, 0x15]);   // x 10 to 13, y 20 to 21
        spu.AddRange([0x06, (byte)(top >> 8), (byte)top, (byte)(bottom >> 8), (byte)bottom]);
        spu.Add(0x01);
        spu.Add(0xff);
        var bytes = spu.ToArray();
        bytes[0] = (byte)(bytes.Length >> 8); bytes[1] = (byte)bytes.Length; bytes[2] = (byte)(dcsq >> 8); bytes[3] = (byte)dcsq;

        var sp = Nav.Decode(bytes)!;

        Assert.Equal((10, 20, 4, 2), (sp.X, sp.Y, sp.Width, sp.Height));
        Assert.Equal(new byte[] { 1, 1, 2, 2, 3, 3, 3, 3 }, sp.Codes);
        Assert.Equal(new[] { 0, 1, 2, 3 }, sp.Colours);
        Assert.Equal(0, sp.Contrasts[0]);
    }

    // A chain: its commands before it, its cells (sectors, still), no programs but one per cell.
    static Pgc Chain(IReadOnlyList<ulong> pre, params (uint First, uint Last, int Still, int Command)[] cells) => new(
        cells.Length, cells.Length, default, 0, [], [], 0, 0, 0, 0, 0, new uint[16], new Commands(pre, [], []),
        Enumerable.Range(1, cells.Length).ToList(),
        cells.Select((c, i) => new Cell(c.Still << 8 | c.Command, default, c.First, 0, 0, c.Last, 1, i + 1)).ToList());

    static Disc.Info Info(Pgc firstPlay, params Pgc[] vmgMenus)
    {
        var video = new Attributes(VideoAttributes.Of(new byte[] { 0x10, 0 }), [], []);
        var vmg = new Vmgi(1, 0, "", 0, firstPlay, [], [new MenuLanguage("en", 0x80, vmgMenus.Select((p, i) => new PgcEntry(i == 0 ? 0x82000000u : 0u, p)).ToList())],
            video, [], []);
        return new Disc.Info(vmg, new Dictionary<int, Vtsi?>(), []);
    }

    [Fact]
    public void TheProgramSetsComparesGoesToALineAndJumpsToAMenu()
    {
        var firstPlay = Chain([
            0x7100000000050000,   // mov GPRM0, 5
            0x7300000000030000,   // add GPRM0, 3
            0x00A1000000080005,   // if GPRM0 == 8 goto 5
            0x3001000000000000,   // exit (passed over)
            0x3006000200C00000,   // JumpSS VMGM pgc 2
        ]);
        var menu1 = Chain([], (0, 9, 0, 0));
        var menu2 = Chain([0x5600000008000000 /* SetHL_BTNN 2 */], (10, 19, 255, 0));
        var vm = new Vm(@"D:\none.iso", Info(firstPlay, menu1, menu2));

        var seg = vm.Start()!;

        Assert.Equal(Vm.Domain.VmgMenu, vm.Now);
        Assert.Equal(255, seg.Still);
        Assert.True(seg.Menu);
        Assert.EndsWith(@"VIDEO_TS\SEG_00M_10_19.VOB", seg.Path);
        Assert.Equal(2, vm.SelectedButton);
    }

    [Fact]
    public void SetStnChoosesTheSound()
    {
        var firstPlay = Chain([
            0x5100008100000000,   // SetSTN sound 1 (the Turkije disc's button)
            0x3006000100C00000,   // JumpSS VMGM pgc 1
        ]);
        var vm = new Vm(@"D:\none.iso", Info(firstPlay, Chain([], (0, 9, 255, 0))));

        vm.Start();

        Assert.Equal(1, vm.Sound);
    }

    [Fact]
    public void APacksSoundIsKeptAsTheFirstAndTheOthersMadePadding()
    {
        var pack = new byte[2048];
        byte[] header = [0, 0, 1, 0xBA, 0x44, 0, 4, 0, 4, 1, 1, 0x89, 0xC3, 0xF8];   // stuffing 0
        header.CopyTo(pack, 0);
        int Pes(int at, byte id, byte sub)
        {
            byte[] pes = [0, 0, 1, id, 0, 20, 0x81, 0x80, 5, 0x21, 0, 1, 0, 1, sub, 1, 0, 1];
            pes.CopyTo(pack, at);
            return at + 6 + 20;
        }
        var second = Pes(14, 0xBD, 0x80);
        var third = Pes(second, 0xBD, 0x81);
        Pes(third, 0xC1, 0);

        SoundPick.Pick(pack, 1);

        Assert.Equal(0xBE, pack[14 + 3]);                         // sound 0: padding
        Assert.Equal((0xBD, 0x80), (pack[second + 3], pack[second + 14]));   // sound 1: now the first AC-3
        Assert.Equal(0xC0, pack[third + 3]);                      // MPEG sound 1: the first MPEG sound
    }

    [Fact]
    public void AfterTheLastCellTheChainsNextIsPlayedAndTheProgramStopsWithoutOne()
    {
        var menu = Chain([0x2004000000000002 /* LinkPGCN 2 */]);
        var vm = new Vm(@"D:\none.iso", Info(Chain([0x3006000100C00000 /* JumpSS VMGM pgc 1 */]), menu, Chain([], (0, 4, 0, 0), (5, 9, 0, 0))));

        var seg = vm.Start()!;
        Assert.EndsWith("SEG_00M_0_9.VOB", seg.Path);   // two cells one after the other: one run

        Assert.Null(vm.Ended());
        Assert.Equal(Vm.Domain.Stopped, vm.Now);
    }

    [Fact]
    public void AVideoTsFolderIsItsDvdAndOneWithoutIfosPlaysItsTitleSetsInOrder()
    {
        var dvd = Directory.CreateTempSubdirectory("imostra-loose").FullName;
        try
        {
            var ts = Directory.CreateDirectory(Path.Combine(dvd, "VIDEO_TS")).FullName;
            Assert.Equal(dvd, Disc.Root(ts));
            Assert.Equal(dvd, Disc.Root(ts + @"\"));
            Assert.Equal(@"D:\x\a.iso", Disc.Root(@"D:\x\a.iso\VIDEO_TS"));
            Assert.Equal(dvd, Disc.Root(dvd));
            Assert.False(Disc.Is(dvd));

            foreach (var name in new[] { "VIDEO_TS.VOB", "VTS_01_0.VOB", "VTS_01_1.VOB", "VTS_01_2.VOB", "VTS_02_1.VOB", "VTS_04_1.VOB" })
                File.WriteAllBytes(Path.Combine(ts, name), new byte[4096]);
            Assert.True(Disc.Is(dvd));
            Assert.True(Disc.Is(ts));
            Assert.Null(Disc.Read(dvd));

            var runs = Disc.Loose(dvd);   // sets 01 and 02; 04 past the missing 03
            Assert.Equal(2, runs.Count);
            Assert.EndsWith(@"VIDEO_TS\SEG_01T_0_4294967295.VOB", runs[0]);
            Assert.EndsWith(@"VIDEO_TS\SEG_02T_0_4294967295.VOB", runs[1]);
            using var s = Disc.OpenVirtual(runs[0])!;
            Assert.Equal(8192, s.Length);   // VTS_01_1 and VTS_01_2 joined, the menu's VTS_01_0 not
        }
        finally { Directory.Delete(dvd, true); }
    }
}
