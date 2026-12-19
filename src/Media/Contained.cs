using System.Collections.Concurrent;
using Imostra.Frame.Shell;
using Imostra.Media.Disc;

namespace Imostra.Media;

/// <summary>
/// A file inside a container (an archive or a disc image shown as a folder, docs/plans/executed/27-PLAN-iso-and-dvd.md 3.3): its
/// path is the container's plus the path inside it, which is no file on disk. A file in a disc image is read in place
/// (OpenRead: a stretch of the image); everything that needs a file on disk (a picture decoded, a thumbnail, a file in
/// an archive) gets a copy extracted once a session (Local). Off the window's thread.
/// </summary>
static class Contained
{
    /// <summary>Whether a path is a file inside a container.</summary>
    public static bool Is(string path) => Archives.Inside(path);

    /// <summary>A file inside a disc image as a seekable stream read in place; null for anything else.</summary>
    public static Stream? OpenRead(string path) => DiscImages.OpenRead(path);

    // The copies made this session, by path inside; deleted with the other extractions at the end (Archives.CleanUp).
    static readonly ConcurrentDictionary<string, Lazy<Task<string?>>> copies = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The path of a copy of a file inside a container, extracted the first time (once however many ask);
    /// null when it could not be. A path that is no file inside a container comes back as it is.</summary>
    public static Task<string?> Local(string path)
    {
        if (!Is(path)) return Task.FromResult<string?>(path);
        var lazy = copies.GetOrAdd(path, p => new Lazy<Task<string?>>(() => Extract(p)));
        var task = lazy.Value;
        // One that failed is tried again next time.
        _ = task.ContinueWith(t => { if (t.Result is null) copies.TryRemove(new KeyValuePair<string, Lazy<Task<string?>>>(path, lazy)); },
            TaskContinuationOptions.ExecuteSynchronously);
        return task;
    }

    /// <summary>The same, waited for (on a thread that may wait: a reading worker, an STA thread).</summary>
    public static string? LocalNow(string path) => Local(path).GetAwaiter().GetResult();

    // A disc image's file copied by Imostra's reader; any other through Foldex's extraction (the shell or 7-Zip, an
    // STA thread), kept under a key of its own so no preview lets it go.
    static Task<string?> Extract(string path) => DiscImages.Split(path) is { } inImage
        ? Task.Run(() =>
        {
            var dir = Path.Combine(Path.GetTempPath(), "foldex-archive", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var target = Path.Combine(dir, Path.GetFileName(inImage.Inside));
            return DiscImages.Extract(inImage.Image, inImage.Inside, target) ? target : null;
        })
        : StaWorker.Once("contained", () => Archives.Extract(path, "contained:" + path));
}
