using FFmpeg.AutoGen;
using Imostra.Media;
using Imostra.Media.Ff;
using Xunit;
using static FFmpeg.AutoGen.ffmpeg;

namespace Imostra.Tests;

/// <summary>ffmpeg's pipeline (docs/plans/executed/28-PLAN-ffmpeg.md 3.7) on short clips made here by libavformat: an MPEG-2
/// program stream (as a VOB, a camcorder's .MPG or .MOD), an MPEG-2 transport stream with AC-3 (a Blu-ray's or HDV
/// .m2ts) and DV in AVI (the DV tapes).</summary>
public sealed unsafe partial class FfTests : IDisposable
{
    const int Rate = 25, Seconds = 12;
    readonly string folder = Directory.CreateTempSubdirectory("imostra-ff-").FullName;

    // A test that failed may leave a session open: its folder then stays in the temp folder.
    public void Dispose()
    {
        try { Directory.Delete(folder, true); }
        catch (IOException) { }
    }

    public static TheoryData<string, string, AVCodecID, AVCodecID, int, int> Clips => new()
    {
        { "clip.mpg", "vob", AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_MP2, 720, 576 },
        { "clip.m2ts", "mpegts", AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_AC3, 720, 576 },
        { "clip.avi", "avi", AVCodecID.AV_CODEC_ID_DVVIDEO, AVCodecID.AV_CODEC_ID_PCM_S16LE, 720, 576 },
    };

    [Theory, MemberData(nameof(Clips))]
    public void AClipIsMadeIntoPiecesWithPictureAndSoundAlsoAfterASeek(string name, string container, AVCodecID video, AVCodecID audio, int w, int h)
    {
        Assert.True(Ff.Started);
        var path = Clip(name, container, video, audio, w, h);

        var t = Transcoded.Open(() => Input.Of(File.OpenRead(path)));

        Assert.Contains("avc1.", t.Mime);
        Assert.Contains("flac", t.Mime);
        Assert.Equal(576, t.Size.Height);
        Assert.InRange(t.Length, (Seconds - 1) * 90000L, (Seconds + 1) * 90000L);
        var (first, next) = t.Piece(0);
        Assert.Equal(2, Count(first, "moof"));            // picture and sound
        Assert.True(next is >= 10 * 90000L and < 10 * 90000L + 90000 / Rate, $"next {next}");   // the first frame from 10 s on
        var (second, end) = t.Piece(next!.Value);
        Assert.Equal(2, Count(second, "moof"));
        Assert.Null(end);

        // A piece asked out of order (winding back): read from a seek, the same piece.
        var (again, _) = t.Piece(0);
        var other = Transcoded.Open(() => Input.Of(File.OpenRead(path)));
        var (seeked, _) = other.Piece(next.Value);
        t.Release();
        other.Release();
        Assert.Equal(2, Count(again, "moof"));
        Assert.Equal(2, Count(seeked, "moof"));
        Assert.InRange(seeked.Length, second.Length * 9 / 10, second.Length * 11 / 10);
    }

    [Fact]
    public void AThumbnailIsTakenFromAVideoItsPixelsSquare()
    {
        var path = Clip("clip.avi", "avi", AVCodecID.AV_CODEC_ID_DVVIDEO, AVCodecID.AV_CODEC_ID_PCM_S16LE, 720, 576, aspect: (16, 15));

        using var frame = VideoFrame.Make(path, 192);

        Assert.NotNull(frame);
        Assert.Equal((192, 144), (frame.Width, frame.Height));   // 768 x 576 shown
    }

    [Fact]
    public void AStillMenusMpeg2PictureIsDecoded()
    {
        var path = Clip("still.m2v", "mpeg2video", AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_NONE, 720, 576, frames: 1);

        var jpeg = Media.Dvd.Still.FrameOf(File.ReadAllBytes(path));

        Assert.NotNull(jpeg);
        using var image = System.Drawing.Image.FromStream(new MemoryStream(jpeg));
        Assert.Equal((720, 576), (image.Width, image.Height));
    }

    [Fact]
    public void TheGraphicsCardsEncoderWhenThereIsOneMakesPiecesToo()
    {
        if (Encoders.Card() is not { } card) return;   // no such card here
        var path = Clip("clip.mpg", "vob", AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_MP2, 720, 576);

        var t = Transcoded.Open(() => Input.Of(File.OpenRead(path)), encoder: card);

        var (piece, _) = t.Piece(0);
        t.Release();
        Assert.Equal(2, Count(piece, "moof"));
    }

    [Fact]
    public void TheVideoTypesIncludeTheCamcordersAndTapes()
    {
        foreach (var ext in new[] { ".mod", ".tod", ".mpg", ".avi", ".dv", ".vob", ".mts", ".wmv" })
            Assert.Contains(ext, MediaTypes.VideoContainers);
    }

    static int Count(byte[] data, string box)
    {
        var n = 0;
        var b = System.Text.Encoding.ASCII.GetBytes(box);
        for (var i = 0; i + 4 <= data.Length; i++)
            if (data.AsSpan(i, 4).SequenceEqual(b)) n++;
        return n;
    }

