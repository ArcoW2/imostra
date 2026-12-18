using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using Imostra.Frame.Shell;
using Imostra.Media;

namespace Imostra.Tests;

/// <summary>Bursts told from the date taken and the camera (docs/plans/executed/12-PLAN-accompanying-images.md 3.2, 3.9).</summary>
public class BurstTests
{
    const double T = 1_219_082_579_000;   // a whole second, ms since 1970
    static Bursts.Shot S(string id, double second, double? fraction, string camera = "A") => new(id, camera, T + second * 1000, fraction);
    static string[][] Find(Bursts.Shot[] shots, double seconds = 0.2, bool same = true, bool sameSize = true, bool sameCamera = true) =>
        Bursts.Find(shots, new Bursts.Rule(seconds, sameSize, sameCamera, same)).Select(b => b.ToArray()).ToArray();

    [Fact]
    public void AChainOfShotsEachWithinTheTimeIsOneBurstLongerThanItFromFirstToLast() =>
        Assert.Equal([["a", "b", "c", "d"]], Find([S("a", 0, 0.0), S("b", 0, 0.1), S("c", 0, 0.2), S("d", 0, 0.3)]));

    [Fact]
    public void AGapLongerThanTheTimeStartsANewBurst() =>
        Assert.Equal([["a", "b"], ["c", "d"]], Find([S("a", 0, 0.0), S("b", 0, 0.1), S("c", 0, 0.4), S("d", 0, 0.5)]));

    [Fact]
    public void TheSettingChanged() =>
        Assert.Equal([["a", "b", "c", "d"]], Find([S("a", 0, 0.0), S("b", 0, 0.1), S("c", 0, 0.4), S("d", 0, 0.5)], seconds: 0.3));

    [Fact]
    public void TwoCamerasAtTheSameTimeAreTwoBursts() =>
        Assert.Equal(2, Find([S("a", 0, 0.0, "A"), S("b", 0, 0.1, "A"), S("c", 0, 0.0, "B"), S("d", 0, 0.1, "B")]).Length);

    // A grouping's rule without One camera or One picture size: those do not keep shots apart.
    [Fact]
    public void TheRuleMayLetCamerasAndSizesTogether()
    {
        Bursts.Shot[] cameras = [S("a", 0, 0.0, "A"), S("b", 0, 0.1, "B")];
        Assert.Empty(Find(cameras));
        Assert.Equal([["a", "b"]], Find(cameras, sameCamera: false));
        Bursts.Shot[] sizes = [S("a", 0, 0.0) with { Size = "1840x3264" }, S("b", 0, 0.1) with { Size = "289x462" }];
        Assert.Empty(Find(sizes));
        Assert.Equal([["a", "b"]], Find(sizes, sameSize: false));
    }

    // A Same burst line's fields: a field not there or not right is its default; seconds kept within its bounds.
    [Fact]
    public void ALinesRuleWithItsDefaults()
    {
        Assert.Equal(Bursts.Rule.Default, Bursts.Rule.Of(System.Text.Json.Nodes.JsonNode.Parse("""{ "test": "burst" }""")));
        Assert.Equal(new Bursts.Rule(2.5, false, true, false),
            Bursts.Rule.Of(System.Text.Json.Nodes.JsonNode.Parse("""{ "seconds": 2.5, "sameSize": false, "sameCamera": "x", "sameSecond": false }""")));
        Assert.Equal(Bursts.Rule.Most, Bursts.Rule.Of(System.Text.Json.Nodes.JsonNode.Parse("""{ "seconds": 1000 }""")).Seconds);
        Assert.Equal(Bursts.Rule.Default.Seconds, Bursts.Rule.Of(System.Text.Json.Nodes.JsonNode.Parse("""{ "seconds": -1 }""")).Seconds);
    }

