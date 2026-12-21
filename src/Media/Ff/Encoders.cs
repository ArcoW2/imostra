using FFmpeg.AutoGen;
using static FFmpeg.AutoGen.ffmpeg;

namespace Imostra.Media.Ff;

/// <summary>
/// The H.264 encoder for the page (docs/plans/executed/28-PLAN-ffmpeg.md 3.8): OpenH264, or, when the setting asks for it, the
/// graphics card's (NVENC, Quick Sync, AMF, the first that opens), else OpenH264. Not x264 (GPL) and not Windows'
/// (Media Foundation).
/// </summary>
static unsafe class Encoders
{
    public sealed record Choice(string Name, string PixelFormat, AVPixelFormat Format);

    public static readonly Choice Software = new("libopenh264", "yuv420p", AVPixelFormat.AV_PIX_FMT_YUV420P);
    static readonly Choice[] Cards =
    [
        new("h264_nvenc", "nv12", AVPixelFormat.AV_PIX_FMT_NV12),
        new("h264_qsv", "nv12", AVPixelFormat.AV_PIX_FMT_NV12),
        new("h264_amf", "nv12", AVPixelFormat.AV_PIX_FMT_NV12),
    ];

    /// <summary>The setting videoEncoderCard: the graphics card's encoder when it has one. Read once a session.</summary>
    static readonly Lazy<bool> useCard = new(() =>
    {
        try
        {
            return Frame.SettingsFile.Load(Frame.AppHost.DataDir)["values"]?["videoEncoderCard"] is System.Text.Json.Nodes.JsonValue v
                && v.TryGetValue<bool>(out var on) && on;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return false; }
    });
    static bool UseCard => useCard.Value;

    static Choice? card;
    static bool tried;
    static readonly object gate = new();

    /// <summary>The encoder to use now: the card's when the setting asks for it and one opened (tried once a
    /// session), else OpenH264.</summary>
    public static Choice Choose() => UseCard ? Card() ?? Software : Software;

    /// <summary>The graphics card's encoder, the first that opens (tried once a session); null when none does.</summary>
    internal static Choice? Card()
    {
        lock (gate)
        {
            if (!tried)
            {
                tried = true;
                foreach (var c in Cards)
                {
                    try
                    {
                        var context = Open(c, 640, 360, Ff.Rational(25, 1), 1_000_000);
                        avcodec_free_context(&context);
                        card = c;
                        break;
                    }
                    catch (InvalidDataException) { }
                }
            }
            return card;
        }
    }

    /// <summary>An encoder opened for `width` x `height` at `rate` frames a second, `bitrate` bits a second, time in
    /// 90 kHz ticks, no B frames.</summary>
    public static AVCodecContext* Open(Choice choice, int width, int height, AVRational rate, long bitrate)
    {
        var codec = avcodec_find_encoder_by_name(choice.Name);
        if (codec is null) throw new InvalidDataException($"no encoder {choice.Name}");
        var c = avcodec_alloc_context3(codec);
        try
        {
            c->width = width;
            c->height = height;
            c->pix_fmt = choice.Format;
            c->time_base = Ff.Rational(1, Mts.MpegTs.Ticks);
            c->framerate = rate;
            c->sample_aspect_ratio = Ff.Rational(1, 1);
            c->bit_rate = bitrate;
            c->gop_size = 1000;   // a piece is one run from its key frame: chosen, not measured
            c->max_b_frames = 0;
            if (choice == Software)
            {
                av_opt_set(c->priv_data, "profile", "constrained_baseline", 0);
                av_opt_set(c->priv_data, "rc_mode", "bitrate", 0);
            }
            else av_opt_set(c->priv_data, "bf", "0", 0);
            Ff.Check(avcodec_open2(c, codec, null), $"encoder {choice.Name}");
            return c;
        }
        catch
        {
            avcodec_free_context(&c);
            throw;
        }
    }
}
