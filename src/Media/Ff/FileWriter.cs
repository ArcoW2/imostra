using System.Globalization;
using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using static FFmpeg.AutoGen.ffmpeg;

namespace Imostra.Media.Ff;

/// <summary>
/// Sound and video converted (docs/plans/executed/30-PLAN-convert-sound-video.md 3.2, 3.3): what the shipped ffmpeg build can
/// write, read from it at run time (its muxers, and per muxer the encoders it takes), and one file written. The
/// picture and the sound are each decoded, filtered and encoded on their own (or copied as they are) and the muxer
/// joins them; either can be left out. Off the window thread; the caller's thread does the work.
/// </summary>
static unsafe class FileWriter
{
    /// <summary>A container the build writes: its muxer's name, its description, its extensions (the first the one
    /// written), the encoders it takes for sound and for video (most common first), and its default of each.</summary>
    public sealed record Container(string Name, string Title, string[] Exts, string[] Audio, string[] Video, string? DefaultAudio, string? DefaultVideo);

    /// <summary>An encoder the build has: its name, its description, picture or sound, whether it has a constant
    /// quality (crf), and whether it is lossless (its bit rate means nothing).</summary>
    public sealed record Coder(string Name, string Title, bool Video, bool Crf, bool Lossless);

    public sealed record Formats(IReadOnlyList<Container> Containers, IReadOnlyList<Coder> Coders);

    // The common ones first (3.2); the rest after them, by description.
    static readonly string[] CommonContainers = ["mp4", "matroska", "webm", "mov", "avi", "mp3", "ipod", "ogg", "opus", "flac", "wav"];
    static readonly string[] CommonCoders =
    [
        "libopenh264", "h264_nvenc", "h264_qsv", "h264_amf", "libvpx-vp9", "libsvtav1", "libaom-av1", "libkvazaar", "hevc_nvenc",
        "hevc_qsv", "hevc_amf", "libvpx", "mpeg4", "aac", "libmp3lame", "libopus", "libvorbis", "flac", "pcm_s16le",
    ];
    // Muxers that write no file of one stream to keep: checks, playlists, streaming.
    static readonly string[] NotFiles = ["null", "hash", "crc", "md5", "framecrc", "framehash", "framemd5", "streamhash", "uncodedframecrc",
        "chromaprint", "ffmetadata", "segment", "stream_segment", "ssegment", "hls", "dash", "tee", "fifo", "rtp", "rtp_mpegts", "rtsp",
        "sap", "smoothstreaming", "whip"];
    // Encoders of a graphics card or of Windows: only the card's that opens on this PC (Encoders.Card).
    static readonly string[] HardwareEnds = ["_nvenc", "_qsv", "_amf", "_mf", "_vaapi", "_vulkan", "_d3d12va", "_v4l2m2m", "_videotoolbox"];

    static readonly Lazy<Formats> formats = new(Read);

    /// <summary>What the build writes (read once a session).</summary>
    public static Formats Available => formats.Value;

    static string Str(byte* p) => p is null ? "" : Marshal.PtrToStringUTF8((IntPtr)p) ?? "";

