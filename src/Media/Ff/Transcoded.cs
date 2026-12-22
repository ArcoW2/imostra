using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using FFmpeg.AutoGen;
using Imostra.Media.Mts;
using static FFmpeg.AutoGen.ffmpeg;

namespace Imostra.Media.Ff;

/// <summary>
/// A video the page's player cannot play as it is (a DVD's VOB or run of cells, a Blu-ray's MPEG-2 `.m2ts`, an AVI with
/// DV, a camcorder's `.MOD` or `.MPG`), played while ffmpeg makes it into H.264 and FLAC (docs/plans/executed/28-PLAN-ffmpeg.md
/// 3.2): libavformat reads it, libavcodec decodes picture and sound, a filter graph deinterlaces what is interlaced and
/// makes the pixels square, the encoder of Encoders makes the picture H.264, and the sound becomes FLAC. Both are
/// written as the MP4 pieces the `.mts` player takes (`?mts=info`, `init`, `piece&amp;at=T`, mtsplayer.js), so it winds
/// both ways. Each piece is encoded by an encoder of its own, so it starts on a key frame and stands alone. The reading
/// goes on from where the last piece stopped; a piece from elsewhere seeks.
/// </summary>
sealed class Transcoded
{
    // How long a piece is (in 90 kHz ticks), how far before a time a seek is first set again when it landed past it,
    // the picture's bit rate at DVD size, and how many picture packets are held while the sound catches up: chosen,
    // not measured.
    const long PieceTicks = 10 * MpegTs.Ticks;
    const long Back = 10 * MpegTs.Ticks;
    const long Bitrate = 4_000_000;   // at 720x576; a larger picture gets as much per pixel (1920x1080: 5 times)
    const int MaxBlock = 4608;
    const int MaxHeld = 2000;
    const int OpenSessions = 2;

    static readonly ConcurrentDictionary<string, Task<Transcoded>> opened = new(StringComparer.OrdinalIgnoreCase);
    static readonly LinkedList<Transcoded> live = [];   // the ones with a session open, the last used last
    static uint sequence;

    readonly Func<Input> open;
    readonly int sound;   // a DVD's sound stream to play (its number on the disc), -1 for libavformat's choice
    readonly object gate = new();
    Session? session;
    int width, height;    // the picture as encoded: pixels square, even sizes
    AVRational rate = Ff.Rational(25, 1);
    long end;             // the length in 90 kHz ticks, 0 when not known
    Flac? flac;
    Encoders.Choice encoder = null!;
    byte[] sps = [], pps = [], header = [];

    Transcoded(Func<Input> open, int sound) => (this.open, this.sound) = (open, sound);

    internal string Mime => $"video/mp4; codecs=\"avc1.{sps[1]:x2}{sps[2]:x2}{sps[3]:x2}{(flac is null ? "" : ",flac")}\"";
    internal long Length => end;
    internal (int Width, int Height) Size => (width, height);
    internal byte[] Header => header;

