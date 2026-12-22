using System.Text.Json.Nodes;
using Imostra.Frame;

namespace Imostra.Media;

/// <summary>Deleting what full screen shows (docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.2, 3.6): the files with the
/// sidecars that are theirs alone, a video let go of first, through Windows' file operation as a pane's Delete runs it.</summary>
static class Deleting
{
    /// <summary>`ids` and their sidecars: the files of the same folder and name (before the extension) that are no media
    /// files, when no media file of that name stays (then they are its: a JPEG deleted alone leaves its RAW's .xmp); a
    /// RAW's own .xmp always.</summary>
    public static List<string> WithSidecars(IReadOnlyList<string> ids)
    {
        var all = new List<string>(ids);
        var going = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        foreach (var id in ids)
        {
            var folder = Path.GetDirectoryName(id);
            var stem = Path.GetFileNameWithoutExtension(id);
            if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(stem)) continue;
            string[] same;
            try
            {
                same = Directory.GetFiles(folder, stem + ".*")
                    .Where(f => string.Equals(Path.GetFileNameWithoutExtension(f), stem, StringComparison.OrdinalIgnoreCase)).ToArray();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { continue; }
            // A RAW's .xmp is its own (RawOrientation.SidecarOf), also when its JPEG stays.
            if (RawOrientation.IsRaw(id) && same.FirstOrDefault(f => string.Equals(f, RawOrientation.SidecarOf(id), StringComparison.OrdinalIgnoreCase)) is { } xmp
                && going.Add(xmp)) all.Add(xmp);
            if (same.Any(f => MediaTypes.IsMedia(f) && !going.Contains(f))) continue;
            foreach (var f in same)
                if (!MediaTypes.IsMedia(f) && going.Add(f)) all.Add(f);
        }
        return all;
    }

    /// <summary>Deletes `ids` (to the Recycle Bin, or permanently) with their own sidecars, the question asked already;
    /// `owner` the window Windows' progress and errors show over. Answers { gone: the ids no longer there, error, aborted }.</summary>
    public static async Task<JsonObject> Run(AppHost app, IntPtr owner, IReadOnlyList<string> ids, bool permanent)
    {
        foreach (var id in ids) Ff.Transcoded.Forget(id);
        var files = await Task.Run(() => WithSidecars(ids));
        var op = app.FileOps.Start(permanent ? "deletePermanent" : "delete", files, null, owner, confirmed: true);
        await op.Completion.Task;
        var gone = await Task.Run(() => ids.Where(id => !File.Exists(id) && !Directory.Exists(id)).ToList());
        return new JsonObject
        {
            ["gone"] = new JsonArray([.. gone.Select(id => (JsonNode?)id)]),
            ["error"] = op.Error,
            ["aborted"] = op.Aborted,
        };
    }
}
