namespace Imostra.Media.Mts;

/// <summary>
/// Samples as FLAC (docs/plans/executed/22-PLAN-media-server.md 3.6), the form the page's player decodes itself, PCM not being
/// one it takes: each frame's subframes uncompressed (verbatim), so nothing is computed but two checksums. Frames of a
/// fixed size are numbered by frame (AC-3: 1536 samples), others by their first sample (LPCM).
/// </summary>
sealed class Flac(int rate, int channels, int bits, bool fixedSize)
{
    public int Rate { get; } = rate;
    public int Channels { get; } = channels;
    public int Bits { get; } = bits;

    /// <summary>The STREAMINFO block (the last metadata block) for MP4's `dfLa` box.</summary>
    public byte[] StreamInfo(int minBlock, int maxBlock)
    {
        var b = new byte[4 + 34];
        b[0] = 0x80;   // last block, type 0
        b[3] = 34;
        b[4] = (byte)(minBlock >> 8); b[5] = (byte)minBlock;
        b[6] = (byte)(maxBlock >> 8); b[7] = (byte)maxBlock;
        // Frame sizes and the sample count unknown (0); rate 20 bits, channels-1 3 bits, bits-1 5 bits.
        var v = ((ulong)Rate << 44) | ((ulong)(Channels - 1) << 41) | ((ulong)(Bits - 1) << 36);
        for (var i = 0; i < 8; i++) b[14 + i] = (byte)(v >> (56 - 8 * i));
        return b;
    }

    /// <summary>One frame: `count` samples per channel, interleaved in `pcm`; `number` the frame's number (fixed size)
    /// or its first sample's (else).</summary>
    public byte[] Frame(ReadOnlySpan<int> pcm, int count, long number)
    {
        var w = new BitWriter(16 + Channels * count * Bits / 8 + Channels + 8);
        w.Put(0xFFF8 | (fixedSize ? 0 : 1), 16);
        w.Put(0x7, 4);   // block size: 16 bits at the end of the header
        w.Put(RateCode(Rate), 4);
        w.Put(Channels - 1, 4);   // independent channels
        w.Put(SizeCode(Bits), 3);
        w.Put(0, 1);
        Utf8(w, number);
        w.Put(count - 1, 16);
        if (RateCode(Rate) == 0xC) w.Put(Rate / 1000, 8);
        w.Put(Crc8(w.Bytes()), 8);
        for (var c = 0; c < Channels; c++)
        {
            w.Put(0x02, 8);   // zero bit, VERBATIM (000001), no wasted bits
            for (var i = 0; i < count; i++) w.Put(pcm[i * Channels + c] & ((1 << Bits) - 1), Bits);
        }
        w.Align();
        w.Put(Crc16(w.Bytes()), 16);
        return w.Bytes().ToArray();
    }

    static int RateCode(int rate) => rate switch
    {
        88200 => 0x1, 176400 => 0x2, 192000 => 0x3, 8000 => 0x4, 16000 => 0x5, 22050 => 0x6, 24000 => 0x7,
        32000 => 0x8, 44100 => 0x9, 48000 => 0xA, 96000 => 0xB, _ => rate % 1000 == 0 && rate / 1000 < 256 ? 0xC : 0,
    };

    static int SizeCode(int bits) => bits switch { 8 => 1, 12 => 2, 16 => 4, 20 => 5, 24 => 6, _ => 0 };

    static void Utf8(BitWriter w, long n)
    {
        if (n < 0x80) { w.Put((int)n, 8); return; }
        var extra = n < 0x800 ? 1 : n < 0x10000 ? 2 : n < 0x200000 ? 3 : n < 0x4000000 ? 4 : n < 0x80000000 ? 5 : 6;
        var lead = extra == 6 ? 0xFE : (0xFF00 >> (extra + 1)) & 0xFF;
        w.Put((int)(lead | (n >> (6 * extra))) & 0xFF, 8);
        for (var i = extra - 1; i >= 0; i--) w.Put((int)(0x80 | ((n >> (6 * i)) & 0x3F)), 8);
    }

    internal static int Crc8(ReadOnlySpan<byte> b)
    {
        var c = 0;
        foreach (var x in b)
        {
            c ^= x;
            for (var i = 0; i < 8; i++) c = (c & 0x80) != 0 ? ((c << 1) ^ 0x07) & 0xFF : (c << 1) & 0xFF;
        }
        return c;
    }

    internal static int Crc16(ReadOnlySpan<byte> b)
    {
        var c = 0;
        foreach (var x in b)
        {
            c ^= x << 8;
            for (var i = 0; i < 8; i++) c = (c & 0x8000) != 0 ? ((c << 1) ^ 0x8005) & 0xFFFF : (c << 1) & 0xFFFF;
        }
        return c;
    }

    sealed class BitWriter(int capacity)
    {
        byte[] buffer = new byte[Math.Max(16, capacity)];
        int length;   // whole bytes
        ulong acc;
        int held;     // bits in acc

        public void Put(int value, int bits)
        {
            acc = (acc << bits) | ((ulong)(uint)value & ((1UL << bits) - 1));
            held += bits;
            while (held >= 8)
            {
                if (length == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
                buffer[length++] = (byte)(acc >> (held - 8));
                held -= 8;
            }
        }

        public void Align() { if (held > 0) Put(0, 8 - held); }

        public ReadOnlySpan<byte> Bytes() => buffer.AsSpan(0, length);
    }
}
