using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json.Nodes;
using Imostra.Frame.Shell;
using Imostra.Media;

namespace Imostra.Tests;

/// <summary>The information panel's reading and writing (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.11): a JPEG's
/// properties written through Windows' property system and read back, its dates kept or not, GPS as degrees.</summary>
public class InfoEditTests
{
    static string Jpeg()
    {
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imostra-info-" + Guid.NewGuid().ToString("N"))).FullName;
        var path = Path.Combine(dir, "test.jpg");
        using (var bmp = new Bitmap(64, 48))
        {
            using (var g = Graphics.FromImage(bmp)) g.Clear(Color.SteelBlue);
            bmp.Save(path, ImageFormat.Jpeg);
        }
        return path;
    }

    static Task<T> Sta<T>(Func<T> f) => StaWorker.Once("test", f);

    static JsonObject? FieldOf(JsonObject read, string name) =>
        read["groups"]!.AsArray().SelectMany(g => g!["fields"]!.AsArray()).OfType<JsonObject>().FirstOrDefault(f => f["name"]!.GetValue<string>() == name);

    [Fact]
    public async Task AJpegsInformationIsWrittenAndReadBackItsDatesKept()
    {
        var path = Jpeg();
        try
        {
            var modified = new DateTime(2020, 5, 6, 7, 8, 9, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(path, modified);
            var before = await Sta(() => InfoEdit.Read(path));
            Assert.True(FieldOf(before, "System.Comment")?["writable"]?.GetValue<bool>(), "Comments writable");
            Assert.Null(FieldOf(before, "System.Comment")?["value"]);

            var error = await Sta(() => InfoEdit.Write(path, new JsonObject
            {
                ["System.Comment"] = "A line\nand another",
                ["System.Title"] = "The title",
                ["System.Keywords"] = new JsonArray("one", "two"),
                ["System.Rating"] = 75,
            }, keepDates: true));
            Assert.Null(error);
            Assert.Equal(modified, File.GetLastWriteTimeUtc(path));

            var after = await Sta(() => InfoEdit.Read(path));
            Assert.Equal("A line\nand another", FieldOf(after, "System.Comment")?["value"]?.GetValue<string>()?.Replace("\r\n", "\n"));
            Assert.Equal("The title", FieldOf(after, "System.Title")?["value"]?.GetValue<string>());
            Assert.Equal(["one", "two"], FieldOf(after, "System.Keywords")!["value"]!.AsArray().Select(n => n!.GetValue<string>()));
            Assert.Equal(75, FieldOf(after, "System.Rating")?["value"]?.GetValue<double>());
            // GPS: written through WIC (the property system refuses it), read back as Windows reads it; the pixels as
            // they were, the date kept.
            Assert.Null(await Sta(() => InfoEdit.Write(path, new JsonObject { [InfoEdit.GpsLat] = 52.0907, [InfoEdit.GpsLon] = -5.1214 }, keepDates: true)));
            var gps = await Sta(() => InfoEdit.Read(path));
            Assert.Equal(52.0907, FieldOf(gps, InfoEdit.GpsLat)!["value"]!.GetValue<double>(), 4);
            Assert.Equal(-5.1214, FieldOf(gps, InfoEdit.GpsLon)!["value"]!.GetValue<double>(), 4);
            Assert.Equal("The title", FieldOf(gps, "System.Title")?["value"]?.GetValue<string>());   // the other metadata kept
            Assert.Equal(modified, File.GetLastWriteTimeUtc(path));
            // Only one of the two: refused.
            Assert.NotNull(await Sta(() => InfoEdit.Write(path, new JsonObject { [InfoEdit.GpsLat] = null }, keepDates: true)));

            // Without keeping the dates, the write changes the modified date.
            Assert.Null(await Sta(() => InfoEdit.Write(path, new JsonObject { ["System.Title"] = "Again" }, keepDates: false)));
            Assert.NotEqual(modified, File.GetLastWriteTimeUtc(path));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public async Task GpsOnAFileWithoutRoomRewritesItLosslesslyAndKeepsItsDates()
    {
        var path = Jpeg();
        try
        {
            var created = new DateTime(2019, 1, 2, 3, 4, 5, DateTimeKind.Utc);
            var modified = new DateTime(2020, 5, 6, 7, 8, 9, DateTimeKind.Utc);
            File.SetCreationTimeUtc(path, created);
            File.SetLastWriteTimeUtc(path, modified);
            Assert.Null(await Sta(() => InfoEdit.Write(path, new JsonObject { [InfoEdit.GpsLat] = -33.8568, [InfoEdit.GpsLon] = 151.2153 }, keepDates: true)));
            var read = await Sta(() => InfoEdit.Read(path));
            Assert.Equal(-33.8568, FieldOf(read, InfoEdit.GpsLat)!["value"]!.GetValue<double>(), 4);
            Assert.Equal(151.2153, FieldOf(read, InfoEdit.GpsLon)!["value"]!.GetValue<double>(), 4);
            Assert.Equal(modified, File.GetLastWriteTimeUtc(path));
            Assert.Equal(created, File.GetCreationTimeUtc(path));
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(path)!, "*.imostra-gps"));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public async Task AReadOnlyFileSaysWhyAndKeepsItsInformation()
    {
        var path = Jpeg();
        try
        {
            File.SetAttributes(path, FileAttributes.ReadOnly);
            var error = await Sta(() => InfoEdit.Write(path, new JsonObject { ["System.Title"] = "Not written" }, keepDates: true));
            Assert.NotNull(error);
            File.SetAttributes(path, FileAttributes.Normal);
            Assert.Null((await Sta(() => InfoEdit.Read(path))).Let(r => FieldOf(r, "System.Title")?["value"]));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }

    [Fact]
    public void SeveralFilesAreOneValueWhereTheyAgreeAndMixedWhereTheyDiffer()
    {
        static JsonObject Read(string title, string? tag) => new()
        {
            ["groups"] = new JsonArray(new JsonObject
            {
                ["title"] = "Description",
                ["fields"] = new JsonArray(
                    new JsonObject { ["name"] = "System.Title", ["title"] = "Title", ["kind"] = "text", ["shown"] = title, ["value"] = title, ["writable"] = true },
                    new JsonObject { ["name"] = "System.Keywords", ["title"] = "Tags", ["kind"] = "list", ["shown"] = tag, ["value"] = tag is null ? null : new JsonArray(tag), ["writable"] = false }),
            }),
        };
        var merged = InfoEdit.Merge([Read("Same", "a"), Read("Same", "b"), Read("Same", "a")]);
        Assert.Equal(3, merged["count"]!.GetValue<int>());
        var fields = merged["groups"]![0]!["fields"]!.AsArray();
        Assert.Equal("Same", fields[0]!["value"]!.GetValue<string>());
        Assert.False(fields[0]!["mixed"]!.GetValue<bool>());
        Assert.Null(fields[1]!["value"]);
        Assert.True(fields[1]!["mixed"]!.GetValue<bool>());
        // A field missing in one file counts as empty there: different.
        var missing = InfoEdit.Merge([Read("T", "a"), new JsonObject { ["groups"] = new JsonArray() }]);
        Assert.True(missing["groups"]![0]!["fields"]![0]!["mixed"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData(52.0907, 52, 5, 26.52)]
    [InlineData(-5.5, 5, 30, 0)]
    [InlineData(0.99999999, 1, 0, 0)]
    public void ADecimalDegreeIsDegreesMinutesAndSeconds(double value, double deg, double min, double sec)
    {
        var (d, m, s) = InfoEdit.Dms(value);
        Assert.Equal(deg, d);
        Assert.Equal(min, m);
        Assert.Equal(sec, s, 2);
    }
}

static class LetExtension
{
    public static TOut Let<TIn, TOut>(this TIn value, Func<TIn, TOut> f) => f(value);
}
