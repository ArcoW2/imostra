using System.Buffers.Binary;
using Imostra.Media.Mts;

namespace Imostra.Tests;

// An .mts repacked while it plays (docs/plans/executed/22-PLAN-media-server.md 3.6): FLAC frames, LPCM, and a small MPEG-TS
// made here (192-byte packets as AVCHD's, H.264 with an I frame every 12, LPCM sound) read into MP4 pieces.
public class MtsTests
{
    [Fact]
    public void FlacChecksumsAreTheFormatsOnes()
    {
        // The check values of CRC-8 (poly 0x07) and CRC-16 (poly 0x8005, not reflected) for "123456789".
        var check = "123456789"u8;
        Assert.Equal(0xF4, Flac.Crc8(check));
        Assert.Equal(0xFEE8, Flac.Crc16(check));
    }

    [Fact]
    public void AFlacFrameHoldsTheSamplesAsTheyAre()
    {
        var flac = new Flac(48000, 2, 16, true);
        int[] pcm = [1, -1, 2, -2, 32767, -32768];
        var f = flac.Frame(pcm, 3, 5);
        Assert.Equal(0xFF, f[0]);
        Assert.Equal(0xF8, f[1]);   // fixed block size
        Assert.Equal(0x7A, f[2]);   // block size at the end, 48 kHz
        Assert.Equal(0x18, f[3]);   // 2 channels, 16 bits
        Assert.Equal(5, f[4]);      // frame number
        Assert.Equal(3 - 1, BinaryPrimitives.ReadUInt16BigEndian(f.AsSpan(5)));   // 3 samples, written as 3 - 1
        Assert.Equal(Flac.Crc8(f.AsSpan(0, 7)), f[7]);
        // Channel 1 verbatim, then channel 2.
        Assert.Equal(0x02, f[8]);
        Assert.Equal(new short[] { 1, 2, 32767 }, Enumerable.Range(0, 3).Select(i => BinaryPrimitives.ReadInt16BigEndian(f.AsSpan(9 + 2 * i))));
        Assert.Equal(0x02, f[15]);
        Assert.Equal(new short[] { -1, -2, -32768 }, Enumerable.Range(0, 3).Select(i => BinaryPrimitives.ReadInt16BigEndian(f.AsSpan(16 + 2 * i))));
        Assert.Equal(Flac.Crc16(f.AsSpan(0, f.Length - 2)), BinaryPrimitives.ReadUInt16BigEndian(f.AsSpan(f.Length - 2)));
    }

    [Fact]
    public void LpcmIsTakenIntoFlacsChannelOrder()
    {
        // Stereo, 48 kHz, 16 bits: two samples.
        byte[] stereo = [0, 8, 0x31, 0x40, 0x00, 0x01, 0xFF, 0xFF, 0x7F, 0xFF, 0x80, 0x00];
        var f = Lpcm.Of(stereo)!;
        Assert.Equal((48000, 2, 16), (f.Rate, f.Channels, f.Bits));
        var got = new List<int>();
        Assert.Equal(2, Lpcm.Read(stereo, f, got));
        Assert.Equal([1, -1, 32767, -32768], got);

        // 24 bits.
        byte[] deep = [0, 6, 0x31, 0xC0, 0x00, 0x00, 0x01, 0xFF, 0xFF, 0xFE];
        f = Lpcm.Of(deep)!;
        got.Clear();
        Assert.Equal(1, Lpcm.Read(deep, f, got));
        Assert.Equal([1, -2], got);

        // 5.1: stored L R C Ls Rs LFE, given as L R C LFE Ls Rs.
        var six = new byte[4 + 12];
        six[2] = 0x91;
        six[3] = 0x40;
        for (var c = 0; c < 6; c++) six[4 + 2 * c + 1] = (byte)(c + 1);
        f = Lpcm.Of(six)!;
        got.Clear();
        Lpcm.Read(six, f, got);
        Assert.Equal([1, 2, 3, 6, 4, 5], got);
    }

    // The test stream: frames every 3600 ticks (25 a second), an I frame every 12th, 30 s; the sound LPCM, one unit
    // per frame of 1920 samples (48 kHz, stereo, 16 bits).
    const int Frames = 750, Gop = 12, Tick = 3600;

