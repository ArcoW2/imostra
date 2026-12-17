// AC-3 (Dolby Digital) decoder, written from ATSC A/52 (Digital Audio Compression Standard): syncinfo, bsi, audblk,
// exponents, parametric bit allocation, mantissas, coupling, rematrixing, block switching, IMDCT, overlap-add, LFE.
// Not E-AC-3 (bsid > 8 is refused).
//
// The bit allocation tables (latab, hth, baptab) and the band sizes are those of A/52 section 7.2; they were taken from
// ac3.js (https://github.com/DanielleHuisman/ac3.js, MIT licence), but for latab[208] and latab[209], which are 1 in the
// standard and 0 in ac3.js (with 0 some frames of a camera's stream did not decode). ac3.js's notice:
//   The MIT License (MIT)
//   Copyright (c) 2018 Danielle Huisman
//   Copyright (c) 2018 Karl Koscher
//   Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
//   documentation files (the "Software"), to deal in the Software without restriction, including without limitation
//   the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and
//   to permit persons to whom the Software is furnished to do so, subject to the following conditions: The above
//   copyright notice and this permission notice shall be included in all copies or substantial portions of the
//   Software. THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED.
// The window is computed here from its definition (Kaiser-Bessel derived, alpha 5), not copied.
//
// Dynamic range control (dynrng, compr) is read and not applied: the output is the full range of the stream. Windows'
// own decoder does apply both (measured with tools/ac3-reference: dynrng at full scale, cut and boost; compr E2, which
// cameras and Windows' encoder write, makes its output 0.18 dB lower). dialnorm is not applied either.
//
// Output channel order is WAVE/FLAC order:
//   1/0 -> mono; 1+1 (dual mono) and 2/0 -> L R; 3/0 -> L R C; 2/1 and 2/2 -> L R Ls Rs; 3/1 and 3/2 -> L R C Ls Rs.
//   A single surround channel (2/1, 3/1) goes into both Ls and Rs at -3 dB.
//   With LFE on, every layout is put out as 6 channels L R C LFE Ls Rs (the only FLAC order with an LFE channel and
//   no extra channels); channels the stream does not have are silent there (for 1/0 the one channel is C).
namespace Imostra.Media.Mts;

public sealed class Ac3Decoder
{
    public const int SamplesPerFrame = 1536;

    public int SampleRate { get; private set; } = 48000;
    public int Channels { get; private set; } = 2;

