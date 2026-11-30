using System.Text.Json.Nodes;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// A picture's group as a location of its own (docs/plans/executed/12-PLAN-accompanying-images.md 3.3): `group:&lt;path&gt;`, the
/// files in the picture's folder with the same name before the extension (other formats, the RAW, sidecars), listed
/// as the folder cache lists a folder. Run off the window's thread.
/// </summary>
static class Groups
{
    public const string Prefix = "group:", BurstPrefix = "burst:";

    public static bool Handles(string location) => location.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || IsBurst(location);

    static bool IsBurst(string location) => location.StartsWith(BurstPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The picture a group's location is of.</summary>
    public static string PathOf(string location) => location[(IsBurst(location) ? BurstPrefix : Prefix).Length..];

    /// <summary>The burst settings the page gave last (Settings > Media > Files), for a `burst:` location.</summary>
    public static (double Seconds, bool SameSecond) BurstSettings { get; set; } = (0.2, true);

    // A burst's files: each shot's same-name files, the shots in the order taken; the picture's group when in no burst.
    static (IReadOnlyList<string> Files, bool Burst) BurstFiles(string path)
    {
        var folder = Path.GetDirectoryName(path);
        if (folder is null || !Directory.Exists(folder)) return ([], false);
        var stem = Path.GetFileNameWithoutExtension(path);
        var (seconds, same) = BurstSettings;
        var burst = Bursts.Of(Bursts.Pictures(folder), seconds, same)
            .FirstOrDefault(b => b.Any(id => string.Equals(Path.GetFileNameWithoutExtension(id), stem, StringComparison.OrdinalIgnoreCase)));
        return burst is null ? (Files(path), false) : (burst.SelectMany(Files).ToList(), true);
    }

    /// <summary>The files of the picture's group, the picture first known: same folder, same stem, any extension.</summary>
    public static IReadOnlyList<string> Files(string path)
    {
        var folder = Path.GetDirectoryName(path);
        var stem = Path.GetFileNameWithoutExtension(path);
        if (folder is null || !Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder, stem + ".*", new EnumerationOptions { IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = 0 })
            .Where(f => string.Equals(Path.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The group's listing: its files' entries as a folder's listing gives them, and its name for the pane's
    /// head ("PICT3791 (3 files)").</summary>
    public static (JsonArray Entries, string Name, string? Error) List(string location)
    {
        var path = PathOf(location);
        try
        {
            var (files, burst) = IsBurst(location) ? BurstFiles(path) : (Files(path), false);
            var entries = new JsonArray();
            foreach (var f in files) entries.Add(ShellListing.DiskEntry(new FileInfo(f)));
            var stem = Path.GetFileNameWithoutExtension(path);
            return (entries, $"{(burst ? "Burst of " : "")}{stem} ({files.Count} file{(files.Count == 1 ? "" : "s")})", files.Count == 0 ? "The picture is not there any more." : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ([], Path.GetFileName(path), ex.Message); }
    }
}
