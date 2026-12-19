using System.Drawing;
using System.Drawing.Imaging;
using FFmpeg.AutoGen;
using static FFmpeg.AutoGen.ffmpeg;

namespace Imostra.Media.Ff;

/// <summary>
/// Single pictures out of video by ffmpeg (docs/plans/executed/28-PLAN-ffmpeg.md 3.4): a thumbnail's frame (VideoFrame) and a
/// DVD or Blu-ray still menu's MPEG-2 picture (Dvd.Still).
/// </summary>
static unsafe class Pictures
{
    // At most this many frames are decoded to reach the one wanted, from where the seek lands [chosen, not measured].
    // A seek can land past it (an MPEG-TS seeks by an estimate: seen 0.7 s past on a server's .MTS), so it is set this
    // much earlier, then twice that, up to Backs times [chosen, not measured].
    const int MostFrames = 600, Backs = 3;
    const long Back = 10_000_000;   // 100 ns

    static readonly AVRational Hundreds = new() { num = 1, den = 10_000_000 };

    /// <summary>A frame 4 to 6 seconds in (VideoFrame.At), `size` on its long side, pixels square; null when the
    /// video cannot be read.</summary>
    public static Bitmap? Frame(Func<Input> open, int size)
    {
        Input input;
        try { input = open(); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException) { return null; }
        using (input)
        {
            var format = input.Format;
            var v = input.Best(AVMediaType.AVMEDIA_TYPE_VIDEO);
            if (v < 0) return null;
            for (var i = 0; i < (int)format->nb_streams; i++)
                if (i != v) format->streams[i]->discard = AVDiscard.AVDISCARD_ALL;
            var stream = format->streams[v];
            var tb = stream->time_base;
            var start = stream->start_time != AV_NOPTS_VALUE ? stream->start_time : 0;
            var length = format->duration > 0 ? format->duration * 10 : 0;
            var target = VideoFrame.At(length);
            var near = target / 5;
            AVCodecContext* decoder = null;
            var packet = av_packet_alloc();
            var frame = av_frame_alloc();
            var last = av_frame_alloc();
            try
            {
                decoder = Decoder(stream);
                if (decoder is null) return null;
                var have = false;
                for (var round = 0; ; round++)
                {
                    var from = round == 0 ? target : Math.Max(0, target - (Back << (round - 1)));
                    if (from > 0)
                    {
                        av_seek_frame(format, v, av_rescale_q(from, Hundreds, tb) + start, AVSEEK_FLAG_BACKWARD);
                        avcodec_flush_buffers(decoder);
                    }
                    var first = true;
                    var past = false;
                    var ended = false;
                    for (var tries = 0; tries < MostFrames && Next(format, v, decoder, packet, frame, ref ended); tries++)
                    {
                        av_frame_unref(last);
                        av_frame_move_ref(last, frame);
                        have = true;
                        var pts = last->best_effort_timestamp;
                        var time = pts == AV_NOPTS_VALUE ? 0 : av_rescale_q(pts - start, tb, Hundreds);
                        past = first && time > target + near;
                        first = false;
                        if (time >= target - near) break;
                    }
                    if (!past || from == 0 || round == Backs) break;
                }
                if (!have) return null;
                var sar = last->sample_aspect_ratio;
                if (sar.num <= 0 || sar.den <= 0) sar = av_guess_sample_aspect_ratio(format, stream, last);
                var shown = sar.num > 0 && sar.den > 0 ? last->width * (double)sar.num / sar.den : last->width;
                var scale = Math.Min(1.0, (double)size / Math.Max(shown, last->height));
                return Bitmap(last, Math.Max(1, (int)Math.Round(shown * scale)), Math.Max(1, (int)Math.Round(last->height * scale)));
            }
            catch (InvalidDataException) { return null; }
            finally
            {
                if (decoder is not null) avcodec_free_context(&decoder);
                av_packet_free(&packet);
                av_frame_free(&frame);
                av_frame_free(&last);
            }
        }
    }

