using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Imostra.Media.Mts;
using static Imostra.Media.Dvd.Mf;

namespace Imostra.Media.Dvd;

/// <summary>
/// A DVD's video (a VOB, or a title's VOBs one after another) played while it is made into H.264 and FLAC
/// (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.4). The page cannot play MPEG-2, so Media Foundation's source reader unpacks the
/// MPEG program stream, decodes the picture (Windows' MPEG-2 decoder) deinterlaced and the sound as PCM; the picture is
/// encoded again by Windows' H.264 encoder, the sound made FLAC, and both written as the MP4 pieces the `.mts` player
/// takes (`?mts=info`, `init`, `piece&amp;at=T`, mtsplayer.js), so it winds both ways. Each piece is encoded by an
/// encoder of its own, so it starts on a key frame and stands alone.
/// </summary>
sealed class VobFile
{
    // How long a piece is (in 90 kHz ticks), how far before a time a seek is first set again when it landed past it,
    // and the picture's bit rate: chosen, not measured.
    const long PieceTicks = 10 * MpegTs.Ticks;
    const long Back = 10_000_000;
    const uint Bitrate = 4_000_000;   // at DVD size (720x576); a larger picture gets as much per pixel (a Blu-ray's 1920x1080: 5 times)
    const int MaxBlock = 4608;

    static readonly ConcurrentDictionary<string, Task<VobFile>> opened = new(StringComparer.OrdinalIgnoreCase);
    static uint sequence;

    readonly Func<Stream> open;
    readonly string name;   // the name Media Foundation goes by: its extension says the container
    int width, height, pixelWidth = 1, pixelHeight = 1, rateNum = 25, rateDen = 1;
    long end;   // the length in 90 kHz ticks
    Flac? sound;
    byte[] sps = [], pps = [], header = [];

    VobFile(Func<Stream> open, string name) => (this.open, this.name) = (open, name);

    int Shown => width * pixelWidth / pixelHeight;
    internal string Mime => $"video/mp4; codecs=\"avc1.{sps[1]:x2}{sps[2]:x2}{sps[3]:x2}{(sound is null ? "" : ",flac")}\"";
    internal long Length => end;
    internal (int Width, int Height) Size => (Shown, height);
    internal byte[] Header => header;

    /// <summary>Whether a path is played through here: a VOB.</summary>
    public static bool Handles(string path) => path.EndsWith(".vob", StringComparison.OrdinalIgnoreCase);

