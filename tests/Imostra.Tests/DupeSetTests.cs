using System.Text.Json.Nodes;
using Imostra.Media;

namespace Imostra.Tests;

/// <summary>The duplicate engine against the test set's truth table (docs/plans/20-PLAN-duplicate-engine.md 3.12, 3.13):
/// every pair compared and every group answered, failing with the list of rows that gave something else. The set is
/// outside the repo (made by tools\dupe-set); its folder is given by the environment variable IMOSTRA_DUPESET. Without
/// it there is nothing to check.</summary>
[Collection("Library")]
public class DupeSetTests : IDisposable
{
    static readonly string? Set = Environment.GetEnvironmentVariable("IMOSTRA_DUPESET");
    readonly string data = Path.Combine(Path.GetTempPath(), "imostra-dupeset-" + Guid.NewGuid().ToString("N"));

    public DupeSetTests()
    {
        Library.Close();
        Library.Configure(data, new JsonObject { ["mediaStore"] = "central" });
    }

    public void Dispose()
    {
        Library.Close();
        try { Directory.Delete(data, true); } catch (IOException) { }
    }

    static string TruthFile => Path.Combine(AppContext.BaseDirectory, "dupeset", "truth.tsv");

    [Fact]
    public async Task EveryRowOfTheTruthTable()
    {
        if (Set is null || !Directory.Exists(Set)) return;
        var truth = Truth.Read(TruthFile, Set);
        var paths = truth.Pairs.SelectMany(r => new[] { r.A, r.B }).Concat(truth.Groups.SelectMany(g => g.Files)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var files = (await DupeFile.Load(paths, "test", CancellationToken.None)).ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);
        var wrong = new List<string>();
        foreach (var row in truth.Pairs)
        {
            if (!files.TryGetValue(row.A, out var a) || !files.TryGetValue(row.B, out var b)) { wrong.Add($"missing: {row.Line}"); continue; }
            var pair = DupeCompare.Compare(a, b);
            if (pair.Level != row.Level || row.Lie is { } lie && pair.Lie != lie)
                wrong.Add($"{row.A} ~ {row.B}: {pair.Level} {pair.Lie}, expected {row.Level} {row.Lie}");
        }
        foreach (var group in truth.Groups)
        {
            var have = group.Files.Where(files.ContainsKey).Select(p => files[p]).ToList();
            var mine = DupeGroups.Group(have, group.Level).FirstOrDefault(g => g.Files.Contains(group.Content, StringComparer.OrdinalIgnoreCase));
            if (mine is null || mine.Files.Count != group.Files.Count) { wrong.Add($"group of {group.Content}: {mine?.Files.Count ?? 0} files"); continue; }
            var received = have.Select(f => f.Folder).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(Directory.EnumerateFiles);
            var best = DupeBest.Of(mine.Files.Select(p => files[p]).ToList(), mine.Duplicates, mine.Shots, _ => DupeShots.Keep.Both, new DupeNames(received));
            if (!best.Content.Contains(group.Content, StringComparer.OrdinalIgnoreCase) || best.Name != group.Name)
                wrong.Add($"group of {group.Content}: content {string.Join(", ", best.Content)}, name {best.Name}");
            if (group.TakenFrom is { } from && files.TryGetValue(from, out var dated)
                && (best.Info.GetValueOrDefault(DupeInfo.Taken) is not { } t || files[t.From].Info.TakenAt != dated.Info.TakenAt))
                wrong.Add($"group of {group.Content}: date taken from {best.Info.GetValueOrDefault(DupeInfo.Taken)?.From ?? "none"}");
        }
        Assert.True(wrong.Count == 0, "Rows that gave something else:\n" + string.Join("\n", wrong));
    }

    [Fact]
    public void TheTruthTableReads()
    {
        // Without a set it still parses: a broken row fails here, not only on a PC with the set.
        var truth = Truth.Read(TruthFile, Path.Combine(data, "no set"));
        Assert.Empty(truth.Pairs.Where(p => !p.Line.Contains("{o}")));
    }
}
