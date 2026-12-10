using Imostra.Media;

namespace Imostra.Tests;

/// <summary>
/// The test set's truth table (docs/plans/20-PLAN-duplicate-engine.md 3.12), tab separated, '#' a comment:
/// <c>pair  A  B  level  [turn]</c> (the turn of B that matches A: 90, 180, 270, m0, m90, ...) and
/// <c>group  level%  file;file;...  content  name  [date from]</c> (the file the best's date taken must come from). Paths
/// are within the set; <c>{o}</c> stands for every original's folder in it (a folder holding original.jpg, made by
/// tools\dupe-set). Shared by the test and the tool (linked into it).
/// </summary>
sealed class Truth
{
    public sealed record Pair(string A, string B, DupeLevel Level, Lie? Lie, string Line);

    public sealed record Group(double Level, IReadOnlyList<string> Files, string Content, string Name, string? TakenFrom, string Line);

    public List<Pair> Pairs { get; } = [];
    public List<Group> Groups { get; } = [];

    public static Truth Read(string file, string set)
    {
        var truth = new Truth();
        var originals = Directory.Exists(set)
            ? Directory.EnumerateDirectories(set).Where(d => File.Exists(Path.Combine(d, "original.jpg"))).Order(StringComparer.OrdinalIgnoreCase).ToList()
            : [];
        foreach (var raw in File.ReadAllLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split('\t', StringSplitOptions.TrimEntries);
            var expanded = line.Contains("{o}") ? originals.Select(o => (Func<string, string>)(p => Path.GetFullPath(Path.Combine(set, p.Replace("{o}", Path.GetFileName(o)))))).ToList()
                : [p => Path.GetFullPath(Path.Combine(set, p))];
            foreach (var at in expanded)
            {
                if (parts[0] == "pair" && parts.Length >= 4)
                    truth.Pairs.Add(new Pair(at(parts[1]), at(parts[2]), Enum.Parse<DupeLevel>(parts[3]), parts.Length > 4 ? LieOf(parts[4]) : null, raw));
                else if (parts[0] == "group" && parts.Length >= 5)
                    truth.Groups.Add(new Group(double.Parse(parts[1].TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture),
                        parts[2].Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(at).ToList(),
                        at(parts[3]), parts[4], parts.Length > 5 ? at(parts[5]) : null, raw));
                else throw new FormatException($"truth table: {raw}");
            }
        }
        return truth;
    }

    static Lie LieOf(string text) => text.StartsWith('m') ? new Lie(int.Parse(text[1..]), true) : new Lie(int.Parse(text), false);
}
