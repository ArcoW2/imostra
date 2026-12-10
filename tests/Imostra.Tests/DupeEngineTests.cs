using ImageMagick;
using ImageMagick.Drawing;
using Imostra.Media;

namespace Imostra.Tests;

/// <summary>The duplicate engine (docs/plans/20-PLAN-duplicate-engine.md 3.13, unit tests without the test set): small
/// pictures made in a temporary folder, and files with made-up fingerprints for the rules that need no picture.</summary>
public class DupeEngineTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("imostra-dupes-").FullName;

    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    // ---------- Pictures made here ----------

    // A picture with detail and colour, the same every time for a seed: shapes on a gradient.
    static MagickImage Made(int seed, int w = 480, int h = 320)
    {
        var image = new MagickImage(new MagickColor("#2060a0"), (uint)w, (uint)h);
        var rnd = new Random(seed);
        var draw = new Drawables();
        for (var i = 0; i < 40; i++)
        {
            draw.FillColor(new MagickColor((byte)rnd.Next(256), (byte)rnd.Next(256), (byte)rnd.Next(256)));
            int x = rnd.Next(w), y = rnd.Next(h);
            if (i % 2 == 0) draw.Rectangle(x, y, x + rnd.Next(10, w / 3), y + rnd.Next(10, h / 3));
            else draw.Ellipse(x, y, rnd.Next(5, w / 5), rnd.Next(5, h / 5), 0, 360);
        }
        draw.Draw(image);
        image.Depth = 8;
        // Read back from a PNG: exact 8-bit values, as a file's (Magick.NET keeps 16 bits in memory, and its writers
        // round them each their own way).
        using (image) return new MagickImage(image.ToByteArray(MagickFormat.Png));
    }

    string Save(MagickImage image, string name, uint quality = 92)
    {
        var path = Path.Combine(dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        image.Quality = quality;
        image.Write(path);
        return path;
    }

    static DupeFile Load(string path) => new(path, new FileInfo(path).Length, DupePrints.Make(path), DupeInfo.Empty);

    static DupePair Compare(string a, string b) =>
        DupeCompare.Compare(Load(a), Load(b), null, (f, lie) => DupePrints.PixelHash(f.Path, lie));

    [Fact]
    public void EachOfTheEightTurnsIsSamePixelsWithItsTurn()
    {
        using var original = Made(1);
        var a = Save(original, "a.png");
        foreach (var lie in Lie.All)
        {
            using var turned = (MagickImage)original.Clone();
            if (lie.Mirrored) turned.Flop();
            if (lie.Degrees != 0) turned.Rotate(lie.Degrees);
            var b = Save(turned, $"b{lie.Index}.png");
            var pair = Compare(a, b);
            Assert.True(lie == Lie.None ? pair.Level == DupeLevel.SameBytes || pair.Level == DupeLevel.SamePixels : pair.Level == DupeLevel.SamePixels,
                $"{lie}: {pair.Level}");
            // b turned by the pair's lie matches a: b is a turned by `lie`, so the pair's lie undoes it.
            if (lie != Lie.None) Assert.Equal(lie.Inverse, pair.Lie);
            // The fingerprint's own turns agree with Magick.NET's: b's upright hash is a's hash in that turn.
            Assert.Equal(DupePrints.Make(a).PHash[lie.Index], DupePrints.Make(b).PHash[0]);
        }
    }

    [Fact]
    public void TheLevelsOfMadeCopies()
    {
        using var original = Made(2);
        var png = Save(original, "o.png");
        var copy = Path.Combine(dir, "copy.png");
        File.Copy(png, copy);
        Assert.Equal(DupeLevel.SameBytes, Compare(png, copy).Level);

        var tif = Save(original, "o.tif");   // lossless, another container
        Assert.Equal(DupeLevel.SamePixels, Compare(png, tif).Level);

        var q95 = Save(original, "q95.jpg", 95);
        var q60 = Save(original, "q60.jpg", 60);
        Assert.Equal(DupeLevel.SamePicture, Compare(q95, q60).Level);
        Assert.Equal(DupeLevel.SamePicture, Compare(png, q60).Level);

        using var small = (MagickImage)original.Clone();
        small.Resize(240, 160);
        small.Rotate(90);
        Assert.Equal(DupeLevel.SamePicture, Compare(png, Save(small, "small90.jpg")).Level);

        using var grey = (MagickImage)original.Clone();
        grey.Grayscale();
        Assert.Equal(DupeLevel.Similar, Compare(png, Save(grey, "grey.png")).Level);

        using var crop = (MagickImage)original.Clone();
        crop.Crop(new MagickGeometry(0, 0, 300, 320));
        crop.ResetPage();
        Assert.NotEqual(DupeLevel.SamePicture, Compare(png, Save(crop, "crop.png")).Level);

        using var other = Made(3);
        Assert.Equal(DupeLevel.None, Compare(png, Save(other, "other.png")).Level);

        using var deep = (MagickImage)original.Clone();
        deep.Depth = 16;
        var p16 = Path.Combine(dir, "deep.png");
        deep.Write(p16, MagickFormat.Png48);
        Assert.Equal(16, DupePrints.Make(p16).Depth);
        var level16 = Compare(png, p16).Level;
        Assert.Equal(DupeLevel.SamePicture, level16);   // a 16-bit and an 8-bit copy: Same picture at most
    }

    [Fact]
    public void BothWaysTheSameEveryTimeAndInOrder()
    {
        using var original = Made(4);
        var files = new List<string> { Save(original, "x.png"), Save(original, "x.jpg", 80), Save(original, "x2.jpg", 50) };
        using (var g = (MagickImage)original.Clone()) { g.Grayscale(); files.Add(Save(g, "xg.png")); }
        using (var t = (MagickImage)original.Clone()) { t.Rotate(270); files.Add(Save(t, "xt.png")); }
        using (var o = Made(5)) files.Add(Save(o, "y.png"));
        foreach (var a in files)
            foreach (var b in files)
            {
                var ab = Compare(a, b);
                var ba = Compare(b, a);
                Assert.Equal(ab.Level, ba.Level);
                Assert.Equal(ab.Percent, ba.Percent);
                Assert.Equal(ab.Lie, ba.Lie.Inverse);
                Assert.Equal(ab, Compare(a, b));
                // In order: the percentage follows the level.
                if (ab.Level == DupeLevel.SameBytes) Assert.Equal(100, ab.Percent);
                if (ab.Level == DupeLevel.SamePicture) Assert.True(ab.Percent >= DupeScale.PictureEdge);
                if (ab.Level == DupeLevel.Similar) Assert.True(ab.Percent < DupeScale.PictureEdge);
            }
    }

    [Fact]
    public void AFingerprintIsKeptAndReadBack()
    {
        using var original = Made(6);
        var path = Save(original, "k.jpg");
        var p = DupePrints.Make(path);
        p.Pixels = DupePrints.PixelHash(path, Lie.None);
        var back = DupePrints.Read(DupePrints.Write(p))!;
        Assert.Equal(p.PHash, back.PHash);
        Assert.Equal(p.DHash, back.DHash);
        Assert.Equal(p.Colour, back.Colour);
        Assert.Equal((p.Width, p.Height, p.Depth, p.Bytes, p.Pixels, p.Type, p.Quality), (back.Width, back.Height, back.Depth, back.Bytes, back.Pixels, back.Type, back.Quality));
        Assert.Equal("JPEG", p.Type);
        Assert.InRange(p.Quality, 90, 94);
    }

    [Fact]
    public void FixedFingerprintsOfAFixedPicture()
    {
        // A change in decoding or in the hashes fails here, not silently (3.13).
        using var image = new MagickImage("gradient:#000000-#ffffff", 64, 48);
        image.Draw(new Drawables().FillColor(MagickColors.Red).Rectangle(4, 4, 30, 20));
        var path = Save(image, "fixed.png");
        var p = DupePrints.Make(path);
        Assert.Equal(Fixed.P, p.PHash[0].ToString("x16"));
        Assert.Equal(Fixed.D, p.DHash[0].ToString("x16"));
    }

    static class Fixed
    {
        public const string P = "cceeeeeeee011101", D = "58cac948d858c143";
    }

    [Fact]
    public void APictureThatCannotBeDecodedIsSameBytesAtMost()
    {
        var a = Path.Combine(dir, "bad.jpg");
        File.WriteAllBytes(a, [1, 2, 3, 4]);
        var b = Path.Combine(dir, "bad2.jpg");
        File.WriteAllBytes(b, [1, 2, 3, 4]);
        var c = Path.Combine(dir, "bad3.jpg");
        File.WriteAllBytes(c, [1, 2, 3, 5]);
        Assert.False(DupePrints.Make(a).Decoded);
        Assert.Equal(DupeLevel.SameBytes, Compare(a, b).Level);
        Assert.Equal(DupeLevel.None, Compare(a, c).Level);
    }

    // ---------- Files with made-up fingerprints ----------

    static readonly Random noise = new(7);

    // A file whose DCT and gradient hashes are `bits` set in an otherwise empty hash (the other turns far away).
    static DupeFile F(string path, ulong bits = 0, int w = 400, int h = 300, int size = 1000, string type = "JPEG", int quality = 90,
        bool lossless = false, int depth = 8, DupeInfo? info = null, byte colour = 128, UInt128? bytes = null)
    {
        var p = new ulong[8];
        var d = new ulong[8];
        p[0] = d[0] = bits;
        for (var i = 1; i < 8; i++) p[i] = d[i] = 0xAAAAAAAAAAAAAAAAUL ^ (ulong)i;
        var print = new DupePrint(w, h, depth, bytes ?? (UInt128)(ulong)path.GetHashCode(), p, d, Enumerable.Repeat(colour, 48).ToArray(), null,
            type, lossless, quality);
        return new DupeFile(path, size, print, info ?? DupeInfo.Empty);
    }

    static ulong Bits(int from, int count) => count == 0 ? 0 : (count >= 64 ? ulong.MaxValue : ((1UL << count) - 1)) << from;

    static DupeInfo Info(DateTime? taken = null, string? make = null, double? lat = null, string? keywords = null, double? rating = null,
        string? title = null, double? fraction = null)
    {
        var map = new Dictionary<string, (string?, double?)>();
        if (taken is { } t) map[DupeInfo.Taken] = (t.ToString("s"), new DateTimeOffset(t).ToUnixTimeMilliseconds());
        if (fraction is { } f) map[SubSec.Name] = (f.ToString(System.Globalization.CultureInfo.InvariantCulture), f);
        if (make is not null) { map[DupeInfo.Make] = (make, null); map[DupeInfo.Model] = (make + " 1", null); }
        if (lat is { } la) { map[DupeInfo.Lat] = (la.ToString(System.Globalization.CultureInfo.InvariantCulture), la); map[DupeInfo.Lon] = ("4", 4); }
        if (keywords is not null) map[DupeInfo.Keywords] = (keywords, null);
        if (rating is { } r) map[DupeInfo.Rating] = (r.ToString(System.Globalization.CultureInfo.InvariantCulture), r);
        if (title is not null) map[DupeInfo.Title] = (title, null);
        return new DupeInfo(map);
    }

    static string N(string name) => Path.Combine(@"C:\pics", name);

    [Fact]
    public void NoChaining()
    {
        // A~B and B~C close, A and C not: A and C are not put together.
        var a = F(N("a.jpg"), Bits(0, 0), size: 3000);
        var b = F(N("b.jpg"), Bits(0, 6), size: 2000);
        var c = F(N("c.jpg"), Bits(0, 12), size: 1000);
        var groups = DupeGroups.Group([a, b, c], DupeScale.PictureEdge);
        Assert.Single(groups);
        Assert.Equal([a.Path, b.Path], groups[0].Files);
        Assert.Equal(a.Path, groups[0].Centre);
    }

    [Fact]
    public void APictureCloseToTwoGroupsGoesToTheCloserAndIsPossibleInTheOther()
    {
        var a = F(N("a.jpg"), Bits(0, 0), w: 800, h: 600);
        var a2 = F(N("a2.jpg"), Bits(63, 1), size: 400);
        var c = F(N("c.jpg"), Bits(0, 12), w: 800, h: 600, size: 900);
        var b = F(N("b.jpg"), Bits(0, 7), size: 500);   // 7 from a, 5 from c
        var groups = DupeGroups.Group([a, a2, b, c], DupeScale.PictureEdge);
        Assert.Equal(2, groups.Count);
        var withB = groups.Single(g => g.Files.Contains(b.Path));
        Assert.Equal(c.Path, withB.Centre);
        Assert.Contains(b.Path, groups.Single(g => g.Centre == a.Path).Possible);
    }

    [Fact]
    public void IgnoredPairsAreKeptApart()
    {
        var a = F(N("a.jpg"), size: 2000);
        var b = F(N("b.jpg"), Bits(0, 2));
        Assert.Single(DupeGroups.Group([a, b], DupeScale.PictureEdge));
        Assert.Empty(DupeGroups.Group([a, b], DupeScale.PictureEdge, ignored: new HashSet<(string, string)> { (b.Path, a.Path) }));
        // The level itself is still reported.
        Assert.Equal(DupeLevel.SamePicture, DupeCompare.Compare(a, b, null, (_, _) => null).Level);
    }

    [Fact]
    public void ADuplicateGroupAndItsRelativesAreKeptApart()
    {
        var a = F(N("a.jpg"), size: 3000);
        var a2 = F(N("a copy.jpg"), Bits(0, 2), size: 1000);
        var s = F(N("s.jpg"), Bits(0, 16), size: 2000);   // Similar to a
        var groups = DupeGroups.Group([a, a2, s], 60);
        var dup = groups.Single(g => g.Duplicates);
        Assert.Equal([a.Path, a2.Path], dup.Files);
        var rel = groups.Single(g => !g.Duplicates);
        Assert.Equal(DupeLevel.Similar, rel.Level);
        Assert.Equal([a.Path, s.Path], rel.Files);   // the duplicates take part by their best only
    }

    [Fact]
    public void TheSimilarityLevel()
    {
        UInt128 same = 42;
        var a = F(N("a.jpg"), bytes: same, size: 5);
        var a2 = F(N("a2.jpg"), bytes: same, size: 5);
        var b = F(N("b.jpg"), Bits(0, 4));
        var c = F(N("c.jpg"), Bits(0, 14));
        var d = F(N("d.jpg"), Bits(0, 24));
        DupeFile[] all = [a, a2, b, c, d];
        // 100%: Same bytes only.
        Assert.Equal([a.Path, a2.Path], DupeGroups.Group(all, 100).Single().Files);
        // Looser never drops a pair.
        var previous = new HashSet<(string, string)>();
        for (var level = 100; level >= 0; level -= 5)
        {
            var paired = new HashSet<(string, string)>();
            foreach (var g in DupeGroups.Group(all, level))
                foreach (var x in g.Files) foreach (var y in g.Files) paired.Add((x, y));
            foreach (var p in previous) Assert.Contains(p, paired);
            previous = paired;
        }
        // A pair at p% groups at p% and not above; its measures fall in the range p converts into.
        foreach (var x in all)
            foreach (var y in all)
            {
                if (x == y) continue;
                var pair = DupeCompare.Compare(x, y, null, (_, _) => null);
                if (pair.Level is DupeLevel.None or DupeLevel.SameBytes) continue;
                Assert.Contains(DupeGroups.Group([x, y], pair.Percent), g => g.Files.Count == 2);
                Assert.DoesNotContain(DupeGroups.Group([x, y], pair.Percent + 0.1), g => g.Files.Count == 2);
                var range = DupeScale.Range(pair.Percent);
                Assert.True(pair.PDistance <= range.P && pair.DDistance <= range.D, $"{pair.Percent}: {pair.PDistance} {pair.DDistance} in {range}");
            }
    }

    [Fact]
    public void ANarrowingCheckNeverAddsAPair()
    {
        var t = new DateTime(2024, 5, 1, 12, 0, 0);
        var a = F(N("beach.jpg"), info: Info(t, "Cam"), size: 3000);
        var b = F(N("beach (1).jpg"), Bits(0, 3), info: Info(t.AddSeconds(1), "Cam"));
        var c = F(N("other.jpg"), Bits(0, 3), info: Info(t.AddSeconds(30), "Cam2"));
        var e = F(N("nodate.jpg"), Bits(0, 3));
        DupeFile[] all = [a, b, c, e];
        Assert.Equal(4, DupeGroups.Group(all, 80).Single().Files.Count);
        Assert.Equal([a.Path, b.Path], DupeGroups.Group(all, 80, new DupeChecks(SimilarName: true)).Single().Files);
        Assert.Equal([a.Path, b.Path], DupeGroups.Group(all, 80, new DupeChecks(CloseSeconds: 2)).Single().Files);
        Assert.Equal([a.Path, b.Path], DupeGroups.Group(all, 80, new DupeChecks(SameCamera: true)).Single().Files);
    }

    [Fact]
    public void TheDateRuleAtItsEdges()
    {
        var real = DupeBest.DateRule.IsReal;
        Assert.False(real(new DateTime(1979, 12, 31, 23, 59, 59)));
        Assert.True(real(new DateTime(1980, 1, 1)));
        Assert.False(real(new DateTime(2000, 1, 1)));
        Assert.False(real(new DateTime(2000, 1, 7, 23, 59, 59)));
        Assert.True(real(new DateTime(2000, 1, 8)));
        Assert.False(real(null));

        var reset = F(N("r.jpg"), info: Info(new DateTime(2000, 1, 3)));
        var later = F(N("l.jpg"), info: Info(new DateTime(2019, 6, 1)));
        var later2 = F(N("l2.jpg"), info: Info(new DateTime(2021, 6, 1)));
        var none = F(N("n.jpg"));
        Assert.Equal(later, DupeBest.DateRule.Pick([reset, later2, later, none]));
        var reset2 = F(N("r2.jpg"), info: Info(new DateTime(2000, 1, 2)));
        Assert.Equal(reset2, DupeBest.DateRule.Pick([reset, reset2]));
        Assert.Null(DupeBest.DateRule.Pick([none]));
    }

    [Fact]
    public void TheInformationMerged()
    {
        var t = new DateTime(2019, 6, 1, 10, 0, 0);
        var content = F(N("big.png"), lossless: true, info: Info(t.AddYears(2), title: "mine", keywords: "a; b", rating: 50));
        var camera = F(N("IMG_1.jpg"), info: Info(t, "Cam", lat: 52, keywords: "b; c", fraction: 0.25));
        var other = F(N("x.jpg"), info: Info(t.AddDays(1), "Other", rating: 75, title: "theirs"));
        var info = DupeBest.Merge([content, camera, other], content);
        Assert.Equal(camera.Path, info[DupeInfo.Taken].From);
        Assert.Equal(camera.Path, info[SubSec.Name].From);                   // the fraction from the date's copy
        Assert.Equal(camera.Path, info[DupeInfo.Make].From);                  // the camera from the date's copy
        Assert.Equal(camera.Path, info[DupeInfo.Lat].From);                   // content has no GPS: the date's copy
        Assert.Equal("a; b; c", info[DupeInfo.Keywords].Shown);               // all, each once
        Assert.Equal(75, info[DupeInfo.Rating].Raw);                          // the highest
        Assert.Equal("mine", info[DupeInfo.Title].Shown);                     // the content's own
        Assert.False(info.ContainsKey("System.Photo.Orientation"));           // never merged

        var withGps = content with { Info = Info(t.AddYears(2), lat: 10) };
        Assert.Equal(withGps.Path, DupeBest.Merge([withGps, camera], withGps)[DupeInfo.Lat].From);
    }

    [Fact]
    public void RelativesAreNotMerged()
    {
        var names = new DupeNames([]);
        var a = F(N("a.jpg"), w: 800, h: 600, info: Info(new DateTime(2020, 1, 1)));
        var b = F(N("b.jpg"), info: Info(new DateTime(2019, 1, 1), "Cam"));
        var best = DupeBest.Of([a, b], duplicates: false, [], _ => DupeShots.Keep.Both, names, upscaled: (_, _) => false);
        Assert.Equal(a.Path, best.Info[DupeInfo.Taken].From);
        Assert.False(best.Info.ContainsKey(DupeInfo.Make));
    }

    [Fact]
    public void TheQualityScoreRuleByRule()
    {
        var names = new DupeNames([]);
        DupeFile Best(params DupeFile[] f) => DupeBest.Ranked(f, names, (_, _) => false)[0];
        var big = F(N("big.jpg"), w: 800, h: 600);
        Assert.Equal(big, Best(F(N("small.png"), lossless: true), big));                          // resolution
        var png = F(N("p.png"), lossless: true, type: "PNG");
        Assert.Equal(png, Best(F(N("j.jpg"), quality: 98, size: 5000), png));                      // lossless
        var q95 = F(N("q95.jpg"), quality: 95);
        Assert.Equal(q95, Best(F(N("q70.jpg"), quality: 70, size: 9000), q95));                    // JPEG quality
        var deep = F(N("d.png"), lossless: true, depth: 16);
        Assert.Equal(deep, Best(png, deep));                                                       // bit depth
        var dated = F(N("dated.jpg"), info: Info(new DateTime(2020, 1, 1), "Cam"));
        Assert.Equal(dated, Best(F(N("stripped.jpg"), size: 2000), dated));                        // information
        var larger = F(N("l.jpg"), size: 2000);
        Assert.Equal(larger, Best(F(N("s.jpg")), larger));                                         // file size
        UInt128 same = 9;
        var named = F(N("Holiday.jpg"), bytes: same);
        Assert.Equal(named, Best(F(N("IMG_1234.jpg"), bytes: same), named));                      // equal: the better name
        // An upscaled copy does not win on resolution.
        var up = F(N("up.jpg"), w: 1600, h: 1200, quality: 80);
        var orig = F(N("orig.jpg"), quality: 95);
        Assert.Equal(orig, DupeBest.Ranked([up, orig], names, (l, s) => l == up)[0]);
    }

    [Fact]
    public void TheNameScore()
    {
        var folder = @"C:\pics";
        string P(string n) => Path.Combine(folder, n);
        var names = new DupeNames([P("Holiday 001.jpg"), P("Holiday 012.jpg"), P("Holiday 014.jpg"), P("rot90.jpg"), P("rot180.jpg"), P("beach.jpg"), P("IMG_1234.jpg"),
            P("beach (1).jpg"), P("WhatsApp Image 2024-05-01 at 12.00.00.jpeg"), P("sunset.jpg"), P("sunset_1.jpg"), P("Trip_3.jpg")]);
        Assert.Equal((DupeNames.Kind.Series, 2), (names.Score(P("Holiday 014.jpg")).Kind, names.Score(P("Holiday 014.jpg")).Series));
        Assert.NotEqual(DupeNames.Kind.Series, names.Score(P("Holiday 001.jpg")).Kind);   // more than RunningGap from the others
        Assert.NotEqual(DupeNames.Kind.Series, names.Score(P("rot90.jpg")).Kind);
        Assert.True(names.Compare(P("Holiday 014.jpg"), P("beach.jpg")) > 0);            // a series name over a better single name
        Assert.True(names.Compare(P("beach.jpg"), P("IMG_1234.jpg")) > 0);                // given over generated
        Assert.Equal(DupeNames.Kind.Generated, names.Score(P("WhatsApp Image 2024-05-01 at 12.00.00.jpeg")).Kind);
        Assert.True(names.Compare(P("IMG_1234.jpg"), P("beach (1).jpg")) > 0);            // generated over a copy's
        Assert.Equal(DupeNames.Kind.CopyMark, names.Score(P("sunset_1.jpg")).Kind);       // _1 beside sunset
        Assert.NotEqual(DupeNames.Kind.CopyMark, names.Score(P("Trip_3.jpg")).Kind);      // _3 with no Trip beside it
        Assert.Equal("beach", DupeNames.Stem("beach (1)"));
        Assert.Equal("holiday", DupeNames.Stem("Holiday 014"));
        Assert.Equal("beach", DupeNames.Stem("beach - Copy"));
    }

    [Fact]
    public void TheBestOfABurstWithItsName()
    {
        var t = new DateTime(2024, 5, 1, 12, 0, 0);
        DupeFile Shot(string n, int quality, int i) => F(N(n), Bits(0, 14 + i), quality: quality, info: Info(t, "Cam", fraction: i / 10.0));
        DupeFile[] burst = [Shot("Run 001.jpg", 85, 0), Shot("Run 002.jpg", 95, 1), Shot("Run 003.jpg", 90, 2)];
        var names = new DupeNames(burst.Select(b => b.Path));
        var best = DupeBest.Of(burst, duplicates: false, [], _ => DupeShots.Keep.Both, names, upscaled: (_, _) => false);
        Assert.Equal([burst[1].Path], best.Content);
        Assert.Equal("Run 002.jpg", best.Name);
    }

    [Fact]
    public void TheContentAndNameApartAndByHand()
    {
        var files = new[] { F(N("Holiday 014.jpg"), size: 500), F(N("Holiday 015.jpg"), Bits(0, 30), size: 100), F(N("IMG_9.png"), lossless: true, type: "PNG") };
        var names = new DupeNames(files.Select(f => f.Path));
        var best = DupeBest.Of([files[0], files[2]], true, [], _ => DupeShots.Keep.Both, names, upscaled: (_, _) => false);
        Assert.Equal([files[2].Path], best.Content);
        Assert.Equal("Holiday 014.png", best.Name);   // the series name, the content's extension
        var mine = DupeBest.Of([files[0], files[2]], true, [], _ => DupeShots.Keep.Both, names, new DupeBest.Override(Content: files[0].Path, Typed: "Mine"), (_, _) => false);
        Assert.Equal([files[0].Path], mine.Content);
        Assert.Equal("Mine.jpg", mine.Name);
    }

    [Fact]
    public void AFoldersShots()
    {
        var t = new DateTime(2024, 5, 1, 12, 0, 0);
        var jpg = F(N(@"Trip\PICT1.jpg"), quality: 95);
        var same = F(N(@"Trip\PICT1.MRW"), Bits(0, 20), type: "RAW", lossless: true, depth: 16, size: 9000);
        Assert.Equal(DupeLevel.SameShot, DupeCompare.Compare(jpg, same, null, (_, _) => null).Level);
        var sub = same with { Path = N(@"Trip\.RAW\PICT1.MRW") };
        var subfolder = new DupeShots.Choice(DupeShots.Layout.Subfolder, DupeShots.Keep.Both, ".RAW");
        Assert.Equal(DupeLevel.SameShot, DupeCompare.Compare(jpg, sub, subfolder, (_, _) => null).Level);
        Assert.NotEqual(DupeLevel.SameShot, DupeCompare.Compare(jpg, sub, null, (_, _) => null).Level);
        var tree = same with { Path = @"E:\Raw\Trip\PICT1.MRW" };
        var parallel = new DupeShots.Choice(DupeShots.Layout.Parallel, DupeShots.Keep.Both, "", @"C:\pics", @"E:\Raw");
        Assert.Equal(DupeLevel.SameShot, DupeCompare.Compare(jpg, tree, parallel, (_, _) => null).Level);
        // Developed later, under another name: the date taken and the camera, the hashes close.
        var raw = F(N(@"Trip\PICT2.MRW"), type: "RAW", lossless: true, info: Info(t, "Cam", fraction: 0.5));
        var dev = F(N(@"Trip\edit.jpg"), Bits(0, 12), info: Info(t, "Cam", fraction: 0.5));
        Assert.Equal(DupeLevel.SameShot, DupeCompare.Compare(raw, dev, null, (_, _) => null).Level);
        Assert.NotEqual(DupeLevel.SameShot, DupeCompare.Compare(raw, dev with { Info = Info(t, "Cam", fraction: 0.6) }, null, (_, _) => null).Level);

        // A shot's files group at every level, and the content follows the folder's choice; the RAW's information merged.
        var rawInfo = same with { Info = Info(t, "Cam", lat: 52) };
        var chat = F(N(@"Trip\WhatsApp Image 1.jpeg"), Bits(0, 3), w: 200, h: 150, quality: 70);
        foreach (var level in new[] { 100.0, 90, 50 })
            Assert.Contains(DupeGroups.Group([jpg, rawInfo], level), g => g.Files.Count == 2);
        var groups = DupeGroups.Group([jpg, rawInfo, chat], DupeScale.PictureEdge);
        var group = groups.Single();
        Assert.Equal(3, group.Files.Count);
        Assert.Single(group.Shots);
        var names = new DupeNames(group.Files);
        var files = new[] { jpg, rawInfo, chat };
        var keepJpeg = DupeBest.Of(files, true, group.Shots, _ => DupeShots.Keep.Picture, names, upscaled: (_, _) => false);
        Assert.Equal([jpg.Path], keepJpeg.Content);
        Assert.Equal(rawInfo.Path, keepJpeg.Info[DupeInfo.Lat].From);
        var keepBoth = DupeBest.Of(files, true, group.Shots, _ => DupeShots.Keep.Both, names, upscaled: (_, _) => false);
        Assert.Equal(2, keepBoth.Content.Count);
        var keepRaw = DupeBest.Of(files, true, group.Shots, _ => DupeShots.Keep.Raw, names, upscaled: (_, _) => false);
        Assert.Equal([rawInfo.Path], keepRaw.Content);
    }

    [Fact]
    public void TheDefaultLayoutByLooking()
    {
        var trip = Directory.CreateDirectory(Path.Combine(dir, "Trip")).FullName;
        DupeShots.Configure(null);
        Assert.Equal(DupeShots.Layout.Mixed, DupeShots.Default(trip).Layout);
        Directory.CreateDirectory(Path.Combine(trip, "RAW"));
        var found = DupeShots.Default(trip);
        Assert.Equal((DupeShots.Layout.Subfolder, "RAW"), (found.Layout, found.Subfolder));
        DupeShots.Configure(new System.Text.Json.Nodes.JsonObject { ["rawBases"] = $@"{dir}>E:\Raw", ["rawKeep"] = "picture", ["rawSubfolders"] = ".RAW" });
        var parallel = DupeShots.Default(trip);
        Assert.Equal((DupeShots.Layout.Parallel, DupeShots.Keep.Picture), (parallel.Layout, parallel.Keep));
        Assert.Equal(@"E:\Raw\Trip", parallel.RawFolders(trip)[1]);
        DupeShots.Configure(null);
    }

    [Fact]
    public void AskingForTheBestWritesNothing()
    {
        using var original = Made(8);
        var a = Save(original, "w1.png");
        var b = Save(original, "w2.jpg", 70);
        var before = new[] { a, b }.Select(p => (new FileInfo(p).Length, File.GetLastWriteTimeUtc(p))).ToList();
        var files = new[] { Load(a), Load(b) };
        var groups = DupeGroups.Group(files, DupeScale.PictureEdge, pixels: (f, l) => DupePrints.PixelHash(f.Path, l));
        DupeBest.Of(files, true, groups.Single().Shots, _ => DupeShots.Keep.Both, new DupeNames([a, b]));
        Assert.Equal(before, new[] { a, b }.Select(p => (new FileInfo(p).Length, File.GetLastWriteTimeUtc(p))).ToList());
        Assert.Equal(2, Directory.GetFiles(dir).Length);
    }
}
