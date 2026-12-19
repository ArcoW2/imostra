namespace Imostra.Media.Dvd;

/// <summary>
/// A still menu's picture (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7): a still cell has video and subpictures but no
/// sound, one picture shown for a while. Its MPEG-2 video is taken out of the program stream here and decoded by
/// libavcodec (docs/plans/executed/28-PLAN-ffmpeg.md 3.4), the first picture kept, as JPEG, shown by the page as a picture.
/// </summary>
static class Still
{
    /// <summary>The first picture of the MPEG-2 video in `vob` (a program stream), as JPEG; null when there is none or
    /// no decoder.</summary>
    public static byte[]? Frame(Stream vob, int maxBytes = 4 << 20) => Ff.Ff.Started ? FrameOf(Video(vob, maxBytes)) : null;

    /// <summary>The first picture of an MPEG-2 video elementary stream (a Blu-ray still menu's, taken out of its
    /// transport stream), as JPEG; null when there is none or no decoder.</summary>
    public static byte[]? FrameOf(byte[] es) => Ff.Pictures.Mpeg2(es);

    // The video packets' payloads (stream 0xE0) one after another.
    static byte[] Video(Stream vob, int max)
    {
        var es = new MemoryStream();
        var b = new byte[2048];
        vob.Position = 0;
        while (es.Length < max && vob.ReadAtLeast(b, 2048, false) == 2048)
        {
            if (b[0] != 0 || b[1] != 0 || b[2] != 1 || b[3] != 0xba) continue;
            var at = 14 + (b[13] & 7);
            while (at + 9 <= 2048 && b[at] == 0 && b[at + 1] == 0 && b[at + 2] == 1)
            {
                var length = b[at + 4] << 8 | b[at + 5];
                if (b[at + 3] == 0xe0)
                {
                    var data = at + 9 + b[at + 8];
                    var end = Math.Min(2048, at + 6 + length);
                    if (data < end) es.Write(b, data, end - data);
                }
                at += 6 + length;
            }
        }
        return es.ToArray();
    }
}
