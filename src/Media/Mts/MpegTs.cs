namespace Imostra.Media.Mts;

/// <summary>A unit of one stream of an MPEG-TS: its time stamps (90 kHz, -1 when it has none) and its bytes.</summary>
sealed record Pes(int Pid, long Pts, long Dts, byte[] Data);

/// <summary>
/// MPEG-TS read for repacking (docs/plans/executed/22-PLAN-media-server.md 3.6): packets of 188 bytes, or 192 (AVCHD: a 4-byte
/// time code before each), the program's streams from its tables (PAT, PMT), and the units (PES) of the streams kept.
/// Fed bytes in pieces from any packet boundary on; a unit started before the first byte fed is skipped.
/// </summary>
sealed class MpegTs
{
    public const int Ticks = 90000;
    public const int H264 = 0x1b, Ac3 = 0x81, Lpcm = 0x80;

    public int PacketSize { get; }
    public int VideoPid { get; private set; } = -1;
    public int AudioPid { get; private set; } = -1;
    public int AudioType { get; private set; }
    /// <summary>The program's picture is MPEG-1 or MPEG-2 (stream type 1 or 2: a Blu-ray or HDV recording), not H.264.</summary>
    public bool Mpeg2Video { get; private set; }

    readonly int skip;   // the time code before each packet (192) or nothing
    int pmtPid = -1;
    readonly byte[] rest;
    int restLength;
    readonly Dictionary<int, MemoryStream> open = new();

    public MpegTs(int packetSize, int videoPid = -1, int audioPid = -1, int audioType = 0)
    {
        PacketSize = packetSize;
        skip = packetSize - 188;
        rest = new byte[packetSize];
        VideoPid = videoPid;
        AudioPid = audioPid;
        AudioType = audioType;
    }

    /// <summary>The packet size of a file from its first bytes: 192 or 188; 0 when it is no MPEG-TS.</summary>
    public static int SizeOf(ReadOnlySpan<byte> start)
    {
        foreach (var size in new[] { 192, 188 })
        {
            var at = size - 188;
            if (start.Length < at + 3 * size) continue;
            if (start[at] == 0x47 && start[at + size] == 0x47 && start[at + 2 * size] == 0x47) return size;
        }
        return 0;
    }

    /// <summary>Bytes from a packet boundary on, or from where the last call ended; the units completed go to
    /// `units`.</summary>
    public void Feed(ReadOnlySpan<byte> data, List<Pes> units)
    {
        if (restLength > 0)
        {
            var take = Math.Min(PacketSize - restLength, data.Length);
            data[..take].CopyTo(rest.AsSpan(restLength));
            restLength += take;
            data = data[take..];
            if (restLength < PacketSize) return;
            Packet(rest.AsSpan(skip, 188), units);
            restLength = 0;
        }
        var i = 0;
        for (; i + PacketSize <= data.Length; i += PacketSize)
        {
            if (data[i + skip] != 0x47)
            {
                // Out of step: on to the next place where two packets follow each other.
                var found = false;
                for (var j = i + 1; j + skip + PacketSize < data.Length; j++)
                    if (data[j + skip] == 0x47 && data[j + skip + PacketSize] == 0x47) { i = j; found = true; break; }
                if (!found) return;
            }
            Packet(data.Slice(i + skip, 188), units);
        }
        data[i..].CopyTo(rest);
        restLength = data.Length - i;
    }

    /// <summary>The units still open, as they are (at the end of the bytes read).</summary>
    public void Flush(List<Pes> units)
    {
        foreach (var pid in open.Keys.ToList()) Close(pid, units);
    }

    void Packet(ReadOnlySpan<byte> p, List<Pes> units)
    {
        var pid = ((p[1] & 0x1f) << 8) | p[2];
        var start = (p[1] & 0x40) != 0;
        var a = 4;
        if ((p[3] & 0x20) != 0) a += 1 + p[4];
        if ((p[3] & 0x10) == 0 || a >= 188) return;
        var payload = p[a..];
        if (pid == 0 && start) Pat(payload);
        else if (pid == pmtPid && start && VideoPid < 0) Pmt(payload);
        else if (pid == VideoPid || pid == AudioPid)
        {
            if (start)
            {
                Close(pid, units);
                open[pid] = new MemoryStream();
            }
            if (open.TryGetValue(pid, out var unit)) unit.Write(payload);
        }
    }

