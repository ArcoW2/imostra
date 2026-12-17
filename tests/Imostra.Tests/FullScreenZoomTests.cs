using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Media;
using Jint;

namespace Imostra.Tests;

// Full screen's zoom, moving and information (docs/plans/executed/08-PLAN-fullscreen-zoom-info.md 3.8): the plain functions of
// src/web/fullscreenzoom.js, run.
public class FullScreenZoomTests
{
    static readonly string Web = Path.GetDirectoryName(AppHost.FindProjectFolder(AppContext.BaseDirectory, Path.Combine("web", "frame"))!)!;

    static Jint.Engine Engine()
    {
        var e = new Jint.Engine();
        e.Execute(File.ReadAllText(Path.Combine(Web, "fullscreenzoom.js")));
        return e;
    }

    static double Num(Jint.Engine e, string js) => e.Evaluate(js).AsNumber();
    static string Str(Jint.Engine e, string js) => e.Evaluate(js).ToString();

    [Theory]
    // The table of 3.1: a screen of 1920 x 1080, a factor of 1.5, the picture's width (16:9) and its levels in %.
    [InlineData(128, new[] { 100, 1500, 2250, 3375, 5063, 7594, 11391, 17086, 25629, 38443 })]
    [InlineData(1600, new[] { 100, 120, 180, 270, 405, 608, 911, 1367, 2050, 3075 })]
    [InlineData(1920, new[] { 100, 100, 150, 225, 338, 506, 759, 1139, 1709, 2563 })]
    [InlineData(2400, new[] { 100, 80, 120, 180, 270, 405, 608, 911, 1367, 2050 })]
    [InlineData(3840, new[] { 100, 50, 75, 113, 169, 253, 380, 570, 854, 1281 })]
    [InlineData(9600, new[] { 100, 20, 30, 45, 68, 101, 152, 228, 342, 513 })]
    public void TheLevelsAreTheTablesOf31(int width, int[] percents)
    {
        var e = Engine();
        e.Execute($"var v = modeView({width}, {width * 9 / 16}, 1920, 1080, 'fit');");
        for (var level = 0; level <= 9; level++)
            Assert.Equal(percents[level], (int)Math.Round(Num(e, $"toLevel(v, {level}, 1.5, 1920, 1080).zx * 100"), MidpointRounding.AwayFromZero));
    }

    [Fact]
    public void ZoomingStopsAt1And50000Percent()
    {
        var e = Engine();
        e.Execute("var v = modeView(128, 72, 1920, 1080, 'fit'); var w = v; for (let i = 0; i < 40; i++) w = zoomBy(w, 1.5, 960, 540, 1920, 1080);");
        Assert.Equal(500, Num(e, "w.zx"), 6);
        Assert.Equal(500, Num(e, "zoomBy(w, 1.05, 10, 10, 1920, 1080).zx"), 6);
        e.Execute("for (let i = 0; i < 200; i++) w = zoomBy(w, 1 / 1.5, 960, 540, 1920, 1080);");
        Assert.Equal(0.01, Num(e, "w.zx"), 6);
        Assert.Equal(0.01, Num(e, "zoomBy(w, 1 / 1.05, 0, 0, 1920, 1080).zx"), 6);
        // A level past 50000% stops there too (a region as well).
        Assert.Equal(500, Num(e, "toLevel(modeView(4, 2, 1920, 1080, 'fit'), 9, 1.5, 1920, 1080).zx"), 6);
        Assert.Equal(500, Num(e, "regionView(toLevel(v, 9, 1.5, 1920, 1080), { x: 0, y: 0, w: 20, h: 20 }, 1920, 1080).zx"), 6);
    }

    [Fact]
    public void TheWheelKeepsThePointUnderTheMouse()
    {
        var e = Engine();
        e.Execute("var v = modeView(3840, 2160, 1920, 1080, 'fit'); var z = zoomBy(v, 1.05 ** 10, 300, 200, 1920, 1080);");
        // The picture's point under (300, 200) before and after.
        Assert.Equal(Num(e, "(300 - v.x) / v.zx"), Num(e, "(300 - z.x) / z.zx"), 6);
        Assert.Equal(Num(e, "(200 - v.y) / v.zy"), Num(e, "(200 - z.y) / z.zy"), 6);
    }

