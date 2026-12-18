using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// Bursts (docs/plans/executed/12-PLAN-accompanying-images.md 3.2): the pictures of one camera in the order taken form a chain; a
/// shot taken at most `seconds` after the one before is in its burst, a longer gap starts a new one. A picture whose date
/// taken has no fraction of a second cannot be held against `seconds`: such shots of one camera in the same whole second
/// are one burst when `sameSecond` is on, else never in one. A burst is two or more shots, all of one picture size
/// (width and height either way round): a resized or cropped copy keeps the original's date taken and camera, but is no
/// shot of its burst. Each of these is a grouping's to say (its Same burst line's Rule); the defaults are as above.
/// </summary>
static class Bursts
{
    public const string Taken = "System.Photo.DateTaken", Make = "System.Photo.CameraManufacturer", Model = "System.Photo.CameraModel",
        Width = "System.Image.HorizontalSize", Height = "System.Image.VerticalSize";

    /// <summary>A shot: its camera, its date taken in whole seconds (ms since 1970), its fraction of a second if known, its
    /// picture size ("small x large"; empty when not known).</summary>
    public record Shot(string Id, string Camera, double TakenMs, double? Fraction, string Size = "");

    /// <summary>What a burst is, as a grouping's Same burst line says (docs/plans/executed/26-PLAN-grouping-sets.md;
    /// web/groupings.js groupingBurstRule): shots at most `Seconds` apart; of one picture size and one camera when those
    /// are on; shots without a fraction of a second in one whole second one burst when SameSecond is on.</summary>
    public sealed record Rule(double Seconds = 0.2, bool SameSize = true, bool SameCamera = true, bool SameSecond = true)
    {
        public const double Least = 0.01, Most = 60;
        public static readonly Rule Default = new();

        /// <summary>A Same burst line's rule (or a request's: the same fields); a field not there or not right is its default.</summary>
        public static Rule Of(JsonNode? o)
        {
            var s = o?["seconds"] is JsonValue v && v.TryGetValue<double>(out var d) && d > 0 ? Math.Clamp(d, Least, Most) : Default.Seconds;
            static bool On(JsonNode? n) => n?.GetValueKind() != System.Text.Json.JsonValueKind.False;
            return new Rule(s, On(o?["sameSize"]), On(o?["sameCamera"]), On(o?["sameSecond"]));
        }
    }

    public static List<List<string>> Find(IEnumerable<Shot> shots, Rule rule)
    {
        var bursts = new List<List<string>>();
        foreach (var camera in shots.GroupBy(s => (rule.SameCamera ? s.Camera : "") + "|" + (rule.SameSize ? s.Size : ""), StringComparer.OrdinalIgnoreCase))
        {
            var order = camera.OrderBy(At).ThenBy(s => s.Id, StringComparer.OrdinalIgnoreCase).ToList();
            var run = new List<string>();
            for (var i = 0; i < order.Count; i++)
            {
                if (i > 0 && !Joins(order[i - 1], order[i], rule.Seconds, rule.SameSecond))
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
    public static List<List<string>> Of(IReadOnlyList<string> ids, Rule rule)
    {
        var props = Library.Props(ids, [Taken, Make, Model, SubSec.Name, Width, Height]);
        var shots = new List<Shot>();
        foreach (var id in ids)
        {
            if (props[id] is not JsonObject p || Raw(p, Taken) is not { } taken) continue;
            // Windows' date taken has the fraction in it when the file has one, but cannot tell none from .000: the
            // whole second from it, the fraction (and whether there is one) from SubSec.
            var size = Raw(p, Width) is { } w && Raw(p, Height) is { } h ? $"{Math.Min(w, h)}x{Math.Max(w, h)}" : "";
            shots.Add(new Shot(id, $"{Shown(p, Make)}|{Shown(p, Model)}", Math.Floor(taken / 1000) * 1000, Raw(p, SubSec.Name), size));
        }
        return Find(shots, rule);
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