    void Pat(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 1 || 1 + payload[0] + 12 > payload.Length) return;
        var s = payload[(1 + payload[0])..];
        var length = ((s[1] & 0x0f) << 8) | s[2];
        for (var j = 8; j + 4 <= Math.Min(3 + length - 4, s.Length); j += 4)
            if (((s[j] << 8) | s[j + 1]) != 0) { pmtPid = ((s[j + 2] & 0x1f) << 8) | s[j + 3]; return; }
    }

    void Pmt(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 1 || 1 + payload[0] + 12 > payload.Length) return;
        var s = payload[(1 + payload[0])..];
        var length = ((s[1] & 0x0f) << 8) | s[2];
        var info = ((s[10] & 0x0f) << 8) | s[11];
        var end = Math.Min(3 + length - 4, s.Length);
        for (var j = 12 + info; j + 5 <= end;)
        {
            var type = s[j];
            var pid = ((s[j + 1] & 0x1f) << 8) | s[j + 2];
            if (type == H264 && VideoPid < 0) VideoPid = pid;
            else if (type is 1 or 2) Mpeg2Video = true;
            else if (type is Ac3 or Lpcm && AudioPid < 0) { AudioPid = pid; AudioType = type; }
            j += 5 + (((s[j + 3] & 0x0f) << 8) | s[j + 4]);
        }
    }

    void Close(int pid, List<Pes> units)
    {
        if (!open.Remove(pid, out var unit)) return;
        var b = unit.GetBuffer().AsSpan(0, (int)unit.Length);
        if (b.Length < 9 || b[0] != 0 || b[1] != 0 || b[2] != 1) return;
        var flags = b[7];
        var header = 9 + b[8];
        if (header > b.Length) return;
        long pts = (flags & 0x80) != 0 && b.Length >= 14 ? Time(b[9..]) : -1;
        long dts = (flags & 0x40) != 0 && b.Length >= 19 ? Time(b[14..]) : pts;
        units.Add(new Pes(pid, pts, dts, b[header..].ToArray()));
    }

    static long Time(ReadOnlySpan<byte> b) =>
        ((long)((b[0] >> 1) & 7) << 30) | ((long)b[1] << 22) | ((long)(b[2] >> 1) << 15) | ((long)b[3] << 7) | ((long)b[4] >> 1);

    /// <summary>A time stamp against an origin, over the 33-bit wrap: negative when before it.</summary>
    public static long Since(long time, long origin)
    {
        const long Wrap = 1L << 33;
        var d = (time - origin) & (Wrap - 1);
        return d >= Wrap / 2 ? d - Wrap : d;
    }
}

/// <summary>H.264 in an MPEG-TS (Annex B, start codes) made into MP4's form: each unit length-prefixed, access unit
/// delimiters and filler left out. The first parameter sets (SPS, PPS) go to the header too, and all of them stay in
/// the frames: a camera can use several PPS by id (AVCHD of 2012: five), and a frame names the one it needs.</summary>
static class H264
{
    public sealed record Frame(byte[] Data, bool Key);

