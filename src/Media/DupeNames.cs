using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Imostra.Media;

/// <summary>
/// The name score (docs/plans/20-PLAN-duplicate-engine.md 3.8): which file of a group gives the best its name. A name
/// in a series (files in one folder sharing a stem with a running number, told from the files the engine received)
/// first, the longer series first; then a name someone gave; then a generated one; a copy's name last. The patterns
/// are in defaults\dupenames.json.
/// </summary>
sealed partial class DupeNames
{
    public enum Kind { CopyMark, Generated, Given, Series }

    static readonly Lazy<(Regex[] Marks, Regex[] Beside, Regex[] Generated)> patterns = new(Load);

    static (Regex[], Regex[], Regex[]) Load()
    {
        JsonNode? o = null;
        try
        {
            var file = Path.Combine(Frame.AppHost.DefaultsDir, "dupenames.json");
            if (File.Exists(file))
                o = JsonNode.Parse(File.ReadAllText(file), null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        Regex[] List(string name) => (o?[name] as JsonArray ?? []).Select(n => n?.ToString()).OfType<string>()
            .Select(p => new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToArray();
        return (List("copyMarks"), List("copyMarksBeside"), List("generated"));
    }

    [GeneratedRegex(@"^(.*?)(\d+)$")]
    private static partial Regex Numbered();

    [GeneratedRegex(@"[\s_\-.]*\d+$")]
    private static partial Regex Counter();

    // Series: (folder, stem before the number) -> how many files share it.
    readonly Dictionary<(string Folder, string Prefix), int> series = [];
    readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A scorer for the files the engine received: the series are told among them.</summary>
    public DupeNames(IEnumerable<string> received)
    {
        foreach (var path in received)
        {
            names.Add(Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path)));
        }
        // A shot's files (one stem, several extensions) count once.
        foreach (var stemPath in names)
        {
            var stem = Path.GetFileName(stemPath);
            if (Marked(stemPath) || Numbered().Match(stem) is not { Success: true } m) continue;
            var key = ((Path.GetDirectoryName(stemPath) ?? "").ToLowerInvariant(), m.Groups[1].Value.ToLowerInvariant());
            series[key] = series.GetValueOrDefault(key) + 1;
        }
    }

    bool Marked(string stemPath)
    {
        var stem = Path.GetFileName(stemPath);
        if (patterns.Value.Marks.Any(r => r.IsMatch(stem))) return true;
        foreach (var r in patterns.Value.Beside)
            if (r.Match(stem) is { Success: true } m && names.Contains(Path.Combine(Path.GetDirectoryName(stemPath) ?? "", stem.Remove(m.Index, m.Length))))
                return true;
        return false;
    }

    /// <summary>A name's kind, the length of its series (0 when in none) and the reason a window shows.</summary>
    public (Kind Kind, int Series, string Reason) Score(string path)
    {
        var stemPath = Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path));
        var stem = Path.GetFileName(stemPath);
        if (Marked(stemPath)) return (Kind.CopyMark, 0, "a copy's name");
        if (Numbered().Match(stem) is { Success: true } m
            && series.GetValueOrDefault(((Path.GetDirectoryName(stemPath) ?? "").ToLowerInvariant(), m.Groups[1].Value.ToLowerInvariant())) is > 1 and var n)
            return (Kind.Series, n, $"part of a series of {n}");
        if (patterns.Value.Generated.Any(r => r.IsMatch(stem))) return (Kind.Generated, 0, "a generated name");
        return (Kind.Given, 0, "a name someone gave");
    }

    /// <summary>Above 0 when `a`'s name is better than `b`'s, below when worse, 0 when equal.</summary>
    public int Compare(string a, string b)
    {
        var (ka, sa, _) = Score(a);
        var (kb, sb, _) = Score(b);
        return ka != kb ? ka.CompareTo(kb) : sa.CompareTo(sb);
    }

    /// <summary>The stem the Similar name check compares (3.14): copy marks and a trailing counter left out.</summary>
    public static string Stem(string stem)
    {
        foreach (var r in patterns.Value.Marks.Concat(patterns.Value.Beside)) stem = r.Replace(stem, "");
        return Counter().Replace(stem, "").Trim().ToLowerInvariant();
    }
}
