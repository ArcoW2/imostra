using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// Bursts (docs/plans/executed/12-PLAN-accompanying-images.md 3.2): the pictures of one camera in the order taken form a chain; a
/// shot taken at most `seconds` after the one before is in its burst, a longer gap starts a new one. A picture whose date
/// taken has no fraction of a second cannot be held against `seconds`: such shots of one camera in the same whole second
/// are one burst when `sameSecond` is on, else never in one. A burst is two or more shots.
/// </summary>
static class Bursts
{
    public const string Taken = "System.Photo.DateTaken", Make = "System.Photo.CameraManufacturer", Model = "System.Photo.CameraModel";

    /// <summary>A shot: its camera, its date taken in whole seconds (ms since 1970), its fraction of a second if known.</summary>
    public record Shot(string Id, string Camera, double TakenMs, double? Fraction);

    public static List<List<string>> Find(IEnumerable<Shot> shots, double seconds, bool sameSecond)
    {
        var bursts = new List<List<string>>();
        foreach (var camera in shots.GroupBy(s => s.Camera, StringComparer.OrdinalIgnoreCase))
        {
            var order = camera.OrderBy(At).ThenBy(s => s.Id, StringComparer.OrdinalIgnoreCase).ToList();
            var run = new List<string>();
            for (var i = 0; i < order.Count; i++)
            {
                if (i > 0 && !Joins(order[i - 1], order[i], seconds, sameSecond))
                {
                    if (run.Count >= 2) bursts.Add(run);
                    run = [];
                }
                run.Add(order[i].Id);
            }
            if (run.Count >= 2) bursts.Add(run);
        }
        return bursts;
    }

    static double At(Shot s) => s.TakenMs + (s.Fraction ?? 0) * 1000;

    static bool Joins(Shot a, Shot b, double seconds, bool sameSecond) =>
        a.Fraction is not null && b.Fraction is not null
            ? At(b) - At(a) <= seconds * 1000 + 0.5
            : a.Fraction is null && b.Fraction is null && sameSecond && a.TakenMs == b.TakenMs;

    /// <summary>The bursts among the pictures `ids`, from the properties the media store keeps (read when it has none).</summary>
    public static List<List<string>> Of(IReadOnlyList<string> ids, double seconds, bool sameSecond)
    {
        var props = Library.Props(ids, [Taken, Make, Model, SubSec.Name]);
        var shots = new List<Shot>();
        foreach (var id in ids)
        {
            if (props[id] is not JsonObject p || Raw(p, Taken) is not { } taken) continue;
            // Windows' date taken has the fraction in it when the file has one, but cannot tell none from .000: the
            // whole second from it, the fraction (and whether there is one) from SubSec.
            shots.Add(new Shot(id, $"{Shown(p, Make)}|{Shown(p, Model)}", Math.Floor(taken / 1000) * 1000, Raw(p, SubSec.Name)));
        }
        return Find(shots, seconds, sameSecond);
    }

    static double? Raw(JsonObject p, string name) => p[name] is JsonArray { Count: > 1 } a && a[1] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
    static string Shown(JsonObject p, string name) => p[name] is JsonArray { Count: > 0 } a ? a[0]?.ToString() ?? "" : "";

    /// <summary>The pictures (not RAWs behind a picture of their name: those go by it) of a folder: the ones a burst is
    /// told among.</summary>
    public static List<string> Pictures(string folder) =>
        Directory.EnumerateFiles(folder, "*", new EnumerationOptions { IgnoreInaccessible = true })
            .Where(f => MediaTypes.Of(f) is MediaTypes.Kind.Image or MediaTypes.Kind.Raw)
            .GroupBy(f => Path.Combine(folder, Path.GetFileNameWithoutExtension(f)), StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(f => MediaTypes.Of(f) == MediaTypes.Kind.Raw ? 1 : 0).First())
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
}
