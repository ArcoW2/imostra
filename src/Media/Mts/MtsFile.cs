using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;

namespace Imostra.Media.Mts;

/// <summary>
/// An `.mts` or `.m2ts` played while it is repacked (docs/plans/executed/22-PLAN-media-server.md 3.6). The page's player
/// (mtsplayer.js) asks the stream server, on the video's own link, for `?mts=info` (length, codecs), `?mts=init` (the
/// MP4 header) and `?mts=piece&amp;at=T` (the pieces from time T on, in 90 kHz ticks from the start): the picture copied, the
/// sound decoded (AC-3) or taken (LPCM) into FLAC. A time is found in the file by halving, so winding either way reads
/// only what it plays.
/// </summary>
sealed class MtsFile
{
    // How long a piece is, how far before a time the file is read from so its key frame and its sound are found, and
    // how much is read at a time: chosen, not measured.
    const long PieceTicks = 10 * MpegTs.Ticks;
    const long LeadTicks = 2 * MpegTs.Ticks;
    const int Chunk = 1 << 20;
    const int Probe = 256 * 1024;
    // A key frame counts as at a time this close to it: a time handed back by the page went through seconds.
    const long Slack = 45;

    static readonly ConcurrentDictionary<string, Task<MtsFile>> opened = new(StringComparer.OrdinalIgnoreCase);
    static uint sequence;

    readonly string path;
    int packetSize, videoPid, audioPid, audioType;
    long origin, length, end;
    byte[] sps = [], pps = [];
    int width, height, pixelWidth = 1, pixelHeight = 1;
    // The width shown: wider than the stored one when the pixels are wider than high.
    int Shown => width * pixelWidth / pixelHeight;
    Flac? sound;
    Lpcm.Format? lpcm;
    byte[] header = [];

    MtsFile(string path) => this.path = path;