    static Formats Read()
    {
        var card = Encoders.Card()?.Name;
        var coders = new List<(Coder Coder, AVCodecID Id)>();
        void* it = null;
        AVCodec* c;
        while ((c = av_codec_iterate(&it)) is not null)
        {
            if (av_codec_is_encoder(c) == 0 || c->type is not (AVMediaType.AVMEDIA_TYPE_AUDIO or AVMediaType.AVMEDIA_TYPE_VIDEO)) continue;
            if ((c->capabilities & AV_CODEC_CAP_EXPERIMENTAL) != 0) continue;
            var name = Str(c->name);
            if (HardwareEnds.Any(e => name.EndsWith(e, StringComparison.Ordinal)) && name != card) continue;
            var crf = c->priv_class is not null && av_opt_find(&c->priv_class, "crf", null, 0, AV_OPT_SEARCH_FAKE_OBJ) is not null;
            var lossless = name is "flac" or "alac" or "wavpack" or "tta" or "ffv1" or "huffyuv" or "ffvhuff" or "utvideo" or "png" or "apng"
                || name.StartsWith("pcm_", StringComparison.Ordinal);
            coders.Add((new Coder(name, Str(c->long_name), c->type == AVMediaType.AVMEDIA_TYPE_VIDEO, crf, lossless), c->id));
        }
        coders.Sort((a, b) => Rank(a.Coder.Name, CommonCoders).CompareTo(Rank(b.Coder.Name, CommonCoders)) is var r and not 0 ? r
            : string.Compare(a.Coder.Name, b.Coder.Name, StringComparison.Ordinal));

        var containers = new List<Container>();
        it = null;
        AVOutputFormat* f;
        while ((f = av_muxer_iterate(&it)) is not null)
        {
            var name = Str(f->name);
            var exts = Str(f->extensions).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (exts.Length == 0 || (f->flags & AVFMT_NOFILE) != 0 || NotFiles.Contains(name) || name.EndsWith("pipe", StringComparison.Ordinal)) continue;
            var takes = new List<(Coder Coder, AVCodecID Id)>();
            foreach (var x in coders) if (Takes(f, x.Id)) takes.Add(x);
            var audio = takes.Where(x => !x.Coder.Video).Select(x => x.Coder.Name).ToArray();
            var video = takes.Where(x => x.Coder.Video).Select(x => x.Coder.Name).ToArray();
            // Only pictures (an MP3's or a FLAC's cover): no video container.
            if (!takes.Any(x => x.Coder.Video && !IntraOnly(x.Id))) video = [];
            if (audio.Length == 0 && video.Length == 0) continue;
            // Two muxers of one name (Matroska's audio one, .mka): the second known by its extension too.
            if (containers.Any(x => x.Name == name)) name = $"{name}.{exts[0].ToLowerInvariant()}";
            string? Default(AVCodecID id, string[] names) =>
                coders.FirstOrDefault(x => x.Id == id && names.Contains(x.Coder.Name)).Coder?.Name ?? names.FirstOrDefault();
            containers.Add(new Container(name, Str(f->long_name), [.. exts.Select(e => "." + e.ToLowerInvariant())], audio, video,
                Default(f->audio_codec, audio), Default(f->video_codec, video)));
        }
        containers.Sort((a, b) => Rank(a.Name, CommonContainers).CompareTo(Rank(b.Name, CommonContainers)) is var r and not 0 ? r
            : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        return new Formats(containers, [.. coders.Select(x => x.Coder)]);
    }

    // A codec of single pictures: intra only (MJPEG) or a still type (PNG, BMP, TIFF, which ffmpeg does not mark so).
    static bool IntraOnly(AVCodecID id) => id is AVCodecID.AV_CODEC_ID_PNG or AVCodecID.AV_CODEC_ID_BMP or AVCodecID.AV_CODEC_ID_TIFF
        || avcodec_descriptor_get(id) is var d && d is not null && (d->props & AV_CODEC_PROP_INTRA_ONLY) != 0;

    // A container by its name as Read gave it: `matroska`, or `matroska.mka` for the second of that name.
    static AVOutputFormat* Muxer(string name)
    {
        var dot = name.IndexOf('.');
        var (muxer, ext) = dot < 0 ? (name, null) : (name[..dot], name[(dot + 1)..]);
        void* it = null;
        AVOutputFormat* f;
        while ((f = av_muxer_iterate(&it)) is not null)
            if (Str(f->name) == muxer && (ext is null || Str(f->extensions).Split(',').Contains(ext))) return f;
        return null;
    }

    static int Rank(string name, string[] common) => Array.IndexOf(common, name) is var i and >= 0 ? i : common.Length;

    // Whether a muxer takes a codec: as it says; a muxer that does not say takes its own default only.
    static bool Takes(AVOutputFormat* f, AVCodecID id)
    {
        var r = avformat_query_codec(f, id, FF_COMPLIANCE_NORMAL);
        return r == 1 || r < 0 && (id == f->audio_codec || id == f->video_codec);
    }

    // ---------- One file written (3.3) ----------

    /// <summary>How to write: the container; the picture (off: none written) by its encoder (`copy`: as it is), a bit rate
    /// (kb/s, 0: one for its size), a constant quality (crf, when the encoder has one; null: by bit rate), a long side (0:
    /// as it is; never larger), a frame rate (0: as it is), deinterlaced; the sound (off: none) by its encoder, a bit rate,
    /// a sample rate (0: as it is), channels (0: as they are); a part in time (seconds; To 0: the end); the tags
    /// copied.</summary>
    public sealed record Settings
    {
        public string Container { get; init; } = "mp4";
        public bool VideoOn { get; init; } = true;
        public string? VideoCoder { get; init; }
        public int VideoKbps { get; init; }
        public int? Crf { get; init; }
        public int LongSide { get; init; }
        public double Fps { get; init; }
        public bool Deinterlace { get; init; } = true;
        public bool SoundOn { get; init; } = true;
        public string? SoundCoder { get; init; }
        public int SoundKbps { get; init; }
        public int SampleRate { get; init; }
        public int Channels { get; init; }
        public int Track { get; init; }   // the sound track: 0 the main one, n the n-th (a DVD's by its number)
        public double From { get; init; }
        public double To { get; init; }
        public bool Tags { get; init; } = true;
    }

    const double BitsPerPixel = 0.1;      // a picture's bit rate when none is given: per pixel and frame [chosen, not measured]
    const int SoundKbpsDefault = 192;      // a lossy sound's bit rate when none is given [chosen, not measured]

    /// <summary>The input written to `path` (a file not there yet) as `s` says; `progress` gets the part done (0 to 1).
    /// Throws InvalidDataException with what went wrong, OperationCanceledException when cancelled; a file partly written
    /// is the caller's to remove.</summary>
    public static void Write(Input input, string path, Settings s, Action<double>? progress, CancellationToken cancel)
    {
        using var job = new Job(input, path, s, progress, cancel);
        job.Run();
    }

    sealed class Job : IDisposable
    {
        readonly Input input;
        readonly AVFormatContext* ic;
        AVFormatContext* oc;
        readonly Settings s;
        readonly Action<double>? progress;
        readonly CancellationToken cancel;
        readonly double zero, length;   // the input's start and the length written, in seconds
        Track? video, sound;
        readonly AVPacket* packet = av_packet_alloc();

        public Job(Input input, string path, Settings s, Action<double>? progress, CancellationToken cancel)
        {
            this.input = input;
            ic = input.Format;
            this.s = s;
            this.progress = progress;
            this.cancel = cancel;
            zero = ic->start_time != AV_NOPTS_VALUE ? ic->start_time / (double)AV_TIME_BASE : 0;
            var whole = ic->duration > 0 ? ic->duration / (double)AV_TIME_BASE : 0;
            length = Math.Max(0, (s.To > 0 ? Math.Min(s.To, whole > 0 ? whole : s.To) : whole) - s.From);
            AVFormatContext* o = null;
            var muxer = Muxer(s.Container);
            if (muxer is null) throw new InvalidDataException($"no container {s.Container}");
            Ff.Check(avformat_alloc_output_context2(&o, muxer, null, path), $"container {s.Container}");
            oc = o;
            var vi = s.VideoOn ? input.Best(AVMediaType.AVMEDIA_TYPE_VIDEO) : -1;
            var ai = !s.SoundOn ? -1 : s.Track > 0 && SoundTrack(ic, s.Track) is var t and >= 0 ? t : input.Best(AVMediaType.AVMEDIA_TYPE_AUDIO);
            // A picture that is a cover (an MP3's) is no video.
            if (vi >= 0 && (ic->streams[vi]->disposition & AV_DISPOSITION_ATTACHED_PIC) != 0) vi = -1;
            if (vi < 0 && ai < 0) throw new InvalidDataException(s.VideoOn && s.SoundOn ? "it has no picture and no sound" : s.VideoOn ? "it has no picture" : "it has no sound");
            for (var i = 0; i < (int)ic->nb_streams; i++)
                if (i != vi && i != ai) ic->streams[i]->discard = AVDiscard.AVDISCARD_ALL;
            if (vi >= 0) video = new Track(this, vi, true);
            if (ai >= 0) sound = new Track(this, ai, false);
            if (s.Tags)
            {
                Ff.Check(av_dict_copy(&oc->metadata, ic->metadata, 0), "tags");
                if (ai >= 0) av_dict_copy(&sound!.Out->metadata, ic->streams[ai]->metadata, 0);
            }
            if ((oc->oformat->flags & AVFMT_NOFILE) == 0) Ff.Check(avio_open(&oc->pb, path, AVIO_FLAG_WRITE), "the file");
        }

        // The n-th sound track (from 1): a DVD's by its number (AC-3 0x80+n, DTS 0x88+n, LPCM 0xA0+n, MPEG 0x1C0+n, as
        // plan 28's), else the n-th sound stream; -1 when there is none.
        static int SoundTrack(AVFormatContext* f, int n)
        {
            var nth = -1;
            var count = 0;
            for (var i = 0; i < (int)f->nb_streams; i++)
            {
                var st = f->streams[i];
                if (st->codecpar->codec_type != AVMediaType.AVMEDIA_TYPE_AUDIO) continue;
                var id = st->id;
                if ((id is >= 0x80 and <= 0xAF && (id & 7) == n - 1) || (id is >= 0x1C0 and <= 0x1DF && (id & 0x1F) == n - 1)) return i;
                if (++count == n) nth = i;
            }
            return nth;
        }

        public void Run()
        {
            if (s.From > 0)
                av_seek_frame(ic, -1, (long)((s.From + zero) * AV_TIME_BASE), AVSEEK_FLAG_BACKWARD);
            Ff.Check(avformat_write_header(oc, null), "the container's header");
            while (!((video?.Done ?? true) && (sound?.Done ?? true)))
            {
                cancel.ThrowIfCancellationRequested();
                var r = av_read_frame(ic, packet);
                if (r < 0) break;
                try
                {
                    if (video is not null && packet->stream_index == video.In) video.Packet(packet);
                    else if (sound is not null && packet->stream_index == sound.In) sound.Packet(packet);
                }
                finally { av_packet_unref(packet); }
            }
            video?.Finish();
            sound?.Finish();
            Ff.Check(av_write_trailer(oc), "the container's end");
            progress?.Invoke(1);
        }

        void Reached(double t)
        {
            if (length > 0) progress?.Invoke(Math.Clamp(t / length, 0, 1));
        }

        void Mux(AVPacket* p, Track t)
        {
            p->stream_index = t.Out->index;
            Ff.Check(av_interleaved_write_frame(oc, p), "writing");
        }

        public void Dispose()
        {
            video?.Dispose();
            sound?.Dispose();
            if (oc is not null)
            {
                if ((oc->oformat->flags & AVFMT_NOFILE) == 0 && oc->pb is not null) avio_closep(&oc->pb);
                avformat_free_context(oc);
                oc = null;
            }
            var p = packet;
            av_packet_free(&p);
            input.Dispose();
        }

        // ---------- A stream: the picture or the sound ----------

        sealed class Track : IDisposable
        {
            readonly Job job;
            public readonly int In;
            public readonly AVStream* Out;
            readonly bool isVideo, copy;
            readonly AVStream* ist;
            AVCodecContext* dec, enc;
            AVFilterGraph* graph;
            AVFilterContext* src, sink;
            string shape = "";
            readonly AVFrame* frame = av_frame_alloc(), filtered = av_frame_alloc();
            readonly AVPacket* got = av_packet_alloc();
            long copyStart = AV_NOPTS_VALUE;   // a copied stream's first time, taken off every packet
            readonly AVRational rate;          // the picture's frame rate as written
            public bool Done;

            public Track(Job job, int index, bool isVideo)
            {
                this.job = job;
                In = index;
                this.isVideo = isVideo;
                ist = job.ic->streams[index];
                var s = job.s;
                var coder = isVideo ? s.VideoCoder : s.SoundCoder;
                copy = coder == "copy";
                Out = avformat_new_stream(job.oc, null);
                if (Out is null) throw new InvalidDataException("no stream");
                if (copy)
                {
                    if (Takes(job.oc->oformat, ist->codecpar->codec_id) is false)
                        throw new InvalidDataException($"{(isVideo ? "its picture" : "its sound")} ({avcodec_get_name(ist->codecpar->codec_id)}) cannot go into {s.Container} as it is");
                    Ff.Check(avcodec_parameters_copy(Out->codecpar, ist->codecpar), "copy");
                    Out->codecpar->codec_tag = 0;
                    Out->time_base = ist->time_base;
                    return;
                }
                var codec = coder is null ? avcodec_find_encoder(isVideo ? job.oc->oformat->video_codec : job.oc->oformat->audio_codec)
                    : avcodec_find_encoder_by_name(coder);
                if (codec is null) throw new InvalidDataException($"no encoder {coder}");
                dec = Decoder(ist);
                var e = avcodec_alloc_context3(codec);
                enc = e;
                if (isVideo)
                {
                    var r = ist->avg_frame_rate.num > 0 && ist->avg_frame_rate.den > 0 ? ist->avg_frame_rate : ist->r_frame_rate;
                    if (!(r.num > 0 && r.den > 0 && r.num / (double)r.den is > 0 and < 200)) r = Ff.Rational(25, 1);
                    if (s.Fps > 0) r = av_d2q(s.Fps, 1001000);
                    rate = r;
                    var sar = ist->codecpar->sample_aspect_ratio;
                    var w = ist->codecpar->width * (sar.num > 0 && sar.den > 0 ? sar.num / (double)sar.den : 1);
                    var h = (double)ist->codecpar->height;
                    if (w <= 0 || h <= 0) throw new InvalidDataException("the picture's size is not known");
                    if (s.LongSide > 0 && Math.Max(w, h) > s.LongSide)
                    {
                        var k = s.LongSide / Math.Max(w, h);
                        (w, h) = (w * k, h * k);
                    }
                    e->width = Math.Max(2, (int)Math.Round(w / 2) * 2);
                    e->height = Math.Max(2, (int)Math.Round(h / 2) * 2);
                    e->pix_fmt = PixelFormat(e, codec);
                    e->time_base = av_inv_q(r);
                    e->framerate = r;
                    e->sample_aspect_ratio = Ff.Rational(1, 1);
                    if (s.Crf is { } crf && av_opt_set_int(e->priv_data, "crf", crf, 0) >= 0) e->bit_rate = 0;
                    else e->bit_rate = s.VideoKbps > 0 ? s.VideoKbps * 1000L : (long)(e->width * (double)e->height * r.num / r.den * BitsPerPixel);
                    if (Str(codec->name) == "libopenh264") av_opt_set(e->priv_data, "rc_mode", "bitrate", 0);
                }
                else
                {
                    e->sample_fmt = SampleFormat(e, codec, dec->sample_fmt);
                    e->sample_rate = SampleRate(e, codec, s.SampleRate > 0 ? s.SampleRate : dec->sample_rate);
                    var channels = s.Channels > 0 ? s.Channels : dec->ch_layout.nb_channels > 0 ? dec->ch_layout.nb_channels : 2;
                    AVChannelLayout layout;
                    av_channel_layout_default(&layout, channels);
                    if (!LayoutTaken(e, codec, &layout)) av_channel_layout_default(&layout, 2);
                    Ff.Check(av_channel_layout_copy(&e->ch_layout, &layout), "channels");
                    e->time_base = Ff.Rational(1, e->sample_rate);
                    var lossless = Available.Coders.FirstOrDefault(x => x.Name == Str(codec->name))?.Lossless ?? false;
                    if (!lossless) e->bit_rate = (s.SoundKbps > 0 ? s.SoundKbps : SoundKbpsDefault) * 1000L;
                }
                if ((job.oc->oformat->flags & AVFMT_GLOBALHEADER) != 0) e->flags |= AV_CODEC_FLAG_GLOBAL_HEADER;
                e->thread_count = 0;
                Ff.Check(avcodec_open2(e, codec, null), $"encoder {Str(codec->name)}");
                Ff.Check(avcodec_parameters_from_context(Out->codecpar, e), "stream");
                Out->time_base = e->time_base;
            }

            static AVCodecContext* Decoder(AVStream* st)
            {
                var codec = avcodec_find_decoder(st->codecpar->codec_id);
                if (codec is null) throw new InvalidDataException("no decoder");
                var c = avcodec_alloc_context3(codec);
                try
                {
                    Ff.Check(avcodec_parameters_to_context(c, st->codecpar), "decoder parameters");
                    c->pkt_timebase = st->time_base;
                    c->thread_count = 0;
                    Ff.Check(avcodec_open2(c, codec, null), "decoder");
                    return c;
                }
                catch
                {
                    avcodec_free_context(&c);
                    throw;
                }
            }

            static AVPixelFormat PixelFormat(AVCodecContext* e, AVCodec* codec)
            {
                void* list = null;
                int n = 0;
                if (avcodec_get_supported_config(e, codec, AVCodecConfig.AV_CODEC_CONFIG_PIX_FORMAT, 0, &list, &n) < 0 || list is null || n == 0)
                    return AVPixelFormat.AV_PIX_FMT_YUV420P;
                var p = (AVPixelFormat*)list;
                for (var i = 0; i < n; i++) if (p[i] == AVPixelFormat.AV_PIX_FMT_YUV420P) return p[i];
                return p[0];
            }

            static AVSampleFormat SampleFormat(AVCodecContext* e, AVCodec* codec, AVSampleFormat wanted)
            {
                void* list = null;
                int n = 0;
                if (avcodec_get_supported_config(e, codec, AVCodecConfig.AV_CODEC_CONFIG_SAMPLE_FORMAT, 0, &list, &n) < 0 || list is null || n == 0)
                    return wanted;
                var p = (AVSampleFormat*)list;
                for (var i = 0; i < n; i++) if (p[i] == wanted) return wanted;
                return p[0];
            }

            static int SampleRate(AVCodecContext* e, AVCodec* codec, int wanted)
            {
                void* list = null;
                int n = 0;
                if (avcodec_get_supported_config(e, codec, AVCodecConfig.AV_CODEC_CONFIG_SAMPLE_RATE, 0, &list, &n) < 0 || list is null || n == 0)
                    return wanted > 0 ? wanted : 44100;
                var p = (int*)list;
                var best = p[0];
                for (var i = 0; i < n; i++)
                {
                    if (p[i] == wanted) return wanted;
                    // The nearest at or above, else the highest below.
                    if (p[i] >= wanted && (best < wanted || p[i] < best) || best < wanted && p[i] > best) best = p[i];
                }
                return best;
            }

            static bool LayoutTaken(AVCodecContext* e, AVCodec* codec, AVChannelLayout* layout)
            {
                void* list = null;
                int n = 0;
                if (avcodec_get_supported_config(e, codec, AVCodecConfig.AV_CODEC_CONFIG_CHANNEL_LAYOUT, 0, &list, &n) < 0 || list is null || n == 0)
                    return true;
                var p = (AVChannelLayout*)list;
                for (var i = 0; i < n; i++) if (av_channel_layout_compare(&p[i], layout) == 0) return true;
                return false;
            }

            // A time in the stream's base as seconds from the part's start.
            double Seconds(long ts, AVRational tb) => ts * av_q2d(tb) - job.zero - job.s.From;
            bool PastEnd(double t) => job.s.To > 0 && t >= job.s.To - job.s.From;

            public void Packet(AVPacket* p)
            {
                if (Done) return;
                if (copy)
                {
                    var ts = p->dts != AV_NOPTS_VALUE ? p->dts : p->pts;
                    if (ts != AV_NOPTS_VALUE)
                    {
                        var t = Seconds(ts, ist->time_base);
                        if (PastEnd(t)) { Done = true; return; }
                        // From: the key frame before it on (3.3).
                        if (copyStart == AV_NOPTS_VALUE)
                        {
                            if ((p->flags & AV_PKT_FLAG_KEY) == 0 && isVideo) return;
                            copyStart = ts;
                        }
                        if (isVideo) job.Reached(t);
                    }
                    else if (copyStart == AV_NOPTS_VALUE) return;
                    if (p->pts != AV_NOPTS_VALUE) p->pts -= copyStart;
                    if (p->dts != AV_NOPTS_VALUE) p->dts -= copyStart;
                    av_packet_rescale_ts(p, ist->time_base, Out->time_base);
                    p->pos = -1;
                    job.Mux(p, this);
                    return;
                }
                if (avcodec_send_packet(dec, p) < 0) return;   // a broken packet: skipped
                Decoded();
            }

            void Decoded()
            {
                while (avcodec_receive_frame(dec, frame) >= 0)
                {
                    try
                    {
                        var ts = frame->best_effort_timestamp;
                        if (ts == AV_NOPTS_VALUE) ts = frame->pts;
                        if (ts == AV_NOPTS_VALUE) continue;
                        var t = Seconds(ts, ist->time_base);
                        if (t < 0 && (!isVideo || t + 1 / av_q2d(rate) <= 0)) continue;   // before From
                        if (PastEnd(t)) { Done = true; return; }
                        if (isVideo || job.video is null) job.Reached(t);
                        Filter(t);
                    }
                    finally { av_frame_unref(frame); }
                }
            }

            // A decoded frame into the graph (made anew when the frame's kind changes), timed from the part's start.
            void Filter(double t)
            {
                string now;
                if (isVideo)
                {
                    var sar = frame->sample_aspect_ratio;
                    if (sar.num <= 0 || sar.den <= 0) sar = ist->codecpar->sample_aspect_ratio;
                    if (sar.num <= 0 || sar.den <= 0) sar = Ff.Rational(1, 1);
                    frame->sample_aspect_ratio = sar;
                    now = string.Create(CultureInfo.InvariantCulture,
                        $"video_size={frame->width}x{frame->height}:pix_fmt={frame->format}:time_base=1/{Ticks}:pixel_aspect={sar.num}/{sar.den}");
                    frame->pts = (long)Math.Round(Math.Max(0, t) * Ticks);
                    // Its length in the same time (the fps filter writes the last frame for it).
                    frame->duration = frame->duration > 0 ? av_rescale_q(frame->duration, ist->time_base, Ff.Rational(1, Ticks))
                        : (long)Math.Round(Ticks / av_q2d(rate));
                }
                else
                {
                    var desc = Layout(&frame->ch_layout);
                    now = string.Create(CultureInfo.InvariantCulture,
                        $"time_base=1/{frame->sample_rate}:sample_rate={frame->sample_rate}:sample_fmt={av_get_sample_fmt_name((AVSampleFormat)frame->format)}:channel_layout={desc}");
                    frame->pts = (long)Math.Round(t * frame->sample_rate);
                    frame->duration = frame->nb_samples;
                }
                if (graph is null || now != shape) Graph(now);
                Ff.Check(av_buffersrc_add_frame_flags(src, frame, 0), "filter");
                Drain(false);
            }

            const int Ticks = 90000;   // the picture's time into the graph, as plan 28's

            static string Layout(AVChannelLayout* l)
            {
                var buffer = stackalloc byte[128];
                if (av_channel_layout_describe(l, buffer, 128) < 0) return "stereo";
                return Marshal.PtrToStringAnsi((IntPtr)buffer) ?? "stereo";
            }

            void Graph(string args)
            {
                if (graph is not null)
                {
                    // The frames still in the old graph first.
                    av_buffersrc_add_frame_flags(src, null, 0);
                    Drain(false);
                    var old = graph;
                    avfilter_graph_free(&old);
                }
                shape = args;
                graph = avfilter_graph_alloc();
                AVFilterContext* a, b;
                Ff.Check(avfilter_graph_create_filter(&a, avfilter_get_by_name(isVideo ? "buffer" : "abuffer"), "in", args, null, graph), "filter source");
                Ff.Check(avfilter_graph_create_filter(&b, avfilter_get_by_name(isVideo ? "buffersink" : "abuffersink"), "out", null, null, graph), "filter sink");
                src = a;
                sink = b;
                string chain;
                if (isVideo)
                {
                    var r = string.Create(CultureInfo.InvariantCulture, $"{rate.num}/{rate.den}");
                    chain = (job.s.Deinterlace ? "bwdif=mode=send_frame:deint=interlaced," : "")
                        + string.Create(CultureInfo.InvariantCulture, $"scale={enc->width}:{enc->height}:flags=bicubic,setsar=1,fps={r},format={av_get_pix_fmt_name(enc->pix_fmt)}");
                }
                else
                {
                    var l = enc->ch_layout;
                    chain = string.Create(CultureInfo.InvariantCulture,
                        $"aresample={enc->sample_rate},aformat=sample_fmts={av_get_sample_fmt_name(enc->sample_fmt)}:sample_rates={enc->sample_rate}:channel_layouts={Layout(&l)}");
                }
                var outputs = avfilter_inout_alloc();
                var inputs = avfilter_inout_alloc();
                try
                {
                    outputs->name = av_strdup("in");
                    outputs->filter_ctx = a;
                    inputs->name = av_strdup("out");
                    inputs->filter_ctx = b;
                    Ff.Check(avfilter_graph_parse_ptr(graph, chain, &inputs, &outputs, null), "filter chain");
                    Ff.Check(avfilter_graph_config(graph, null), "filter graph");
                }
                finally
                {
                    avfilter_inout_free(&inputs);
                    avfilter_inout_free(&outputs);
                }
                if (!isVideo && enc->frame_size > 0 && (enc->codec->capabilities & AV_CODEC_CAP_VARIABLE_FRAME_SIZE) == 0)
                    av_buffersink_set_frame_size(b, (uint)enc->frame_size);
            }

            // What the graph has, encoded; at the end (`last`) the encoder emptied too.
            void Drain(bool last)
            {
                while (sink is not null && av_buffersink_get_frame(sink, filtered) >= 0)
                {
                    try
                    {
                        filtered->pts = av_rescale_q(filtered->pts, av_buffersink_get_time_base(sink), enc->time_base);
                        filtered->pict_type = AVPictureType.AV_PICTURE_TYPE_NONE;
                        Encode(filtered);
                    }
                    finally { av_frame_unref(filtered); }
                }
                if (last) Encode(null);
            }

            void Encode(AVFrame* f)
            {
                var r = avcodec_send_frame(enc, f);
                if (r < 0 && r != AVERROR_EOF) Ff.Check(r, "encoding");
                while (avcodec_receive_packet(enc, got) >= 0)
                {
                    av_packet_rescale_ts(got, enc->time_base, Out->time_base);
                    job.Mux(got, this);
                    av_packet_unref(got);
                }
            }

            public void Finish()
            {
                if (copy) return;
                if (!Done)
                {
                    avcodec_send_packet(dec, null);
                    Decoded();
                }
                if (graph is not null)
                {
                    av_buffersrc_add_frame_flags(src, null, 0);
                    Drain(true);
                }
                else Encode(null);
                Done = true;
            }

            public void Dispose()
            {
                if (graph is not null) { var g = graph; avfilter_graph_free(&g); graph = null; }
                if (dec is not null) { var d = dec; avcodec_free_context(&d); dec = null; }
                if (enc is not null) { var e = enc; avcodec_free_context(&e); enc = null; }
                var f1 = frame;
                av_frame_free(&f1);
                var f2 = filtered;
                av_frame_free(&f2);
                var p = got;
                av_packet_free(&p);
            }
        }
    }
}
