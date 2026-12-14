using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// Change date taken (docs/plans/16-PLAN-change-date-taken.md 3.3, 3.4): per file the new date taken the page worked
/// out, written one file after another on an STA thread of its own. A picture's or video's through Windows' property
/// store; a RAW's in its sidecar, or in the RAW itself (the setting, or the dialog's Write in the original files) by
/// the in-place writer; with Also change the other dates, the file's other dates moved by the same change (DateWriter).
/// The files' created and modified dates set to the new date taken as the checkmarks say, else kept as infoKeepDates
/// says. Every window told which files changed.
/// </summary>
static class DateChange
{
    /// <summary>One file: its path, the property its date taken is (System.Photo.DateTaken, System.Media.DateEncoded),
    /// its old and new date taken (ms since 1970) and the change on the clock (ms; differs from new minus old when a
    /// summer time change lies between).</summary>
    public sealed record Job(string Id, string Prop, double Old, double New, double Wall);

    /// <summary>What to write besides the date taken.</summary>
    public sealed record Options(bool Created, bool Modified, bool Others, bool Original, bool KeepDates, bool Sidecars);

    public static async Task<JsonObject> Run(AppHost app, JsonObject msg)
    {
        var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
        bool On(string name) => msg[name]?.GetValue<bool>() == true;
        var options = new Options(On("created"), On("modified"), On("others"), On("original"),
            values?["infoKeepDates"]?.GetValue<bool>() != false, !Sidecar.InRaw(values));
        var jobs = (msg["files"]?.AsArray() ?? []).OfType<JsonObject>().Select(o => new Job(o["id"]!.GetValue<string>(),
            o["prop"]?.GetValue<string>() ?? Sidecar.Taken, o["old"]!.GetValue<double>(), o["new"]!.GetValue<double>(),
            o["wall"]?.GetValue<double>() ?? o["new"]!.GetValue<double>() - o["old"]!.GetValue<double>())).ToList();
        var result = await StaWorker.Once("dates", () =>
        {
            var results = new JsonArray();
            foreach (var job in jobs)
            {
                var (error, note) = Do(job, options);
                results.Add(new JsonObject { ["id"] = job.Id, ["error"] = error, ["note"] = note });
                if (error is null) { Library.InfoWritten(job.Id); MediaServer.Bump(job.Id); }
            }
            return new JsonObject { ["results"] = results };
        });
        var changed = new JsonArray([.. result["results"]!.AsArray().OfType<JsonObject>().Where(r => r["error"] is null).Select(r => (JsonNode)r["id"]!.GetValue<string>())]);
        if (changed.Count > 0)
            foreach (var w in app.Windows.ToList())
                w.BeginInvoke(() => w.Tell(new JsonObject { ["event"] = "mediaChanged", ["ids"] = changed.DeepClone() }));
        return result;
    }

    /// <summary>One file changed: null, or why not (nothing changed then); a note when the date taken is changed but
    /// some of the rest is not.</summary>
    internal static (string? Error, string? Note) Do(Job job, Options o)
    {
        var path = job.Id;
        DateTime created, modified;
        try { (created, modified) = (File.GetCreationTimeUtc(path), File.GetLastWriteTimeUtc(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (ex.Message, null); }
        var wall = TimeSpan.FromMilliseconds(job.Wall);
        var instant = TimeSpan.FromMilliseconds(job.New - job.Old);
        var raw = RawOrientation.IsRaw(path);
        var toSidecar = raw && o.Sidecars && !o.Original;
        var sidecar = RawOrientation.SidecarOf(path);
        var notes = new List<string>();

        // What the in-place writer will move, read before anything is written (3.7).
        var target = toSidecar ? sidecar : path;
        List<DateWriter.Field> before = [];
        string? readError = null;
        if ((o.Others || raw && !toSidecar) && File.Exists(target)) (before, readError) = DateWriter.Read(target);

        // The date taken.
        string? error;
        if (toSidecar) error = Sidecar.Write(path, [new(Sidecar.Taken, job.New)]);
        else if (raw)
        {
            // In the RAW itself: Windows writes none; its EXIF date taken where it stands.
            error = readError ?? (!before.Any(IsTaken) ? "no date taken found in the RAW to change"
                : DateWriter.Write(path, before, wall, instant, k => o.Others || IsTaken(k)));
        }
        else error = InfoEdit.Write(path, new JsonObject { [job.Prop] = job.New }, keepDates: true);
        if (error is not null) return (error, null);

        // The other dates of the file (or of the RAW's sidecar), moved by the same change.
        if (o.Others && !raw || o.Others && toSidecar)
        {
            if (readError is not null) notes.Add($"other dates not changed: {readError}");
            else if (before.Count > 0 && DateWriter.Write(target, before, wall, instant, _ => true) is { } othersError)
                notes.Add($"other dates not changed: {othersError}");
        }

        // The file's own dates.
        try
        {
            var taken = DateTimeOffset.FromUnixTimeMilliseconds((long)job.New).UtcDateTime;
            if (o.Created) File.SetCreationTimeUtc(path, taken);
            else if (o.KeepDates) File.SetCreationTimeUtc(path, created);
            if (o.Modified) File.SetLastWriteTimeUtc(path, taken);
            else if (o.KeepDates) File.SetLastWriteTimeUtc(path, modified);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { notes.Add($"the file's dates not set: {ex.Message}"); }
        return (null, notes.Count > 0 ? string.Join("; ", notes) : null);
    }

    // The EXIF date taken (DateTimeOriginal), in any IFD.
    static bool IsTaken(DateWriter.Field f) => IsTaken(f.Key);
    static bool IsTaken(string key) => key.StartsWith("exif:", StringComparison.Ordinal) && key.EndsWith($":{DateWriter.DateTimeOriginal:x4}", StringComparison.Ordinal);
}