    /// <summary>Answers one of the player's requests for the file at `path` (a file or a media server's address).</summary>
    public static async Task Serve(string path, string op, HttpListenerRequest request, HttpListenerResponse response)
    {
        MtsFile file;
        try { file = await opened.GetOrAdd(path, p => Open(p)); }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException)
        {
            opened.TryRemove(path, out _);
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
                var (piece, next) = await file.Piece(Math.Max(0, at));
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

    static readonly ConcurrentDictionary<string, Task<bool>> mpeg2 = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the file's picture is MPEG-2 (a Blu-ray's or an HDV recording's), which is not repacked here but
    /// decoded and encoded again as a VOB is (Ff.Transcoded; docs/plans/executed/27-PLAN-iso-and-dvd.md 3.10). Known once a session.</summary>
    public static Task<bool> IsMpeg2(string path) => mpeg2.GetOrAdd(path, async p =>
    {
        try
        {
            using var source = Source.Of(p);
            var start = await source.Read(0, (int)Math.Min(Probe, await source.Length()));
            var size = MpegTs.SizeOf(start);
            if (size == 0) return false;
            var ts = new MpegTs(size);
            ts.Feed(start, []);
            return ts.VideoPid < 0 && ts.Mpeg2Video;
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidDataException or UnauthorizedAccessException) { return false; }
    });

    // For the tests: the file's length in ticks, its codecs, its picture size.
    internal long Length => end;
    internal (int Width, int Height) Size => (Shown, height);

    internal string Mime => $"video/mp4; codecs=\"avc1.{sps[1]:x2}{sps[2]:x2}{sps[3]:x2}{(sound is null ? "" : ",flac")}\"";

    internal static async Task<MtsFile> Open(string path)
    {
        var f = new MtsFile(path);
        using var source = Source.Of(path);
        f.length = await source.Length();
        var start = await source.Read(0, (int)Math.Min(4 * Chunk, f.length));
        f.packetSize = MpegTs.SizeOf(start);
        if (f.packetSize == 0) throw new InvalidDataException("no MPEG-TS");
        var ts = new MpegTs(f.packetSize);
        var units = new List<Pes>();
        ts.Feed(start, units);
        if (ts.VideoPid < 0) throw new InvalidDataException("no H.264 picture");
        (f.videoPid, f.audioPid, f.audioType) = (ts.VideoPid, ts.AudioPid, ts.AudioType);
        byte[]? sps = null, pps = null;
        var firstSet = false;
        foreach (var u in units)
        {
            if (u.Pid == f.videoPid)
            {
                if (u.Dts >= 0 && !firstSet) { f.origin = u.Dts; firstSet = true; }
                H264.Read(u.Data, ref sps, ref pps);
            }
            else if (u.Pid == f.audioPid && f.sound is null) f.Sound(u.Data);
        }
        if (sps is null || pps is null || !firstSet) throw new InvalidDataException("no H.264 parameter sets");
        (f.sps, f.pps) = (sps, pps);
        (f.width, f.height, f.pixelWidth, f.pixelHeight) = H264.Size(sps);
        // The length: the last picture's time, from the end of the file.
        var tailAt = Math.Max(0, f.length - 2 * Chunk) / f.packetSize * f.packetSize;
        var tail = await source.Read(tailAt, (int)(f.length - tailAt));
        var last = new MpegTs(f.packetSize, f.videoPid, f.audioPid, f.audioType);
        var tailUnits = new List<Pes>();
        last.Feed(tail, tailUnits);
        last.Flush(tailUnits);
        f.end = tailUnits.Where(u => u.Pid == f.videoPid && u.Pts >= 0).Select(u => MpegTs.Since(u.Pts, f.origin)).DefaultIfEmpty(0).Max()
            + MpegTs.Ticks / 25;
        var block = f.lpcm is null ? 1536 : 16;
        f.header = Fmp4.Header(sps, pps, f.width, f.height, f.pixelWidth, f.pixelHeight, f.sound, block, f.lpcm is null ? 1536 : 4608);
        return f;
    }

    // The sound's form from its first unit; none when it cannot be read (the picture plays without sound).
    void Sound(byte[] unit)
    {
        if (audioType == MpegTs.Ac3)
        {
            for (var i = 0; i + 7 <= unit.Length; i++)
            {
                var n = Ac3Decoder.FrameLength(unit.AsSpan(i));
                if (n == 0 || i + n > unit.Length) continue;
                var decoder = new Ac3Decoder();
                var pcm = new short[1536 * 6];
                if (decoder.Decode(unit.AsSpan(i, n), pcm) == 0) continue;
                sound = new Flac(decoder.SampleRate, decoder.Channels, 16, true);
                return;
            }
        }
        else if (audioType == MpegTs.Lpcm && Lpcm.Of(unit) is { } format)
        {
            lpcm = format;
            sound = new Flac(format.Rate, format.Channels, format.Bits, false);
        }
    }

    /// <summary>The pieces from `at` on (ticks from the start): from the last key frame at or before it, until the first
    /// key frame a piece's length later; the time to ask next, null at the end.</summary>
    // AVCHD's GOPs are open: the B frames right after an I frame show before it and need the GOP before. A piece
    // therefore stands on its own: only its first frame is marked a key frame (winding inside it decodes from there),
    // and that frame's leading B frames are left out, the I frame shown in their time instead (at a piece's start
    // the picture stands still for those frames). With them, the player's decoder failed after winding.
    internal async Task<(byte[], long?)> Piece(long at)
    {
        using var source = Source.Of(path);
        var target = at;
        var from = at <= LeadTicks ? 0 : await Locate(source, target - LeadTicks);
        var ts = new MpegTs(packetSize, videoPid, audioPid, audioType);
        var units = new List<Pes>();
        var pictures = new List<(long Dts, long Pts, H264.Frame Frame)>();
        var sounds = new List<Pes>();
        long? first = null, stop = null;
        var ended = false;
        byte[]? s = null, p = null;
        for (var pos = from; ; pos += Chunk)
        {
            if (pos >= length) { ts.Flush(units); ended = true; }
            else ts.Feed(await source.Read(pos, (int)Math.Min(Chunk, length - pos)), units);
            foreach (var u in units)
            {
                if (u.Pid == audioPid) { sounds.Add(u); continue; }
                if (u.Pid != videoPid || stop is not null || u.Dts < 0) continue;
                if (H264.Read(u.Data, ref s, ref p) is not { } frame) continue;
                var dts = MpegTs.Since(u.Dts, origin);
                var pts = MpegTs.Since(u.Pts, origin);
                // The piece starts at the last key frame at or before the time (the first one read when none is);
                // it ends before the first key frame a piece's length later, which is kept to close the last duration.
                if (frame.Key && (first is null || pts <= target + Slack)) { pictures.Clear(); first = pts; }
                else if (first is null) continue;
                else if (frame.Key && pts >= first + PieceTicks) stop = pts;
                pictures.Add((dts, pts, frame));
            }
            units.Clear();
            if (ended) break;
            // Done once the next piece's key frame is read and the sound has come up to it.
            if (stop is { } st && sounds.Count > 0 && MpegTs.Since(sounds[^1].Pts, origin) >= st) break;
        }
        if (first is null || pictures.Count == 0) return ([], null);
        var start = first.Value;
        var limit = stop ?? long.MaxValue;
        var video = new List<Sample>();
        // The boundary key frame closes the last duration and is not part of this piece.
        var kept = stop is null ? pictures : pictures.Take(pictures.Count - 1).ToList();
        var leading = kept.Skip(1).Where(x => x.Pts < start).Select(x => x.Pts).DefaultIfEmpty(start).Min();
        kept = kept.Where((x, i) => i == 0 || x.Pts >= start).ToList();
        for (var i = 0; i < kept.Count; i++)
        {
            var (dts, pts, frame) = kept[i];
            if (i == 0) pts = Math.Max(dts, leading);
            var next = i + 1 < kept.Count ? kept[i + 1].Dts : stop is not null ? pictures[^1].Dts
                : dts + (i > 0 ? dts - kept[i - 1].Dts : MpegTs.Ticks / 25);
            video.Add(new Sample(dts, (int)Math.Max(1, next - dts), frame.Data, i == 0, (int)(pts - dts)));
        }
        var output = new MemoryStream();
        output.Write(Fmp4.Piece(1, Interlocked.Increment(ref sequence), video));
        if (sound is not null && Sounds(sounds, start, limit) is { Count: > 0 } audio)
            output.Write(Fmp4.Piece(2, Interlocked.Increment(ref sequence), audio));
        return (output.ToArray(), ended && stop is null ? null : stop);
    }

    // The sound from `start` to `limit` (ticks) as FLAC frames, each with its time in the sound's own rate. AC-3 is
    // decoded from the first unit read on, so the frames before `start` prime the decoder.
    List<Sample> Sounds(List<Pes> units, long start, long limit)
    {
        var o = new List<Sample>();
        var rate = sound!.Rate;
        long Time(long ticks) => ticks * rate / MpegTs.Ticks;
        if (lpcm is { } format)
        {
            var samples = new List<int>();
            foreach (var u in units)
            {
                if (u.Pts < 0) continue;
                var t = MpegTs.Since(u.Pts, origin);
                if (t < start || t >= limit) continue;
                samples.Clear();
                var count = Lpcm.Read(u.Data, format, samples);
                for (var k = 0; k < count; k += 4608)
                {
                    var n = Math.Min(4608, count - k);
                    var at = Time(t) + k;
                    var frame = sound.Frame(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(samples).Slice(k * format.Channels, n * format.Channels), n, at);
                    o.Add(new Sample(at, n, frame, true));
                }
            }
            return o;
        }
        var decoder = new Ac3Decoder();
        var pcm = new short[1536 * 6];
        var wide = new int[1536 * 6];
        var buffer = new List<byte>();
        long nextTime = -1;
        foreach (var u in units)
        {
            // A unit's time belongs to the first frame that starts in it.
            var unitTime = u.Pts >= 0 ? MpegTs.Since(u.Pts, origin) : -1;
            var startsAt = buffer.Count;
            buffer.AddRange(u.Data);
            var bytes = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(buffer);
            var i = 0;
            while (i + 7 <= bytes.Length)
            {
                var n = Ac3Decoder.FrameLength(bytes[i..]);
                if (n == 0) { i++; continue; }
                if (i + n > bytes.Length) break;
                var time = unitTime >= 0 && i >= startsAt ? unitTime : nextTime;
                if (i >= startsAt) unitTime = -1;
                var got = decoder.Decode(bytes.Slice(i, n), pcm);
                var duration = 1536L * MpegTs.Ticks / Math.Max(1, decoder.SampleRate);
                if (time >= 0) nextTime = time + duration;
                i += n;
                if (got == 0 || time < start || time >= limit || decoder.Channels != sound.Channels) continue;
                var values = decoder.Channels * got;
                for (var k = 0; k < values; k++) wide[k] = pcm[k];
                o.Add(new Sample(Time(time), got, sound.Frame(wide.AsSpan(0, values), got, Time(time) / 1536), true));
            }
            buffer.RemoveRange(0, i);
        }
        // Frames of a fixed size follow each other without gaps in the player's timeline: each one's time from the
        // first and its place.
        for (var k = 1; k < o.Count; k++)
            if (o[k].Time - o[k - 1].Time != o[k - 1].Duration && Math.Abs(o[k].Time - o[k - 1].Time - o[k - 1].Duration) < 64)
                o[k] = o[k] with { Time = o[k - 1].Time + o[k - 1].Duration };
        return o;
    }

    // The byte position, on a packet's boundary, of a picture at or before `ticks`: halving the file.
    async Task<long> Locate(Source source, long ticks)
    {
        long low = 0, high = length / packetSize;
        while (high - low > Probe / packetSize)
        {
            var mid = (low + high) / 2;
            var at = mid * packetSize;
            var ts = new MpegTs(packetSize, videoPid, audioPid, audioType);
            var units = new List<Pes>();
            ts.Feed(await source.Read(at, (int)Math.Min(Probe, length - at)), units);
            var t = units.FirstOrDefault(u => u.Pid == videoPid && u.Pts >= 0) is { } u0 ? MpegTs.Since(u0.Pts, origin) : long.MaxValue;
            if (t <= ticks) low = mid; else high = mid;
        }
        return low * packetSize;
    }

    /// <summary>The bytes of a file or of a media server's address, read by position.</summary>
    abstract class Source : IDisposable
    {
        public static Source Of(string path) =>
            path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? new Web(path)
            // Inside a disc image: read in place (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.3).
            : Contained.OpenRead(path) is { } inImage ? new Streamed(inImage) : new Disk(path);
        public abstract Task<long> Length();
        public abstract Task<byte[]> Read(long at, int count);
        public virtual void Dispose() { }

        sealed class Disk(string path) : Source
        {
            readonly SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.Asynchronous);
            public override Task<long> Length() => Task.FromResult(RandomAccess.GetLength(handle));
            public override async Task<byte[]> Read(long at, int count)
            {
                var b = new byte[count];
                var got = 0;
                while (got < count)
                {
                    var n = await RandomAccess.ReadAsync(handle, b.AsMemory(got), at + got);
                    if (n == 0) break;
                    got += n;
                }
                return got == count ? b : b[..got];
            }
            public override void Dispose() => handle.Dispose();
        }

        sealed class Streamed(Stream stream) : Source
        {
            public override Task<long> Length() => Task.FromResult(stream.Length);
            public override async Task<byte[]> Read(long at, int count)
            {
                var b = new byte[count];
                stream.Position = at;
                var got = 0;
                while (got < count)
                {
                    var n = await stream.ReadAsync(b.AsMemory(got));
                    if (n == 0) break;
                    got += n;
                }
                return got == count ? b : b[..got];
            }
            public override void Dispose() => stream.Dispose();
        }

        sealed class Web(string url) : Source
        {
            static readonly HttpClient client = new() { Timeout = TimeSpan.FromSeconds(30) };
            public override async Task<long> Length()
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, url);
                ask.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 0);
                using var answer = await client.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead);
                answer.EnsureSuccessStatusCode();
                return answer.Content.Headers.ContentRange?.Length ?? answer.Content.Headers.ContentLength
                    ?? throw new InvalidDataException("no length");
            }
            public override async Task<byte[]> Read(long at, int count)
            {
                using var ask = new HttpRequestMessage(HttpMethod.Get, url);
                ask.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(at, at + count - 1);
                using var answer = await client.SendAsync(ask);
                answer.EnsureSuccessStatusCode();
                return await answer.Content.ReadAsByteArrayAsync();
            }
        }
    }
}