    public static Frame? Read(ReadOnlySpan<byte> pes, ref byte[]? sps, ref byte[]? pps)
    {
        var output = new MemoryStream(pes.Length + 16);
        bool key = false, sliced = false;
        foreach (var (from, to) in Units(pes))
        {
            var nal = pes[from..to];
            if (nal.Length == 0) continue;
            switch (nal[0] & 0x1f)
            {
                case 7: sps ??= nal.ToArray(); break;
                case 8: pps ??= nal.ToArray(); break;
                case 9 or 12: continue;
                case 5: key = true; sliced = true; break;
                // AVCHD starts on an IDR frame only; its later key frames are I frames (with a recovery point).
                case 1 when !sliced: sliced = true; key = IntraSlice(nal); break;
            }
            Span<byte> length = stackalloc byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, nal.Length);
            output.Write(length);
            output.Write(nal);
        }
        return output.Length == 0 ? null : new Frame(output.ToArray(), key);
    }

    // Whether a slice is an I slice (slice_type 2 or 7, or SI: 4 or 9), from the start of its header.
    static bool IntraSlice(ReadOnlySpan<byte> nal)
    {
        try
        {
            var r = new BitReader(Unescape(nal[..Math.Min(nal.Length, 16)].ToArray()), 1);
            r.Ue();
            var type = r.Ue() % 5;
            return type is 2 or 4;
        }
        catch (IndexOutOfRangeException) { return false; }
    }

    static List<(int, int)> Units(ReadOnlySpan<byte> b)
    {
        var starts = new List<int>();
        for (var i = 0; i + 3 <= b.Length;)
        {
            if (b[i] == 0 && b[i + 1] == 0 && b[i + 2] == 1) { starts.Add(i + 3); i += 3; }
            else i++;
        }
        var units = new List<(int, int)>(starts.Count);
        for (var k = 0; k < starts.Count; k++)
        {
            var end = k + 1 < starts.Count ? starts[k + 1] - 3 : b.Length;
            while (end > starts[k] && b[end - 1] == 0) end--;
            units.Add((starts[k], end));
        }
        return units;
    }

    /// <summary>The picture size an SPS gives (cropping applied) and the shape of its pixels (1:1 when it says none);
    /// (0, 0) when it cannot be read. AVCHD of 1440x1080 has pixels of 4:3, shown 1920 wide.</summary>
    public static (int Width, int Height, int PixelWidth, int PixelHeight) Size(byte[] sps)
    {
        try
        {
            var r = new BitReader(Unescape(sps), 1);
            int profile = r.Bits(8);
            r.Bits(16);
            r.Ue();
            int chroma = 1;
            if (profile is 100 or 110 or 122 or 244 or 44 or 83 or 86 or 118 or 128 or 138 or 139 or 134 or 135)
            {
                chroma = r.Ue();
                if (chroma == 3) r.Bits(1);
                r.Ue();
                r.Ue();
                r.Bits(1);
                if (r.Bits(1) == 1)
                    for (var i = 0; i < (chroma != 3 ? 8 : 12); i++)
                        if (r.Bits(1) == 1)
                        {
                            int last = 8, next = 8, size = i < 6 ? 16 : 64;
                            for (var j = 0; j < size; j++)
                            {
                                if (next != 0) next = (last + r.Se() + 256) % 256;
                                last = next == 0 ? last : next;
                            }
                        }
            }
            r.Ue();
            var poc = r.Ue();
            if (poc == 0) r.Ue();
            else if (poc == 1)
            {
                r.Bits(1);
                r.Se();
                r.Se();
                var n = r.Ue();
                for (var i = 0; i < n; i++) r.Se();
            }
            r.Ue();
            r.Bits(1);
            var wide = r.Ue() + 1;
            var high = r.Ue() + 1;
            var frames = r.Bits(1);
            if (frames == 0) r.Bits(1);
            r.Bits(1);
            int left = 0, right = 0, top = 0, bottom = 0;
            if (r.Bits(1) == 1) { left = r.Ue(); right = r.Ue(); top = r.Ue(); bottom = r.Ue(); }
            var cropX = chroma == 0 ? 1 : chroma == 3 ? 1 : 2;
            var cropY = (chroma == 1 ? 2 : 1) * (2 - frames);
            var (pw, ph) = (1, 1);
            try
            {
                if (r.Bits(1) == 1 && r.Bits(1) == 1)
                {
                    var idc = r.Bits(8);
                    (pw, ph) = idc == 255 ? (r.Bits(16), r.Bits(16)) : idc is > 0 and < 17 ? Aspects[idc - 1] : (1, 1);
                    if (pw == 0 || ph == 0) (pw, ph) = (1, 1);
                }
            }
            catch (IndexOutOfRangeException) { }
            return (wide * 16 - cropX * (left + right), (2 - frames) * high * 16 - cropY * (top + bottom), pw, ph);
        }
        catch (IndexOutOfRangeException) { return (0, 0, 1, 1); }
    }

    // aspect_ratio_idc 1 to 16 (H.264 Table E-1).
    static readonly (int, int)[] Aspects =
        [(1, 1), (12, 11), (10, 11), (16, 11), (40, 33), (24, 11), (20, 11), (32, 11), (80, 33), (18, 11), (15, 11),
         (64, 33), (160, 99), (4, 3), (3, 2), (2, 1)];

    static byte[] Unescape(byte[] nal)
    {
        var o = new List<byte>(nal.Length);
        for (var i = 0; i < nal.Length; i++)
        {
            if (i >= 2 && nal[i] == 3 && nal[i - 1] == 0 && nal[i - 2] == 0 && o.Count >= 2 && o[^1] == 0 && o[^2] == 0) continue;
            o.Add(nal[i]);
        }
        return o.ToArray();
    }

    sealed class BitReader(byte[] b, int start)
    {
        int bit = start * 8;
        public int Bits(int n)
        {
            var v = 0;
            for (var i = 0; i < n; i++, bit++) v = (v << 1) | ((b[bit >> 3] >> (7 - (bit & 7))) & 1);
            return v;
        }
        public int Ue()
        {
            var zeros = 0;
            while (Bits(1) == 0) if (++zeros > 31) throw new IndexOutOfRangeException();
            return (1 << zeros) - 1 + Bits(zeros);
        }
        public int Se()
        {
            var v = Ue();
            return (v & 1) == 1 ? (v + 1) / 2 : -(v / 2);
        }
    }
}