    [Fact]
    public void ARegionFillsTheScreenItsLongerSideFitting()
    {
        var e = Engine();
        e.Execute("var v = modeView(1920, 1080, 1920, 1080, 'fit');");
        // A wide region: its width fits; its middle in the middle of the screen.
        e.Execute("var r = regionView(v, { x: 100, y: 100, w: 480, h: 100 }, 1920, 1080);");
        Assert.Equal(4, Num(e, "r.zx"), 6);
        Assert.Equal(960, Num(e, "r.x + 340 * r.zx"), 6);
        Assert.Equal(540, Num(e, "r.y + 150 * r.zy"), 6);
        // A tall one: its height fits.
        Assert.Equal(1080.0 / 270, Num(e, "regionView(v, { x: 500, y: 100, w: 50, h: 270 }, 1920, 1080).zx"), 6);
        // Too small: a click.
        Assert.Equal("null", Str(e, "String(regionView(v, { x: 5, y: 5, w: 3, h: 4 }, 1920, 1080))"));
    }

    [Fact]
    public void MovingStaysInsideThePicturesEdges()
    {
        var e = Engine();
        e.Execute("var v = toLevel(modeView(3840, 2160, 1920, 1080, 'fit'), 0, 1.5, 1920, 1080);");   // 100%: twice the screen
        Assert.False(e.Evaluate("fits(v, 1920, 1080)").AsBoolean());
        e.Execute("var h = moved(v, 'Home', 1920, 1080), n = moved(v, 'End', 1920, 1080);");
        Assert.Equal(0, Num(e, "h.x"));
        Assert.Equal(0, Num(e, "h.y"));
        Assert.Equal(-1920, Num(e, "n.x"));
        Assert.Equal(-1080, Num(e, "n.y"));
        Assert.Equal(0, Num(e, "moved(h, 'ArrowLeft', 1920, 1080).x"));                 // at the left edge already
        Assert.Equal(-192, Num(e, "moved(h, 'ArrowRight', 1920, 1080).x"), 6);          // a tenth of the screen
        Assert.Equal(-1080, Num(e, "moved(h, 'PageDown', 1920, 1080).y"), 6);           // a screen's height
        // Only too wide: Page Down goes a screen's width.
        e.Execute("var wide = modeView(4000, 1000, 1920, 1080, 'enlarge');");
        Assert.Equal(-1920, Num(e, "moved(moved(wide, 'Home', 1920, 1080), 'PageDown', 1920, 1080).x"), 6);
        // A picture that fits stays in the middle.
        e.Execute("var s = modeView(800, 600, 1920, 1080, 'shrink');");
        Assert.Equal(560, Num(e, "moveBy(s, 300, 300, 1920, 1080).x"));
    }

    [Fact]
    public void EscapeKnowsTheOpenedAndTheFittedView()
    {
        var e = Engine();
        e.Execute("var o = modeView(3840, 2160, 1920, 1080, 'enlarge'), f = toLevel(o, 1, 1.5, 1920, 1080);");
        Assert.True(e.Evaluate("sameView(o, toLevel(o, 0, 1.5, 1920, 1080))").AsBoolean());
        Assert.False(e.Evaluate("sameView(o, f)").AsBoolean());
        Assert.True(e.Evaluate("isFitted(f, 1920, 1080)").AsBoolean());
        Assert.False(e.Evaluate("isFitted(modeView(800, 600, 1920, 1080, 'stretch'), 1920, 1080)").AsBoolean());
    }

    [Fact]
    public void AKeptViewComesBackTheSameAlsoOnAnotherScreen()
    {
        var e = Engine();
        e.Execute("var v = moved(toLevel(modeView(6000, 3375, 3440, 1440, 'fit'), 0, 1.5, 3440, 1440), 'End', 3440, 1440); var k = keepView(v, 3440, 1440);");
        e.Execute("var back = keptView(k, 6000, 3375, 3440, 1440);");
        Assert.True(e.Evaluate("sameView(back, v)").AsBoolean());
        // On a screen of another size: the same zoom, the same point of the picture in the middle (kept inside its edges).
        e.Execute("var m = toLevel(modeView(6000, 3375, 1920, 1080, 'fit'), 0, 1.5, 1920, 1080); m = moveBy(m, 500, 300, 1920, 1080); var o = keptView(keepView(m, 1920, 1080), 6000, 3375, 2560, 1440);");
        Assert.Equal(1, Num(e, "o.zx"), 6);
        Assert.Equal(Num(e, "(960 - m.x) / 6000"), Num(e, "(1280 - o.x) / 6000"), 6);
        Assert.Equal(Num(e, "(540 - m.y) / 3375"), Num(e, "(720 - o.y) / 3375"), 6);
    }

