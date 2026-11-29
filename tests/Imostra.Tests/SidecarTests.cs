using System.Text.Json.Nodes;
using System.Xml.Linq;
using Imostra.Frame.Shell;
using Imostra.Media;

namespace Imostra.Tests;

/// <summary>A RAW's information in its .xmp sidecar (docs/plans/executed/14-PLAN-raw-sidecar.md 3.5). On a copy of a Minolta MRW
/// of the test folder (D:\prive\_TestImg); without it, nothing to check.</summary>
public class SidecarTests
{
    const string Source = @"D:\prive\_TestImg\withRaw\PICT3808.MRW";

    static string? Copy()
    {
        if (!File.Exists(Source)) return null;
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imostra-sidecar-" + Guid.NewGuid().ToString("N"))).FullName;
        var path = Path.Combine(dir, Path.GetFileName(Source));
        File.Copy(Source, path);
        return path;
    }

    static Task<T> Sta<T>(Func<T> f) => StaWorker.Once("test", f);

    [Fact]
    public async Task EveryFieldGoesToTheSidecarAndComesBackTheRawUntouched()
    {
        if (Copy() is not { } path) return;
        try
        {
            var before = File.ReadAllBytes(path);
            var changes = new JsonObject
            {
                ["System.Title"] = "A title", ["System.Comment"] = "18.8.2008", ["System.Keywords"] = new JsonArray("beach", "2008"),
                ["System.Author"] = new JsonArray("A", "B"), ["System.Copyright"] = "(c) me", ["System.Rating"] = 75,
                [InfoEdit.GpsLat] = 52.0907, [InfoEdit.GpsLon] = -5.1214,
            };
            var saved = await InfoEdit.SaveMany([path], changes, keepDates: true);
            Assert.True(saved["errors"]!.AsArray().Count == 0, saved["errors"]!.ToJsonString());
            Assert.Equal(before, File.ReadAllBytes(path));
            var side = Sidecar.Read(path);
            Assert.Equal("A title", side["System.Title"]!.GetValue<string>());
            Assert.Equal("18.8.2008", side["System.Comment"]!.GetValue<string>());
            Assert.Equal(["beach", "2008"], side["System.Keywords"]!.AsArray().Select(n => n!.GetValue<string>()));
            Assert.Equal(["A", "B"], side["System.Author"]!.AsArray().Select(n => n!.GetValue<string>()));
            Assert.Equal("(c) me", side["System.Copyright"]!.GetValue<string>());
            Assert.Equal(75, side["System.Rating"]!.GetValue<int>());
            Assert.Equal(52.0907, side[InfoEdit.GpsLat]!.GetValue<double>(), 4);
            Assert.Equal(-5.1214, side[InfoEdit.GpsLon]!.GetValue<double>(), 4);
            // The panel: these fields editable, with the sidecar's values.
            var read = await InfoEdit.ReadMany([path]);
            var title = read["groups"]!.AsArray().SelectMany(g => g!["fields"]!.AsArray()).OfType<JsonObject>().First(f => f["name"]!.GetValue<string>() == "System.Title");
            Assert.True(title["writable"]!.GetValue<bool>());
            Assert.Equal("A title", title["value"]!.GetValue<string>());
            // The media store's values: the sidecar's over the RAW's own.
            var props = await Sta(() => Library.Props([path], ["System.Title", "System.Rating"]));
            Assert.Equal("A title", props[path]!["System.Title"]![0]!.GetValue<string>());
            Assert.Equal(75, props[path]!["System.Rating"]![1]!.GetValue<double>());
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public async Task AnExistingSidecarKeepsTheRestAndAFieldEmptiedGoes()
    {
        if (Copy() is not { } path) return;
        try
        {
            File.WriteAllText(RawOrientation.SidecarOf(path), """
                <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:crs="http://ns.adobe.com/camera-raw-settings/1.0/" xmlns:tiff="http://ns.adobe.com/tiff/1.0/"
                  crs:Exposure2012="+0.50" tiff:Orientation="6"/></rdf:RDF></x:xmpmeta>
                """);
            Assert.Null(Sidecar.Write(path, [new("System.Title", "Kept")]));
            Assert.Null(Sidecar.Write(path, [new("System.Title", "")]));
            var doc = XDocument.Load(RawOrientation.SidecarOf(path));
            Assert.Equal("+0.50", doc.Descendants().Attributes(XName.Get("Exposure2012", "http://ns.adobe.com/camera-raw-settings/1.0/")).First().Value);
            Assert.Equal(6, RawOrientation.FromSidecar(path));
            Assert.False(Sidecar.Read(path).ContainsKey("System.Title"));
            // A field a sidecar does not keep: refused, said why.
            var saved = await InfoEdit.SaveMany([path], new JsonObject { ["System.Photo.FNumber"] = 4 }, keepDates: true);
            Assert.Single(saved["errors"]!.AsArray());
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Theory]
    [InlineData(52.0907, "N", "S", "52,5.442N")]
    [InlineData(-5.1214, "E", "W", "5,7.284W")]
    public void TheGpsTextBothWays(double value, string plus, string minus, string text)
    {
        Assert.Equal(text, Sidecar.GpsText(value, plus, minus));
        Assert.Equal(value, Sidecar.GpsOf(text)!.Value, 6);
        Assert.Equal(52.0907, Sidecar.GpsOf("52,5,26.52N")!.Value, 4);
    }
}