    // Length in bytes of the syncframe starting at frame[0] (sync word 0x0B77), from fscod/frmsizecod; 0 when it is no
    // valid syncframe header. Needs at least 5 bytes.
    public static int FrameLength(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 5 || frame[0] != 0x0B || frame[1] != 0x77) return 0;
        int fscod = frame[4] >> 6, code = frame[4] & 0x3F;
        if (fscod == 3 || code > 37) return 0;
        int kbps = BitRates[code >> 1];
        return fscod switch
        {
            0 => kbps * 4,                                  // 48 kHz: kbps * 2 words
            1 => (kbps * 320 / 147 + (code & 1)) * 2,       // 44.1 kHz: the table's words, odd codes one word more
            _ => kbps * 6,                                  // 32 kHz: kbps * 3 words
        };
    }

    // Decodes one whole syncframe into 1536 samples per output channel, interleaved, 16-bit signed, clipped. Returns the
    // number of samples per channel written (1536), or 0 when the frame is bad (CRC fail or parse error) - then pcm is
    // filled with silence for Channels channels and the decoder stays usable for the next frame.
    public int Decode(ReadOnlySpan<byte> frame, Span<short> pcm)
    {
        if (pcm.Length < SamplesPerFrame * 6) throw new ArgumentException("pcm needs room for 1536 x 6 samples", nameof(pcm));
        try
        {
            DecodeFrame(frame);
            Write(pcm);
            return SamplesPerFrame;
        }
        catch (BadFrame)
        {
            pcm[..(SamplesPerFrame * Channels)].Clear();
            // What follows a bad frame starts from silence, not from a half-decoded block.
            foreach (var d in delay) Array.Clear(d);
            return 0;
        }
    }

    sealed class BadFrame : Exception { }

    static void Check(bool ok) { if (!ok) throw new BadFrame(); }

    // ---- Tables (A/52 section 5.4.1.4 and 7.2) ----

    static readonly int[] BitRates = [32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 448, 512, 576, 640];
    static readonly int[] FullBandChannels = [2, 1, 2, 3, 3, 4, 4, 5];
    static readonly int[] SlowDecay = [0x0f, 0x11, 0x13, 0x15];
    static readonly int[] FastDecay = [0x3f, 0x53, 0x67, 0x7b];
    static readonly int[] SlowGain = [0x540, 0x4d8, 0x478, 0x410];
    static readonly int[] DbPerBit = [0x000, 0x700, 0x900, 0xb00];
    static readonly int[] Floors = [0x2f0, 0x2b0, 0x270, 0x230, 0x1f0, 0x170, 0x0f0, -0x800];
    static readonly int[] FastGain = [0x080, 0x100, 0x180, 0x200, 0x280, 0x300, 0x380, 0x400];

    // Band sizes: 28 bands of 1 bin, 7 of 3, 6 of 6, 4 of 12, 5 of 24 (bins 0..252).
    static readonly int[] BandStart = new int[51];
    static readonly byte[] MaskTab = new byte[256];

    static readonly byte[] BapTab =
    [
        0, 1, 1, 1, 1, 1, 2, 2, 3, 3, 3, 4, 4, 5, 5, 6, 6, 6, 6, 7, 7, 7, 7, 8, 8, 8, 8, 9, 9, 9, 9, 10, 10, 10, 10, 11, 11,
        11, 11, 12, 12, 12, 12, 13, 13, 13, 13, 14, 14, 14, 14, 14, 14, 14, 14, 15, 15, 15, 15, 15, 15, 15, 15, 15,
    ];

    static readonly byte[] LaTab =
    [
        0x40, 0x3f, 0x3e, 0x3d, 0x3c, 0x3b, 0x3a, 0x39, 0x38, 0x37, 0x36, 0x35, 0x34, 0x34, 0x33, 0x32, 0x31, 0x30, 0x2f,
        0x2f, 0x2e, 0x2d, 0x2c, 0x2c, 0x2b, 0x2a, 0x29, 0x29, 0x28, 0x27, 0x26, 0x26, 0x25, 0x24, 0x24, 0x23, 0x23, 0x22,
        0x21, 0x21, 0x20, 0x20, 0x1f, 0x1e, 0x1e, 0x1d, 0x1d, 0x1c, 0x1c, 0x1b, 0x1b, 0x1a, 0x1a, 0x19, 0x19, 0x18, 0x18,
        0x17, 0x17, 0x16, 0x16, 0x15, 0x15, 0x15, 0x14, 0x14, 0x13, 0x13, 0x13, 0x12, 0x12, 0x12, 0x11, 0x11, 0x11, 0x10,
        0x10, 0x10, 0x0f, 0x0f, 0x0f, 0x0e, 0x0e, 0x0e, 0x0d, 0x0d, 0x0d, 0x0d, 0x0c, 0x0c, 0x0c, 0x0c, 0x0b, 0x0b, 0x0b,
        0x0b, 0x0a, 0x0a, 0x0a, 0x0a, 0x0a, 0x09, 0x09, 0x09, 0x09, 0x09, 0x08, 0x08, 0x08, 0x08, 0x08, 0x08, 0x07, 0x07,
        0x07, 0x07, 0x07, 0x07, 0x06, 0x06, 0x06, 0x06, 0x06, 0x06, 0x06, 0x06, 0x05, 0x05, 0x05, 0x05, 0x05, 0x05, 0x05,
        0x05, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04, 0x03, 0x03, 0x03, 0x03, 0x03, 0x03, 0x03,
        0x03, 0x03, 0x03, 0x03, 0x03, 0x03, 0x03, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02,
        0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x02, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01,
        0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01, 0x01,
        0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
    ];

    // Hearing threshold per band, for fscod 0 (48 kHz), 1 (44.1 kHz), 2 (32 kHz).
    static readonly short[][] Hth =
    [
        [
            0x04d0, 0x04d0, 0x0440, 0x0400, 0x03e0, 0x03c0, 0x03b0, 0x03b0, 0x03a0, 0x03a0, 0x03a0, 0x03a0, 0x03a0, 0x0390,
            0x0390, 0x0390, 0x0380, 0x0380, 0x0370, 0x0370, 0x0360, 0x0360, 0x0350, 0x0350, 0x0340, 0x0340, 0x0330, 0x0320,
            0x0310, 0x0300, 0x02f0, 0x02f0, 0x02f0, 0x02f0, 0x0300, 0x0310, 0x0340, 0x0390, 0x03e0, 0x0420, 0x0460, 0x0490,
            0x04a0, 0x0460, 0x0440, 0x0440, 0x0520, 0x0800, 0x0840, 0x0840,
        ],
        [
            0x04f0, 0x04f0, 0x0460, 0x0410, 0x03e0, 0x03d0, 0x03c0, 0x03b0, 0x03b0, 0x03a0, 0x03a0, 0x03a0, 0x03a0, 0x03a0,
            0x0390, 0x0390, 0x0390, 0x0380, 0x0380, 0x0380, 0x0370, 0x0370, 0x0360, 0x0360, 0x0350, 0x0350, 0x0340, 0x0340,
            0x0320, 0x0310, 0x0300, 0x02f0, 0x02f0, 0x02f0, 0x02f0, 0x0300, 0x0320, 0x0350, 0x0390, 0x03e0, 0x0420, 0x0450,
            0x04a0, 0x0490, 0x0460, 0x0440, 0x0480, 0x0630, 0x0840, 0x0840,
        ],
        [
            0x0580, 0x0580, 0x04b0, 0x0450, 0x0420, 0x03f0, 0x03e0, 0x03d0, 0x03c0, 0x03b0, 0x03b0, 0x03b0, 0x03a0, 0x03a0,
            0x03a0, 0x03a0, 0x03a0, 0x03a0, 0x03a0, 0x03a0, 0x0390, 0x0390, 0x0390, 0x0390, 0x0380, 0x0380, 0x0380, 0x0370,
            0x0360, 0x0350, 0x0340, 0x0330, 0x0320, 0x0310, 0x0300, 0x02f0, 0x02f0, 0x02f0, 0x0300, 0x0310, 0x0330, 0x0350,
            0x03c0, 0x0410, 0x0470, 0x04a0, 0x0460, 0x0440, 0x0450, 0x04e0,
        ],
    ];

    // Mantissa values (A/52 tables 7.19 - 7.23): symmetric levels 2i/L - (L-1)/L. The codes the standard reserves
    // (e.g. 7 of the 7 levels) give 0 rather than failing the frame.
    static readonly float[] Levels3 = Levels(3, 4), Levels5 = Levels(5, 6), Levels7 = Levels(7, 8), Levels11 = Levels(11, 12), Levels15 = Levels(15, 16);
    static float[] Levels(int n, int room)
    {
        var l = new float[room];
        for (int i = 0; i < n; i++) l[i] = (2f * i - (n - 1)) / n;
        return l;
    }
    // Bits of the asymmetric (two's complement) mantissas, by bap 6..15.
    static readonly int[] AsymmetricBits = [0, 0, 0, 0, 0, 0, 5, 6, 7, 8, 9, 10, 11, 12, 14, 16];

    // 2^-e for exponents 0..24.
    static readonly float[] ExpScale = new float[25];

    // KBD window, first half (A/52 7.9.4), and the IMDCT's twiddles.
    static readonly float[] Window = new float[256];
    static readonly float[] Cos1 = new float[128], Sin1 = new float[128], Cos2 = new float[64], Sin2 = new float[64];
    static readonly float[] FftCos128 = new float[64], FftSin128 = new float[64];
    static readonly byte[] Reverse128 = new byte[128], Reverse64 = new byte[64];

    static Ac3Decoder()
    {
        int[] sizes = [.. Enumerable.Repeat(1, 28), .. Enumerable.Repeat(3, 7), .. Enumerable.Repeat(6, 6), .. Enumerable.Repeat(12, 4), .. Enumerable.Repeat(24, 5)];
        for (int b = 0; b < 50; b++)
        {
            BandStart[b + 1] = BandStart[b] + sizes[b];
            for (int k = BandStart[b]; k < BandStart[b + 1]; k++) MaskTab[k] = (byte)b;
        }
        for (int e = 0; e < 25; e++) ExpScale[e] = MathF.Pow(2, -e);

        // Kaiser-Bessel derived window, alpha 5, N 512: w[n] = sqrt(sum_{j<=n} K(j) / sum_{j<=256} K(j)), K the Kaiser
        // window of length 257.
        double Bessel0(double x)
        {
            double sum = 1, term = 1;
            for (int k = 1; k < 50; k++) { term *= x / (2 * k) * (x / (2 * k)); sum += term; }
            return sum;
        }
        var kaiser = new double[257];
        double total = 0;
        for (int j = 0; j <= 256; j++)
        {
            double r = (4.0 * j / 512) - 1;
            kaiser[j] = Bessel0(Math.PI * 5 * Math.Sqrt(1 - r * r));
            total += kaiser[j];
        }
        double run = 0;
        for (int n = 0; n < 256; n++) { run += kaiser[n]; Window[n] = (float)Math.Sqrt(run / total); }

        const int N = 512;
        for (int k = 0; k < 128; k++)
        {
            Cos1[k] = (float)-Math.Cos(2 * Math.PI * (8 * k + 1) / (8.0 * N));
            Sin1[k] = (float)-Math.Sin(2 * Math.PI * (8 * k + 1) / (8.0 * N));
        }
        for (int k = 0; k < 64; k++)
        {
            Cos2[k] = (float)-Math.Cos(2 * Math.PI * (8 * k + 1) / (4.0 * N));
            Sin2[k] = (float)-Math.Sin(2 * Math.PI * (8 * k + 1) / (4.0 * N));
            FftCos128[k] = (float)Math.Cos(2 * Math.PI * k / 128);
            FftSin128[k] = (float)Math.Sin(2 * Math.PI * k / 128);
        }
        for (int i = 0; i < 128; i++) Reverse128[i] = (byte)ReverseBits(i, 7);
        for (int i = 0; i < 64; i++) Reverse64[i] = (byte)ReverseBits(i, 6);
    }

    static int ReverseBits(int v, int bits)
    {
        int r = 0;
        for (int i = 0; i < bits; i++) { r = (r << 1) | (v & 1); v >>= 1; }
        return r;
    }

    // ---- State ----

    // Channel slots: 0..4 full bandwidth channels (in A/52 order), 5 = LFE, 6 = coupling channel.
    const int Lfe = 5, Cpl = 6;

    readonly byte[] data = new byte[3840 + 8];
    int bitPos, bitEnd;

    int fscod, acmod, nfchans;
    bool lfeon;
    readonly float[][] output = Arrays(6, SamplesPerFrame);   // decoded channels (slots 0..5) of this frame
    readonly float[][] delay = Arrays(6, 256);
    int lastLayout = -1;

    // Audio block side information, kept across blocks (reuse).
    readonly bool[] blksw = new bool[5], dithflag = new bool[5], chincpl = new bool[5];
    bool cplinu, phsflginu;
    int cplbegf, cplendf, ncplbnd, cplstrtmant, cplendmant;
    readonly int[] cplBandOfSubband = new int[18];
    readonly float[][] cplco = Arrays(5, 18);
    readonly bool[] phsflg = new bool[18];
    readonly bool[] rematflg = new bool[4];
    readonly int[] endmant = new int[7], strtmant = new int[7];
    readonly int[][] exps = IntArrays(7, 256 + 48);
    readonly int[][] bap = IntArrays(7, 256);
    int sdcycod, fdcycod, sgaincod, dbpbcod, floorcod;
    int csnroffst;
    readonly int[] fsnroffst = new int[7], fgaincod = new int[7];
    int cplfleak, cplsleak;
    readonly int[] deltbae = new int[7];
    readonly int[][] deltoffst = IntArrays(7, 8), deltlen = IntArrays(7, 8), deltba = IntArrays(7, 8);
    readonly int[] deltnseg = new int[7];

    readonly float[][] coefs = Arrays(7, 256);
    readonly bool[] cplZero = new bool[256];          // coupling mantissas with bap 0 (dithered per channel)
    uint dither = 0x12345678;

    // IMDCT work buffers.
    readonly float[] zr = new float[128], zi = new float[128], xo = new float[512];
    readonly float[] z2r = new float[64], z2i = new float[64];

    static float[][] Arrays(int n, int len) { var a = new float[n][]; for (int i = 0; i < n; i++) a[i] = new float[len]; return a; }
    static int[][] IntArrays(int n, int len) { var a = new int[n][]; for (int i = 0; i < n; i++) a[i] = new int[len]; return a; }

    // ---- Bits ----

    int Bits(int n)
    {
        Check(bitPos + n <= bitEnd);
        int v = 0;
        for (int i = 0; i < n;)
        {
            int byteIndex = bitPos >> 3, bitInByte = bitPos & 7;
            int take = Math.Min(8 - bitInByte, n - i);
            int b = (data[byteIndex] >> (8 - bitInByte - take)) & ((1 << take) - 1);
            v = (v << take) | b;
            i += take; bitPos += take;
        }
        return v;
    }

    bool Bit() => Bits(1) != 0;

    // ---- CRC (x^16 + x^15 + x^2 + 1) ----

    static readonly ushort[] CrcTable = MakeCrcTable();
    static ushort[] MakeCrcTable()
    {
        var t = new ushort[256];
        for (int i = 0; i < 256; i++)
        {
            int c = i << 8;
            for (int k = 0; k < 8; k++) c = (c & 0x8000) != 0 ? (c << 1) ^ 0x8005 : c << 1;
            t[i] = (ushort)c;
        }
        return t;
    }

    static int Crc(ReadOnlySpan<byte> s)
    {
        int crc = 0;
        foreach (var b in s) crc = (ushort)((crc << 8) ^ CrcTable[((crc >> 8) ^ b) & 0xFF]);
        return crc;
    }

    // ---- Frame ----

    void DecodeFrame(ReadOnlySpan<byte> frame)
    {
        int length = FrameLength(frame);
        Check(length > 0 && frame.Length >= length);
        // crc1 covers the first 5/8 of the frame after the sync word, crc2 the rest; each leaves a zero remainder.
        int words = length / 2;
        int fiveEighths = ((words >> 1) + (words >> 3)) * 2;
        Check(Crc(frame[2..fiveEighths]) == 0 && Crc(frame[fiveEighths..length]) == 0);
        frame[..length].CopyTo(data);
        bitPos = 32; bitEnd = length * 8;

        fscod = Bits(2);
        Bits(6);
        ReadBsi();

        int layout = acmod | (lfeon ? 8 : 0);
        if (layout != lastLayout) { foreach (var d in delay) Array.Clear(d); lastLayout = layout; }
        SampleRate = fscod switch { 0 => 48000, 1 => 44100, _ => 32000 };
        Channels = OutputChannels(acmod, lfeon);

        for (int blk = 0; blk < 6; blk++) DecodeBlock(blk);
    }

    static int OutputChannels(int acmod, bool lfeon) =>
        lfeon ? 6 : acmod switch { 0 => 2, 1 => 1, 2 => 2, 3 => 3, 4 => 4, 5 => 5, 6 => 4, _ => 5 };

    void ReadBsi()
    {
        int bsid = Bits(5);
        Check(bsid <= 8);   // 9 and up: not AC-3 (E-AC-3 is 16); 6 is A/52 Annex D, of the same length
        Bits(3);            // bsmod
        acmod = Bits(3);
        nfchans = FullBandChannels[acmod];
        if ((acmod & 1) != 0 && acmod != 1) Bits(2);   // cmixlev
        if ((acmod & 4) != 0) Bits(2);                 // surmixlev
        if (acmod == 2) Bits(2);                       // dsurmod
        lfeon = Bit();
        for (int i = 0; i < (acmod == 0 ? 2 : 1); i++)
        {
            Bits(5);                        // dialnorm
            if (Bit()) Bits(8);             // compr
            if (Bit()) Bits(8);             // langcod
            if (Bit()) Bits(7);             // mixlevel, roomtyp
        }
        Bits(2);                            // copyrightb, origbs
        if (Bit()) Bits(14);                // timecod1 (Annex D: xbsi1)
        if (Bit()) Bits(14);                // timecod2 (Annex D: xbsi2)
        if (Bit()) { int n = Bits(6) + 1; for (int i = 0; i < n; i++) Bits(8); }   // addbsi
    }

    void DecodeBlock(int blk)
    {
        for (int ch = 0; ch < nfchans; ch++) blksw[ch] = Bit();
        for (int ch = 0; ch < nfchans; ch++) dithflag[ch] = Bit();
        for (int i = 0; i < (acmod == 0 ? 2 : 1); i++) if (Bit()) Bits(8);   // dynrng: read, not applied

        // Coupling strategy.
        if (Bit())
        {
            cplinu = Bit();
            if (cplinu)
            {
                for (int ch = 0; ch < nfchans; ch++) chincpl[ch] = Bit();
                phsflginu = acmod == 2 && Bit();
                cplbegf = Bits(4);
                cplendf = Bits(4);
                int nsub = 3 + cplendf - cplbegf;
                Check(nsub >= 1);
                cplstrtmant = 37 + 12 * cplbegf;
                cplendmant = 37 + 12 * (cplendf + 3);
                ncplbnd = 0;
                for (int sb = 0; sb < nsub; sb++)
                {
                    if (sb == 0 || !Bit()) ncplbnd++;
                    cplBandOfSubband[sb] = ncplbnd - 1;
                }
            }
            else Array.Clear(chincpl);
        }
        else Check(blk > 0);

        // Coupling coordinates.
        if (cplinu)
        {
            bool any = false;
            for (int ch = 0; ch < nfchans; ch++)
            {
                if (!chincpl[ch]) continue;
                if (Bit())
                {
                    any = true;
                    int mstrcplco = Bits(2);
                    for (int bnd = 0; bnd < ncplbnd; bnd++)
                    {
                        int e = Bits(4), m = Bits(4);
                        float mant = e == 15 ? m / 16f : (m + 16) / 32f;
                        // The coordinate carries a factor 8 (A/52 7.4.3).
                        cplco[ch][bnd] = mant * MathF.Pow(2, -(e + 3 * mstrcplco)) * 8;
                    }
                }
                else Check(blk > 0);
            }
            if (acmod == 2 && phsflginu && any)
                for (int bnd = 0; bnd < ncplbnd; bnd++) phsflg[bnd] = Bit();
            if (!phsflginu) Array.Clear(phsflg);
        }

        // Rematrixing.
        if (acmod == 2)
        {
            if (Bit())
            {
                int n = !cplinu || cplbegf > 2 ? 4 : cplbegf > 0 ? 3 : 2;
                Array.Clear(rematflg);
                for (int i = 0; i < n; i++) rematflg[i] = Bit();
            }
            else Check(blk > 0);
        }

        // Exponent strategies.
        int cplexpstr = cplinu ? Bits(2) : 0;
        Span<int> chexpstr = stackalloc int[5];
        for (int ch = 0; ch < nfchans; ch++) chexpstr[ch] = Bits(2);
        int lfeexpstr = lfeon ? Bits(1) : 0;
        if (blk == 0)
        {
            Check(!cplinu || cplexpstr != 0);
            for (int ch = 0; ch < nfchans; ch++) Check(chexpstr[ch] != 0);
            Check(!lfeon || lfeexpstr != 0);
        }
        for (int ch = 0; ch < nfchans; ch++)
        {
            if (chexpstr[ch] == 0) continue;
            if (chincpl[ch]) endmant[ch] = cplstrtmant;
            else
            {
                int chbwcod = Bits(6);
                Check(chbwcod <= 60);
                endmant[ch] = 37 + 3 * (chbwcod + 12);
            }
        }

        // Exponents.
        if (cplinu && cplexpstr != 0)
        {
            int grp = 3 << (cplexpstr - 1);
            int ngrps = (cplendmant - cplstrtmant) / grp;
            int absexp = Bits(4) << 1;
            ReadExponents(exps[Cpl], cplstrtmant, absexp, ngrps, cplexpstr);
        }
        for (int ch = 0; ch < nfchans; ch++)
        {
            if (chexpstr[ch] == 0) continue;
            int ngrps = chexpstr[ch] switch
            {
                1 => (endmant[ch] - 1) / 3,
                2 => (endmant[ch] - 1 + 3) / 6,
                _ => (endmant[ch] - 1 + 9) / 12,
            };
            int absexp = Bits(4);
            exps[ch][0] = absexp;
            ReadExponents(exps[ch], 1, absexp, ngrps, chexpstr[ch]);
            Bits(2);    // gainrng
        }
        if (lfeon && lfeexpstr != 0)
        {
            int absexp = Bits(4);
            exps[Lfe][0] = absexp;
            ReadExponents(exps[Lfe], 1, absexp, 2, 1);
        }
        endmant[Lfe] = 7;
        strtmant[Cpl] = cplstrtmant;
        endmant[Cpl] = cplendmant;

        // Bit allocation parameters.
        if (Bit())
        {
            sdcycod = Bits(2); fdcycod = Bits(2); sgaincod = Bits(2); dbpbcod = Bits(2); floorcod = Bits(3);
        }
        else Check(blk > 0);
        if (Bit())
        {
            csnroffst = Bits(6);
            if (cplinu) { fsnroffst[Cpl] = Bits(4); fgaincod[Cpl] = Bits(3); }
            for (int ch = 0; ch < nfchans; ch++) { fsnroffst[ch] = Bits(4); fgaincod[ch] = Bits(3); }
            if (lfeon) { fsnroffst[Lfe] = Bits(4); fgaincod[Lfe] = Bits(3); }
        }
        else Check(blk > 0);
        if (cplinu)
        {
            if (Bit()) { cplfleak = Bits(3); cplsleak = Bits(3); }
            else Check(blk > 0);
        }

        // Delta bit allocation.
        if (Bit())
        {
            if (cplinu) deltbae[Cpl] = Bits(2);
            for (int ch = 0; ch < nfchans; ch++) deltbae[ch] = Bits(2);
            if (cplinu && deltbae[Cpl] == 1) ReadDelta(Cpl);
            for (int ch = 0; ch < nfchans; ch++) if (deltbae[ch] == 1) ReadDelta(ch);
        }
        else if (blk == 0) Array.Fill(deltbae, 2);     // no delta bit allocation

        // Skip field.
        if (Bit()) { int n = Bits(9); Check(bitPos + n * 8 <= bitEnd); bitPos += n * 8; }

        // Bit allocation (every block: exponents and parameters may have changed).
        bool silent = csnroffst == 0;
        if (silent)
        {
            if (cplinu && fsnroffst[Cpl] != 0) silent = false;
            for (int ch = 0; ch < nfchans; ch++) if (fsnroffst[ch] != 0) silent = false;
            if (lfeon && fsnroffst[Lfe] != 0) silent = false;
        }
        for (int ch = 0; ch < nfchans; ch++) Allocate(ch, 0, endmant[ch], silent);
        if (cplinu) Allocate(Cpl, cplstrtmant, cplendmant, silent);
        if (lfeon) Allocate(Lfe, 0, 7, silent);

        ReadMantissas();
        if (cplinu) Decouple();
        if (acmod == 2) Rematrix();

        for (int ch = 0; ch < nfchans; ch++)
            Imdct(coefs[ch], blksw[ch], delay[ch], output[ch].AsSpan(blk * 256, 256));
        if (lfeon) Imdct(coefs[Lfe], false, delay[Lfe], output[Lfe].AsSpan(blk * 256, 256));
    }

    void ReadExponents(int[] exp, int first, int absexp, int ngrps, int expstr)
    {
        int grpsize = 1 << (expstr - 1);
        int prev = absexp, at = first;
        for (int g = 0; g < ngrps; g++)
        {
            int gexp = Bits(7);
            Check(gexp < 125);
            int m1 = gexp / 25, m2 = gexp % 25 / 5, m3 = gexp % 5;
            foreach (int d in (ReadOnlySpan<int>)[m1, m2, m3])
            {
                prev += d - 2;
                Check(prev >= 0 && prev <= 24);
                for (int k = 0; k < grpsize; k++) exp[at++] = prev;
            }
        }
    }

    void ReadDelta(int ch)
    {
        deltnseg[ch] = Bits(3) + 1;
        for (int s = 0; s < deltnseg[ch]; s++) { deltoffst[ch][s] = Bits(5); deltlen[ch][s] = Bits(4); deltba[ch][s] = Bits(3); }
    }

    // ---- Bit allocation (A/52 7.2.2) ----

    void Allocate(int ch, int start, int end, bool silent)
    {
        var b = bap[ch];
        if (silent || end <= start) { Array.Clear(b, start, Math.Max(0, end - start)); return; }
        int snroffset = (((csnroffst - 15) << 4) + fsnroffst[ch]) << 2;
        int fastleak = 0, slowleak = 0;
        if (ch == Cpl) { fastleak = (cplfleak << 8) + 768; slowleak = (cplsleak << 8) + 768; }
        bool delta = ch != Lfe && (deltbae[ch] == 0 || deltbae[ch] == 1) && deltnseg[ch] > 0;
        Allocate(exps[ch], start, end, fscod, SlowDecay[sdcycod], FastDecay[fdcycod], SlowGain[sgaincod], DbPerBit[dbpbcod],
            Floors[floorcod], FastGain[fgaincod[ch]], snroffset, fastleak, slowleak,
            delta ? deltnseg[ch] : 0, deltoffst[ch], deltlen[ch], deltba[ch], b);
    }

    // The parametric bit allocation for one channel: exponents in, baps out (bins start..end-1). Internal so that a
    // test encoder can use the same routine.
    internal static void Allocate(int[] exp, int start, int end, int fscod, int sdecay, int fdecay, int sgain, int dbknee,
        int floor, int fgain, int snroffset, int fastleak, int slowleak, int deltnseg, int[] deltoffst, int[] deltlen,
        int[] deltba, int[] bap)
    {
        Span<int> psd = stackalloc int[256];
        Span<int> bndpsd = stackalloc int[50];
        Span<int> excite = stackalloc int[50];
        Span<int> mask = stackalloc int[50];
        for (int bin = start; bin < end; bin++) psd[bin] = 3072 - (exp[bin] << 7);

        // PSD integration over the bands.
        int j = start, k = MaskTab[start], lastbin;
        do
        {
            lastbin = Math.Min(BandStart[k + 1], end);
            bndpsd[k] = psd[j++];
            for (; j < lastbin; j++) bndpsd[k] = LogAdd(bndpsd[k], psd[j]);
            k++;
        } while (end > lastbin);

        // Excitation.
        int bndstrt = MaskTab[start], bndend = MaskTab[end - 1] + 1;
        int begin;
        if (bndstrt == 0)
        {
            int lowcomp = 0;
            lowcomp = LowComp(lowcomp, bndpsd[0], bndpsd[1], 0);
            excite[0] = bndpsd[0] - fgain - lowcomp;
            lowcomp = LowComp(lowcomp, bndpsd[1], bndpsd[2], 1);
            excite[1] = bndpsd[1] - fgain - lowcomp;
            begin = 7;
            for (int bin = 2; bin < 7; bin++)
            {
                if (bndend != 7 || bin != 6) lowcomp = LowComp(lowcomp, bndpsd[bin], bndpsd[bin + 1], bin);
                fastleak = bndpsd[bin] - fgain;
                slowleak = bndpsd[bin] - sgain;
                excite[bin] = fastleak - lowcomp;
                if ((bndend != 7 || bin != 6) && bndpsd[bin] <= bndpsd[bin + 1]) { begin = bin + 1; break; }
            }
            for (int bin = begin; bin < Math.Min(bndend, 22); bin++)
            {
                if (bndend != 7 || bin != 6) lowcomp = LowComp(lowcomp, bndpsd[bin], bndpsd[bin + 1], bin);
                fastleak = Math.Max(fastleak - fdecay, bndpsd[bin] - fgain);
                slowleak = Math.Max(slowleak - sdecay, bndpsd[bin] - sgain);
                excite[bin] = Math.Max(fastleak - lowcomp, slowleak);
            }
            begin = 22;
        }
        else begin = bndstrt;
        for (int bin = begin; bin < bndend; bin++)
        {
            fastleak = Math.Max(fastleak - fdecay, bndpsd[bin] - fgain);
            slowleak = Math.Max(slowleak - sdecay, bndpsd[bin] - sgain);
            excite[bin] = Math.Max(fastleak, slowleak);
        }

        // Masking curve.
        var hth = Hth[fscod];
        for (int bin = bndstrt; bin < bndend; bin++)
        {
            if (bndpsd[bin] < dbknee) excite[bin] += (dbknee - bndpsd[bin]) >> 2;
            mask[bin] = Math.Max(excite[bin], hth[bin]);
        }

        // Delta bit allocation; band numbers count from the channel's first band (for the coupling channel not 0).
        for (int s = 0, band = bndstrt; s < deltnseg; s++)
        {
            band += deltoffst[s];
            int d = deltba[s] >= 4 ? (deltba[s] - 3) << 7 : (deltba[s] - 4) << 7;
            for (int n = 0; n < deltlen[s] && band < 50; n++) mask[band++] += d;
        }

        // Bit allocation pointers.
        int i = start;
        j = MaskTab[start];
        do
        {
            lastbin = Math.Min(BandStart[j + 1], end);
            int m = mask[j] - snroffset - floor;
            if (m < 0) m = 0;
            m = (m & 0x1fe0) + floor;
            for (; i < lastbin; i++)
            {
                int address = (psd[i] - m) >> 5;
                bap[i] = BapTab[Math.Clamp(address, 0, 63)];
            }
            j++;
        } while (end > lastbin);
    }

    static int LogAdd(int a, int b)
    {
        int c = a - b;
        int address = Math.Min(Math.Abs(c) >> 1, 255);
        return c >= 0 ? a + LaTab[address] : b + LaTab[address];
    }

    static int LowComp(int a, int b0, int b1, int bin)
    {
        if (bin < 7)
        {
            if (b0 + 256 == b1) a = 384;
            else if (b0 > b1) a = Math.Max(0, a - 64);
        }
        else if (bin < 20)
        {
            if (b0 + 256 == b1) a = 320;
            else if (b0 > b1) a = Math.Max(0, a - 64);
        }
        else a = Math.Max(0, a - 128);
        return a;
    }

    // ---- Mantissas (A/52 7.3) ----

    // Grouped mantissas share their groups across the channels of a block.
    int group3Left, group5Left, group11Left;
    readonly float[] group3 = new float[3], group5 = new float[3], group11 = new float[2];

    void ReadMantissas()
    {
        group3Left = group5Left = group11Left = 0;
        bool gotCpl = false;
        for (int ch = 0; ch < nfchans; ch++)
        {
            var c = coefs[ch];
            int end = endmant[ch];
            ReadChannel(c, bap[ch], exps[ch], 0, end, dithflag[ch]);
            Array.Clear(c, end, 256 - end);
            if (cplinu && chincpl[ch] && !gotCpl)
            {
                var cc = coefs[Cpl];
                var b = bap[Cpl];
                ReadChannel(cc, b, exps[Cpl], cplstrtmant, cplendmant, false);
                for (int k = cplstrtmant; k < cplendmant; k++) cplZero[k] = b[k] == 0;
                gotCpl = true;
            }
        }
        if (lfeon)
        {
            ReadChannel(coefs[Lfe], bap[Lfe], exps[Lfe], 0, 7, false);
            Array.Clear(coefs[Lfe], 7, 256 - 7);
        }
    }

    void ReadChannel(float[] c, int[] b, int[] exp, int start, int end, bool dith)
    {
        for (int k = start; k < end; k++)
        {
            float m;
            switch (b[k])
            {
                case 0:
                    m = dith ? Dither() : 0;
                    break;
                case 1:
                    if (group3Left == 0)
                    {
                        int g = Bits(5);
                        group3[0] = Levels3[g / 9]; group3[1] = Levels3[g % 9 / 3]; group3[2] = Levels3[g % 3];
                        group3Left = 3;
                    }
                    m = group3[3 - group3Left--];
                    break;
                case 2:
                    if (group5Left == 0)
                    {
                        int g = Bits(7);
                        group5[0] = Levels5[g / 25]; group5[1] = Levels5[g % 25 / 5]; group5[2] = Levels5[g % 5];
                        group5Left = 3;
                    }
                    m = group5[3 - group5Left--];
                    break;
                case 3:
                {
                    int v = Bits(3);
                    m = Levels7[v];
                    break;
                }
                case 4:
                    if (group11Left == 0)
                    {
                        int g = Bits(7);
                        group11[0] = Levels11[g / 11]; group11[1] = Levels11[g % 11];
                        group11Left = 2;
                    }
                    m = group11[2 - group11Left--];
                    break;
                case 5:
                {
                    int v = Bits(4);
                    m = Levels15[v];
                    break;
                }
                default:
                {
                    int bits = AsymmetricBits[b[k]];
                    int v = Bits(bits);
                    v = (v << (32 - bits)) >> (32 - bits);      // sign extend
                    m = v / (float)(1 << (bits - 1));
                    break;
                }
            }
            c[k] = m * ExpScale[exp[k]];
        }
    }

    // Uniform in [-0.707, 0.707) (A/52 7.3.4).
    float Dither()
    {
        dither ^= dither << 13; dither ^= dither >> 17; dither ^= dither << 5;
        return (int)dither * (0.707f / 2147483648f);
    }

    // ---- Coupling and rematrixing (A/52 7.4, 7.5) ----

    void Decouple()
    {
        var cc = coefs[Cpl];
        var cexp = exps[Cpl];
        for (int ch = 0; ch < nfchans; ch++)
        {
            if (!chincpl[ch]) continue;
            var c = coefs[ch];
            var co = cplco[ch];
            for (int k = cplstrtmant; k < cplendmant; k++)
            {
                int bnd = cplBandOfSubband[(k - cplstrtmant) / 12];
                float f = co[bnd];
                if (ch == 1 && acmod == 2 && phsflginu && phsflg[bnd]) f = -f;
                float v = cplZero[k] ? (dithflag[ch] ? Dither() * ExpScale[cexp[k]] : 0) : cc[k];
                c[k] = v * f;
            }
            Array.Clear(c, cplendmant, 256 - cplendmant);
        }
    }

    static readonly int[] RematrixEnds = [25, 37, 61, 253];

    void Rematrix()
    {
        int end = Math.Min(endmant[0], endmant[1]);
        if (cplinu) end = Math.Min(end, cplstrtmant);
        var l = coefs[0];
        var r = coefs[1];
        int start = 13;
        for (int band = 0; band < 4; band++)
        {
            int stop = Math.Min(RematrixEnds[band], end);
            if (rematflg[band])
                for (int k = start; k < stop; k++)
                {
                    float a = l[k], b = r[k];
                    l[k] = a + b; r[k] = a - b;
                }
            start = stop;
        }
    }

    // ---- IMDCT (A/52 7.9.4), with an FFT of 128 (long) or 64 (two short) points ----

    void Imdct(float[] x, bool shortBlocks, float[] delayLine, Span<float> pcm)
    {
        var o = Synthesize(x, shortBlocks);
        // Overlap and add.
        for (int n = 0; n < 256; n++)
        {
            pcm[n] = 2 * (o[n] + delayLine[n]);
            delayLine[n] = o[256 + n];
        }
    }

    // The windowed 512 samples of one block's coefficients, before overlap-add. Internal for the test encoder, which
    // takes its analysis as the transpose of this.
    internal float[] Synthesize(float[] x, bool shortBlocks)
    {
        const int N = 512;
        var o = xo;
        if (!shortBlocks)
        {
            for (int k = 0; k < 128; k++)
            {
                float a = x[N / 2 - 2 * k - 1], b = x[2 * k];
                zr[k] = a * Cos1[k] - b * Sin1[k];
                zi[k] = a * Sin1[k] + b * Cos1[k];
            }
            InverseFft(zr, zi, 128, Reverse128, 1);
            for (int n = 0; n < 128; n++)
            {
                float a = zr[n], b = zi[n];
                zr[n] = a * Cos1[n] - b * Sin1[n];
                zi[n] = a * Sin1[n] + b * Cos1[n];
            }
            for (int n = 0; n < N / 8; n++)
            {
                o[2 * n] = -zi[N / 8 + n] * Window[2 * n];
                o[2 * n + 1] = zr[N / 8 - n - 1] * Window[2 * n + 1];
                o[N / 4 + 2 * n] = -zr[n] * Window[N / 4 + 2 * n];
                o[N / 4 + 2 * n + 1] = zi[N / 4 - n - 1] * Window[N / 4 + 2 * n + 1];
                o[N / 2 + 2 * n] = -zr[N / 8 + n] * Window[N / 2 - 2 * n - 1];
                o[N / 2 + 2 * n + 1] = zi[N / 8 - n - 1] * Window[N / 2 - 2 * n - 2];
                o[3 * N / 4 + 2 * n] = zi[n] * Window[N / 4 - 2 * n - 1];
                o[3 * N / 4 + 2 * n + 1] = -zr[N / 4 - n - 1] * Window[N / 4 - 2 * n - 2];
            }
        }
        else
        {
            // zr/zi hold the first transform (even coefficients), z2r/z2i the second (odd ones).
            for (int k = 0; k < 64; k++)
            {
                float a = x[2 * (N / 4 - 2 * k - 1)], b = x[2 * (2 * k)];
                zr[k] = a * Cos2[k] - b * Sin2[k];
                zi[k] = a * Sin2[k] + b * Cos2[k];
                a = x[2 * (N / 4 - 2 * k - 1) + 1]; b = x[2 * (2 * k) + 1];
                z2r[k] = a * Cos2[k] - b * Sin2[k];
                z2i[k] = a * Sin2[k] + b * Cos2[k];
            }
            InverseFft(zr, zi, 64, Reverse64, 2);
            InverseFft(z2r, z2i, 64, Reverse64, 2);
            for (int n = 0; n < 64; n++)
            {
                float a = zr[n], b = zi[n];
                zr[n] = a * Cos2[n] - b * Sin2[n];
                zi[n] = a * Sin2[n] + b * Cos2[n];
                a = z2r[n]; b = z2i[n];
                z2r[n] = a * Cos2[n] - b * Sin2[n];
                z2i[n] = a * Sin2[n] + b * Cos2[n];
            }
            for (int n = 0; n < N / 8; n++)
            {
                o[2 * n] = -zi[n] * Window[2 * n];
                o[2 * n + 1] = zr[N / 8 - n - 1] * Window[2 * n + 1];
                o[N / 4 + 2 * n] = -zr[n] * Window[N / 4 + 2 * n];
                o[N / 4 + 2 * n + 1] = zi[N / 8 - n - 1] * Window[N / 4 + 2 * n + 1];
                o[N / 2 + 2 * n] = -z2r[n] * Window[N / 2 - 2 * n - 1];
                o[N / 2 + 2 * n + 1] = z2i[N / 8 - n - 1] * Window[N / 2 - 2 * n - 2];
                o[3 * N / 4 + 2 * n] = z2i[n] * Window[N / 4 - 2 * n - 1];
                o[3 * N / 4 + 2 * n + 1] = -z2r[N / 8 - n - 1] * Window[N / 4 - 2 * n - 2];
            }
        }
        return o;
    }

    // In place: z[n] = sum_k Z[k] e^(+j 2 pi k n / size). stride picks the twiddles of the 128-point table.
    static void InverseFft(float[] re, float[] im, int size, byte[] reverse, int stride)
    {
        for (int i = 0; i < size; i++)
        {
            int r = reverse[i];
            if (r > i) { (re[i], re[r]) = (re[r], re[i]); (im[i], im[r]) = (im[r], im[i]); }
        }
        for (int len = 2; len <= size; len <<= 1)
        {
            int half = len >> 1, step = size / len * stride;
            for (int i = 0; i < size; i += len)
                for (int j = 0; j < half; j++)
                {
                    float wr = FftCos128[j * step], wi = FftSin128[j * step];
                    int a = i + j, b = a + half;
                    float tr = re[b] * wr - im[b] * wi, ti = re[b] * wi + im[b] * wr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                }
        }
    }

    // ---- Output ----

    const float Minus3dB = 0.70710678f;

    void Write(Span<short> pcm)
    {
        int nch = Channels;
        // Output slot -> (decoded channel, gain); -1 = silent.
        Span<int> src = stackalloc int[6];
        Span<float> gain = stackalloc float[6];
        src.Fill(-1);
        gain.Fill(1);
        if (lfeon)
        {
            // 6 channels L R C LFE Ls Rs.
            switch (acmod)
            {
                case 0: case 2: src[0] = 0; src[1] = 1; break;
                case 1: src[2] = 0; break;
                case 3: src[0] = 0; src[2] = 1; src[1] = 2; break;
                case 4: src[0] = 0; src[1] = 1; src[4] = src[5] = 2; gain[4] = gain[5] = Minus3dB; break;
                case 5: src[0] = 0; src[2] = 1; src[1] = 2; src[4] = src[5] = 3; gain[4] = gain[5] = Minus3dB; break;
                case 6: src[0] = 0; src[1] = 1; src[4] = 2; src[5] = 3; break;
                case 7: src[0] = 0; src[2] = 1; src[1] = 2; src[4] = 3; src[5] = 4; break;
            }
            src[3] = Lfe;
        }
        else
        {
            switch (acmod)
            {
                case 0: case 2: src[0] = 0; src[1] = 1; break;
                case 1: src[0] = 0; break;
                case 3: src[0] = 0; src[1] = 2; src[2] = 1; break;                                  // L R C
                case 4: src[0] = 0; src[1] = 1; src[2] = src[3] = 2; gain[2] = gain[3] = Minus3dB; break;  // L R Ls Rs
                case 5: src[0] = 0; src[1] = 2; src[2] = 1; src[3] = src[4] = 3; gain[3] = gain[4] = Minus3dB; break;
                case 6: src[0] = 0; src[1] = 1; src[2] = 2; src[3] = 3; break;
                case 7: src[0] = 0; src[1] = 2; src[2] = 1; src[3] = 3; src[4] = 4; break;
            }
        }
        for (int c = 0; c < nch; c++)
        {
            if (src[c] < 0)
            {
                for (int i = 0; i < SamplesPerFrame; i++) pcm[i * nch + c] = 0;
                continue;
            }
            var s = output[src[c]];
            float g = gain[c] * 32768f;
            for (int i = 0; i < SamplesPerFrame; i++)
            {
                float v = s[i] * g;
                pcm[i * nch + c] = v >= 32767f ? (short)32767 : v <= -32768f ? (short)-32768 : (short)MathF.Round(v);
            }
        }
    }
}