    [Fact]
    public async Task AStreamIsReadIntoPiecesThatStartOnKeyFrames()
    {
        var path = Path.Combine(Path.GetTempPath(), $"imostra-mts-{Guid.NewGuid():N}.mts");
        await File.WriteAllBytesAsync(path, Stream());
        try
        {
            var file = await MtsFile.Open(path);
            Assert.Equal((1920, 1080), file.Size);
            Assert.Contains("avc1.42", file.Mime);
            Assert.Contains("flac", file.Mime);
            Assert.InRange(file.Length, (long)(Frames - 1) * Tick, (long)(Frames + 2) * Tick);

            // From the start: until the first key frame 10 s on (frame 252: pts 253 * Tick), each frame once.
            var (piece, next) = await file.Piece(0);
            Assert.Equal(253L * Tick, next);
            var video = Samples(piece, 1);
            Assert.Equal(252, video.Count);
            Assert.Equal(0L, video[0].Time);
            Assert.True(video[0].Key);
            Assert.All(video.Skip(1), s => Assert.False(s.Key));
            Assert.All(video, s => Assert.Equal(Tick, s.Offset));   // pts - dts kept
            var sound = Samples(piece, 2);
            Assert.NotEmpty(sound);

            // The next one goes on where that one ended.
            (piece, _) = await file.Piece(next!.Value);
            video = Samples(piece, 1);
            Assert.Equal(252L * Tick, video[0].Time);
            Assert.True(video[0].Key);

            // A time in the middle: from the last key frame at or before it, found by halving the file.
            (piece, _) = await file.Piece(15L * 90000);
            video = Samples(piece, 1);
            var first = video[0].Time + video[0].Offset;   // its pts
            Assert.InRange(first, 15L * 90000 - Gop * Tick, 15L * 90000);
            Assert.Equal(0, video[0].Time / Tick % Gop);

            // The last one: no time after it.
            (piece, next) = await file.Piece(28L * 90000);
            Assert.Null(next);
            Assert.NotEmpty(Samples(piece, 1));
        }
        finally { File.Delete(path); }
    }

    sealed record Got(long Time, bool Key, int Offset);

    // The samples of one track in a piece: from its moof's tfdt and trun.
    static List<Got> Samples(byte[] piece, int track)
    {
        var o = new List<Got>();
        for (var at = 0; at + 8 <= piece.Length;)
        {
            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(piece.AsSpan(at));
            if (System.Text.Encoding.ASCII.GetString(piece, at + 4, 4) == "moof")
            {
                int id = 0;
                long time = 0;
                for (var b = at + 8; b < at + size;)
                {
                    var bs = (int)BinaryPrimitives.ReadUInt32BigEndian(piece.AsSpan(b));
                    if (System.Text.Encoding.ASCII.GetString(piece, b + 4, 4) == "traf")
                        for (var c = b + 8; c < b + bs;)
                        {
                            var cs = (int)BinaryPrimitives.ReadUInt32BigEndian(piece.AsSpan(c));
                            var type = System.Text.Encoding.ASCII.GetString(piece, c + 4, 4);
                            if (type == "tfhd") id = (int)BinaryPrimitives.ReadUInt32BigEndian(piece.AsSpan(c + 12));
                            if (type == "tfdt") time = (long)BinaryPrimitives.ReadUInt64BigEndian(piece.AsSpan(c + 12));
                            if (type == "trun" && id == track)
                            {
                                var n = (int)BinaryPrimitives.ReadUInt32BigEndian(piece.AsSpan(c + 12));
                                for (var i = 0; i < n; i++)
                                {
                                    var e = piece.AsSpan(c + 20 + 16 * i);
                                    o.Add(new Got(time, BinaryPrimitives.ReadUInt32BigEndian(e[8..]) == 0x02000000, BinaryPrimitives.ReadInt32BigEndian(e[12..])));
                                    time += BinaryPrimitives.ReadUInt32BigEndian(e);
                                }
                            }
                            c += cs;
                        }
                    b += bs;
                }
            }
            at += size;
        }
        return o;
    }

    // ---------- the test stream ----------

    const int VideoPid = 0x1011, AudioPid = 0x1100, PmtPid = 0x100;

    static byte[] Stream()
    {
        var o = new MemoryStream();
        var counters = new Dictionary<int, int>();
        Packets(o, counters, 0, Section([0x00, 0xB0, 13, 0, 1, 0xC1, 0, 0, 0, 1, 0xE0 | (PmtPid >> 8), PmtPid & 0xFF]));
        Packets(o, counters, PmtPid, Section([0x02, 0xB0, 23, 0, 1, 0xC1, 0, 0, 0xE0 | (VideoPid >> 8), VideoPid & 0xFF, 0xF0, 0,
            0x1B, 0xE0 | (VideoPid >> 8), VideoPid & 0xFF, 0xF0, 0,
            0x80, 0xE0 | (AudioPid >> 8), AudioPid & 0xFF, 0xF0, 0]));
        var sps = Sps();
        byte[] pps = [0x68, 0xCE, 0x3C, 0x80];
        const long origin = 90000;
        for (var n = 0; n < Frames; n++)
        {
            var dts = origin + (long)n * Tick;
            var key = n % Gop == 0;
            var es = new MemoryStream();
            void Nal(byte[] b) { es.Write([0, 0, 0, 1]); es.Write(b); }
            Nal([0x09, 0xF0]);   // access unit delimiter: left out
            if (key) { Nal(sps); Nal(pps); }
            // A slice: first_mb 0 ('1'), slice_type 7 (I, '0001000') or 5 (P, '00110'), then filler bits.
            Nal(key ? [0x21, 0x88, 0x80, 0x40, 0x10] : [0x21, 0x9A, 0x80, 0x40, 0x10]);
            Packets(o, counters, VideoPid, Pes(0xE0, dts + Tick, dts, es.ToArray()));
            var lpcm = new byte[4 + 1920 * 4];
            BinaryPrimitives.WriteUInt16BigEndian(lpcm, (ushort)(1920 * 4));
            lpcm[2] = 0x31;
            lpcm[3] = 0x40;
            Packets(o, counters, AudioPid, Pes(0xBD, dts + Tick, -1, lpcm));
        }
        return o.ToArray();
    }