    [Fact]
    public void ThePercentage()
    {
        var e = Engine();
        Assert.Equal("150%", Str(e, "percentText({ zx: 1.5, zy: 1.5 })"));
        Assert.Equal("2.5%", Str(e, "percentText({ zx: 0.025, zy: 0.025 })"));
        Assert.Equal("1%", Str(e, "percentText({ zx: 0.01, zy: 0.01 })"));
        Assert.Equal("120% x 95%", Str(e, "percentText({ zx: 1.2, zy: 0.95 })"));
        Assert.Equal("240% x 180%", Str(e, "percentText(modeView(800, 600, 1920, 1080, 'stretch'))"));
    }

    [Fact]
    public void TheFieldsInTheirOrderWithOrWithoutNameAndValue()
    {
        var e = Engine();
        e.Execute("""
            var fields = [{ id: 'gps', show: true, name: true }, { id: 'name', show: true, name: false },
              { id: 'rating', show: true, name: false }, { id: 'taken', show: false, name: true }];
            var values = { name: 'a.jpg', gps: '', rating: '', taken: 'today' };
            """);
        Assert.Equal("a.jpg", Str(e, "infoLines(fields, values, false).map(l => l.text).join('|')"));
        // Without information shown: only a field with its name says unknown.
        Assert.Equal("GPS: unknown|a.jpg", Str(e, "infoLines(fields, values, true).map(l => l.text).join('|')"));
        // Every field once; one not in the setting is not shown.
        Assert.Equal(11, Num(e, "infoOrder([{ id: 'zoom', show: true }, { id: 'zoom' }, { id: 'nope' }]).length"));
        Assert.Equal("zoom", Str(e, "infoOrder([{ id: 'zoom', show: true }])[0].id"));
    }

    [Fact]
    public void TheValuesOfAPicture()
    {
        var e = Engine();
        e.Execute("""
            var props = { 'System.Image.HorizontalSize': ['4000', 4000], 'System.Image.VerticalSize': ['3000', 3000], 'System.Size': ['2.1 MB', 2200000],
              'System.Photo.CameraManufacturer': ['Canon', null], 'System.Photo.CameraModel': ['Canon EOS R6', null],
              'System.GPS.LatitudeDecimal': ['52.1', 52.1], 'System.GPS.LongitudeDecimal': ['4.3', 4.3], 'System.GPS.LatitudeRef': ['N', null],
              'System.Rating': ['3', 50] };
            var x = infoValues({ id: 'C:\\p\\a.jpg' }, 3, 12, props, 'Delft, Nederland', { zx: 2, zy: 2 });
            """);
        Assert.Equal("a.jpg", Str(e, "x.name"));
        Assert.Equal("3 / 12", Str(e, "x.number"));
        Assert.Equal("4000 x 3000, 2.1 MB", Str(e, "x.size"));
        Assert.Equal("Canon EOS R6", Str(e, "x.camera"));
        Assert.Equal("52.10000 N, 4.30000 E", Str(e, "x.gps"));
        Assert.Equal("Delft, Nederland", Str(e, "x.place"));
        Assert.Equal(3, Num(e, "x.rating.length"));
        Assert.Equal("200%", Str(e, "x.zoom"));
        Assert.Equal("", Str(e, "x.exposure"));
    }
}

// The GPS place's coordinates and name (plan 08 3.6); nothing online.
public class PlacesTests
{
    [Fact]
    public void CoordinatesRoundedSoNearbyPicturesShareAName()
    {
        Assert.Equal("52.01,4.36", Places.Key(52.0123, 4.3567));
        Assert.Equal(Places.Key(52.0123, 4.3567), Places.Key(52.0141, 4.3612));
        Assert.Equal("-33.87,151.21", Places.Key(-33.8688, 151.2093));
    }

    [Fact]
    public void SouthAndWestAreNegative()
    {
        var props = new JsonObject
        {
            ["System.GPS.LatitudeDecimal"] = new JsonArray("33.8", 33.8), ["System.GPS.LongitudeDecimal"] = new JsonArray("70.6", 70.6),
            ["System.GPS.LatitudeRef"] = new JsonArray("S", null), ["System.GPS.LongitudeRef"] = new JsonArray("W", null),
        };
        Assert.Equal((-33.8, -70.6), Places.Position(props));
        Assert.Null(Places.Position(new JsonObject()));
    }