    /// <summary>Answers one of the player's requests for the video under `key`, its bytes from `open`; `name` (as
    /// `video.vob`, `video.m2ts`) tells Media Foundation the container.</summary>
    public static async Task Serve(string key, Func<Stream> open, string op, HttpListenerRequest request, HttpListenerResponse response,
        string name = "video.vob")
    {
        VobFile file;
        try { file = await opened.GetOrAdd(key, _ => Task.Run(() => Open(open, name))); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or COMException)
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
                    ["width"] = file.Shown,
                    ["height"] = file.height,
                }.ToJsonString());
                break;
            case "init":
                response.ContentType = "video/mp4";
                body = file.header;
                break;
            case "piece":
                if (!long.TryParse(request.QueryString["at"], NumberStyles.Integer, CultureInfo.InvariantCulture, out var at)) { response.StatusCode = 400; return; }
                var (piece, next) = await Task.Run(() => file.Piece(Math.Max(0, at)));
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

    /// <summary>Opens the video: its picture's size, shape and rate, its sound, its length, and the MP4 header (the
    /// parameter sets from encoding its first frame).</summary>
    internal static VobFile Open(Func<Stream> open, string name = "video.vob")
    {
        if (!Started) throw new InvalidDataException("no Media Foundation");
        var f = new VobFile(open, name);
        using (var video = Reader.Of(open, FirstVideo, name))
        {
            var a = Attributes(video.Type);
            if (a.GetUINT64(FrameSize, out var wh) < 0) throw new InvalidDataException("no picture size");
            (f.width, f.height) = ((int)(wh >> 32), (int)(wh & 0xFFFFFFFF));
            if (a.GetUINT64(PixelAspect, out var par) >= 0 && (uint)par > 0 && (par >> 32) > 0)
                (f.pixelWidth, f.pixelHeight) = ((int)(par >> 32), (int)(uint)par);
            if (a.GetUINT64(FrameRate, out var fr) >= 0 && (uint)fr > 0 && (fr >> 32) > 0)
                (f.rateNum, f.rateDen) = ((int)(fr >> 32), (int)(uint)fr);
            f.end = video.Length * 9 / 1000;
            using var encoder = new Encoder(f.width, f.height, f.rateNum, f.rateDen);
            var first = video.Next(out var time) ?? throw new InvalidDataException("no picture");
            try { encoder.Put(first, time, FrameTime(f)); }
            finally { Marshal.ReleaseComObject(first); }
            byte[]? sps = null, pps = null;
            foreach (var (data, _) in encoder.Drain()) H264.Read(data, ref sps, ref pps);
            if (sps is null || pps is null) encoder.ParameterSets(ref sps, ref pps);
            if (sps is null || pps is null) throw new InvalidDataException("no H.264 parameter sets");
            (f.sps, f.pps) = (sps, pps);
        }
        try
        {
            using var audio = Reader.Of(open, FirstAudio, name);
            var a = Attributes(audio.Type);
            if (a.GetUINT32(AudioRate, out var rate) >= 0 && a.GetUINT32(AudioChannels, out var channels) >= 0 && channels is > 0 and <= 8)
                f.sound = new Flac((int)rate, (int)channels, 16, false);
        }
        catch (Exception ex) when (ex is InvalidDataException or COMException) { }   // no sound: the picture plays alone
        f.header = Fmp4.Header(f.sps, f.pps, f.width, f.height, f.pixelWidth, f.pixelHeight, f.sound, 16, MaxBlock);
        return f;
    }

    // One frame's time in 100 ns.
    static long FrameTime(VobFile f) => 10_000_000L * f.rateDen / f.rateNum;

    /// <summary>The piece from `at` (90 kHz ticks from the start): the frames from there for a piece's length, encoded
    /// anew; the sound of the same time; the time to ask next, null at the end.</summary>
    internal (byte[], long?) Piece(long at)
    {
        var from = at * 1000 / 9;                       // 100 ns
        var until = (at + PieceTicks) * 1000 / 9;
        var frame = FrameTime(this);
        var video = new List<Sample>();
        long? start = null, stop = null;
        var ended = true;
        using (var reader = Reader.Of(open, FirstVideo, name))
        using (var encoder = new Encoder(width, height, rateNum, rateDen))
        {
            foreach (var (sample, time) in reader.From(from, frame / 2))
            {
                try
                {
                    if (time >= until) { stop = time; ended = false; break; }
                    start ??= time;
                    encoder.Put(sample, time, frame);
                }
                finally { Marshal.ReleaseComObject(sample); }
            }
            foreach (var (data, time) in encoder.Drain())
            {
                byte[]? s = null, p = null;
                if (H264.Read(data, ref s, ref p) is not { } f) continue;
                video.Add(new Sample(time * 9 / 1000, 0, f.Data, video.Count == 0));
            }
        }
        if (video.Count == 0 || start is null) return ([], null);
        var last = (stop ?? video[^1].Time * 1000 / 9 + frame) * 9 / 1000;
        for (var i = 0; i < video.Count; i++)
        {
            var next = i + 1 < video.Count ? video[i + 1].Time : last;
            video[i] = video[i] with { Duration = (int)Math.Max(1, next - video[i].Time) };
        }
        var output = new MemoryStream();
        output.Write(Fmp4.Piece(1, Interlocked.Increment(ref sequence), video));
        if (sound is not null && Sounds(start.Value, stop ?? long.MaxValue) is { Count: > 0 } audio)
            output.Write(Fmp4.Piece(2, Interlocked.Increment(ref sequence), audio));
        return (output.ToArray(), ended ? null : stop!.Value * 9 / 1000);
    }

    // The sound from `start` to `stop` (100 ns) as FLAC frames, each numbered by its first sample.
    List<Sample> Sounds(long start, long stop)
    {
        var o = new List<Sample>();
        var rate = sound!.Rate;
        var channels = sound.Channels;
        long Index(long t) => (long)Math.Round(t * (double)rate / 10_000_000);
        var first = Index(start);
        var last = stop == long.MaxValue ? long.MaxValue : Index(stop);
        var pcm = new List<int>();
        long at = -1;   // the sample index of pcm[0]
        try
        {
            using var reader = Reader.Of(open, FirstAudio, name);
            foreach (var (sample, time) in reader.From(start, 0))
            {
                try
                {
                    var values = Pcm16(sample);
                    var index = Index(time);
                    if (at < 0) at = index;
                    var have = at + pcm.Count / channels;
                    // A block that starts where the sound so far ends is put after it (its own time drifts by rounding).
                    if (Math.Abs(index - have) > rate / 100) { Flush(); pcm.Clear(); at = index; }
                    pcm.AddRange(values);
                    if (at + pcm.Count / channels >= last) break;
                }
                finally { Marshal.ReleaseComObject(sample); }
            }
            Flush();
        }
        catch (Exception ex) when (ex is InvalidDataException or COMException) { }
        return o;

        void Flush()
        {
            if (at < 0) return;
            var span = CollectionsMarshal.AsSpan(pcm);
            var count = span.Length / channels;
            for (var k = 0; k < count;)
            {
                var index = at + k;
                if (index < first) { k += (int)Math.Min(count - k, first - index); continue; }
                if (index >= last) break;
                var n = (int)Math.Min(Math.Min(MaxBlock, count - k), last - index);
                o.Add(new Sample(index, n, sound.Frame(span.Slice(k * channels, n * channels), n, index), true));
                k += n;
            }
        }
    }

    // A PCM sample's 16-bit values, interleaved.
    static int[] Pcm16(IMFSample sample)
    {
        if (sample.ConvertToContiguousBuffer(out var buffer) < 0) return [];
        try
        {
            if (buffer.Lock(out var data, out _, out var length) < 0) return [];
            try
            {
                var shorts = new short[length / 2];
                Marshal.Copy(data, shorts, 0, shorts.Length);
                return Array.ConvertAll(shorts, s => (int)s);
            }
            finally { buffer.Unlock(); }
        }
        finally { Marshal.ReleaseComObject(buffer); }
    }

    /// <summary>A source reader over a fresh stream of the video, its one stream (picture or sound) selected and
    /// decoded: the picture as NV12 deinterlaced, the sound as 16-bit PCM.</summary>
    sealed class Reader : IDisposable
    {
        readonly Stream stream;
        readonly IntPtr byteStream;
        readonly IMFSourceReader reader;
        readonly uint index;
        public object Type { get; }
        public long Length { get; }   // 100 ns; 0 when not known

        Reader(Stream stream, IntPtr byteStream, IMFSourceReader reader, uint index, object type, long length) =>
            (this.stream, this.byteStream, this.reader, this.index, Type, Length) = (stream, byteStream, reader, index, type, length);

        public static Reader Of(Func<Stream> open, uint index, string name)
        {
            var stream = open();
            IntPtr byteStream = IntPtr.Zero;
            IMFSourceReader? reader = null;
            try
            {
                if (MFCreateMFByteStreamOnStream(new ComStream(stream), out byteStream) < 0) throw new InvalidDataException("no byte stream");
                // The name the source resolver goes by: an MPEG program stream (`.vob`) or transport stream (`.m2ts`).
                if (Marshal.GetObjectForIUnknown(byteStream) is IMFAttributes named) named.SetString(OriginName, name);
                if (MFCreateAttributes(out var attributes, 1) < 0) throw new InvalidDataException("no attributes");
                if (index == FirstVideo) attributes.SetUINT32(AdvancedVideoProcessing, 1);
                if (MFCreateSourceReaderFromByteStream(byteStream, attributes, out reader) < 0) throw new InvalidDataException("not readable");
                reader.SetStreamSelection(AllStreams, false);
                if (reader.SetStreamSelection(index, true) < 0) throw new InvalidDataException("no such stream");
                var wanted = index == FirstVideo ? NewType(Video, Nv12) : NewType(Audio, Pcm);
                if (index == FirstVideo) Attributes(wanted).SetUINT32(InterlaceMode, 2 /* progressive */);
                else Attributes(wanted).SetUINT32(AudioBits, 16);
                if (reader.SetCurrentMediaType(index, IntPtr.Zero, wanted) < 0) throw new InvalidDataException("not decodable");
                if (reader.GetCurrentMediaType(index, out var type) < 0) throw new InvalidDataException("no type");
                var length = reader.GetPresentationAttribute(MediaSource, Duration, out var d) >= 0 && d.Type == 21 ? d.Value : 0;
                return new Reader(stream, byteStream, reader, index, type, length);
            }
            catch
            {
                if (reader is not null) Marshal.ReleaseComObject(reader);
                if (byteStream != IntPtr.Zero) Marshal.Release(byteStream);
                stream.Dispose();
                throw;
            }
        }

        /// <summary>The next sample and its time (100 ns); null at the end.</summary>
        public IMFSample? Next(out long time)
        {
            while (true)
            {
                if (reader.ReadSample(index, 0, out _, out var flags, out time, out var sample) < 0) return null;
                if (sample is not null) return sample;
                if ((flags & 0x2 /* end of stream */) != 0) return null;
            }
        }

        /// <summary>The samples from `from` (100 ns) on, those more than `slack` before it left out. A seek that lands
        /// past it is set earlier (by Back, then twice that, and so on) and read forward: the sound's seek can land far past
        /// (seen on a title's sound after a cell change: a seek to 132 s, also to 131 s to 152 s, landing at 174 s), and
        /// a piece without its sound never fills the player's buffer, so the player asks it again and again.</summary>
        public IEnumerable<(IMFSample Sample, long Time)> From(long from, long slack)
        {
            for (var round = 0; ; round++)
            {
                var at = round == 0 ? from : Math.Max(0, from - (Back << (round - 1)));
                if (at > 0 || round > 0) Seek(at);
                var sample = Next(out var time);
                // After a seek the sound's first block can come stamped near the start (seen: 0.03 s, 0.06 s), left
                // from before it: not where the seek landed.
                while (sample is not null && time < at - 2 * Back)
                {
                    Marshal.ReleaseComObject(sample);
                    sample = Next(out time);
                }
                if (sample is null) yield break;
                if (time > from + Math.Max(slack, 200_000) && at > 0)
                {
                    Marshal.ReleaseComObject(sample);
                    continue;
                }
                while (sample is not null)
                {
                    if (time >= from - slack) yield return (sample, time);
                    else Marshal.ReleaseComObject(sample);
                    sample = Next(out time);
                }
                yield break;
            }
        }

        void Seek(long at)
        {
            var position = new PropVariant { Type = 20 /* VT_I8 */, Value = at };
            reader.SetCurrentPosition(Guid.Empty, ref position);
        }

        public void Dispose()
        {
            Marshal.ReleaseComObject(Type);
            Marshal.ReleaseComObject(reader);
            Marshal.Release(byteStream);
            stream.Dispose();
        }
    }

    /// <summary>Windows' H.264 encoder (software), NV12 in, Annex B out, no B frames.</summary>
    sealed class Encoder : IDisposable
    {
        readonly IMFTransform mft;
        readonly OutputStreamInfo info;
        readonly int width, height;

        public Encoder(int width, int height, int rateNum, int rateDen)
        {
            (this.width, this.height) = (width, height);
            var type = System.Type.GetTypeFromCLSID(H264Encoder) ?? throw new InvalidDataException("no H.264 encoder");
            mft = (IMFTransform)(Activator.CreateInstance(type) ?? throw new InvalidDataException("no H.264 encoder"));
            var output = NewType(Video, H264Format);
            var o = Attributes(output);
            o.SetUINT32(AvgBitrate, (uint)Math.Max(Bitrate, (long)Bitrate * width * height / (720 * 576)));
            o.SetUINT64(FrameSize, Pair(width, height));
            o.SetUINT64(FrameRate, Pair(rateNum, rateDen));
            o.SetUINT64(PixelAspect, Pair(1, 1));
            o.SetUINT32(InterlaceMode, 2);
            o.SetUINT32(Mpeg2Profile, 66 /* baseline: no B frames, so each frame comes out in its own order */);
            Check(mft.SetOutputType(0, output, 0), "H.264 output type");
            var input = NewType(Video, Nv12);
            var i = Attributes(input);
            i.SetUINT64(FrameSize, Pair(width, height));
            i.SetUINT64(FrameRate, Pair(rateNum, rateDen));
            i.SetUINT64(PixelAspect, Pair(1, 1));
            i.SetUINT32(InterlaceMode, 2);
            Check(mft.SetInputType(0, input, 0), "H.264 input type");
            Check(mft.GetOutputStreamInfo(0, out info), "H.264 output info");
            mft.ProcessMessage(0x10000000 /* begin streaming */, IntPtr.Zero);
            mft.ProcessMessage(0x10000003 /* start of stream */, IntPtr.Zero);
        }

        static void Check(int hr, string what) { if (hr < 0) throw new InvalidDataException($"{what}: 0x{hr:x8}"); }

        readonly List<(byte[], long)> pending = [];

        /// <summary>A frame in, its time and length (100 ns) set; what the encoder gives back meanwhile kept.</summary>
        public void Put(IMFSample frame, long time, long duration)
        {
            frame.SetSampleTime(time);
            frame.SetSampleDuration(duration);
            var hr = mft.ProcessInput(0, Contiguous(frame), 0);
            if (hr == unchecked((int)0xC00D36B5) /* not accepting */) { Collect(); hr = mft.ProcessInput(0, Contiguous(frame), 0); }
            Check(hr, "H.264 input");
            Collect();
        }

        // The reader's frame as the encoder takes it: one buffer of width x height NV12 (the reader's may be wider).
        IMFSample Contiguous(IMFSample frame) => frame;

        /// <summary>The rest, after the last frame; with what was kept, in order.</summary>
        public List<(byte[] Data, long Time)> Drain()
        {
            mft.ProcessMessage(0x00000001 /* drain */, IntPtr.Zero);
            Collect();
            var all = new List<(byte[], long)>(pending);
            pending.Clear();
            return all;
        }

        void Collect()
        {
            while (true)
            {
                var buffers = new OutputDataBuffer[1];
                IMFSample? own = null;
                if ((info.Flags & 0x100 /* provides samples */) == 0)
                {
                    MFCreateSample(out own);
                    MFCreateMemoryBuffer((int)Math.Max(info.Size, (uint)(width * height * 3 / 2)), out var buffer);
                    own.AddBuffer(buffer);
                    Marshal.ReleaseComObject(buffer);
                    buffers[0].Sample = Marshal.GetComInterfaceForObject(own, typeof(IMFSample));
                }
                var hr = mft.ProcessOutput(0, 1, buffers, out _);
                IMFSample? got = null;
                if (buffers[0].Sample != IntPtr.Zero)
                {
                    got = (IMFSample)Marshal.GetObjectForIUnknown(buffers[0].Sample);
                    Marshal.Release(buffers[0].Sample);
                }
                if (buffers[0].Events != IntPtr.Zero) Marshal.Release(buffers[0].Events);
                try
                {
                    if (hr == NeedMoreInput) return;
                    if (hr == StreamChange) continue;
                    Check(hr, "H.264 output");
                    if (got is null) return;
                    got.GetSampleTime(out var time);
                    if (got.ConvertToContiguousBuffer(out var data) < 0) continue;
                    try
                    {
                        data.Lock(out var p, out _, out var length);
                        var bytes = new byte[length];
                        Marshal.Copy(p, bytes, 0, length);
                        data.Unlock();
                        pending.Add((bytes, time));
                    }
                    finally { Marshal.ReleaseComObject(data); }
                }
                finally
                {
                    if (got is not null && !ReferenceEquals(got, own)) Marshal.ReleaseComObject(got);
                    if (own is not null) Marshal.ReleaseComObject(own);
                }
            }
        }

        /// <summary>The parameter sets from the output type (MF_MT_MPEG_SEQUENCE_HEADER), when they did not come in the
        /// frames.</summary>
        public void ParameterSets(ref byte[]? sps, ref byte[]? pps)
        {
            if (mft.GetOutputCurrentType(0, out var type) < 0) return;
            try
            {
                var a = Attributes(type);
                if (a.GetBlobSize(SequenceHeader, out var size) < 0 || size == 0) return;
                var blob = new byte[size];
                if (a.GetBlob(SequenceHeader, blob, size, out _) < 0) return;
                H264.Read(blob, ref sps, ref pps);
            }
            finally { Marshal.ReleaseComObject(type); }
        }

        public void Dispose()
        {
            mft.ProcessMessage(0x10000001 /* end streaming */, IntPtr.Zero);
            Marshal.ReleaseComObject(mft);
        }
    }
}