    [Fact]
    public void AnSpsGivesThePicturesSizeAndThePixelsShape()
    {
        Assert.Equal((1920, 1080, 1, 1), H264.Size(Sps()));
        // AVCHD 1440x1080: pixels of 4:3 (aspect_ratio_idc 14), shown 1920 wide.
        Assert.Equal((1440, 1080, 4, 3), H264.Size(Sps(90, 14)));
        // A shape given as numbers (idc 255).
        Assert.Equal((1440, 1080, 4, 3), H264.Size(Sps(90, 255)));
    }

    // A baseline SPS for 1920x1080 (1088 coded, cropped by 8), or `macroblocks` wide; with `aspect`, a VUI giving the
    // pixels' shape by that aspect_ratio_idc (255: as 4:3 in numbers).
    static byte[] Sps(int macroblocks = 120, int aspect = 0)
    {
        var bits = new List<int>();
        void U(int v, int n) { for (var i = n - 1; i >= 0; i--) bits.Add((v >> i) & 1); }
        void Ue(int v) { var x = v + 1; var len = 32 - System.Numerics.BitOperations.LeadingZeroCount((uint)x); U(0, len - 1); U(x, len); }
        U(66, 8); U(0, 8); U(40, 8);
        Ue(0); Ue(0); Ue(0); Ue(0); Ue(1); U(0, 1);
        Ue(macroblocks - 1); Ue(67); U(1, 1); U(1, 1);
        U(1, 1); Ue(0); Ue(0); Ue(0); Ue(4);
        if (aspect == 0) U(0, 1);
        else
        {
            U(1, 1); U(1, 1); U(aspect, 8);
            if (aspect == 255) { U(4, 16); U(3, 16); }
            U(0, 8);   // the rest of the VUI's flags: none set
        }
        U(1, 1);
        while (bits.Count % 8 != 0) bits.Add(0);
        var b = new byte[1 + bits.Count / 8];
        b[0] = 0x67;
        for (var i = 0; i < bits.Count; i++) b[1 + i / 8] |= (byte)(bits[i] << (7 - i % 8));
        return b;
    }

    static byte[] Section(int[] head)
    {
        var b = new byte[1 + head.Length + 4];
        for (var i = 0; i < head.Length; i++) b[1 + i] = (byte)head[i];
        return b;   // pointer field 0; the CRC left at 0 (not checked)
    }

    static byte[] Pes(int id, long pts, long dts, byte[] data)
    {
        var both = dts >= 0;
        var head = new List<byte> { 0, 0, 1, (byte)id, 0, 0, 0x80, (byte)(both ? 0xC0 : 0x80), (byte)(both ? 10 : 5) };
        head.AddRange(Time(both ? 3 : 2, pts));
        if (both) head.AddRange(Time(1, dts));
        var length = head.Count - 6 + data.Length;
        if (id != 0xE0) { head[4] = (byte)(length >> 8); head[5] = (byte)length; }
        return [.. head, .. data];
    }

    static byte[] Time(int prefix, long t) =>
    [
        (byte)((prefix << 4) | (int)((t >> 29) & 0x0E) | 1),
        (byte)(t >> 22), (byte)(((t >> 14) & 0xFE) | 1),
        (byte)(t >> 7), (byte)(((t << 1) & 0xFE) | 1),
    ];

    // A unit in 192-byte packets: a 4-byte time code (0), then the 188-byte packet; the last one filled with stuffing.
    static void Packets(MemoryStream o, Dictionary<int, int> counters, int pid, byte[] unit)
    {
        for (var at = 0; at < unit.Length;)
        {
            var p = new byte[192];
            var take = Math.Min(184, unit.Length - at);
            var cc = counters.GetValueOrDefault(pid);
            counters[pid] = (cc + 1) & 0x0F;
            p[4] = 0x47;
            p[5] = (byte)((at == 0 ? 0x40 : 0) | (pid >> 8));
            p[6] = (byte)pid;
            var pos = 8;
            if (take < 184)
            {
                p[7] = (byte)(0x30 | cc);
                var fill = 184 - take - 1;
                p[8] = (byte)fill;
                if (fill > 0) { p[9] = 0; for (var i = 10; i < 9 + fill; i++) p[i] = 0xFF; }
                pos = 9 + fill;
            }
            else p[7] = (byte)(0x10 | cc);
            unit.AsSpan(at, take).CopyTo(p.AsSpan(pos));
            at += take;
            o.Write(p);
        }
    }
}
