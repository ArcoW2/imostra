using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Imostra.Media;

/// <summary>
/// Grouping sets (docs/plans/executed/26-PLAN-grouping-sets.md): groupings.json, and the same joining the panes do
/// (web/groupings.js), for the files the host groups itself: a stack's listing (`group:`, Groups.cs) and the steps of
/// full screen from Explorer (ExplorerShow.cs).
///
/// The file (3.1, 3.8), as Foldex's colouring.json (Foldex src/ColouringFile.cs): the sets in order, each { name, key,
/// groupings }; a grouping { name, off, lines, choices }; a line { join, open, close, not, test, text }, a Same burst
/// line with its rule (seconds, sameSize, sameCamera, sameSecond; Bursts.Rule) where it is not the default; a choice
/// { kind, weight, list }. And the set new panes get (default). The one in defaults is shipped: its sets always there,
/// read-only, new with every version; a groupings.json in the data folder holds your own sets and the default, written
/// through a temporary file. Anything not right in it is left out.
/// </summary>
static class Groupings
{
    public const string Name = "groupings.json";

    static readonly JsonDocumentOptions Options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    static readonly string[] Tests = ["name", "burst", "regex", "extensions"];
    static readonly string[] Choices = ["quality", "similar", "pixels", "compression", "extensions"];

    // ---------- The file ----------