    // The stream's decoder opened; null when there is none.
    static AVCodecContext* Decoder(AVStream* s)
    {
        var codec = avcodec_find_decoder(s->codecpar->codec_id);
        if (codec is null) return null;
        var c = avcodec_alloc_context3(codec);
        if (avcodec_parameters_to_context(c, s->codecpar) < 0 || avcodec_open2(c, codec, null) < 0)
        {
            avcodec_free_context(&c);
            return null;
        }
        c->pkt_timebase = s->time_base;
        return c;
    }

    // The next decoded frame of stream `v`; false at the end.
    static bool Next(AVFormatContext* format, int v, AVCodecContext* decoder, AVPacket* packet, AVFrame* frame, ref bool ended)
    {
        while (true)
        {
            var r = avcodec_receive_frame(decoder, frame);
            if (r >= 0) return true;
            if (r == AVERROR_EOF) return false;
            if (ended) { avcodec_send_packet(decoder, null); continue; }
            if (av_read_frame(format, packet) < 0)
            {
                ended = true;
                continue;
            }
            if (packet->stream_index == v) avcodec_send_packet(decoder, packet);
            av_packet_unref(packet);
        }
    }

    /// <summary>The first picture of an MPEG-2 video elementary stream, at its coded size, as JPEG; null when there is
    /// none.</summary>
    public static byte[]? Mpeg2(byte[] es)
    {
        if (!Ff.Started || es.Length == 0) return null;
        var codec = avcodec_find_decoder(AVCodecID.AV_CODEC_ID_MPEG2VIDEO);
        if (codec is null) return null;
        var c = avcodec_alloc_context3(codec);
        var parser = av_parser_init((int)codec->id);
        var packet = av_packet_alloc();
        var frame = av_frame_alloc();
        try
        {
            if (parser is null || avcodec_open2(c, codec, null) < 0) return null;
            fixed (byte* data = es)
            {
                for (var at = 0; ;)
                {
                    byte* output;
                    int outputSize;
                    var input = at < es.Length ? data + at : null;
                    var used = av_parser_parse2(parser, c, &output, &outputSize, input, es.Length - at, AV_NOPTS_VALUE, AV_NOPTS_VALUE, 0);
                    if (used < 0) break;
                    at += used;
                    if (outputSize > 0)
                    {
                        packet->data = output;
                        packet->size = outputSize;
                        avcodec_send_packet(c, packet);
                        if (avcodec_receive_frame(c, frame) >= 0) return Jpeg(frame);
                    }
                    else if (input is null) break;   // the parser is empty
                }
            }
            packet->data = null;
            packet->size = 0;
            avcodec_send_packet(c, null);
            return avcodec_receive_frame(c, frame) >= 0 ? Jpeg(frame) : null;
        }
        finally
        {
            packet->data = null;
            av_packet_free(&packet);
            av_frame_free(&frame);
            if (parser is not null) av_parser_close(parser);
            avcodec_free_context(&c);
        }
    }

    static byte[]? Jpeg(AVFrame* frame)
    {
        using var bitmap = Bitmap(frame, frame->width, frame->height);
        if (bitmap is null) return null;
        using var jpeg = new MemoryStream();
        bitmap.Save(jpeg, ImageFormat.Jpeg);
        return jpeg.ToArray();
    }

    /// <summary>A decoded frame made `width` x `height` RGB.</summary>
    public static Bitmap? Bitmap(AVFrame* frame, int width, int height)
    {
        if (frame->width <= 0 || frame->height <= 0) return null;
        var sws = sws_getContext(frame->width, frame->height, (AVPixelFormat)frame->format, width, height,
            AVPixelFormat.AV_PIX_FMT_BGRA, (int)SwsFlags.SWS_BICUBIC, null, null, null);
        if (sws is null) return null;
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        var bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            var dst = new byte*[] { (byte*)bits.Scan0, null, null, null };
            var stride = new[] { bits.Stride, 0, 0, 0 };
            sws_scale(sws, frame->data, frame->linesize, 0, frame->height, dst, stride);
        }
        finally
        {
            bitmap.UnlockBits(bits);
            sws_freeContext(sws);
        }
        return bitmap;
    }
}