    [Fact]
    public void OnlineOnlyWithBothSwitches()
    {
        Assert.False(Places.Online(new JsonObject()));                                   // the defaults: the master off
        Assert.True(Places.Online(new JsonObject { ["allowOnline"] = true }));            // place names on by default
        Assert.False(Places.Online(new JsonObject { ["allowOnline"] = true, ["placesOnline"] = false }));
        Assert.False(Places.Online(new JsonObject { ["allowOnline"] = false, ["placesOnline"] = true }));
    }

    [Fact]
    public void TheNameIsTownAndCountry()
    {
        Assert.Equal("Delft, Nederland", Places.Name(JsonNode.Parse("""{ "address": { "town": "Delft", "country": "Nederland" }, "display_name": "x" }""")!.AsObject()));
        Assert.Equal("Den Haag, Nederland", Places.Name(JsonNode.Parse("""{ "address": { "city": "Den Haag", "village": "y", "country": "Nederland" } }""")!.AsObject()));
        Assert.Equal("Somewhere", Places.Name(JsonNode.Parse("""{ "display_name": "Somewhere" }""")!.AsObject()));
    }
}

// The map's plain functions (docs/plans/executed/09-PLAN-map.md 3.5, 3.7) and the tile store's sums (3.8).
public class MapTests
{
    static readonly string Web = Path.GetDirectoryName(AppHost.FindProjectFolder(AppContext.BaseDirectory, Path.Combine("web", "frame"))!)!;

    static Jint.Engine Engine()
    {
        var e = new Jint.Engine();
        e.Execute(File.ReadAllText(Path.Combine(Web, "fullscreenzoom.js")));
        return e;
    }

    [Fact]
    public void TheArrowsGoToTheNearestPictureThatWay()
    {
        var e = Engine();
        e.Execute("var p = [{ x: 100, y: 100 }, { x: 200, y: 110 }, { x: 150, y: 300 }, { x: 400, y: 100 }, { x: 100, y: 20 }];");
        Assert.Equal(1, e.Evaluate("mapNeighbour(p, 0, 'ArrowRight')").AsNumber());   // the nearest to the right
        Assert.Equal(2, e.Evaluate("mapNeighbour(p, 0, 'ArrowDown')").AsNumber());    // 50 across, 200 down: within 45 degrees
        Assert.Equal(4, e.Evaluate("mapNeighbour(p, 0, 'ArrowUp')").AsNumber());
        Assert.Equal(-1, e.Evaluate("mapNeighbour(p, 0, 'ArrowLeft')").AsNumber());   // none that way: stays
        Assert.Equal(-1, e.Evaluate("mapNeighbour([{ x: 0, y: 0 }, { x: 10, y: 30 }], 0, 'ArrowRight')").AsNumber());   // more than 45 degrees off
        Assert.Equal(0, e.Evaluate("mapNeighbour(p, 1, 'ArrowLeft')").AsNumber());
    }

    [Fact]
    public void TheCitiesShownAreThoseOfTheZoomInView()
    {
        var e = Engine();
        e.Execute("""
            var c = [['Amsterdam', 52.37, 4.89, 3.7], ['Utrecht', 52.09, 5.12, 5.1], ['Paris', 48.86, 2.35, 3], ['Arnhem', 51.98, 5.91, 7]];
            c.sort((a, b) => a[3] - b[3]);
            var nl = { south: 50.7, north: 53.6, west: 3.3, east: 7.3 };
            """);
        Assert.Equal("Amsterdam", e.Evaluate("mapCities(c, 4, nl).map(x => x[0]).join()").ToString());
        Assert.Equal("Amsterdam,Utrecht,Arnhem", e.Evaluate("mapCities(c, 7, nl).map(x => x[0]).join()").ToString());
        Assert.Equal("Paris,Amsterdam", e.Evaluate("mapCities(c, 4, { south: 40, north: 60, west: -10, east: 10 }).map(x => x[0]).join()").ToString());
        Assert.Equal(1, e.Evaluate("mapCities(c, 9, nl, 1).length").AsNumber());
    }

    [Fact]
    public void TheNetherlandsTilesAreKept()
    {
        // Amsterdam at level 12 is one of the Netherlands' kept tiles; Paris is not; nothing below level 12 + 1.
        var (ax, ay) = MapTiles.TileOf(4.89, 52.37, 12);
        Assert.True(MapTiles.Kept(12, ax, ay));
        var (px, py) = MapTiles.TileOf(2.35, 48.86, 12);
        Assert.False(MapTiles.Kept(12, px, py));
        var (bx, by) = MapTiles.TileOf(4.89, 52.37, 13);
        Assert.False(MapTiles.Kept(13, bx, by));
        Assert.Equal((0, 0), MapTiles.TileOf(4.89, 52.37, 0));
        Assert.True(MapTiles.KeptCount() > 0);
    }