    /// <summary>{ sets: [{ name, key, shipped, groupings }], default, hidden? }: the shipped sets first, marked `shipped`,
    /// then yours; a set of yours with a shipped set's name is yours. The default: yours once you have the file, else the
    /// shipped one's. Hidden: the names of the sets left out of the drop-down list (yours only).</summary>
    public static JsonObject Load(string dataDir, string defaultsPath)
    {
        var shipped = Clean(Read(defaultsPath));
        var path = Path.Combine(dataDir, Name);
        if (!File.Exists(path))
        {
            foreach (var set in shipped["sets"]!.AsArray()) set!["shipped"] = true;
            return shipped;
        }
        var shippedNames = shipped["sets"]!.AsArray().Select(s => s!["name"]!.GetValue<string>()).ToList();
        var mine = Clean(Read(path), shippedNames);
        var mineNames = mine["sets"]!.AsArray().Select(s => s!["name"]!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sets = new JsonArray();
        foreach (var set in shipped["sets"]!.AsArray().Where(s => !mineNames.Contains(s!["name"]!.GetValue<string>())).ToList())
        {
            shipped["sets"]!.AsArray().Remove(set);
            set!["shipped"] = true;
            sets.Add(set);
        }
        foreach (var set in mine["sets"]!.AsArray().ToList())
        {
            mine["sets"]!.AsArray().Remove(set);
            sets.Add(set);
        }
        var all = new JsonObject { ["sets"] = sets, ["default"] = mine["default"]?.DeepClone() };
        if (mine["hidden"] is JsonArray hidden) all["hidden"] = hidden.DeepClone();
        return all;
    }

    static JsonNode? Read(string path)
    {
        try { return JsonNode.Parse(File.ReadAllText(path), documentOptions: Options); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    internal static JsonObject Clean(JsonNode? root, IEnumerable<string>? others = null)
    {
        var sets = new JsonArray();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in root?["sets"] as JsonArray ?? [])
        {
            var name = Text(s?["name"])?.Trim() ?? "";
            if (name.Length == 0 || !names.Add(name)) continue;
            var groupings = new JsonArray();
            foreach (var g in s!["groupings"] as JsonArray ?? []) if (Grouping(g) is { } kept) groupings.Add(kept);
            var set = new JsonObject { ["name"] = name, ["groupings"] = groupings };
            if (Text(s["key"]) is { } k && Frame.KeysFile.Normalize(k) is string key) set["key"] = key;
            sets.Add(set);
        }
        var chosen = Text(root?["default"]);
        var known = new HashSet<string>(names.Concat(others ?? []), StringComparer.OrdinalIgnoreCase);
        var result = new JsonObject { ["sets"] = sets, ["default"] = chosen is not null && known.Contains(chosen) ? chosen : null };
        if (Hidden(root, known) is { Count: > 0 } hidden) result["hidden"] = hidden;
        return result;
    }

    // The sets left out of the drop-down list (Grouping on the ribbon, the pane head's menu), by name: shipped sets and
    // yours alike, so one list (a shipped set is not written); names of no set dropped. Still used where in use.
    static JsonArray Hidden(JsonNode? root, HashSet<string> known)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return new JsonArray([.. (root?["hidden"] as JsonArray ?? []).Select(Text)
            .Where(n => n is not null && known.Contains(n) && seen.Add(n)).Select(n => (JsonNode)JsonValue.Create(n)!)]);
    }

    static string? Text(JsonNode? n) => n?.GetValueKind() == JsonValueKind.String ? n.GetValue<string>() : null;
    static int Count(JsonNode? n, int max) => n?.GetValueKind() == JsonValueKind.Number
        ? Math.Clamp((int)Math.Round(double.Parse(n.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture)), 0, max) : 0;

    static JsonObject? Grouping(JsonNode? g)
    {
        if (g is not JsonObject o) return null;
        var lines = new JsonArray();
        foreach (var l in o["lines"] as JsonArray ?? [])
        {
            if (l is not JsonObject line || Text(line["test"]) is not { } test || !Tests.Contains(test)) continue;
            var kept = new JsonObject { ["join"] = Text(line["join"]) == "or" ? "or" : "and", ["test"] = test };
            if (Count(line["open"], 9) is > 0 and var open) kept["open"] = open;
            if (Count(line["close"], 9) is > 0 and var close) kept["close"] = close;
            if (line["not"]?.GetValueKind() == JsonValueKind.True) kept["not"] = true;
            if (Text(line["text"]) is { } text) kept["text"] = text;
            // A Same burst line's rule: what differs from the default only.
            if (test == "burst")
            {
                var rule = Bursts.Rule.Of(line);
                if (rule.Seconds != Bursts.Rule.Default.Seconds) kept["seconds"] = rule.Seconds;
                if (!rule.SameSize) kept["sameSize"] = false;
                if (!rule.SameCamera) kept["sameCamera"] = false;
                if (!rule.SameSecond) kept["sameSecond"] = false;
            }
            lines.Add(kept);
        }
        var choices = new JsonArray();
        foreach (var c in o["choices"] as JsonArray ?? [])
        {
            if (c is not JsonObject choice || Text(choice["kind"]) is not { } kind || !Choices.Contains(kind)) continue;
            var kept = new JsonObject { ["kind"] = kind, ["weight"] = Math.Max(1, Math.Min(10, Count(choice["weight"], 10))) };
            if (Text(choice["list"]) is { } list) kept["list"] = list;
            choices.Add(kept);
        }
        var result = new JsonObject { ["name"] = Text(o["name"])?.Trim() ?? "", ["lines"] = lines, ["choices"] = choices };
        if (o["off"]?.GetValueKind() == JsonValueKind.True) result["off"] = true;
        return result;
    }

    /// <summary>Yours written: the sets not marked shipped, the default and the hidden names; returned as Load gives it.</summary>
    public static JsonObject Save(string dataDir, JsonNode groupings, string defaultsPath)
    {
        var shippedNames = Clean(Read(defaultsPath))["sets"]!.AsArray().Select(s => s!["name"]!.GetValue<string>()).ToList();
        var own = new JsonObject
        {
            ["sets"] = new JsonArray([.. (groupings["sets"] as JsonArray ?? []).Where(s => s?["shipped"]?.GetValueKind() != JsonValueKind.True).Select(s => s!.DeepClone())]),
            ["default"] = groupings["default"]?.DeepClone(),
            ["hidden"] = groupings["hidden"]?.DeepClone(),
        };
        var clean = Clean(own, shippedNames);
        var path = Path.Combine(dataDir, Name);
        Directory.CreateDirectory(dataDir);
        File.WriteAllText(path + ".tmp", "// Your grouping sets and the set new panes get (docs/plans/executed/26-PLAN-grouping-sets.md). Written by Imostra.\n" +
            clean.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        File.Move(path + ".tmp", path, true);
        return Load(dataDir, defaultsPath);
    }

    /// <summary>The setting of before (A RAW with its JPEG once, `rawWithJpegOnce`) off and no groupings.json of yours
    /// yet (3.8): a copy of the shipped default with its groupings joining by name off, made yours and the default.</summary>
    public static void CarryOver(string dataDir, string defaultsPath, bool rawWithJpegOnce)
    {
        if (rawWithJpegOnce || File.Exists(Path.Combine(dataDir, Name))) return;
        var shipped = Clean(Read(defaultsPath));
        var name = shipped["default"]?.GetValue<string>();
        if (shipped["sets"]!.AsArray().FirstOrDefault(s => s!["name"]!.GetValue<string>() == name) is not JsonObject set) return;
        var mine = (JsonObject)set.DeepClone();
        mine["name"] = $"{name} (RAW apart)";
        foreach (var g in mine["groupings"]!.AsArray())
            if (g!["lines"]!.AsArray().Any(l => l!["test"]!.GetValue<string>() == "name")) g["off"] = true;
        Save(dataDir, new JsonObject { ["sets"] = new JsonArray(mine), ["default"] = mine["name"]!.GetValue<string>() }, defaultsPath);
    }

    /// <summary>A set by name from what Load gives; the default when that one is not there.</summary>
    public static JsonObject? SetOf(JsonObject all, string? name)
    {
        var sets = all["sets"]!.AsArray().OfType<JsonObject>().ToList();
        return sets.FirstOrDefault(s => string.Equals(s["name"]!.GetValue<string>(), name, StringComparison.OrdinalIgnoreCase))
            ?? sets.FirstOrDefault(s => string.Equals(s["name"]!.GetValue<string>(), Text(all["default"]), StringComparison.OrdinalIgnoreCase));
    }

    // ---------- Joining (as web/groupings.js) ----------

    /// <summary>A stack: its face, the files behind it in order, its number of shots when a Same burst line made it.</summary>
    public sealed record Stack(string Face, List<string> Behind, int Shots);

    sealed class Unit
    {
        public required string Face;
        public required List<string> Ids;
        public int Shots, Order;
    }

    sealed record Line(string Join, int Open, int Close, bool Not, string Test, string Text, Regex? Re, List<string> Tokens, Bursts.Rule? Rule);

    /// <summary>The rules of a set's Same burst lines (of groupings that are on), each once.</summary>
    public static List<Bursts.Rule> BurstRules(JsonObject? set) =>
        (set?["groupings"] as JsonArray ?? []).OfType<JsonObject>().Where(g => g["off"]?.GetValueKind() != JsonValueKind.True)
            .SelectMany(g => (g["lines"] as JsonArray ?? []).OfType<JsonObject>().Where(l => Text(l["test"]) == "burst"))
            .Select(Bursts.Rule.Of).Distinct().ToList();

    /// <summary>The stacks a set makes of `files` (media files, in order). `burstOf`: the burst a file is in by a rule
    /// and its place (null: none); `bursts`: whether groupings with a Same burst line take part. Choices that need values
    /// from the files count for nothing here: the extension list and the order decide.</summary>
    public static List<Stack> Stacks(JsonObject? set, IReadOnlyList<string> files, Func<string, Bursts.Rule, (int N, int At)?> burstOf, bool bursts)
    {
        var units = files.Select((f, i) => new Unit { Face = f, Ids = [f], Order = i }).ToList();
        foreach (var g in set?["groupings"] as JsonArray ?? [])
        {
            if (g is not JsonObject o || o["off"]?.GetValueKind() == JsonValueKind.True || LinesOf(o) is not { } lines) continue;
            var burstLine = lines.Any(l => l.Test == "burst");
            if (burstLine && !bursts) continue;
            units = Join(units, lines, o["choices"] as JsonArray ?? [], burstLine, burstOf);
        }
        return units.Where(u => u.Ids.Count > 1).Select(u => new Stack(u.Face, u.Ids.Skip(1).ToList(), u.Shots)).ToList();
    }

    /// <summary>The pictures of `files` a burst is told among (docs/plans/executed/26-PLAN-grouping-sets.md 3.9): the pictures and
    /// RAWs not behind a main picture of the groupings before the set's first Same burst one (as groupings.js
    /// groupingBurstPictures).</summary>
    public static List<string> BurstPictures(JsonObject? set, IReadOnlyList<string> files)
    {
        var before = new JsonArray();
        foreach (var g in set?["groupings"] as JsonArray ?? [])
        {
            if (g is JsonObject o && o["off"]?.GetValueKind() != JsonValueKind.True
                && (o["lines"] as JsonArray ?? []).Any(l => Text(l?["test"]) == "burst")) break;
            before.Add(g?.DeepClone());
        }
        var behind = Stacks(new JsonObject { ["groupings"] = before }, files, (_, _) => null, false)
            .SelectMany(s => s.Behind).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return files.Where(f => MediaTypes.Of(f) is MediaTypes.Kind.Image or MediaTypes.Kind.Raw && !behind.Contains(f)).ToList();
    }

    // The lines of a grouping, or null when it has a problem (groupings.js groupingProblem).
    static List<Line>? LinesOf(JsonObject g)
    {
        var lines = new List<Line>();
        var depth = 0;
        foreach (var l in g["lines"] as JsonArray ?? [])
        {
            if (l is not JsonObject o) return null;
            var test = Text(o["test"]) ?? "";
            var text = Text(o["text"]) ?? "";
            Regex? re = null;
            if (test == "regex")
            {
                if (text.Length == 0) return null;
                try { re = new Regex(text, RegexOptions.IgnoreCase | RegexOptions.ECMAScript); }
                catch (ArgumentException)
                {
                    try { re = new Regex(text, RegexOptions.IgnoreCase); } catch (ArgumentException) { return null; }
                }
            }
            var tokens = test == "extensions" ? TokensOf(text) : [];
            if (test == "extensions" && tokens.Count == 0) return null;
            var line = new Line(Text(o["join"]) == "or" ? "or" : "and", Count(o["open"], 9), Count(o["close"], 9), o["not"]?.GetValueKind() == JsonValueKind.True, test, text, re, tokens,
                test == "burst" ? Bursts.Rule.Of(o) : null);
            depth += line.Open - line.Close;
            if (depth < 0 || !Tests.Contains(test)) return null;
            lines.Add(line);
        }
        if (lines.Count == 0 || depth != 0) return null;
        var ext = lines.Select((l, k) => l.Test == "extensions" ? k : -1).Where(k => k >= 0).ToList();
        for (var mask = 0; mask < 1 << Math.Min(ext.Count, 10); mask++)
        {
            var values = lines.Select((l, k) => (l.Test == "extensions" && (mask & (1 << ext.IndexOf(k))) != 0) != l.Not).ToList();
            if (Eval(lines, values)) return null;
        }
        return lines;
    }

    static readonly Dictionary<string, MediaTypes.Kind[]> Families = new(StringComparer.OrdinalIgnoreCase)
    {
        ["raw"] = [MediaTypes.Kind.Raw], ["pictures"] = [MediaTypes.Kind.Image, MediaTypes.Kind.Raw], ["videos"] = [MediaTypes.Kind.Video],
    };

    static List<string> TokensOf(string text) =>
        text.Split([' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim().ToLowerInvariant())
            .Select(t => t.StartsWith('.') ? t : Families.ContainsKey(t) ? t : "." + t).ToList();

    static bool TokenHas(string token, string path) =>
        token.StartsWith('.') ? Path.GetExtension(path).Equals(token, StringComparison.OrdinalIgnoreCase) : Families[token].Contains(MediaTypes.Of(path));

    static string? RegexKey(Regex re, string name)
    {
        var m = re.Match(name);
        if (!m.Success) return null;
        return (m.Groups.Count > 1 ? string.Join("|", m.Groups.Cast<Group>().Skip(1).Where(x => x.Success).Select(x => x.Value)) : m.Value).ToLowerInvariant();
    }

    // As groupings.js groupingEval: And before Or, brackets first.
    static bool Eval(List<Line> lines, List<bool> values)
    {
        var tokens = new List<object>();
        for (var k = 0; k < lines.Count; k++)
        {
            if (k > 0) tokens.Add(lines[k].Join);
            for (var i = 0; i < lines[k].Open; i++) tokens.Add("(");
            tokens.Add(values[k]);
            for (var i = 0; i < lines[k].Close; i++) tokens.Add(")");
        }
        var at = 0;
        bool Primary()
        {
            var t = at < tokens.Count ? tokens[at++] : null;
            if (t is "(") { var v = Or(); at++; return v; }
            return t is true;
        }
        bool And() { var v = Primary(); while (at < tokens.Count && tokens[at] is "and") { at++; v = Primary() && v; } return v; }
        bool Or() { var v = And(); while (at < tokens.Count && tokens[at] is "or") { at++; v = And() || v; } return v; }
        return Or();
    }

    static List<Unit> Join(List<Unit> units, List<Line> lines, JsonArray choices, bool burstLine, Func<string, Bursts.Rule, (int N, int At)?> burstOf)
    {
        // A burst's order taken: by its grouping's first Same burst line.
        var rule = lines.FirstOrDefault(l => l.Rule is not null)?.Rule ?? Bursts.Rule.Default;
        string? KeyOf(Unit u, Line l) => l.Test switch
        {
            "name" => Path.Combine(Path.GetDirectoryName(u.Face) ?? "", Path.GetFileNameWithoutExtension(u.Face)).ToLowerInvariant(),
            "burst" => burstOf(u.Face, l.Rule!) is { } b ? "b" + b.N : null,
            "regex" => RegexKey(l.Re!, Path.GetFileName(u.Face)),
            _ => null,
        };
        var keys = units.Select(u => lines.Select(l => KeyOf(u, l)).ToArray()).ToArray();
        var passes = units.Select(u => lines.Select(l => l.Test == "extensions" && l.Tokens.Any(t => TokenHas(t, u.Face))).ToArray()).ToArray();
        bool Holds(int a, int b) => Eval(lines, lines.Select((l, k) =>
            (l.Test == "extensions" ? passes[a][k] && passes[b][k] : keys[a][k] is { } ka && ka == keys[b][k]) != l.Not).ToList());
        var parent = Enumerable.Range(0, units.Count).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        for (var k = 0; k < lines.Count; k++)
        {
            if (lines[k].Test == "extensions") continue;
            foreach (var bucket in Enumerable.Range(0, units.Count).Where(i => keys[i][k] is not null).GroupBy(i => keys[i][k]!).Select(b => b.ToList()))
                for (var x = 0; x < bucket.Count; x++)
                    for (var y = x + 1; y < bucket.Count; y++)
                    {
                        int a = Root(bucket[x]), b = Root(bucket[y]);
                        if (a != b && Holds(bucket[x], bucket[y])) parent[Math.Max(a, b)] = Math.Min(a, b);
                    }
        }
        var output = new List<Unit>();
        foreach (var group in Enumerable.Range(0, units.Count).GroupBy(Root))
        {
            var members = group.Select(i => units[i]).ToList();
            if (members.Count == 1) { output.Add(members[0]); continue; }
            members = burstLine
                ? members.OrderBy(u => burstOf(u.Face, rule)?.At ?? 0).ThenBy(u => u.Order).ToList()
                : members.OrderBy(u => u.Order).ToList();
            var main = Main(members, choices);
            output.Add(new Unit
            {
                Face = main.Face, Ids = [.. main.Ids, .. members.Where(u => u != main).SelectMany(u => u.Ids)],
                Order = members.Min(u => u.Order), Shots = burstLine ? members.Count : members.Count == 1 ? members[0].Shots : 0,
            });
        }
        return output.OrderBy(u => u.Order).ToList();
    }

    static Unit Main(List<Unit> members, JsonArray choices)
    {
        var totals = new double[members.Count];
        foreach (var c in choices.OfType<JsonObject>())
        {
            if (Text(c["kind"]) != "extensions") continue;
            var w = Math.Max(1, Math.Min(10, Count(c["weight"], 10)));
            var first = TokensOf(Text(c["list"]) ?? "").FirstOrDefault(t => members.Any(u => TokenHas(t, u.Face)));
            if (first is null) continue;
            for (var i = 0; i < members.Count; i++) if (TokenHas(first, members[i].Face)) totals[i] += w;
        }
        var best = 0;
        for (var i = 1; i < members.Count; i++) if (totals[i] > totals[best] + 1e-9) best = i;
        return members[best];
    }
}