    [Fact]
    public void WholeSecondsOnlyTheSameSecondIsOneBurstWhenTheSettingIsOn()
    {
        Bursts.Shot[] shots = [S("a", 0, null), S("b", 0, null), S("c", 0, null), S("d", 1, null)];
        Assert.Equal([["a", "b", "c"]], Find(shots, same: true));
        Assert.Empty(Find(shots, same: false));
    }

    [Fact]
    public void ShotsWithAFractionInTheSameSecondStillGoByTheTime() =>
        Assert.Equal([["a", "b"]], Find([S("a", 0, 0.0), S("b", 0, 0.1), S("c", 0, 0.7)]));

    [Fact]
    public void ALoneShotIsNoBurst() => Assert.Empty(Find([S("a", 0, 0.0), S("b", 5, 0.0)]));

    // A resized copy keeps the original's date taken and camera (\\Opslag\Arco\Foto\Ministeck\Sem): no shot of its
    // burst. A shot turned a quarter is the same size.
    [Fact]
    public void ShotsOfAnotherSizeAreNoBurst()
    {
        Assert.Empty(Find([S("a", 0, null) with { Size = "1840x3264" }, S("b", 0, null) with { Size = "289x462" }]));
        Assert.Equal([["a", "b"]], Find([S("a", 0, 0.0) with { Size = "1840x3264" }, S("b", 0, 0.1) with { Size = "1840x3264" }, S("c", 0, 0.15) with { Size = "289x462" }]));
    }

    [Theory]
    [InlineData("37", 0.37)]
    [InlineData(" 5", 0.5)]
    [InlineData("080", 0.08)]
    public void TheFractionFromExifDigits(string text, double value) => Assert.Equal(value, SubSec.Parse(text)!.Value, 6);

    [Fact]
    public void NoDigitsNoFraction() => Assert.Null(SubSec.Parse("  "));

    // The test folder's bursts (D:\prive\_TestImg\burst): B1 to B3 0.15 s apart with fractions, S1 and S2 in one whole
    // second without, L1 alone; without the folder, nothing to check.
    [Fact]
    public async Task TheBurstsOfAFolderFromItsFiles()
    {
        const string folder = @"D:\prive\_TestImg\burst";
        if (!Directory.Exists(folder)) return;
        var found = await StaWorker.Once("test", () => Bursts.Of(Bursts.Pictures(folder), Bursts.Rule.Default));
        Assert.Equal([["B1.jpg", "B2.jpg", "B3.jpg"], ["S1.jpg", "S2.jpg"]], found.Select(b => b.Select(Path.GetFileName).ToArray()).OrderBy(b => b[0]).ToArray());
        // 0.1 s between shots, the same second off: none.
        Assert.Empty(await StaWorker.Once("test", () => Bursts.Of(Bursts.Pictures(folder), new Bursts.Rule(0.1, SameSecond: false))));
    }

    [Fact]
    public async Task TheFractionIsReadFromAJpegAndKeptWithTheOtherProperties()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imostra-burst-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var path = Path.Combine(dir, "shot.jpg");
            using (var bmp = new Bitmap(16, 16))
            {
                // A property item cannot be made, only taken from an image and changed.
                var item = (PropertyItem)RuntimeHelpers.GetUninitializedObject(typeof(PropertyItem));
                foreach (var (id, text) in new[] { (0x9003, "2008:08:18 20:02:59\0"), (0x9291, "37\0") })
                {
                    item.Id = id; item.Type = 2; item.Value = System.Text.Encoding.ASCII.GetBytes(text); item.Len = item.Value.Length;
                    bmp.SetPropertyItem(item);
                }
                bmp.Save(path, ImageFormat.Jpeg);
            }
            Assert.Equal(0.37, (await StaWorker.Once("test", () => SubSec.Fraction(path)))!.Value, 6);
            var props = await StaWorker.Once("test", () => Library.Props([path], [SubSec.Name]));
            Assert.Equal(0.37, props[path]![SubSec.Name]![1]!.GetValue<double>(), 6);
        }
        // A media store run beside it (MediaStoreTests' folder stores) may still hold a store file there: left to the temp folder.
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }
}
