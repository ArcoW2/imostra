using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Media;
using Jint;

namespace Imostra.Tests;

// Grouping sets (docs/plans/executed/26-PLAN-grouping-sets.md 3.11): the joining and the main picture of web/groupings.js run in
// Jint, and the same cases through the host's copy of the joining (src/Media/Groupings.cs), so both give the same stacks.
public class GroupingsTests
{
    static readonly string Web = Path.GetDirectoryName(AppHost.FindProjectFolder(AppContext.BaseDirectory, Path.Combine("web", "frame"))!)!;
    const string Folder = @"C:\t\";

    static Engine Js()
    {
        var e = new Engine();
        e.Execute(File.ReadAllText(Path.Combine(Web, "groupings.js")));
        // A file's kind as the page tells it (media.js mediaKind), for the extensions these cases use.
        e.Execute("""
            var kindOf = n => /\.(cr2|nef|mrw)$/i.test(n) ? 'raw' : /\.(mov|mp4)$/i.test(n) ? 'video' : /\.(jpg|jpeg|png|heic|tif)$/i.test(n) ? 'image' : null;
            var keyOf = f => f.name.replace(/\.[^.]*$/, '').toLowerCase();
            """);
        return e;
    }

    static JsonObject Set(string groupings) => JsonNode.Parse($$"""{ "name": "t", "groupings": {{groupings}} }""")!.AsObject();

    // The stacks as text, "face: behind, behind" per stack, the stacks in order: from the page's engine.
    static string JsStacks(string set, string[] names, string bursts = "[]", bool burstsOn = true, string values = "null")
    {
        var e = Js();
        var files = string.Join(",", names.Select(n => $"{{ id: '{Folder.Replace(@"\", @"\\")}{n}', name: '{n}' }}"));
        e.Execute($$"""
            var bursts = {{bursts}};
            var burstOf = id => { for (let n = 0; n < bursts.length; n++) { const at = bursts[n].indexOf(id.split('\\').pop()); if (at >= 0) return { n, at }; } return null; };
            var values = {{values}};
            var got = groupingStacks({ groupings: {{set}} }, [{{files}}], { kindOf, keyOf, burstOf, bursts: {{(burstsOn ? "true" : "false")}},
              valuesOf: ids => values });
            """);
        return e.Evaluate("got.map(s => s.face.split('\\\\').pop() + ': ' + s.behind.map(b => b.split('\\\\').pop()).join(', ') + (s.shots ? ' (' + s.shots + ')' : '')).join(' | ')").ToString();
    }

    // The same from the host's engine (no values: its choices are the extension list and the order).
    static string CsStacks(string set, string[] names, string[][]? bursts = null, bool burstsOn = true)
    {
        bursts ??= [];
        (int N, int At)? BurstOf(string id, Bursts.Rule rule)
        {
            for (var n = 0; n < bursts.Length; n++) { var at = Array.IndexOf(bursts[n], Path.GetFileName(id)); if (at >= 0) return (n, at); }
            return null;
        }
        var stacks = Groupings.Stacks(Set(set), names.Select(n => Folder + n).ToList(), BurstOf, burstsOn);
        return string.Join(" | ", stacks.Select(s => $"{Path.GetFileName(s.Face)}: {string.Join(", ", s.Behind.Select(Path.GetFileName))}{(s.Shots > 0 ? $" ({s.Shots})" : "")}"));
    }

    const string RawWithJpeg = """[{ "name": "r", "lines": [{ "join": "and", "test": "name" }, { "join": "and", "test": "extensions", "text": "raw .jpg .png" }], "choices": [{ "kind": "extensions", "weight": 1, "list": ".jpg .png" }] }]""";

