using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json.Nodes;
using Imostra.Frame.Shell;
using Imostra.Media;
using Xunit.Abstractions;

namespace Imostra.Tests;

/// <summary>How each kind of file is turned (docs/plans/13-PLAN-rotate.md 3.11): the kind a file is, the way its row
/// allows, and each way done: the image, the orientation only, a sidecar.</summary>
public class TurnWaysTests(ITestOutputHelper output)
{
    static string Picture(int w = 64, int h = 48, string ext = ".jpg")
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imostra-ways-" + Guid.NewGuid().ToString("N"))).FullName;
        var path = Path.Combine(dir, "test" + ext);
        using var bmp = new Bitmap(w, h);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Gray);
            g.FillRectangle(Brushes.Red, 0, 0, 16, 16);
        }
        bmp.Save(path, ext switch { ".png" => ImageFormat.Png, ".bmp" => ImageFormat.Bmp, ".tif" => ImageFormat.Tiff, _ => ImageFormat.Jpeg });
        return path;
    }

    static void Gone(string path) => Directory.Delete(Path.GetDirectoryName(path)!, true);
    static Task<T> Sta<T>(Func<T> f) => StaWorker.Once("test", f);

    [Fact]
    public async Task TheKindOfAFile()
    {
        var jpeg = Picture();
        var partial = Picture(70, 48);
        var png = Picture(ext: ".png");
        try
        {
            Assert.Equal(TurnWays.JpegNoExif, await Sta(() => TurnWays.KindOf(jpeg, Turn.How.Right)));
            // 70 wide: partial blocks at the right; flipped horizontally they would move, vertically they stay.
            Assert.Equal(TurnWays.JpegPartial, await Sta(() => TurnWays.KindOf(partial, Turn.How.FlipHorizontal)));
            Assert.Equal(TurnWays.JpegNoExif, await Sta(() => TurnWays.KindOf(partial, Turn.How.FlipVertical)));
            Assert.Equal(TurnWays.Png, await Sta(() => TurnWays.KindOf(png, Turn.How.Right)));
            Assert.Equal(TurnWays.Raw, TurnWays.KindOf(@"C:\nowhere\x.MRW", Turn.How.Right));
            Assert.Equal(TurnWays.Heic, TurnWays.KindOf(@"C:\nowhere\x.heic", Turn.How.Right));
            Assert.Null(TurnWays.KindOf(@"C:\nowhere\x.gif", Turn.How.Right));
        }
        finally { Gone(jpeg); Gone(partial); Gone(png); }
    }

    [Fact]
    public void TheWaySetOnlyWhatItsRowOffers()
    {
        Assert.Equal(TurnWays.Way.Image, TurnWays.SetFor(TurnWays.JpegExif, new JsonObject()));
        Assert.Equal(TurnWays.Way.Sidecar, TurnWays.SetFor(TurnWays.Raw, new JsonObject()));
        Assert.Equal(TurnWays.Way.Orientation, TurnWays.SetFor(TurnWays.JpegExif, new JsonObject { ["turnJpegExif"] = "orientation" }));
        // Not offered by its row (a RAW's image; a partial JPEG's image until the library): asked.
        Assert.Equal(TurnWays.Way.Ask, TurnWays.SetFor(TurnWays.Raw, new JsonObject { ["turnRaw"] = "image" }));
        Assert.Equal(TurnWays.Way.Ask, TurnWays.SetFor(TurnWays.JpegPartial, new JsonObject { ["turnJpegPartial"] = "image" }));
        Assert.DoesNotContain(TurnWays.Way.Image, TurnWays.JpegPartial.Ways);
        Assert.DoesNotContain(TurnWays.Way.Orientation, TurnWays.Bmp.Ways);
    }

    [Fact]
    public async Task InASidecarTheFileUntouchedImostrasPictureTurned()
    {
        var path = Picture();
        try
        {
            var before = File.ReadAllBytes(path);
            Assert.Null(await Sta(() => Turn.Do(path, Turn.How.Right, keepDates: true, TurnWays.Way.Sidecar)));
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Equal(6, RawOrientation.FromSidecar(path));
            Assert.True(await Sta(() => RawOrientation.TurnedBySidecar(path)));
            using var bmp = await Sta(() => RawOrientation.Make(path, 256));
            Assert.NotNull(bmp);
            Assert.True(bmp!.Height > bmp.Width, $"{bmp.Width} x {bmp.Height}");
            // Turned again from the sidecar's orientation; then its image: the pixels turned, the sidecar normal.
            Assert.Null(await Sta(() => Turn.Do(path, Turn.How.Right, keepDates: true, TurnWays.Way.Sidecar)));
            Assert.Equal(3, RawOrientation.FromSidecar(path));
            Assert.Null(await Sta(() => Turn.Do(path, Turn.How.Half, keepDates: true, TurnWays.Way.Image)));
            Assert.Equal(1, RawOrientation.FromSidecar(path));
        }
        finally { Gone(path); }
    }

    // The orientation only: the tag the turn's, the pixels as they were, no sidecar. Windows writes it into a JPEG
    // without EXIF (GDI+'s), a PNG and a TIFF (checked 2026-11-30); were it refused, the file must be as it was.
    [Theory]
    [InlineData(".jpg")]
    [InlineData(".png")]
    [InlineData(".tif")]
    public async Task TheOrientationOnlyDoneOrRefusedUntouched(string ext)
    {
        var path = Picture(ext: ext);
        try
        {
            var before = File.ReadAllBytes(path);
            var error = await Sta(() => Turn.Do(path, Turn.How.Right, keepDates: true, TurnWays.Way.Orientation));
            output.WriteLine($"{ext}: {error ?? "done"}");
            if (error is not null) Assert.Equal(before, File.ReadAllBytes(path));
            Assert.True(error is null, error);
            Assert.Equal(6, await Sta(() => RawOrientation.OwnOrientation(path)));
            using var stored = new Bitmap(new MemoryStream(File.ReadAllBytes(path)));
            Assert.Equal((64, 48), (stored.Width, stored.Height));   // the pixels not turned
            Assert.False(File.Exists(RawOrientation.SidecarOf(path)));
        }
        finally { Gone(path); }
    }
}
