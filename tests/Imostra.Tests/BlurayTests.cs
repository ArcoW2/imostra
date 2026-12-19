using Imostra.Media.Bluray;
using Xunit;

namespace Imostra.Tests;

// docs/plans/executed/27-PLAN-iso-and-dvd.md 3.11, 3.12: a Blu-ray's index, movie objects and playlists read, its HDMV program
// run, an IG object decoded. The bytes are those of the Loosduinen disc on the share (one film, no menu) and a menu
// playlist of the Pa Witter disc.
public class BlurayTests
{
    static byte[] Hex(string s) => Convert.FromHexString(s);

    const string Index = "494E4458303230300000004E00000000000000000000000000000000000000000000000000000000000000220000506F776572656420627920536F6E696320536F6C7574696F6E7300000000000000000032400000000000000100000000400000004000FFFF000000000002400000000000000000000000400000000000000100000000";
    const string Objects = "4D4F424A303230300000000000000000000000000000000000000000000000000000000000000000000000FE00000000000280000010484002000000000A0000003E208100000000000400000000514000018009C00A80008000208100000000000600000000504000010000000A00000001514000018009800A80008000504000010000000900000000504000010000000A0000000048400200000000010000000142820000000000000000000248400200000000010000000022800000000000000000000050000001000000040000000350400001000000030000000048400300000000040000000021010000000000040000000080000004504000010000000300000000504000010000000100000001504000010000000200000000218100000000000100000000";
    const string FilmList = "4D504C53303230300000003A000000960000000000000000000000000000000000000000000000000000000E000100000000000000000000400000000058000000010000005030303030304D325453000100019BFCC006D06FC8000000000000000000000000002E00000101000000000000000000000901101100000000000005024300000009011100000000000000058131656E670000001E000200010000019BFCC0FFFF000000000001000006D068C0FFFF00000000";
    const string MenuList = "4D504C53303230300000003A000000960000000000000000000000000000000000000000000000000000000E000100002000000000000000400000000058000000010000005030303030314D325453000100019BFCC0019C03C8208000000000000000020000002E000001000001000000000000000009011011000000000000050223000000090114000000000000000591656E670000000010000100010000019BFCC0FFFF00000000";

    [Fact]
    public void TheIndexObjectsAndPlaylistsAreRead()
    {
        var (first, top, titles) = Bd.Index(Hex(Index));
        Assert.Equal(new Bd.Entry(false, 1), first);
        Assert.Equal(new Bd.Entry(false, 0xffff), top);
        Assert.Equal([new Bd.Entry(false, 0), new Bd.Entry(false, 1)], titles);

        var objects = Bd.Objects(Hex(Objects));
        Assert.Equal(2, objects.Count);
        var c = objects[0].Commands[0];   // if GPR10 == 62
        Assert.Equal((1, 0, false, true, 2), (c.Group, c.SubGroup, c.ImmDst, c.ImmSrc, c.Compare));
        Assert.Equal((10u, 62u), (c.Dst, c.Src));

        var film = Bd.Mpls(Hex(FilmList))!;
        Assert.Equal("00000", film.Items.Single().Clip);
        Assert.Equal(0, film.Items[0].StillMode);
        Assert.Equal(2, film.Marks.Count);
        Assert.Equal(1940.5, film.Seconds, 1);

        var menu = Bd.Mpls(Hex(MenuList))!;
        Assert.Equal(("00001", 2), (menu.Items[0].Clip, menu.Items[0].StillMode));
    }

    [Fact]
    public void TheProgramPlaysTheFilmAndEndsAfterIt()
    {
        var (first, top, titles) = Bd.Index(Hex(Index));
        var info = new Bd.Info(first, top, titles, Bd.Objects(Hex(Objects)),
            new Dictionary<int, Bd.Playlist> { [0] = Bd.Mpls(Hex(FilmList))! });
        var vm = new Hdmv(@"C:\none\disc", info);
        var seg = vm.Start()!;
        Assert.EndsWith(@"BDMV\STREAM\00000.m2ts", seg.Path);
        Assert.False(seg.Menu);
        Assert.Equal(2, seg.Chapters.Count);
        Assert.Contains("JumpTitle 1 -1 -1", vm.Trace);
        Assert.Null(vm.Ended());
        Assert.True(vm.Stopped);
    }

    [Fact]
    public void ARunLengthObjectIsDecoded()
    {
        // 4 x 2: line 1 colour 5, then 3 of colour 7 (00 83 07), end of line; line 2 two of colour 0 (00 02), colour 9
        // twice, end of line.
        var data = Hex("000400020500830700000002090900 00".Replace(" ", ""));
        var pic = Ig.Decode(data)!;
        Assert.Equal((4, 2), (pic.Width, pic.Height));
        Assert.Equal(new byte[] { 5, 7, 7, 7, 0, 0, 9, 9 }, pic.Indexes);
    }
}
