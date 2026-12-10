using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// A folder's shots (docs/plans/20-PLAN-duplicate-engine.md 3.10): where its RAWs are beside its JPEGs (the layout) and
/// which of a shot's files remain. Not the engine's choice but its input: per folder, kept in the media store and
/// inherited by its subfolders (<see cref="DupeFolders"/>), else the default from the settings, the layout found by
/// looking. And Same shot (3.1): when a RAW and a picture are one shot.
/// </summary>
static class DupeShots
{
    public enum Layout { Mixed, Subfolder, Parallel }

    public enum Keep { Both, Raw, Picture }

    /// <summary>A folder's choice: its layout (with the subfolder's name, or the picture and RAW base folders of a
    /// parallel tree) and what remains of a shot.</summary>
    public sealed record Choice(Layout Layout, Keep Keep, string Subfolder = "", string PictureBase = "", string RawBase = "")
    {
        public static readonly Choice Mixed = new(Layout.Mixed, Keep.Both);

        /// <summary>The folders where the RAWs of the pictures in `folder` are: the folder itself always (a RAW beside its
        /// JPEG is a shot in every layout), and the place the layout names.</summary>
        public IReadOnlyList<string> RawFolders(string folder)
        {
            var list = new List<string> { folder };
            if (Layout == Layout.Subfolder && Subfolder.Length > 0) list.Add(Path.Combine(folder, Subfolder));
            if (Layout == Layout.Parallel && Under(folder, PictureBase) is { } rel) list.Add(Path.Join(RawBase, rel));
            return list;
        }

        public JsonObject ToJson() => new()
        {
            ["layout"] = Layout.ToString().ToLowerInvariant(), ["keep"] = Keep.ToString().ToLowerInvariant(),
            ["subfolder"] = Subfolder, ["pictureBase"] = PictureBase, ["rawBase"] = RawBase,
        };

        public static Choice? From(JsonNode? o) =>
            o is JsonObject j && Enum.TryParse<Layout>(j["layout"]?.ToString(), true, out var layout) && Enum.TryParse<Keep>(j["keep"]?.ToString(), true, out var keep)
                ? new Choice(layout, keep, j["subfolder"]?.ToString() ?? "", j["pictureBase"]?.ToString() ?? "", j["rawBase"]?.ToString() ?? "")
                : null;
    }

    /// <summary>`folder`'s path below `root` ("" for root itself), or null when it is not under it.</summary>
    internal static string? Under(string folder, string root)
    {
        if (root.Length == 0) return null;
        var f = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        var r = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        if (string.Equals(f, r, StringComparison.OrdinalIgnoreCase)) return "";
        return f.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? f[(r.Length + 1)..] : null;
    }

    // ---------- The settings' default ----------

    /// <summary>The names a folder's RAW subfolder may have (Settings > Duplicates), tried in order.</summary>
    public static IReadOnlyList<string> SubfolderNames { get; private set; } = [".RAW", "RAW"];

    /// <summary>The base folder pairs of parallel trees: pictures under the first, their RAWs at the same path under the second.</summary>
    public static IReadOnlyList<(string Pictures, string Raws)> Bases { get; private set; } = [];

    /// <summary>What remains of a shot by default.</summary>
    public static Keep DefaultKeep { get; private set; } = Keep.Both;

    public static void Configure(JsonNode? values)
    {
        SubfolderNames = (values?["rawSubfolders"]?.ToString() ?? ".RAW; RAW").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Bases = Pairs(values?["rawBases"]?.ToString() ?? "");
        DefaultKeep = Enum.TryParse<Keep>(values?["rawKeep"]?.ToString(), true, out var k) ? k : Keep.Both;
    }

    /// <summary>"D:\Photos&gt;E:\Raw|F:\Pics&gt;G:\Raw": the pairs ('|' and '&gt;' are never in a path).</summary>
    internal static List<(string, string)> Pairs(string text) =>
        text.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split('>', StringSplitOptions.TrimEntries)).Where(p => p.Length == 2 && p[0].Length > 0 && p[1].Length > 0)
            .Select(p => (p[0], p[1])).ToList();

    /// <summary>The default for a folder without a choice of its own: a subfolder by one of the settings' names when it
    /// is there, else a parallel tree when the folder is under a base pair's picture folder, else mixed; what remains
    /// as the settings say. Looks at the disk: off the window's thread.</summary>
    public static Choice Default(string folder)
    {
        foreach (var name in SubfolderNames)
            if (Directory.Exists(Path.Combine(folder, name))) return new Choice(Layout.Subfolder, DefaultKeep, name);
        foreach (var (pictures, raws) in Bases)
            if (Under(folder, pictures) is not null) return new Choice(Layout.Parallel, DefaultKeep, "", pictures, raws);
        return Choice.Mixed with { Keep = DefaultKeep };
    }

    // ---------- Same shot ----------

    /// <summary>How a RAW and a picture (not a RAW) are one shot (3.1), or null: the same name in one folder; the same
    /// name where the picture folder's layout puts its RAWs; or a picture developed later under another name, with the
    /// RAW's date taken (with the fraction of a second) and camera, and its hashes within <see cref="DupeScale.ShotP"/>
    /// and <see cref="DupeScale.ShotD"/> of the RAW's.</summary>
    public static string? ShotBy(DupeFile a, DupeFile b, Choice? layout, int p, int d)
    {
        if (a.IsRaw == b.IsRaw) return null;
        var (raw, picture) = a.IsRaw ? (a, b) : (b, a);
        if (MediaTypes.Of(picture.Path) != MediaTypes.Kind.Image) return null;
        if (string.Equals(raw.Stem, picture.Stem, StringComparison.OrdinalIgnoreCase))
        {
            if (string.Equals(raw.Folder, picture.Folder, StringComparison.OrdinalIgnoreCase)) return "the name";
            if (layout is not null && layout.RawFolders(picture.Folder).Skip(1).Any(f => string.Equals(Path.GetFullPath(f), Path.GetFullPath(raw.Folder), StringComparison.OrdinalIgnoreCase)))
                return "the name, in the folder's layout";
        }
        if (raw.Info.TakenAt is { } tr && picture.Info.TakenAt is { } tp && Math.Abs((tr - tp).TotalMilliseconds) < 1
            && raw.Info.Has(SubSec.Name) == picture.Info.Has(SubSec.Name)
            && raw.Info.Camera is { } cr && string.Equals(cr, picture.Info.Camera, StringComparison.OrdinalIgnoreCase)
            && p <= DupeScale.ShotP && d <= DupeScale.ShotD)
            return "the date taken and camera";
        return null;
    }
}
