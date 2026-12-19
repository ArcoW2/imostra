using System.Drawing;
using Imostra.Media.Ff;

namespace Imostra.Media;

/// <summary>
/// A video's picture made by Imostra where there is no thumbnail for it. On disk (docs/plans/executed/23-PLAN-open-from-explorer.md
/// 3.3): Windows' video thumbnails come from the property handler of the file's extension, so a video under an own
/// extension (or one Windows has no handler for) gets none. On a media server (docs/plans/executed/22-PLAN-media-server.md 3.3):
/// the server gives none, so the video is opened from its address. ffmpeg opens it by its content
/// (docs/plans/executed/28-PLAN-ffmpeg.md 3.4); a frame 4 to 6 seconds into it (a shorter video: near its middle frame) is made
/// `size` on its long side, its pixels square. Off the window's thread.
/// </summary>
static class VideoFrame
{
    /// <summary>The frame of a video on disk.</summary>
    public static Bitmap? Make(string path, int size) =>
        Ff.Ff.Started ? Pictures.Frame(() => Input.Of(File.OpenRead(path)), size) : null;

    /// <summary>The frame of a video at an http address (a media server's item): ffmpeg reads only the ranges it
    /// needs.</summary>
    public static Bitmap? Make(Uri url, int size) =>
        Ff.Ff.Started ? Pictures.Frame(() => Input.Of(url.AbsoluteUri), size) : null;

    /// <summary>The frame of a video read from a stream (a VOB inside a disc image, docs/plans/executed/27-PLAN-iso-and-dvd.md
    /// 3.4); `name` is not needed (the content says the container) and kept for the callers. The stream is disposed.</summary>
    public static Bitmap? Make(Stream video, string name, int size) =>
        Ff.Ff.Started ? Pictures.Frame(() => Input.Of(video), size) : null;

    /// <summary>Where the frame is taken, in 100 ns: 5 seconds in, or the middle of a shorter video (0: its length
    /// not known, the first frame); the first frame within a fifth of that either way is taken.</summary>
    internal static long At(long length) => length <= 0 ? 0 : Math.Min(length / 2, Into);
    const long Into = 50_000_000;   // 5 seconds
}
