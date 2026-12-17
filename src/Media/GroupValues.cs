using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// The values a stack's main picture is chosen by (docs/plans/executed/26-PLAN-grouping-sets.md 3.3, 3.4): per member a score
/// from 0 (worst in the stack) to 1 (best) for best quality, similarity, most pixels and least compression. From the
/// files' fingerprints and information as the duplicate engine has them (plan 20: the media store, made when it has
/// none). Off the window's thread.
/// </summary>
static class GroupValues
{
    public static async Task<JsonObject> Of(IReadOnlyList<string> ids, CancellationToken cancel = default)
    {
        var files = await DupeFile.Load(ids, "groupValues", cancel).ConfigureAwait(false);
        var values = new JsonObject();
        if (files.Count == 0) return values;
        var scores = files.ToDictionary(f => f.Path, _ => new JsonObject(), StringComparer.OrdinalIgnoreCase);

        // Best quality: plan 20's quality score as a whole (DupeBest.Ranked), by place.
        var ranked = DupeBest.Ranked(files, new DupeNames(files.Select(f => f.Path)));
        for (var i = 0; i < ranked.Count; i++) scores[ranked[i].Path]["quality"] = ByPlace(i, ranked.Count);

        // Most pixels, upright.
        Spread(files, f => (double)f.Print.Width * f.Print.Height, "pixels", scores);

        // Least compression: lossless over lossy; a JPEG by its quality, another lossy type by its bits per pixel.
        Spread(files, f => f.Print.Lossless ? 3 : f.Print.Quality > 0 ? 1 + f.Print.Quality / 100.0
            : 1 + Math.Min(1, (f.Print.Width * (double)f.Print.Height is > 0 and var px ? f.Size * 8 / px : 0) / 24), "compression", scores);

        // Similarity: the member most like the others, by the duplicate engine's percentage, summed over the others.
        var like = files.ToDictionary(f => f.Path, _ => 0.0, StringComparer.OrdinalIgnoreCase);
        for (var a = 0; a < files.Count; a++)
            for (var b = a + 1; b < files.Count; b++)
            {
                cancel.ThrowIfCancellationRequested();
                var percent = DupeCompare.Compare(files[a], files[b], pixels: (_, _) => null).Percent;
                like[files[a].Path] += percent;
                like[files[b].Path] += percent;
            }
        Spread(files, f => like[f.Path], "similar", scores);

        foreach (var id in ids)
            if (scores.TryGetValue(id, out var s)) values[id] = s.DeepClone();
        return values;
    }

    static double ByPlace(int place, int count) => count < 2 ? 1 : 1 - (double)place / (count - 1);

    // The values spread from 0 (the lowest) to 1 (the highest); all the same: 1 for each.
    static void Spread(List<DupeFile> files, Func<DupeFile, double> value, string name, Dictionary<string, JsonObject> scores)
    {
        var v = files.ToDictionary(f => f.Path, value, StringComparer.OrdinalIgnoreCase);
        double min = v.Values.Min(), max = v.Values.Max();
        foreach (var f in files) scores[f.Path][name] = max - min < 1e-9 ? 1 : (v[f.Path] - min) / (max - min);
    }
}