    public static TheoryData<string, string[], string> Cases => new()
    {
        // Same name and both extensions in the list: the JPG and the PNG one stack, the JPG on top by the list.
        { RawWithJpeg, ["80x128 Wit.png", "80x128 Wit.jpg", "other.jpg"], "80x128 Wit.jpg: 80x128 Wit.png" },
        // A RAW with its JPG; the list's first present on top whatever the order.
        { RawWithJpeg, ["P1.CR2", "P1.JPG", "P2.jpg"], "P1.JPG: P1.CR2" },
        // Only these extensions: a PNG left out of the list stays apart.
        { """[{ "lines": [{ "test": "name" }, { "join": "and", "test": "extensions", "text": "raw .jpg" }], "choices": [{ "kind": "extensions", "list": ".jpg" }] }]""",
            ["P1.cr2", "P1.jpg", "P1.png"], "P1.jpg: P1.cr2" },
        // A date in the name: one stack per day; only the listed extensions, so the RAW stays apart.
        { """[{ "lines": [{ "test": "regex", "text": "(\\d{4})-?(\\d{2})-?(\\d{2})" }, { "join": "and", "test": "extensions", "text": ".jpg .png" }] }]""",
            ["20240101_1.jpg", "2024-01-01 b.jpg", "20240101_3.cr2", "20240102_1.jpg"], "20240101_1.jpg: 2024-01-01 b.jpg" },
        // Joined through each other: a with b by name, b with c by date.
        { """[{ "lines": [{ "test": "name" }, { "join": "or", "test": "regex", "text": "^d(\\d+)" }] }]""",
            ["a.jpg", "a.png", "d1 x.png", "d1 y.jpg", "e.jpg"], "a.jpg: a.png | d1 x.png: d1 y.jpg" },
        { """[{ "lines": [{ "test": "name" }, { "join": "or", "test": "regex", "text": "_(\\d)\\.|^(\\d)_" }] }]""",
            ["x_1.jpg", "x_1.png", "1_y.jpg", "z.jpg"], "x_1.jpg: x_1.png, 1_y.jpg" },
        // A part with only a not-line joins nothing: the grouping does nothing.
        { """[{ "lines": [{ "not": true, "test": "extensions", "text": "raw" }] }]""", ["a.jpg", "b.jpg"], "" },
        // Off: nothing.
        { """[{ "off": true, "lines": [{ "test": "name" }] }]""", ["a.jpg", "a.png"], "" },
        // Live Photos: a picture and its video.
        { """[{ "lines": [{ "test": "name" }, { "join": "and", "test": "extensions", "text": ".heic .mov" }], "choices": [{ "kind": "extensions", "list": ".heic" }] }]""",
            ["IMG_1.MOV", "IMG_1.HEIC"], "IMG_1.HEIC: IMG_1.MOV" },
        // No choices: the first in the order on top.
        { """[{ "lines": [{ "test": "name" }] }]""", ["a.png", "a.jpg"], "a.png: a.jpg" },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void ThePageAndTheHostMakeTheSameStacks(string set, string[] names, string expected)
    {
        Assert.Equal(expected, JsStacks(set, names));
        Assert.Equal(expected, CsStacks(set, names));
    }

    const string RawThenBursts = """[ { "lines": [{ "test": "name" }, { "join": "and", "test": "extensions", "text": "raw .jpg" }], "choices": [{ "kind": "extensions", "list": ".jpg" }] }, { "lines": [{ "test": "burst" }] }]""";

    [Fact]
    public void ABurstOfRawWithJpegShotsNestsInTheOrderTaken()
    {
        // B2 was taken first: on top; each shot's RAW goes with it.
        string[] names = ["B1.jpg", "B1.cr2", "B2.jpg", "B2.cr2", "C.jpg"];
        var bursts = "[['B2.jpg', 'B1.jpg']]";
        Assert.Equal("B2.jpg: B2.cr2, B1.jpg, B1.cr2 (2)", JsStacks(RawThenBursts, names, bursts));
        Assert.Equal("B2.jpg: B2.cr2, B1.jpg, B1.cr2 (2)", CsStacks(RawThenBursts, names, [["B2.jpg", "B1.jpg"]]));
        // The burst icon off: the burst grouping does not take part.
        Assert.Equal("B1.jpg: B1.cr2 | B2.jpg: B2.cr2", JsStacks(RawThenBursts, names, bursts, burstsOn: false));
        Assert.Equal("B1.jpg: B1.cr2 | B2.jpg: B2.cr2", CsStacks(RawThenBursts, names, [["B2.jpg", "B1.jpg"]], burstsOn: false));
        // A later grouping (every .jpg) takes the burst along: its stack is no burst, so it has no shots.
        var later = RawThenBursts.TrimEnd(']') + """, { "lines": [{ "test": "regex", "text": "jpg" }] }]""";
        Assert.Equal("B2.jpg: B2.cr2, B1.jpg, B1.cr2, C.jpg", JsStacks(later, names, bursts));
        Assert.Equal("B2.jpg: B2.cr2, B1.jpg, B1.cr2, C.jpg", CsStacks(later, names, [["B2.jpg", "B1.jpg"]]));
    }

    // Each Same burst line says what a burst is (its rule); the page and the host read it alike, and a line asks for
    // the bursts of its own rule.
    [Fact]
    public void ABurstLineHasItsOwnRule()
    {
        const string set = """[{ "lines": [{ "test": "burst", "seconds": 2.5, "sameSize": false }] }, { "lines": [{ "test": "burst" }] }, { "off": true, "lines": [{ "test": "burst", "seconds": 9 }] }]""";
        var e = Js();
        Assert.Equal("2.5|011 | 0.2|111", e.Evaluate($$"""groupingBurstRules({ groupings: {{set}} }).map(groupingBurstKey).join(' | ')""").ToString());
        Assert.Equal([new Bursts.Rule(2.5, SameSize: false), Bursts.Rule.Default], Groupings.BurstRules(Set(set)));
        // Each line by its rule: the files in a burst of the first rule only make that grouping's stack.
        string[] names = ["A.jpg", "B.jpg", "C.jpg"];
        var js = Js();
        js.Execute($$"""
            var files = [{ id: 'A.jpg', name: 'A.jpg' }, { id: 'B.jpg', name: 'B.jpg' }, { id: 'C.jpg', name: 'C.jpg' }];
            var burstOf = (id, rule) => rule === '2.5|011' && id !== 'C.jpg' ? { n: 0, at: id === 'A.jpg' ? 0 : 1 } : null;
            var got = groupingStacks({ groupings: {{set}} }, files, { kindOf, keyOf, burstOf, bursts: true, valuesOf: () => null })
              .map(s => s.face + ': ' + s.behind.join(', ')).join(' | ');
            """);
        Assert.Equal("A.jpg: B.jpg", js.Evaluate("got").ToString());
        var cs = Groupings.Stacks(Set(set), names.Select(n => Folder + n).ToList(),
            (id, rule) => rule == new Bursts.Rule(2.5, SameSize: false) && !id.EndsWith("C.jpg") ? (0, id.EndsWith("A.jpg") ? 0 : 1) : null, true);
        Assert.Equal("A.jpg: B.jpg", string.Join(" | ", cs.Select(s => $"{Path.GetFileName(s.Face)}: {string.Join(", ", s.Behind.Select(Path.GetFileName))}")));
    }

    // The file keeps a Same burst line's rule where it is not the default, and nothing of it on other lines.
    [Fact]
    public void TheFileKeepsABurstLinesRule()
    {
        var clean = Groupings.Clean(JsonNode.Parse("""
            { "sets": [{ "name": "s", "groupings": [{ "lines": [
              { "test": "burst", "seconds": 0.2, "sameSize": true, "sameCamera": false },
              { "join": "and", "test": "name", "seconds": 3 }] }] }] }
            """));
        var lines = clean["sets"]![0]!["groupings"]![0]!["lines"]!.AsArray();
        Assert.Equal("""{"join":"and","test":"burst","sameCamera":false}""", lines[0]!.ToJsonString());
        Assert.Equal("""{"join":"and","test":"name"}""", lines[1]!.ToJsonString());
    }

    [Fact]
    public void TheBurstsAreToldAmongTheMainPicturesOfTheGroupingsBeforeThem()
    {
        // The RAW and the PNG behind B1.jpg are left out; a grouping after the burst one (all .jpg) does not count; the
        // video is no picture.
        var set = RawThenBursts.TrimEnd(']') + """, { "lines": [{ "test": "regex", "text": "jpg" }] }]""";
        string[] names = ["B1.jpg", "B1.cr2", "B1.png", "B2.jpg", "B2.cr2", "C.png", "V.mov"];
        var e = Js();
        var files = string.Join(",", names.Select(n => $"{{ id: '{n}', name: '{n}' }}"));
        e.Execute($$"""var got = groupingBurstPictures({ groupings: {{set}} }, [{{files}}], { kindOf, keyOf, burstOf: () => null, bursts: true }).map(f => f.name).join(', ');""");
        Assert.Equal("B1.jpg, B1.png, B2.jpg, C.png", e.Evaluate("got").ToString());
        Assert.Equal("B1.jpg, B1.png, B2.jpg, C.png", string.Join(", ", Groupings.BurstPictures(Set(set), names.Select(n => Folder + n).ToList()).Select(Path.GetFileName)));
    }

    [Fact]
    public void TheWeightedChoicesPickTheMainPicture()
    {
        const string set = """[{ "lines": [{ "test": "name" }], "choices": [ { "kind": "extensions", "weight": 1, "list": ".jpg" }, { "kind": "pixels", "weight": 3 }] }]""";
        string[] names = ["a.jpg", "a.png"];
        // No values yet: the extension list decides.
        Assert.Equal("a.jpg: a.png", JsStacks(set, names));
        // The PNG has the most pixels, weighing more than the list: on top.
        var values = $$"""{ '{{Folder.Replace(@"\", @"\\")}}a.png': { pixels: 1 }, '{{Folder.Replace(@"\", @"\\")}}a.jpg': { pixels: 0 } }""";
        Assert.Equal("a.png: a.jpg", JsStacks(set, names, values: values));
        // At a lower weight the list still wins.
        Assert.Equal("a.jpg: a.png", JsStacks(set.Replace("\"weight\": 3", "\"weight\": 1").Replace("\"weight\": 1, \"list\"", "\"weight\": 2, \"list\""), names, values: values));
    }

    [Theory]
    [InlineData("""{ "lines": [] }""", "No lines")]
    [InlineData("""{ "lines": [{ "test": "name", "open": 1 }] }""", "not closed")]
    [InlineData("""{ "lines": [{ "test": "regex", "text": "(" }] }""", "Line 1")]
    [InlineData("""{ "lines": [{ "test": "extensions", "text": "raw .jpg" }] }""", "would join almost every file")]
    [InlineData("""{ "lines": [{ "test": "name", "not": true }] }""", "would join almost every file")]
    [InlineData("""{ "lines": [{ "test": "name" }, { "join": "or", "test": "extensions", "text": ".jpg" }] }""", "would join almost every file")]
    [InlineData("""{ "lines": [{ "test": "name" }, { "join": "and", "test": "extensions", "text": ".jpg" }] }""", "")]
    public void AGroupingThatWouldJoinEverythingIsWrong(string grouping, string problem)
    {
        var got = Js().Evaluate($"groupingProblem({grouping}) ?? ''").ToString();
        if (problem.Length == 0) Assert.Equal("", got);
        else Assert.Contains(problem, got);
    }

    [Fact]
    public void TheShippedSetIsThereBesideYoursAndTheOldSettingCarriesOver()
    {
        var dir = Directory.CreateTempSubdirectory("imostra-groupings").FullName;
        try
        {
            var shipped = Path.Combine(AppHost.DefaultsDir, Groupings.Name);
            var all = Groupings.Load(dir, shipped);
            Assert.Equal("Standard", all["default"]!.GetValue<string>());
            Assert.True(all["sets"]![0]!["shipped"]!.GetValue<bool>());
            Assert.Equal(2, all["sets"]![0]!["groupings"]!.AsArray().Count);
            // A RAW with its JPEG once was off: your copy of Standard with its name grouping off, your default.
            Groupings.CarryOver(dir, shipped, rawWithJpegOnce: false);
            all = Groupings.Load(dir, shipped);
            Assert.Equal("Standard (RAW apart)", all["default"]!.GetValue<string>());
            var mine = Groupings.SetOf(all, null)!;
            Assert.True(mine["groupings"]![0]!["off"]!.GetValue<bool>());
            Assert.Null(mine["groupings"]![1]!["off"]);
            Assert.Equal(2, all["sets"]!.AsArray().Count);
            // Once yours is there, carrying over does nothing more.
            Groupings.CarryOver(dir, shipped, rawWithJpegOnce: false);
            Assert.Equal(2, Groupings.Load(dir, shipped)["sets"]!.AsArray().Count);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AHiddenSetIsKeptByNameShippedOrYoursAndLeftOutOfTheMenuOnly()
    {
        var dir = Directory.CreateTempSubdirectory("imostra-groupings").FullName;
        try
        {
            var shipped = Path.Combine(AppHost.DefaultsDir, Groupings.Name);
            var all = Groupings.Save(dir, JsonNode.Parse("""
                { "sets": [{ "name": "Mine", "groupings": [] }], "default": "Mine", "hidden": ["Standard", "mine", "Gone", "Standard"] }
                """)!, shipped);
            Assert.Equal("Standard, mine", string.Join(", ", all["hidden"]!.AsArray().Select(n => n!.GetValue<string>())));
            Assert.Equal("", Js().Evaluate($"groupingSetsShown({all.ToJsonString()}).map(s => s.name).join()").ToString());
            Assert.Equal("Mine", Js().Evaluate("groupingSetsShown({ sets: [{ name: 'Standard' }, { name: 'Mine' }], hidden: ['standard'] }).map(s => s.name).join()").ToString());
        }
        finally { Directory.Delete(dir, true); }
    }
}
