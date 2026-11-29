using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json.Nodes;
using Imostra.Frame.Shell;
using Imostra.Media;

namespace Imostra.Tests;

/// <summary>Turning and flipping without loss (docs/plans/13-PLAN-rotate.md 3.10): a picture's corners where the turn
/// puts them, its orientation tag normal after, its dates kept; a JPEG's partial edge blocks never moved.</summary>
public class TurnTests
{
    // Four corners in four colours, the rest grey; 64 x 48: whole blocks of 16.
    static string Picture(int w = 64, int h = 48, string ext = ".jpg")
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imostra-turn-" + Guid.NewGuid().ToString("N"))).FullName;
        var path = Path.Combine(dir, "test" + ext);
        using var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Gray);
            g.FillRectangle(Brushes.Red, 0, 0, 16, 16);              // top left
            g.FillRectangle(Brushes.Lime, w - 16, 0, 16, 16);        // top right
            g.FillRectangle(Brushes.Blue, 0, h - 16, 16, 16);        // bottom left
            g.FillRectangle(Brushes.Yellow, w - 16, h - 16, 16, 16); // bottom right
        }
        bmp.Save(path, ext == ".png" ? ImageFormat.Png : ImageFormat.Jpeg);
        return path;
    }

    // The colour near each corner: "R", "G", "B", "Y" or "?".
    static string Corners(string path)
    {
        using var bmp = new Bitmap(new MemoryStream(File.ReadAllBytes(path)));
        string Name(Color c) => c.R > 180 && c.G < 90 && c.B < 90 ? "R" : c.G > 180 && c.R < 90 && c.B < 90 ? "G"
            : c.B > 180 && c.R < 90 && c.G < 90 ? "B" : c.R > 180 && c.G > 180 && c.B < 90 ? "Y" : "?";
        int w = bmp.Width, h = bmp.Height;
        return $"{Name(bmp.GetPixel(4, 4))}{Name(bmp.GetPixel(w - 5, 4))}{Name(bmp.GetPixel(4, h - 5))}{Name(bmp.GetPixel(w - 5, h - 5))} {w}x{h}";
    }

    static Task<T> Sta<T>(Func<T> f) => StaWorker.Once("test", f);

    [Theory]
    [InlineData("Right", "BRYG 48x64")]
    [InlineData("Left", "GYRB 48x64")]
    [InlineData("Half", "YBGR 64x48")]
    [InlineData("FlipHorizontal", "GRYB 64x48")]
    [InlineData("FlipVertical", "BYRG 64x48")]
    public async Task AJpegTurnsWithoutLossItsDatesKept(string turn, string corners)
    {
        var how = Enum.Parse<Turn.How>(turn);
        var path = Picture();
        try
        {
            var modified = new DateTime(2021, 3, 4, 5, 6, 7, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, modified);
            Assert.Equal("RGBY 64x48", Corners(path));
            var error = await Sta(() => Turn.Do(path, how, keepDates: true));
            Assert.True(error is null, error);
            Assert.Equal(corners, Corners(path));
            Assert.Equal(modified, File.GetLastWriteTimeUtc(path));
            Assert.Single(Directory.GetFiles(Path.GetDirectoryName(path)!));   // nothing left beside it
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public async Task APngTurnsWithTheSamePixels()
    {
        var path = Picture(ext: ".png");
        try
        {
            Assert.Null(await Sta(() => Turn.Do(path, Turn.How.Right, keepDates: true)));
            Assert.Equal("BRYG 48x64", Corners(path));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public async Task CorrectOrientationTurnsThePixelsAsTheTagSaysAndSetsItNormal()
    {
        var path = Picture();
        try
        {
            // Tag 6: shown turned a quarter clockwise.
            Assert.Null(await Sta(() => InfoEdit.Write(path, new JsonObject { ["System.Photo.Orientation"] = 6 }, keepDates: true)));
            Assert.Null(await Sta(() => Turn.Do(path, Turn.How.Correct, keepDates: true)));
            Assert.Equal("BRYG 48x64", Corners(path));
            var read = await Sta(() => InfoEdit.Read(path));
            var tag = read["groups"]!.AsArray().SelectMany(g => g!["fields"]!.AsArray()).OfType<JsonObject>()
                .FirstOrDefault(f => f["name"]!.GetValue<string>() == "System.Photo.Orientation")?["value"]?.GetValue<double>();
            Assert.True(tag is null or 1, $"tag {tag}");
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    // Where the corners go under a turn: each corner's colour at its new place (TL, TR, BL, BR), and the new size.
    static string Expected(Turn.M m)
    {
        var at = new Dictionary<(int, int), char> { [(-1, -1)] = 'R', [(1, -1)] = 'G', [(-1, 1)] = 'B', [(1, 1)] = 'Y' };
        var moved = at.ToDictionary(kv => m.Of(kv.Key.Item1, kv.Key.Item2), kv => kv.Value);
        var size = m.A == 0 ? "48x64" : "64x48";
        return $"{moved[(-1, -1)]}{moved[(1, -1)]}{moved[(-1, 1)]}{moved[(1, 1)]} {size}";
    }

    [Theory]
    [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)]
    public async Task CorrectOrientationOfEveryTagIsRightOrRefused(int tag)
    {
        var path = Picture();
        try
        {
            Assert.Null(await Sta(() => InfoEdit.Write(path, new JsonObject { ["System.Photo.Orientation"] = tag }, keepDates: true)));
            var error = await Sta(() => Turn.Do(path, Turn.How.Correct, keepDates: true));
            if (error is null) Assert.Equal(Expected(Turn.Upright(tag)), Corners(path));
            else Assert.Equal("RGBY 64x48", Corners(path));   // refused: left as it was
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public async Task PartialEdgeBlocksAreNeverMoved()
    {
        // 70 wide: its right edge has partial blocks; 48 high: whole blocks.
        var path = Picture(70, 48);
        try
        {
            Assert.Equal((true, false), Turn.PartialEdges(path) is { } e ? (e.Right, e.Bottom) : (false, false));
            var before = File.ReadAllBytes(path);
            Assert.NotNull(await Sta(() => Turn.Do(path, Turn.How.FlipHorizontal, keepDates: true)));   // the right edge would go left
            Assert.Equal(before, File.ReadAllBytes(path));
            var error = await Sta(() => Turn.Do(path, Turn.How.FlipVertical, keepDates: true));       // the right edge stays right
            Assert.True(error is null, error);
            Assert.Equal("BYRG 70x48", Corners(path));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public void TheTurnsMatrixMath()
    {
        Assert.Equal(Turn.M.I, Turn.M.R90.Pow(4));
        Assert.Equal(1, Turn.WicOptions(Turn.M.R90));
        Assert.Equal(8, Turn.WicOptions(Turn.M.FlipH));
        for (var o = 1; o <= 8; o++) Assert.Equal(o, Turn.TagOf(Turn.Upright(o)));
        Assert.Equal(Turn.M.I, Turn.Inverse(Turn.M.R90) * Turn.M.R90);
    }
}