    // A tile of `kb` KB in a store at `root`, last used `daysAgo` days ago.
    static string Tile(string root, int z, int x, int y, int kb, int daysAgo)
    {
        var file = Path.Combine(root, z.ToString(), x.ToString(), y + ".png");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[kb * 1024]);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-daysAgo));
        return file;
    }

    [Fact]
    public void TheTileStoreIsHeldUnderItsSizeTheOldestFirst()
    {
        // Paris at level 14: four tiles of 10 KB, used 4, 3, 2 and 1 days ago; a limit of 25 KB keeps the two newest.
        var root = Path.Combine(Path.GetTempPath(), "imostra-tiles-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (x, y) = MapTiles.TileOf(2.35, 48.86, 14);
            var files = Enumerable.Range(0, 4).Select(k => Tile(root, 14, x + k, y, 10, 4 - k)).ToList();
            var (bytes, tiles) = MapTiles.Trim(root, 25 * 1024);
            Assert.Equal(20 * 1024, bytes);
            Assert.Equal(2, tiles);
            Assert.False(File.Exists(files[0]));
            Assert.False(File.Exists(files[1]));
            Assert.True(File.Exists(files[2]));
            Assert.True(File.Exists(files[3]));
            // Under its size: nothing goes.
            Assert.Equal((20L * 1024, 2L), MapTiles.Trim(root, 25 * 1024));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void TheNetherlandsTilesStayWhenTheStoreIsOverItsSize()
    {
        // An old tile of Amsterdam at level 12 (kept) and at level 13 (not), and a new one of Paris; a limit of 5 KB:
        // the other two go, the kept one stays though the store is still over its size.
        var root = Path.Combine(Path.GetTempPath(), "imostra-tiles-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (ax, ay) = MapTiles.TileOf(4.89, 52.37, 12);
            var (bx, by) = MapTiles.TileOf(4.89, 52.37, 13);
            var (px, py) = MapTiles.TileOf(2.35, 48.86, 12);
            var kept = Tile(root, 12, ax, ay, 10, 30);
            var deeper = Tile(root, 13, bx, by, 10, 20);
            var paris = Tile(root, 12, px, py, 10, 1);
            var (bytes, tiles) = MapTiles.Trim(root, 5 * 1024);
            Assert.True(File.Exists(kept));
            Assert.False(File.Exists(deeper));
            Assert.False(File.Exists(paris));
            Assert.Equal((10L * 1024, 1L), (bytes, tiles));
        }
        finally { Directory.Delete(root, true); }
    }

    // A stack in full screen (docs/plans/executed/25-PLAN-fullscreen-stack.md 3.5): through it with Shift+arrows, its ends kept.
    [Fact]
    public void AStackIsBrowsedWithinItsEnds()
    {
        var e = Engine();
        Assert.Equal(1, e.Evaluate("stackStep(2, 0, 1)").AsNumber());
        Assert.Equal(2, e.Evaluate("stackStep(2, 1, 1)").AsNumber());
        Assert.True(e.Evaluate("stackStep(2, 2, 1)").IsNull());     // at the last: stays
        Assert.Equal(1, e.Evaluate("stackStep(2, 2, -1)").AsNumber());
        Assert.Equal(0, e.Evaluate("stackStep(2, 1, -1)").AsNumber());
        Assert.True(e.Evaluate("stackStep(2, 0, -1)").IsNull());    // at the face: stays, no wrap to the bottom
        Assert.True(e.Evaluate("stackStep(0, 0, 1)").IsNull());     // no stack: nothing
    }

    [Fact]
    public void APictureBehindAFaceIsFoundInItsStep()
    {
        var e = Engine();
        e.Execute("var list = [{ id: 'A.jpg', stack: [{ id: 'A.cr2' }, { id: 'A.tif' }] }, { id: 'B.jpg' }];");
        Assert.Equal("1,0", e.Evaluate("[locate(list, 'b.JPG').i, locate(list, 'b.JPG').s].join()").ToString());
        Assert.Equal("0,2", e.Evaluate("[locate(list, 'A.tif').i, locate(list, 'A.tif').s].join()").ToString());
        Assert.True(e.Evaluate("locate(list, 'C.jpg')").IsNull());
    }
}
