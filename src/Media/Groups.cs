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

    // `group:<picture>|<set>` (docs/plans/executed/26-PLAN-grouping-sets.md 3.9): the stack the pane's grouping set makes of the
    // picture; `burst:` with bursts as one stack. Without `|<set>` (a location kept from before): its files of its name.
    static (string Path, string? Set) Parts(string location)
    {
        var rest = location[(IsBurst(location) ? BurstPrefix : Prefix).Length..];
        var bar = rest.IndexOf('|');
        return bar < 0 ? (rest, null) : (rest[..bar], rest[(bar + 1)..]);
    }

    /// <summary>The picture a group's location is of.</summary>
    public static string PathOf(string location) => Parts(location).Path;

    // The files of the stack the set makes of the picture's folder that holds the picture, each with the files of its
    // name that are no pictures (sidecars); whether a Same burst line made it. In no stack: its files of its name.
    static (IReadOnlyList<string> Files, bool Burst) StackFiles(string path, string setName, bool bursts)
    {
        var folder = Path.GetDirectoryName(path);
        if (folder is null || !Directory.Exists(folder)) return ([], false);
        var all = Groupings.Load(Frame.AppHost.DataDir, Path.Combine(Frame.AppHost.DefaultsDir, Groupings.Name));
        var set = setName.Length == 0 ? null : Groupings.SetOf(all, setName);
        if (set is null) return (Files(path), false);
        var files = Directory.EnumerateFiles(folder, "*", new EnumerationOptions { IgnoreInaccessible = true })
            .Where(f => MediaTypes.Of(f) != MediaTypes.Kind.None).Order(StringComparer.OrdinalIgnoreCase).ToList();
        // The bursts by each rule of the set's Same burst lines (their own seconds, camera, size).
        var burstAt = new Dictionary<(Bursts.Rule, string), (int, int)>();
        if (bursts)
        {
            var pictures = Groupings.BurstPictures(set, files);
            foreach (var rule in Groupings.BurstRules(set))
            {
                var found = Bursts.Of(pictures, rule);
                for (var n = 0; n < found.Count; n++)
                    for (var at = 0; at < found[n].Count; at++) burstAt[(rule, found[n][at].ToLowerInvariant())] = (n, at);
            }
        }
        var stack = Groupings.Stacks(set, files, (id, rule) => burstAt.TryGetValue((rule, id.ToLowerInvariant()), out var b) ? b : null, bursts)
            .FirstOrDefault(st => string.Equals(st.Face, path, StringComparison.OrdinalIgnoreCase)
                || st.Behind.Any(b => string.Equals(b, path, StringComparison.OrdinalIgnoreCase)));
        if (stack is null) return (Files(path), false);
        var inStack = new HashSet<string>([stack.Face, .. stack.Behind], StringComparer.OrdinalIgnoreCase);
        var members = inStack.SelectMany(f => Files(f).Where(x => inStack.Contains(x) || MediaTypes.Of(x) == MediaTypes.Kind.None))
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        return (members, stack.Shots > 0);
    }

    // A burst's files (a `burst:` location kept from before grouping sets): each shot's same-name files, the shots in
    // the order taken, by the default rule; the picture's group when in no burst.
    static (IReadOnlyList<string> Files, bool Burst) BurstFiles(string path)
    {
        var folder = Path.GetDirectoryName(path);
        if (folder is null || !Directory.Exists(folder)) return ([], false);
        var stem = Path.GetFileNameWithoutExtension(path);
        var burst = Bursts.Of(Bursts.Pictures(folder), Bursts.Rule.Default)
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
        // A file inside a disc image or a 7-Zip archive (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.3): its same-stem files from
        // the container's own listing; no folder on disk to look in.
        if (Contained.Is(path) && Archives.ArchiveOf(path) is { } archive && !Archives.ByShell(archive))
        {
            var stem = Path.GetFileNameWithoutExtension(path);
            var (all, error, _) = Archives.ListBySevenZip(Path.GetDirectoryName(path)!, false, false);
            var own = new JsonArray(all.OfType<JsonObject>().Where(e => e["folder"]?.GetValue<bool>() != true
                && string.Equals(Path.GetFileNameWithoutExtension(e["name"]!.GetValue<string>()), stem, StringComparison.OrdinalIgnoreCase))
                .Select(e => (JsonNode)e.DeepClone()).ToArray());
            return (own, $"{stem} ({own.Count} file{(own.Count == 1 ? "" : "s")})", error ?? (own.Count == 0 ? "The picture is not there any more." : null));
        }
        try
        {
            var set = Parts(location).Set;
            var (files, burst) = set is not null ? StackFiles(path, set, IsBurst(location)) : IsBurst(location) ? BurstFiles(path) : (Files(path), false);
            var entries = new JsonArray();
            foreach (var f in files) entries.Add(ShellListing.DiskEntry(new FileInfo(f)));
            var stem = Path.GetFileNameWithoutExtension(path);
            return (entries, $"{(burst ? "Burst of " : "")}{stem} ({files.Count} file{(files.Count == 1 ? "" : "s")})", files.Count == 0 ? "The picture is not there any more." : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return ([], Path.GetFileName(path), ex.Message); }
    }
}
