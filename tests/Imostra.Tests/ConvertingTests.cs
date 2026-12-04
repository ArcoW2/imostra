using System.Text.Json.Nodes;
using ImageMagick;
using Imostra.Frame.Shell;
using Imostra.Media;
using static Imostra.Media.Converting;
using Size = Imostra.Media.Converting.Size;

namespace Imostra.Tests;

/// <summary>Convert's work on one picture (docs/plans/19-PLAN-convert.md 3.3 to 3.7): cut then size, the quality, the
/// information, writing. On pictures made in a temporary folder; the RAW cases on the MRW of the test folder
/// (D:\prive\_TestImg), without it nothing to check there.</summary>
public class ConvertingTests : IDisposable
{
    const string Raw = @"D:\prive\_TestImg\withRaw\PICT3808.MRW";
    readonly string dir = Directory.CreateTempSubdirectory("imostra-convert-").FullName;

    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    static Task<T> Sta<T>(Func<T> f) => StaWorker.Once("test", f);

    // A picture of w x h, noisy enough that compression shows, written as `format` with the quality and EXIF given.
    string Picture(string name, int w, int h, MagickFormat format, uint quality = 92, ushort orientation = 1, bool gps = false)
    {
        var path = Path.Combine(dir, name);
        using var image = new MagickImage("plasma:fractal", (uint)w, (uint)h);
        image.Depth = 8;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, orientation);
        if (gps)
        {
            exif.SetValue(ExifTag.GPSLatitude, [new Rational(52, 1), new Rational(22, 1), new Rational(0, 1)]);
            exif.SetValue(ExifTag.GPSLatitudeRef, "N");
            exif.SetValue(ExifTag.GPSLongitude, [new Rational(4, 1), new Rational(54, 1), new Rational(0, 1)]);
            exif.SetValue(ExifTag.GPSLongitudeRef, "E");
        }
        image.SetProfile(exif);
        image.Orientation = (ImageMagick.Orientation)orientation;
        image.Quality = quality;
        image.Write(path, format);
        return path;
    }

    static How With(Action<JsonObject>? set = null)
    {
        var o = new JsonObject();
        set?.Invoke(o);
        return How.From(o);
    }

    // ---------- Cut and size ----------

    [Fact]
    public void ACutOffTheEdgesInPixelsOrPercent()
    {
        Assert.Equal((10, 20, 380, 260), CutRect(400, 300, new Cut(false, false, 20, 10, 20, 10, 0, 0)));
        Assert.Equal((40, 30, 320, 240), CutRect(400, 300, new Cut(false, true, 10, 10, 10, 10, 0, 0)));
        Assert.Null(CutRect(400, 300, new Cut(false, true, 50, 0, 50, 0, 0, 0)));   // leaves nothing
    }

    [Fact]
    public void AShapeFollowsThePicturesOrientation()
    {
        Assert.Equal((0, 375, 4000, 2250), CutRect(4000, 3000, new Cut(true, false, 0, 0, 0, 0, 16, 9)));
        // 16:9 on a portrait picture is 9:16: it stays portrait.
        Assert.Equal((375, 0, 2250, 4000), CutRect(3000, 4000, new Cut(true, false, 0, 0, 0, 0, 16, 9)));
        Assert.Equal((500, 0, 3000, 3000), CutRect(4000, 3000, new Cut(true, false, 0, 0, 0, 0, 1, 1)));
    }

    [Fact]
    public void TheSizesWorkOutAsTheRowSays()
    {
        Assert.Equal((1920, 1440), SizeOf(4000, 3000, new Size("long", 1920, 0, 0, false, false)));
        Assert.Equal((1000, 750), SizeOf(4000, 3000, new Size("short", 750, 0, 0, false, false)));
        Assert.Equal((2000, 1500), SizeOf(4000, 3000, new Size("percent", 0, 0, 50, false, false)));
        Assert.Equal((800, 600), SizeOf(4000, 3000, new Size("width", 800, 0, 0, false, false)));
        Assert.Equal((800, 600), SizeOf(4000, 3000, new Size("height", 0, 600, 0, false, false)));
        Assert.Equal((1000, 1000), SizeOf(4000, 3000, new Size("both", 1000, 1000, 0, true, false)));
        Assert.Equal((1000, 750), SizeOf(4000, 3000, new Size("box", 1000, 1000, 0, false, false)));
        // Never larger: a picture already smaller stays its size.
        Assert.Equal((400, 300), SizeOf(400, 300, new Size("long", 1920, 0, 0, false, true)));
        Assert.Equal((1920, 1440), SizeOf(400, 300, new Size("long", 1920, 0, 0, false, false)));
        // To 16:9, long side 1920: 1920 x 1080 from a landscape picture.
        var r = CutRect(4000, 3000, new Cut(true, false, 0, 0, 0, 0, 16, 9))!.Value;
        Assert.Equal((1920, 1080), SizeOf(r.W, r.H, new Size("long", 1920, 0, 0, false, false)));
    }

    // ---------- Quality and type ----------

    [Fact]
    public void TheQualityIsTheValueCheckedTheOwnUncheckedOrLossless()
    {
        var on = With(o => o["quality"] = new JsonObject { ["on"] = true, ["value"] = 70 });
        var off = With(o => o["quality"] = new JsonObject { ["on"] = false, ["value"] = 80 });
        Assert.Equal((70, false), QualityFor("JPEG", on, 95));
        Assert.Equal((95, true), QualityFor("JPEG", off, 95));         // a JPEG keeps its own
        Assert.Equal((80, false), QualityFor("JPEG", off, null));      // no JPEG: the value shown
        Assert.Equal(((int?)null, false), QualityFor("WebP", off, null));   // lossless
        Assert.Equal(((int?)null, false), QualityFor("PNG", on, 95));       // no quality
    }

    [Fact]
    public void ARawIsSkippedWithTypeSame()
    {
        Assert.Null(TypeOf(@"C:\x\a.nef", With()));
        Assert.Equal("JPEG", TypeOf(@"C:\x\a.JPEG", With()));
        Assert.Equal("PNG", TypeOf(@"C:\x\a.nef", With(o => o["type"] = "PNG")));
        var (made, why) = Make(@"C:\x\a.nef", With());
        Assert.Null(made);
        Assert.Contains("RAW", why);
    }

    // ---------- Making pictures ----------

    [Fact]
    public void APictureIsWrittenUprightWithOrientationNormal()
    {
        var path = Picture("turned.jpg", 300, 200, MagickFormat.Jpeg, orientation: 6);
        var (made, why) = Make(path, With(o => o["type"] = "PNG"));
        Assert.True(made is not null, why);
        Assert.Equal((200, 300), (made!.Width, made.Height));
        using var back = new MagickImage(made.Data);
        Assert.Equal((200u, 300u), (back.Width, back.Height));
        Assert.True(back.Orientation is ImageMagick.Orientation.TopLeft or ImageMagick.Orientation.Undefined, back.Orientation.ToString());
    }

    [Fact]
    public void AJpegMadeSmallerKeepsItsOwnQualityAndAPngGetsTheValue()
    {
        var jpeg = Picture("q85.jpg", 400, 300, MagickFormat.Jpeg, quality: 85);
        var smaller = With(o => o["size"] = new JsonObject { ["kind"] = "long", ["w"] = 200 });
        var (made, _) = Make(jpeg, smaller);
        Assert.NotNull(made);
        Assert.True(made!.OwnQuality);
        Assert.Equal(85, made.Quality);
        Assert.Equal((200, 150), (made.Width, made.Height));

        var png = Picture("p.png", 400, 300, MagickFormat.Png);
        var (fromPng, _) = Make(png, With(o => { o["type"] = "JPEG"; o["quality"] = new JsonObject { ["on"] = false, ["value"] = 77 }; }));
        Assert.Equal(77, fromPng!.Quality);
        Assert.False(fromPng.OwnQuality);
    }

    [Fact]
    public void AJpegCutOnWholeBlocksStaysWithoutLoss()
    {
        var jpeg = Picture("blocks.jpg", 320, 240, MagickFormat.Jpeg);
        var (same, _) = Make(jpeg, With());
        Assert.True(same!.Lossless);
        Assert.Equal(File.ReadAllBytes(jpeg), same.Data);
        // Off the top and left by 16 px (whole blocks): without loss; by 5 px: encoded again.
        var (cut, _) = Make(jpeg, With(o => o["cut"] = new JsonObject { ["top"] = 16, ["left"] = 16 }));
        Assert.True(cut!.Lossless);
        Assert.Equal((304, 224), (cut.Width, cut.Height));
        var (off, _) = Make(jpeg, With(o => o["cut"] = new JsonObject { ["top"] = 5, ["left"] = 5 }));
        Assert.False(off!.Lossless);
        Assert.Equal((315, 235), (off.Width, off.Height));
        // Quality checked: always encoded at it.
        var (q, _) = Make(jpeg, With(o => o["quality"] = new JsonObject { ["on"] = true, ["value"] = 60 }));
        Assert.False(q!.Lossless);
        Assert.Equal(60, q.Quality);
    }

    [Fact]
    public void TheGpsIsLeftOutAndNoneLeavesNothingButTheColourProfile()
    {
        var path = Picture("gps.jpg", 200, 100, MagickFormat.Jpeg, gps: true);
        var (all, _) = Make(path, With(o => o["type"] = "PNG"));
        using (var a = new MagickImage(all!.Data)) Assert.NotNull(a.GetExifProfile()?.GetValue(ExifTag.GPSLatitude));
        var (noGps, _) = Make(path, With(o => { o["type"] = "PNG"; o["information"] = "noGps"; }));
        using (var n = new MagickImage(noGps!.Data))
        {
            Assert.NotNull(n.GetExifProfile());
            Assert.Null(n.GetExifProfile()!.GetValue(ExifTag.GPSLatitude));
        }
        var (none, _) = Make(path, With(o => { o["type"] = "PNG"; o["information"] = "none"; }));
        using (var x = new MagickImage(none!.Data)) Assert.Null(x.GetExifProfile());
    }

    [Fact]
    public void TheInformationInASidecarOnly()
    {
        var path = Picture("side.jpg", 200, 100, MagickFormat.Jpeg, gps: true);
        var (made, _) = Make(path, With(o => { o["type"] = "PNG"; o["where"] = "sidecar"; }));
        Assert.NotNull(made!.Sidecar);
        using var x = new MagickImage(made.Data);
        Assert.Null(x.GetExifProfile());
    }

    [Fact]
    public void LossyTypesWithoutAQualityAreLossless()
    {
        var png = Picture("l.png", 64, 48, MagickFormat.Png);
        using var source = new MagickImage(png);
        foreach (var type in new[] { "WebP", "JPEG XL" })
        {
            var (made, why) = Make(png, With(o => o["type"] = type));
            Assert.True(made is not null, $"{type}: {why}");
            using var back = new MagickImage(made!.Data);
            Assert.True(source.Compare(back, ErrorMetric.Absolute) == 0, $"{type} is not lossless");
        }
        // AVIF: as near as it gets, no channel more than one level in 255 off.
        var (avif, _) = Make(png, With(o => o["type"] = "AVIF"));
        using var a = new MagickImage(avif!.Data);
        Assert.True(source.Compare(a, ErrorMetric.PeakAbsolute) <= 1.0 / 255 + 1e-6, "AVIF is further off");
    }

    [Fact]
    public void HeicIsWrittenThroughWindowsWhereItCan()
    {
        if (!Codecs.WriteTypes.Any(t => t.Name == "HEIC")) return;
        var png = Picture("h.png", 128, 96, MagickFormat.Png);
        var (made, why) = Make(png, With(o => { o["type"] = "HEIC"; o["quality"] = new JsonObject { ["on"] = true, ["value"] = 80 }; }));
        Assert.True(made is not null, why);
        Assert.Equal("ftyp", System.Text.Encoding.ASCII.GetString(made!.Data, 4, 4));
        using var back = new MagickImage(made.Data);
        Assert.Equal((128u, 96u), (back.Width, back.Height));
    }

    [Fact]
    public void AHeicGetsItsInformationInASidecarWithTheExifsValues()
    {
        if (!Codecs.WriteTypes.Any(t => t.Name == "HEIC")) return;
        var jpg = Picture("h.jpg", 128, 96, MagickFormat.Jpeg, gps: true);
        using (var image = new MagickImage(jpg))
        {
            var exif = image.GetExifProfile()!;
            exif.SetValue(ExifTag.DateTimeOriginal, "2024:05:01 10:11:12");
            exif.SetValue(ExifTag.Model, "TestCam");
            image.SetProfile(exif);
            image.Write(jpg);
        }
        // Where: in the file. HEIC cannot hold it, so a sidecar all the same.
        var (made, why) = Make(jpg, With(o => o["type"] = "HEIC"));
        Assert.True(made is not null, why);
        Assert.NotNull(made!.Sidecar);
        var xmp = System.Text.Encoding.UTF8.GetString(made.Sidecar!);
        Assert.Contains("2024-05-01T10:11:12", xmp);
        Assert.Contains("TestCam", xmp);
        Assert.Contains("GPSLatitude", xmp);
        // Without the GPS place: none in the sidecar either. None: no sidecar.
        var (noGps, _) = Make(jpg, With(o => { o["type"] = "HEIC"; o["information"] = "noGps"; }));
        Assert.DoesNotContain("GPSLatitude", System.Text.Encoding.UTF8.GetString(noGps!.Sidecar!));
        var (none, _) = Make(jpg, With(o => { o["type"] = "HEIC"; o["information"] = "none"; }));
        Assert.Null(none!.Sidecar);
    }

    [Fact]
    public async Task ThePlaceNameAppendedInASidecarKeepsItsText()
    {
        var path = Picture("side.jpg", 200, 100, MagickFormat.Jpeg, gps: true);
        // Comments as Windows writes them: EXIF's XPComment.
        using (var image = new MagickImage(path))
        {
            var exif = image.GetExifProfile()!;
            exif.SetValue(ExifTag.XPComment, System.Text.Encoding.Unicode.GetBytes("Holiday\0"));
            image.SetProfile(exif);
            image.Write(path);
        }
        var dest = Path.Combine(dir, "side-out.jpg");
        var how = With(o => { o["where"] = "sidecar"; o["place"] = new JsonObject { ["field"] = "comment", ["mode"] = "append" }; });
        var done = await Sta(() => Write(new Job(path, dest, false), how, _ => "Leiden, NL"));
        Assert.True(done.Error is null && done.Note is null, done.Error ?? done.Note);
        var comment = Sidecar.Read(dest, anyFile: true)["System.Comment"]?.ToString();
        Assert.Equal(["Holiday", "Leiden, NL"], comment!.Split(["\r\n", "\n"], StringSplitOptions.None));
        // Subject has a field of its own in a sidecar.
        var subject = Path.Combine(dir, "side-subject.jpg");
        var how2 = With(o => { o["where"] = "sidecar"; o["place"] = new JsonObject { ["field"] = "subject", ["mode"] = "replace" }; });
        var done2 = await Sta(() => Write(new Job(path, subject, false), how2, _ => "Leiden, NL"));
        Assert.True(done2.Error is null && done2.Note is null, done2.Error ?? done2.Note);
        var side = Sidecar.Read(subject, anyFile: true);
        Assert.Equal("Leiden, NL", side["System.Subject"]?.ToString());
        // The place in fields of its own as well, in the sidecar only.
        Assert.Equal(("Leiden", "NL"), (side[Sidecar.City]?.ToString(), side[Sidecar.Country]?.ToString()));
        Assert.Equal(("Leiden", (string?)null), PlaceParts("Leiden"));
    }

    // ---------- Writing ----------

    [Fact]
    public async Task WrittenWithTheOriginalsDatesAndNeverOverAFileUnasked()
    {
        var path = Picture("dated.jpg", 200, 100, MagickFormat.Jpeg);
        var when = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
        File.SetCreationTimeUtc(path, when);
        File.SetLastWriteTimeUtc(path, when);
        var dest = Path.Combine(dir, "out", "dated.png");
        var done = await Sta(() => Write(new Job(path, dest, false), With(o => o["type"] = "PNG")));
        Assert.Null(done.Error);
        Assert.Equal(when, File.GetLastWriteTimeUtc(dest));
        Assert.Empty(Directory.GetFiles(Path.Combine(dir, "out"), "*.tmp"));
        // There already, not to be replaced: left alone.
        var again = await Sta(() => Write(new Job(path, dest, false), With(o => o["type"] = "PNG")));
        Assert.NotNull(again.Error);
        // Dates now.
        var now = await Sta(() => Write(new Job(path, Path.Combine(dir, "out", "now.png"), false), With(o => { o["type"] = "PNG"; o["datesNow"] = true; })));
        Assert.Null(now.Error);
        Assert.True(File.GetLastWriteTimeUtc(Path.Combine(dir, "out", "now.png")) > when.AddYears(10));
    }

    [Fact]
    public void ThePlaceNameIsPutInAsTheModeSays()
    {
        Assert.Equal("Leiden, NL", WithPlace("old text", "Leiden, NL", "replace"));
        Assert.Equal("Leiden, NL\r\nold text", WithPlace("old text", "Leiden, NL", "start"));
        Assert.Equal("old text\r\nLeiden, NL", WithPlace("old text", "Leiden, NL", "append"));
        Assert.Equal("Leiden, NL", WithPlace(null, "Leiden, NL", "append"));
        // Not twice.
        Assert.Equal("old text\r\nLeiden, NL", WithPlace("old text\r\nLeiden, NL", "Leiden, NL", "append"));
        Assert.Equal("Leiden, NL\r\nold text", WithPlace("Leiden, NL\r\nold text", "Leiden, NL", "start"));
    }

    [Fact]
    public async Task ThePlaceNameGoesIntoTheCommentsOfTheNewFile()
    {
        var path = Picture("place.jpg", 200, 100, MagickFormat.Jpeg, gps: true);
        Assert.NotNull(Position(path));
        var dest = Path.Combine(dir, "placed.jpg");
        var how = With(o => { o["quality"] = new JsonObject { ["on"] = true, ["value"] = 80 }; o["place"] = new JsonObject { ["field"] = "comment", ["mode"] = "append" }; });
        var done = await Sta(() => Write(new Job(path, dest, false), how, _ => "Leiden, NL"));
        Assert.True(done.Error is null && done.Note is null, done.Error ?? done.Note);
        Task<string?> Comment(string p) => Sta(() => FieldText(p, "System.Comment"));
        Assert.Equal("Leiden, NL", await Comment(dest));
        // The new file converted again, appending: on a new line after the text it has, not twice.
        var first = await Sta(() => InfoEdit.Write(dest, new JsonObject { ["System.Comment"] = "Holiday" }, keepDates: true));
        Assert.Null(first);
        var again = Path.Combine(dir, "again.jpg");
        Assert.Null((await Sta(() => Write(new Job(dest, again, false), how, _ => "Leiden, NL"))).Error);
        var appended = await Comment(again);
        Assert.NotNull(appended);
        Assert.Equal(["Holiday", "Leiden, NL"], appended!.Split(["\r\n", "\n"], StringSplitOptions.None));
        // No place name found: noted, the picture written all the same.
        var none = await Sta(() => Write(new Job(path, Path.Combine(dir, "unplaced.jpg"), false), how, _ => null));
        Assert.Null(none.Error);
        Assert.NotNull(none.Note);
    }

    [Fact]
    public async Task ARawGivesItsDevelopedPictureItsPreviewOrBoth()
    {
        if (!File.Exists(Raw)) return;
        var jpeg = With(o => o["type"] = "JPEG");
        var (developed, _) = Make(Raw, jpeg);
        var (preview, _) = Make(Raw, jpeg, preview: true);
        Assert.True(developed!.Width * developed.Height > preview!.Width * preview.Height);
        var dest = Path.Combine(dir, "raw.jpg");
        var done = await Sta(() => Write(new Job(Raw, dest, false), With(o => { o["type"] = "JPEG"; o["raw"] = "both"; })));
        Assert.Null(done.Error);
        Assert.Equal([dest, Path.Combine(dir, "raw_preview.jpg")], done.Written);
        Assert.True(File.Exists(Path.Combine(dir, "raw_preview.jpg")));
    }
}