    /// <summary>Answers one of the player's requests for the video under `key`, its bytes from `open`; `sound` a DVD's
    /// sound stream to play (Dvd.Disc.SoundOf), -1 for the video's own choice.</summary>
    public static async Task Serve(string key, Func<Input> open, string op, HttpListenerRequest request, HttpListenerResponse response,
        int sound = -1)
    {
        Transcoded file;
        try { file = await opened.GetOrAdd(key, _ => Task.Run(() => Open(open, sound))); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            opened.TryRemove(key, out _);
            response.StatusCode = 502;
            return;
        }
        response.AddHeader("Access-Control-Expose-Headers", "X-Next");
        byte[] body;
        switch (op)
        {
            case "info":
                response.ContentType = "application/json";
                body = System.Text.Encoding.UTF8.GetBytes(new JsonObject
                {
                    ["duration"] = (double)file.end / MpegTs.Ticks,
                    ["mime"] = file.Mime,
                    ["width"] = file.width,
                    ["height"] = file.height,
                }.ToJsonString());
                break;
            case "init":
                response.ContentType = "video/mp4";
                body = file.header;
                break;
            case "piece":
                if (!long.TryParse(request.QueryString["at"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var at)) { response.StatusCode = 400; return; }
                byte[] piece;
                long? next;
                try { (piece, next) = await Task.Run(() => file.Piece(Math.Max(0, at))); }
                catch (InvalidDataException) { response.StatusCode = 502; return; }
                response.ContentType = "video/mp4";
                response.AddHeader("X-Next", next is { } n ? n.ToString(CultureInfo.InvariantCulture) : "end");
                body = piece;
                break;
            default:
                response.StatusCode = 400;
                return;
        }
        response.ContentLength64 = body.Length;
        await response.OutputStream.WriteAsync(body);
    }

    /// <summary>Opens the video: its picture's size and rate, its sound, its length, and the MP4 header (the parameter
    /// sets from encoding its first frame).</summary>
    internal static unsafe Transcoded Open(Func<Input> open, int sound = -1, Encoders.Choice? encoder = null)
    {
        if (!Ff.Started) throw new InvalidDataException("no ffmpeg");
        var t = new Transcoded(open, sound) { encoder = encoder ?? Encoders.Choose() };
        lock (t.gate)
        {
            var s = t.SessionFor(0);
            var first = s.NextFrame();
            if (first is null) throw new InvalidDataException("no picture");
            (t.width, t.height) = (first->width, first->height);
            using (var e = new Encoder(t.encoder, t.width, t.height, t.rate))
            {
                first->pts = 0;
                e.Put(first);
                byte[]? sps = null, pps = null;
                foreach (var (data, _, _) in e.Drain()) H264.Read(data, ref sps, ref pps);
                if (sps is null || pps is null) throw new InvalidDataException("no H.264 parameter sets");
                (t.sps, t.pps) = (sps, pps);
            }
            t.Close();   // the first frame was taken; the first piece reads from the start again
            t.header = Fmp4.Header(t.sps, t.pps, t.width, t.height, 1, 1, t.flac, 16, MaxBlock);
        }
        return t;
    }

    // The open session, or a new one; a new one at the start, `at` 0.
    Session SessionFor(long at)
    {
        if (session is null || (at == 0 && session.Next != 0)) { Close(); session = new Session(this, open()); }
        lock (live)
        {
            live.Remove(this);
            live.AddLast(this);
            // The oldest other session closed, so a long run of videos does not keep their files and buffers open.
            if (live.Count > OpenSessions && live.First!.Value is var old && Monitor.TryEnter(old.gate))
            {
                try { old.Close(); }
                finally { Monitor.Exit(old.gate); }
            }
        }
        return session;
    }

    /// <summary>The video under `key` let go of and forgotten, its session closed, so its file can be deleted
    /// (docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.6); one asked for again opens anew.</summary>
    internal static void Forget(string key)
    {
        if (opened.TryRemove(key, out var task) && task.IsCompletedSuccessfully) task.Result.Release();
    }

    /// <summary>The open session closed (its file let go); the next piece opens it again.</summary>
    internal void Release()
    {
        lock (gate) Close();
    }

    void Close()
    {
        session?.Dispose();
        session = null;
        lock (live) live.Remove(this);
    }

    /// <summary>The piece from `at` (90 kHz ticks from the start): the frames from there for a piece's length, encoded
    /// anew; the sound of the same time; the time to ask next, null at the end.</summary>
    internal (byte[], long?) Piece(long at)
    {
        lock (gate)
        {
            var s = SessionFor(at);
            try { return Piece(s, at); }
            catch
            {
                Close();
                throw;
            }
        }
    }

    unsafe (byte[], long?) Piece(Session s, long at)
    {
        var frame = MpegTs.Ticks * (long)rate.den / Math.Max(1, rate.num);
        if (s.Next != at) s.Seek(at, frame / 2);
        var until = at + PieceTicks;
        var video = new List<Sample>();
        long? start = null, stop = null;
        using (var e = new Encoder(encoder, width, height, rate))
        {
            while (s.NextFrame() is var f && f is not null)
            {
                var time = s.Time(f);
                if (time < at - frame / 2) { s.Consume(); continue; }
                if (time >= until) { stop = time; break; }   // kept for the next piece
                start ??= time;
                f->pts = time;
                e.Put(f);
                s.Consume();
                Collect(e.Take());
            }
            Collect(e.Drain());
        }
        s.Next = stop ?? -1;
        if (video.Count == 0 || start is null) return ([], null);
        var last = stop ?? video[^1].Time + frame;
        for (var i = 0; i < video.Count; i++)
        {
            var next = i + 1 < video.Count ? video[i + 1].Time : last;
            video[i] = video[i] with { Duration = (int)Math.Max(1, next - video[i].Time) };
        }
        var output = new MemoryStream();
        output.Write(Fmp4.Piece(1, Interlocked.Increment(ref sequence), video));
        if (flac is not null && s.Sound(flac, start.Value, stop ?? long.MaxValue, MaxBlock) is { Count: > 0 } audio)
            output.Write(Fmp4.Piece(2, Interlocked.Increment(ref sequence), audio));
        return (output.ToArray(), stop);

        void Collect(List<(byte[] Data, long Time, bool Key)> packets)
        {
            foreach (var (data, time, key) in packets)
            {
                byte[]? sp = null, pp = null;
                if (H264.Read(data, ref sp, ref pp) is not { } h) continue;
                if (video.Count == 0 && !(key || h.Key)) continue;
                video.Add(new Sample(time, 0, h.Data, video.Count == 0 || key || h.Key));
            }
        }
    }

    /// <summary>
    /// One reading of the video: its input, its decoders, the filter graph and the sound so far. Frames come out
    /// deinterlaced, square and in the encoder's pixel format; times are 90 kHz ticks from the video's start.
    /// </summary>
    sealed unsafe class Session : IDisposable
    {
        readonly Transcoded owner;
        readonly Input input;
        readonly AVFormatContext* format;
        readonly int video, audio;
        readonly AVRational videoBase, audioBase;
        readonly long zero;   // the video's start, in ticks
        AVCodecContext* picture, sound;
        AVFilterGraph* graph;
        AVFilterContext* source, sink;
        (int W, int H, int Format, int SarNum, int SarDen) shape;   // what the graph was made for
        SwrContext* resampler;
        readonly AVPacket* packet;
        readonly AVFrame* decoded, filtered, heard;
        readonly Queue<nint> held = new();   // picture packets read while the sound caught up
        bool ended, drained, flushed, ready, keyWanted;
        long lastPts = AV_NOPTS_VALUE;
        // The sound read so far: runs of interleaved 16-bit samples, each from its first sample's index.
        readonly List<(long At, List<int> Pcm)> runs = [];
        int channels, sampleRate;

        public long Next;   // where the next piece is expected from (ticks), -1 when not known

        public Session(Transcoded owner, Input input)
        {
            this.owner = owner;
            this.input = input;
            format = input.Format;
            video = input.Best(AVMediaType.AVMEDIA_TYPE_VIDEO);
            if (video < 0) { input.Dispose(); throw new InvalidDataException("no picture"); }
            audio = owner.sound >= 0 ? DvdSound(owner.sound) : -1;
            if (audio < 0) audio = input.Best(AVMediaType.AVMEDIA_TYPE_AUDIO);
            for (var i = 0; i < (int)format->nb_streams; i++)
                if (i != video && i != audio) format->streams[i]->discard = AVDiscard.AVDISCARD_ALL;
            var v = format->streams[video];
            videoBase = v->time_base;
            zero = format->start_time != AV_NOPTS_VALUE ? av_rescale_q(format->start_time, new AVRational { num = 1, den = AV_TIME_BASE }, Ticks)
                : v->start_time != AV_NOPTS_VALUE ? av_rescale_q(v->start_time, videoBase, Ticks) : 0;
            var r = v->avg_frame_rate.num > 0 && v->avg_frame_rate.den > 0 ? v->avg_frame_rate : v->r_frame_rate;
            if (r.num > 0 && r.den > 0 && r.num / r.den is > 0 and < 200) owner.rate = r;
            if (format->duration > 0) owner.end = av_rescale_q(format->duration, new AVRational { num = 1, den = AV_TIME_BASE }, Ticks);
            try
            {
                picture = Decoder(v);
                if (audio >= 0)
                {
                    var a = format->streams[audio];
                    audioBase = a->time_base;
                    try
                    {
                        sound = Decoder(a);
                        sampleRate = sound->sample_rate;
                        channels = sound->ch_layout.nb_channels is var c and > 0 and <= 8 ? c : 2;
                        if (sampleRate > 0) owner.flac ??= new Flac(sampleRate, channels, 16, false);
                        if (owner.flac is { } f && (f.Rate != sampleRate || f.Channels != channels)) { Free(ref sound); audio = -1; }
                    }
                    catch (InvalidDataException) { audio = -1; }   // no sound: the picture plays alone
                }
                packet = av_packet_alloc();
                decoded = av_frame_alloc();
                filtered = av_frame_alloc();
                heard = av_frame_alloc();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        static readonly AVRational Ticks = new() { num = 1, den = MpegTs.Ticks };

        // A DVD's sound by its number: AC-3 0x80+n, DTS 0x88+n, LPCM 0xA0+n (private stream 1), MPEG 0x1C0+n.
        int DvdSound(int n)
        {
            for (var i = 0; i < (int)format->nb_streams; i++)
            {
                var s = format->streams[i];
                if (s->codecpar->codec_type != AVMediaType.AVMEDIA_TYPE_AUDIO) continue;
                var id = s->id;
                if ((id is >= 0x80 and <= 0xAF && (id & 7) == n) || (id is >= 0x1C0 and <= 0x1DF && (id & 0x1F) == n)) return i;
            }
            return -1;
        }

        static AVCodecContext* Decoder(AVStream* s)
        {
            var codec = avcodec_find_decoder(s->codecpar->codec_id);
            if (codec is null) throw new InvalidDataException("no decoder");
            var c = avcodec_alloc_context3(codec);
            try
            {
                Ff.Check(avcodec_parameters_to_context(c, s->codecpar), "decoder parameters");
                c->pkt_timebase = s->time_base;
                c->thread_count = 0;   // as many as libavcodec thinks fit
                Ff.Check(avcodec_open2(c, codec, null), "decoder");
                return c;
            }
            catch
            {
                avcodec_free_context(&c);
                throw;
            }
        }

        static void Free(ref AVCodecContext* c)
        {
            if (c is null) return;
            var p = c;
            avcodec_free_context(&p);
            c = null;
        }

        /// <summary>A frame's time in ticks from the video's start.</summary>
        public long Time(AVFrame* f) => av_rescale_q(f->pts, av_buffersink_get_time_base(sink), Ticks) - zero;

        /// <summary>The next frame, filtered (it stays the next until Consume); null at the end.</summary>
        public AVFrame* NextFrame()
        {
            while (true)
            {
                if (ready) return filtered;
                if (sink is not null)
                {
                    var r = av_buffersink_get_frame(sink, filtered);
                    if (r >= 0) { ready = true; continue; }
                    if (r == AVERROR_EOF) return null;
                }
                var got = avcodec_receive_frame(picture, decoded);
                if (got >= 0)
                {
                    Filter();
                    continue;
                }
                if (got == AVERROR_EOF)
                {
                    if (sink is null) return null;
                    if (!flushed) { av_buffersrc_add_frame_flags(source, null, 0); flushed = true; continue; }
                    return null;
                }
                if (held.Count > 0)
                {
                    var p = (AVPacket*)held.Dequeue();
                    avcodec_send_packet(picture, p);
                    av_packet_free(&p);
                    continue;
                }
                if (ended)
                {
                    if (drained) return null;
                    avcodec_send_packet(picture, null);
                    drained = true;
                    continue;
                }
                Read(keep: false);
            }
        }

        /// <summary>The frame NextFrame gave is used.</summary>
        public void Consume()
        {
            av_frame_unref(filtered);
            ready = false;
        }

        // One packet read: the picture's to its decoder (or held), the sound's decoded at once.
        void Read(bool keep)
        {
            var r = av_read_frame(format, packet);
            if (r < 0)
            {
                ended = true;
                if (sound is not null) { avcodec_send_packet(sound, null); Hear(); }
                return;
            }
            try
            {
                if (packet->stream_index == video)
                {
                    if (keep) held.Enqueue((nint)av_packet_clone(packet));
                    else avcodec_send_packet(picture, packet);
                }
                else if (packet->stream_index == audio && sound is not null && avcodec_send_packet(sound, packet) >= 0) Hear();
            }
            finally { av_packet_unref(packet); }
        }

        // A decoded picture into the graph, the graph made anew when the picture's type changed (the Stardance DVD:
        // a display extension appears in the sequence header).
        void Filter()
        {
            if (keyWanted)
            {
                if ((decoded->flags & AV_FRAME_FLAG_KEY) == 0 && decoded->pict_type != AVPictureType.AV_PICTURE_TYPE_I) { av_frame_unref(decoded); return; }
                keyWanted = false;
            }
            var pts = decoded->best_effort_timestamp;
            if (pts == AV_NOPTS_VALUE) pts = lastPts == AV_NOPTS_VALUE ? 0 : lastPts + av_rescale_q(1, av_inv_q(owner.rate), videoBase);
            decoded->pts = lastPts = pts;
            var sar = decoded->sample_aspect_ratio;
            if (sar.num <= 0 || sar.den <= 0) sar = av_guess_sample_aspect_ratio(format, format->streams[video], decoded);
            if (sar.num <= 0 || sar.den <= 0) sar = Ff.Rational(1, 1);
            var now = (decoded->width, decoded->height, decoded->format, sar.num, sar.den);
            if (graph is null || now != shape) Graph(now);
            decoded->sample_aspect_ratio = sar;
            var r = av_buffersrc_add_frame_flags(source, decoded, 0);
            av_frame_unref(decoded);
            Ff.Check(r, "filter");
        }

        void Graph((int W, int H, int Format, int SarNum, int SarDen) s)
        {
            if (graph is not null) { var g = graph; avfilter_graph_free(&g); }
            shape = s;
            flushed = false;
            graph = avfilter_graph_alloc();
            var args = string.Create(CultureInfo.InvariantCulture,
                $"video_size={s.W}x{s.H}:pix_fmt={s.Format}:time_base={videoBase.num}/{videoBase.den}:pixel_aspect={s.SarNum}/{s.SarDen}");
            AVFilterContext* src, snk;
            Ff.Check(avfilter_graph_create_filter(&src, avfilter_get_by_name("buffer"), "in", args, null, graph), "filter source");
            Ff.Check(avfilter_graph_create_filter(&snk, avfilter_get_by_name("buffersink"), "out", null, null, graph), "filter sink");
            source = src;
            sink = snk;
            // The size as encoded: set once (from the first picture), so a later change of type keeps it.
            var size = owner.width > 0
                ? string.Create(CultureInfo.InvariantCulture, $"{owner.width}:{owner.height}")
                : "w='trunc(iw*sar/2)*2':h='trunc(ih/2)*2'";
            var chain = $"bwdif=mode=send_frame:deint=interlaced,scale={size}:flags=bicubic,setsar=1,format={owner.encoder.PixelFormat}";
            var outputs = avfilter_inout_alloc();
            var inputs = avfilter_inout_alloc();
            try
            {
                outputs->name = av_strdup("in");
                outputs->filter_ctx = src;
                inputs->name = av_strdup("out");
                inputs->filter_ctx = snk;
                Ff.Check(avfilter_graph_parse_ptr(graph, chain, &inputs, &outputs, null), "filter chain");
                Ff.Check(avfilter_graph_config(graph, null), "filter graph");
            }
            finally
            {
                avfilter_inout_free(&inputs);
                avfilter_inout_free(&outputs);
            }
        }

        // The sound decoder's frames as 16-bit runs.
        void Hear()
        {
            while (avcodec_receive_frame(sound, heard) >= 0)
            {
                try { Keep(); }
                finally { av_frame_unref(heard); }
            }
        }

        void Keep()
        {
            var count = heard->nb_samples;
            if (count <= 0 || heard->sample_rate != sampleRate) return;
            if (resampler is null)
            {
                AVChannelLayout layout;
                av_channel_layout_default(&layout, channels);
                SwrContext* s = null;
                Ff.Check(swr_alloc_set_opts2(&s, &layout, AVSampleFormat.AV_SAMPLE_FMT_S16, sampleRate,
                    &heard->ch_layout, (AVSampleFormat)heard->format, heard->sample_rate, 0, null), "resampler");
                if (swr_init(s) < 0) { swr_free(&s); throw new InvalidDataException("resampler"); }
                resampler = s;
            }
            var pcm = new short[(count + 64) * channels];
            int n;
            fixed (short* o = pcm)
            {
                var outs = (byte*)o;
                n = swr_convert(resampler, &outs, count + 64, heard->extended_data, count);
            }
            if (n <= 0) return;
            var pts = heard->best_effort_timestamp;
            long at;
            var lastEnd = runs.Count > 0 ? runs[^1].At + runs[^1].Pcm.Count / channels : -1;
            if (pts == AV_NOPTS_VALUE) at = Math.Max(0, lastEnd);
            else at = av_rescale_q(pts, audioBase, new AVRational { num = 1, den = sampleRate }) - zero * sampleRate / MpegTs.Ticks;
            // A run that starts where the last ends is put after it (its own time drifts by rounding).
            if (lastEnd >= 0 && Math.Abs(at - lastEnd) <= sampleRate / 100) at = lastEnd;
            List<int> run;
            if (at == lastEnd) run = runs[^1].Pcm;
            else { run = new List<int>(n * channels); runs.Add((at, run)); }
            for (var i = 0; i < n * channels; i++) run.Add(pcm[i]);
        }

        long SoundEnd => runs.Count > 0 ? runs[^1].At + runs[^1].Pcm.Count / channels : long.MinValue;

        /// <summary>The sound from `start` to `stop` (ticks) as FLAC frames numbered by their first sample; what lies
        /// before `stop` let go. Reads on (holding the picture's packets) until the sound reaches `stop`.</summary>
        public List<Sample> Sound(Flac flac, long start, long stop, int maxBlock)
        {
            var o = new List<Sample>();
            if (sound is null) return o;
            long Index(long t) => t == long.MaxValue ? long.MaxValue : (long)Math.Round(t * (double)sampleRate / MpegTs.Ticks);
            var first = Index(start);
            var last = Index(stop);
            while (!ended && SoundEnd < last && held.Count < MaxHeld) Read(keep: true);
            foreach (var (at, pcm) in runs)
            {
                var span = CollectionsMarshal.AsSpan(pcm);
                var count = span.Length / channels;
                for (var k = 0; k < count;)
                {
                    var index = at + k;
                    if (index < first) { k += (int)Math.Min(count - k, first - index); continue; }
                    if (index >= last) break;
                    var n = (int)Math.Min(Math.Min(maxBlock, count - k), last - index);
                    o.Add(new Sample(index, n, flac.Frame(span.Slice(k * channels, n * channels), n, index), true));
                    k += n;
                }
            }
            // Keep only what lies at or after `last`.
            for (var i = runs.Count - 1; i >= 0; i--)
            {
                var (at, pcm) = runs[i];
                var count = pcm.Count / channels;
                if (at + count <= last) runs.RemoveAt(i);
                else if (at < last)
                {
                    var cut = (int)(last - at);
                    pcm.RemoveRange(0, cut * channels);
                    runs[i] = (last, pcm);
                }
            }
            return o;
        }

        /// <summary>Goes to `at` (ticks): the key frame at or before it. A seek that lands past it (more than `slack`) is
        /// set earlier, by Back, then twice that, and so on.</summary>
        public void Seek(long at, long slack)
        {
            for (var round = 0; ; round++)
            {
                var target = round == 0 ? at : Math.Max(0, at - (Back << (round - 1)));
                av_seek_frame(format, video, av_rescale_q(target + zero, Ticks, videoBase), AVSEEK_FLAG_BACKWARD);
                Reset();
                var f = NextFrame();
                if (f is null || target == 0 || Time(f) <= at + Math.Max(slack, MpegTs.Ticks / 50)) break;
            }
            Next = at;
        }

        void Reset()
        {
            avcodec_flush_buffers(picture);
            if (sound is not null) avcodec_flush_buffers(sound);
            while (held.Count > 0) { var p = (AVPacket*)held.Dequeue(); av_packet_free(&p); }
            if (graph is not null) { var g = graph; avfilter_graph_free(&g); graph = null; source = sink = null; }
            av_frame_unref(filtered);
            runs.Clear();
            (ended, drained, flushed, ready, keyWanted) = (false, false, false, false, true);
            lastPts = AV_NOPTS_VALUE;
        }

        public void Dispose()
        {
            while (held.Count > 0) { var p = (AVPacket*)held.Dequeue(); av_packet_free(&p); }
            if (graph is not null) { var g = graph; avfilter_graph_free(&g); graph = null; }
            if (resampler is not null) { var s = resampler; swr_free(&s); resampler = null; }
            Free(ref picture);
            Free(ref sound);
            var pk = packet; if (pk is not null) av_packet_free(&pk);
            foreach (var f in new[] { (nint)decoded, (nint)filtered, (nint)heard })
                if (f != 0) { var fr = (AVFrame*)f; av_frame_free(&fr); }
            input.Dispose();
        }
    }

    /// <summary>An H.264 encoder of one piece: frames in, Annex B packets out, no B frames.</summary>
    sealed unsafe class Encoder : IDisposable
    {
        AVCodecContext* context;
        readonly AVPacket* packet = av_packet_alloc();
        readonly List<(byte[], long, bool)> pending = [];

        public Encoder(Encoders.Choice choice, int width, int height, AVRational rate)
        {
            context = Encoders.Open(choice, width, height, rate,
                Math.Max(Bitrate, Bitrate * width * height / (720 * 576)));
        }

        public void Put(AVFrame* frame)
        {
            frame->pict_type = AVPictureType.AV_PICTURE_TYPE_NONE;
            var r = avcodec_send_frame(context, frame);
            if (r == AVERROR(11 /* EAGAIN */)) { Receive(); r = avcodec_send_frame(context, frame); }
            Ff.Check(r, "encode");
            Receive();
        }

        /// <summary>What came out so far.</summary>
        public List<(byte[] Data, long Time, bool Key)> Take()
        {
            var all = new List<(byte[], long, bool)>(pending);
            pending.Clear();
            return all;
        }

        /// <summary>The rest, after the last frame.</summary>
        public List<(byte[] Data, long Time, bool Key)> Drain()
        {
            avcodec_send_frame(context, null);
            Receive();
            return Take();
        }

        void Receive()
        {
            while (avcodec_receive_packet(context, packet) >= 0)
            {
                var bytes = new byte[packet->size];
                Marshal.Copy((IntPtr)packet->data, bytes, 0, bytes.Length);
                pending.Add((bytes, packet->pts, (packet->flags & AV_PKT_FLAG_KEY) != 0));
                av_packet_unref(packet);
            }
        }

        public void Dispose()
        {
            var c = context;
            avcodec_free_context(&c);
            context = null;
            var p = packet;
            av_packet_free(&p);
        }
    }
}
