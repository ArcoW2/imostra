using System.Text.Json.Nodes;
using Imostra.Media.Ff;

namespace Imostra.Media;

/// <summary>
/// Converting a sound or video file (docs/plans/executed/30-PLAN-convert-sound-video.md 3.3 to 3.6): the source opened (a file, a
/// DVD's main title or a title of it, a MIDI file rendered), written by <see cref="Ff.FileWriter"/> to a temporary name in the
/// destination's folder, then moved to its name (a file it replaces to the Recycle Bin first), its dates as the
/// source's. A run stopped or failed leaves no file behind. Off the window thread.
/// </summary>
static class MediaConverting
{
    public sealed record How(Ff.FileWriter.Settings Settings, bool DatesNow);

    static double D(JsonNode? n) => n is JsonValue v ? v.TryGetValue<double>(out var x) ? x : v.TryGetValue<int>(out var i) ? i : 0 : 0;
    static string? S(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;
    static bool B(JsonNode? n, bool d = false) => n is JsonValue v && v.TryGetValue<bool>(out var b) ? b : d;

    /// <summary>The dialog's settings: { type, datesNow, media: { video: { on, coder, kbps, crf, longSide, fps,
    /// deinterlace }, sound: { on, coder, kbps, sampleRate, channels, track }, from, to, tags } }.</summary>
    public static How From(JsonObject o)
    {
        var m = o["media"] as JsonObject ?? new JsonObject();
        var v = m["video"] as JsonObject ?? new JsonObject();
        var a = m["sound"] as JsonObject ?? new JsonObject();
        return new How(new Ff.FileWriter.Settings
        {
            Container = S(o["type"]) ?? "mp4",
            VideoOn = B(v["on"]),
            VideoCoder = S(v["coder"]),
            VideoKbps = (int)Math.Max(0, D(v["kbps"])),
            Crf = v["crf"] is JsonValue c && c.TryGetValue<double>(out var crf) ? (int)crf : null,
            LongSide = (int)Math.Max(0, D(v["longSide"])),
            Fps = Math.Max(0, D(v["fps"])),
            Deinterlace = B(v["deinterlace"], true),
            SoundOn = B(a["on"]),
            SoundCoder = S(a["coder"]),
            SoundKbps = (int)Math.Max(0, D(a["kbps"])),
            SampleRate = (int)Math.Max(0, D(a["sampleRate"])),
            Channels = (int)Math.Clamp(D(a["channels"]), 0, 8),
            Track = (int)Math.Clamp(D(a["track"]), 0, 8),
            From = Math.Max(0, D(m["from"])),
            To = Math.Max(0, D(m["to"])),
            Tags = B(m["tags"], true),
        }, B(o["datesNow"]));
    }

    /// <summary>The source as ffmpeg reads it: a DVD folder or image its longest title, a DVD's title path its title,
    /// a MIDI file its sound, any other file itself.</summary>
    public static Input Open(string source)
    {
        if (Midi.Is(source))
        {
            var font = Midi.SoundFont() ?? throw new InvalidDataException("no SoundFont for MIDI files: choose one in the settings (Media > Files)");
            return Input.Of(new MemoryStream(Midi.Wav(source, font), false), "midi.wav");
        }
        // A Blu-ray: its longest playlist, its clips one after the other (whole: a clip's in and out points not cut).
        if (Bluray.Bd.Is(source) && Bluray.Bd.Root(source) is var bd && Bluray.Bd.Read(bd)?.Playlists.Values.MaxBy(p => p.Seconds) is { } list)
        {
            var clips = list.Items.Select(i => Bluray.Bd.Open(bd, @"STREAM\" + i.Clip + ".m2ts")).ToList();
            if (clips.Count == 0 || clips.Any(c => c is null))
            {
                foreach (var c in clips) c?.Dispose();
                throw new InvalidDataException("the Blu-ray's clips cannot be read");
            }
            return Input.Of(new Dvd.Disc.Joined([.. clips.Select(c => (c!, 0L, c!.Length))]), "video.m2ts");
        }
        if (Dvd.Disc.Is(source) && Dvd.Disc.Read(source) is { } info && info.Titles.MaxBy(t => t.Duration) is { } main)
            return Input.Of(Dvd.Disc.OpenTitle(source, main.Number) ?? throw new InvalidDataException("the DVD's title cannot be read"), "video.vob");
        return Input.Of(Dvd.Disc.OpenVirtual(source) ?? Contained.OpenRead(source) ?? File.OpenRead(source), Path.GetFileName(source));
    }

    /// <summary>One file written to its destination as `how` says; `progress` gets the part done (0 to 1).</summary>
    public static Converting.Done Write(Converting.Job job, How how, Action<double>? progress, CancellationToken cancel)
    {
        var dest = job.Dest;
        var folder = Path.GetDirectoryName(dest) ?? throw new ArgumentException("no folder", nameof(job));
        DateTime created, modified;
        try
        {
            Directory.CreateDirectory(folder);
            var dir = Directory.Exists(job.Source);
            created = dir ? Directory.GetCreationTimeUtc(job.Source) : File.GetCreationTimeUtc(job.Source);
            modified = dir ? Directory.GetLastWriteTimeUtc(job.Source) : File.GetLastWriteTimeUtc(job.Source);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return new Converting.Done([], null, ex.Message); }
        if (!job.Replace && File.Exists(dest)) return new Converting.Done([], null, $"{Path.GetFileName(dest)} is there already");
        if (!Ff.Ff.Started) return new Converting.Done([], null, "ffmpeg's libraries are not there");
        var temp = Path.Combine(folder, $"~imostra-{Guid.NewGuid():N}.tmp");
        try
        {
            Ff.FileWriter.Write(Open(job.Source), temp, how.Settings, progress, cancel);
            if (File.Exists(dest))
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(dest, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            File.Move(temp, dest);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OperationCanceledException or ArgumentException)
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return new Converting.Done([], null, ex is OperationCanceledException ? "stopped: nothing written" : ex.Message);
        }
        string? note = null;
        if (!how.DatesNow)
            try
            {
                File.SetCreationTimeUtc(dest, created);
                File.SetLastWriteTimeUtc(dest, modified);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { note = $"its dates: {ex.Message}"; }
        return new Converting.Done([dest], note, null);
    }

    /// <summary>What the build writes, for the dialog: { containers: [{ name, title, ext, exts, audio, video,
    /// defaultAudio, defaultVideo }], coders: [{ name, title, video, crf, lossless }] }, or { why } without ffmpeg.</summary>
    public static JsonObject Types()
    {
        if (!Ff.Ff.Started) return new JsonObject { ["why"] = "ffmpeg's libraries are not there" };
        var f = Ff.FileWriter.Available;
        static JsonArray Strings(IEnumerable<string> s) => new([.. s.Select(x => (JsonNode)x)]);
        return new JsonObject
        {
            ["containers"] = new JsonArray([.. f.Containers.Select(c => (JsonNode)new JsonObject
            {
                ["name"] = c.Name, ["title"] = c.Title, ["ext"] = c.Exts[0], ["exts"] = Strings(c.Exts), ["audio"] = Strings(c.Audio),
                ["video"] = Strings(c.Video), ["defaultAudio"] = c.DefaultAudio, ["defaultVideo"] = c.DefaultVideo,
            })]),
            ["coders"] = new JsonArray([.. f.Coders.Select(c => (JsonNode)new JsonObject
            {
                ["name"] = c.Name, ["title"] = c.Title, ["video"] = c.Video, ["crf"] = c.Crf, ["lossless"] = c.Lossless,
            })]),
        };
    }
}
