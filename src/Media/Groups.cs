using System.Text.Json.Nodes;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// A picture's group as a location of its own (docs/plans/12-PLAN-accompanying-images.md 3.3): `group:&lt;path&gt;`, the
/// files in the picture's folder with the same name before the extension (other formats, the RAW, sidecars), listed
/// as the folder cache lists a folder. Run off the window's thread.
/// </summary>
static class Groups
{
    public const string Prefix = "group:";

    public static bool Handles(string location) => location.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The picture a group's location is of.</summary>
    public static string PathOf(string location) => location[Prefix.Length..];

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
            var files = Files(path);
            var entries = new JsonArray();
            foreach (var f in files) entries.Add(ShellListing.DiskEntry(new FileInfo(f)));
            var stem = Path.GetFileNameWithoutExtension(path);
            return (entries, $"{stem} ({files.Count} file{(files.Count == 1 ? "" : "s")})", files.Count == 0 ? "The picture is not there any more." : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ([], Path.GetFileName(path), ex.Message); }
    }
}