    // A clip of `frames` frames (Seconds at Rate by default): a moving pattern, and a tone when `audio` is given.
    string Clip(string name, string container, AVCodecID video, AVCodecID audio, int w, int h, int frames = Seconds * Rate,
        (int, int)? aspect = null)
    {
        Assert.True(Ff.Started);
        var path = Path.Combine(folder, name);
        AVFormatContext* f = null;
        Check(avformat_alloc_output_context2(&f, null, container, path));
        var v = Encoder(video, c =>
        {
            c->width = w;
            c->height = h;
            c->pix_fmt = AVPixelFormat.AV_PIX_FMT_YUV420P;
            c->time_base = new AVRational { num = 1, den = Rate };
            c->framerate = new AVRational { num = Rate, den = 1 };
            c->gop_size = 12;
            c->bit_rate = 4_000_000;
            if (aspect is var (an, ad)) c->sample_aspect_ratio = new AVRational { num = an, den = ad };
        }, f);
        AVCodecContext* a = null;
        if (audio != AVCodecID.AV_CODEC_ID_NONE)
            a = Encoder(audio, c =>
            {
                c->sample_rate = 48000;
                AVChannelLayout layout;
                av_channel_layout_default(&layout, 2);
                c->ch_layout = layout;
                c->sample_fmt = audio switch
                {
                    AVCodecID.AV_CODEC_ID_AC3 => AVSampleFormat.AV_SAMPLE_FMT_FLTP,
                    _ => AVSampleFormat.AV_SAMPLE_FMT_S16,
                };
                c->bit_rate = 192_000;
                c->time_base = new AVRational { num = 1, den = 48000 };
            }, f);
        var vs = f->streams[0];
        if (aspect is var (sn, sd)) vs->sample_aspect_ratio = new AVRational { num = sn, den = sd };
        Check(avio_open(&f->pb, path, AVIO_FLAG_WRITE));
        Check(avformat_write_header(f, null));
        var pkt = av_packet_alloc();
        var frame = av_frame_alloc();
        frame->width = w;
        frame->height = h;
        frame->format = (int)AVPixelFormat.AV_PIX_FMT_YUV420P;
        Check(av_frame_get_buffer(frame, 0));
        var sound = av_frame_alloc();
        long samples = 0;
        if (a is not null)
        {
            sound->nb_samples = a->frame_size > 0 ? a->frame_size : 1024;
            sound->format = (int)a->sample_fmt;
            sound->ch_layout = a->ch_layout;
            sound->sample_rate = 48000;
            Check(av_frame_get_buffer(sound, 0));
        }
        for (var i = 0; i < frames; i++)
        {
            av_frame_make_writable(frame);
            for (var y = 0; y < h; y++)
                for (var x = 0; x < w; x++) frame->data[0][y * frame->linesize[0] + x] = (byte)(x + y + i * 3);
            for (var y = 0; y < h / 2; y++)
                for (var x = 0; x < w / 2; x++)
                {
                    frame->data[1][y * frame->linesize[1] + x] = (byte)(128 + y + i * 2);
                    frame->data[2][y * frame->linesize[2] + x] = (byte)(64 + x + i * 5);
                }
            frame->pts = i;
            Write(f, v, vs, frame, pkt);
            // The sound up to this frame's end.
            while (a is not null && samples * Rate < (i + 1) * 48000L)
            {
                av_frame_make_writable(sound);
                for (var s = 0; s < sound->nb_samples; s++)
                {
                    var value = Math.Sin(2 * Math.PI * 440 * (samples + s) / 48000.0) * 0.3;
                    if (sound->format == (int)AVSampleFormat.AV_SAMPLE_FMT_FLTP)
                        for (var ch = 0; ch < 2; ch++) ((float*)sound->data[(uint)ch])[s] = (float)value;
                    else
                        for (var ch = 0; ch < 2; ch++) ((short*)sound->data[0])[s * 2 + ch] = (short)(value * 32767);
                }
                sound->pts = samples;
                samples += sound->nb_samples;
                Write(f, a, f->streams[1], sound, pkt);
            }
        }
        Write(f, v, vs, null, pkt);
        if (a is not null) Write(f, a, f->streams[1], null, pkt);
        Check(av_write_trailer(f));
        avio_closep(&f->pb);
        av_frame_free(&frame);
        av_frame_free(&sound);
        av_packet_free(&pkt);
        avcodec_free_context(&v);
        if (a is not null) avcodec_free_context(&a);
        avformat_free_context(f);
        return path;
    }

    delegate void Setup(AVCodecContext* c);

    static AVCodecContext* Encoder(AVCodecID id, Setup setup, AVFormatContext* f)
    {
        var codec = avcodec_find_encoder(id);
        Assert.True(codec is not null, $"no encoder {id}");
        var c = avcodec_alloc_context3(codec);
        setup(c);
        if ((f->oformat->flags & AVFMT_GLOBALHEADER) != 0) c->flags |= AV_CODEC_FLAG_GLOBAL_HEADER;
        Check(avcodec_open2(c, codec, null));
        var s = avformat_new_stream(f, null);
        Check(avcodec_parameters_from_context(s->codecpar, c));
        s->time_base = c->time_base;
        return c;
    }

    static void Write(AVFormatContext* f, AVCodecContext* c, AVStream* s, AVFrame* frame, AVPacket* pkt)
    {
        Check(avcodec_send_frame(c, frame));
        while (avcodec_receive_packet(c, pkt) >= 0)
        {
            av_packet_rescale_ts(pkt, c->time_base, s->time_base);
            pkt->stream_index = s->index;
            Check(av_interleaved_write_frame(f, pkt));
        }
    }

    static void Check(int r)
    {
        if (r < 0) throw new InvalidOperationException(Ff.Error(r));
    }
}
