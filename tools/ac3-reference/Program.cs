// Reference data for Ac3DecoderTests (tests/Imostra.Tests/ac3), made with Windows' own Dolby Digital decoder and encoder.
//   extract <file.mts> <out.ac3> <frames>   the first <frames> AC-3 syncframes of an AVCHD file (192-byte TS packets)
//   tones <out.wav> <seconds> [signals]      a 48 kHz test signal: 6 channels L R C LFE Ls Rs, each another sine, Ls
//                                            with bursts, Rs with noise; or the signals listed, e.g. 4,5 for stereo
//   encode <in.wav> <out.ac3> <kbps>         Windows' Dolby Digital encoder (Media Foundation MFT), raw AC-3 out
//   decode <in.ac3> <out.wav> <channels>     Windows' Dolby Digital decoder (Media Foundation MFT), 16-bit PCM out
//                                            (out.pcm: raw, little-endian, interleaved, no header)
//   encode51 <in.wav> <out.ac3>              the small test encoder in Encoder.cs: 3/2 + LFE from a 6-channel WAV
//   encode20 <in.wav> <out.ac3>              the same: 2/0 with coupling, phase flags and rematrixing
//   compare <in.ac3> <reference.wav>        Imostra's Ac3Decoder against a reference: lag, gain, differences
//   scan <in> <out.ac3>                      the AC-3 syncframes found in any file
//   encoders                                 the output types Windows' encoder offers
//   cut <in.ac3> <out.ac3> <first> <count>  syncframes first .. first+count-1 of a raw AC-3 file
//   speed <in.ac3>                           decode time of Ac3Decoder per second of audio
// Windows' encoder and decoder run with their default settings, through Media Foundation's sink writer and source
// reader (WinRT's MediaTranscoder ignored the channel count and bit rate asked of the encoder). Windows' encoder makes
// mono and stereo only, so the 5.1 and coupling test streams come from the small encoder in Encoder.cs.

static partial class Program
{
    static int Main(string[] a)
    {
        switch (a[0])
        {
            case "extract": Extract(a[1], a[2], int.Parse(a[3])); break;
            case "encode51": EncodeOwn(a[1], a[2], true); break;
            case "encode20": EncodeOwn(a[1], a[2], false); break;
            case "compare": Compare(a[1], a[2]); break;
            case "scan": Scan(a[1], a[2]); break;
            case "encoders": ListEncoderTypes(); break;
            case "speed": Speed(a[1]); break;
            case "cut": Cut(a[1], a[2], int.Parse(a[3]), int.Parse(a[4])); break;
            case "tones": Tones(a[1], double.Parse(a[2], System.Globalization.CultureInfo.InvariantCulture), a.Length > 3 ? a[3].Split(',').Select(int.Parse).ToArray() : [0, 1, 2, 3, 4, 5]); break;
            case "encode": Encode(a[1], a[2], int.Parse(a[3])); break;
            case "decode": Decode(a[1], a[2], int.Parse(a[3])); break;
            default: Console.Error.WriteLine("unknown command"); return 1;
        }
        return 0;
    }

    // MPEG-TS with 192-byte packets (4-byte timecode + 188-byte TS packet). The PMT's stream of type 0x81 is AC-3.
    static void Extract(string mts, string outPath, int frames)
    {
        var data = File.ReadAllBytes(mts);
        int pmtPid = -1, ac3Pid = -1;
        var es = new MemoryStream();
        for (int o = 4; o + 188 <= data.Length; o += 192)
        {
            var p = data.AsSpan(o, 188);
            if (p[0] != 0x47) throw new Exception("lost sync at " + o);
            bool start = (p[1] & 0x40) != 0;
            int pid = (p[1] & 0x1F) << 8 | p[2];
            int afc = (p[3] >> 4) & 3;
            int i = 4;
            if ((afc & 2) != 0) i += 1 + p[4];
            if ((afc & 1) == 0 || i >= 188) continue;
            var pay = p[i..];
            if (pid == 0 && start && pmtPid < 0)
            {
                var s = pay[(1 + pay[0])..];
                int len = (s[1] & 0xF) << 8 | s[2];
                for (int k = 8; k + 4 <= 3 + len - 4; k += 4)
                    if ((s[k] << 8 | s[k + 1]) != 0) { pmtPid = (s[k + 2] & 0x1F) << 8 | s[k + 3]; break; }
            }
            else if (pid == pmtPid && start && ac3Pid < 0)
            {
                var s = pay[(1 + pay[0])..];
                int len = (s[1] & 0xF) << 8 | s[2];
                int info = (s[10] & 0xF) << 8 | s[11];
                for (int k = 12 + info; k + 5 <= 3 + len - 4;)
                {
                    int type = s[k], epid = (s[k + 1] & 0x1F) << 8 | s[k + 2], el = (s[k + 3] & 0xF) << 8 | s[k + 4];
                    if (type == 0x81) ac3Pid = epid;
                    k += 5 + el;
                }
                Console.WriteLine($"PMT pid {pmtPid}, AC-3 pid {ac3Pid}");
            }
            else if (pid == ac3Pid && ac3Pid >= 0)
            {
                if (start)
                {
                    if (pay[0] != 0 || pay[1] != 0 || pay[2] != 1) throw new Exception("no PES start");
                    pay = pay[(9 + pay[8])..];
                }
                es.Write(pay);
            }
        }
        // Whole syncframes only, from the first sync word on.
        var b = es.ToArray();
        int at = 0;
        while (at + 1 < b.Length && !(b[at] == 0x0B && b[at + 1] == 0x77)) at++;
        int start0 = at, n = 0;
        while (n < frames && at + 5 <= b.Length && b[at] == 0x0B && b[at + 1] == 0x77)
        {
            int len = FrameBytes(b[at + 4]);
            if (len == 0 || at + len > b.Length) break;
            at += len; n++;
        }
        File.WriteAllBytes(outPath, b[start0..at]);
        Console.WriteLine($"{n} frames, {at - start0} bytes, skipped {start0} bytes before the first sync word");
    }

    // The AC-3 syncframes in a file of another kind (an MP4 from the encoder): each sync word whose frame is followed
    // by another sync word (or the end of the frames).
    static void Scan(string inPath, string outPath)
    {
        var b = File.ReadAllBytes(inPath);
        var o = new MemoryStream();
        int n = 0;
        for (int at = 0; at + 6 <= b.Length;)
        {
            int len = b[at] == 0x0B && b[at + 1] == 0x77 ? FrameBytes(b[at + 4]) : 0;
            bool next = len > 0 && at + len + 2 <= b.Length && b[at + len] == 0x0B && b[at + len + 1] == 0x77;
            bool prev = n > 0 && o.Length > 0;
            if (len > 0 && (next || prev) && at + len <= b.Length)
            {
                if (n == 0)
                    Console.WriteLine($"first frame at {at}: fscod {b[at + 4] >> 6} frmsizecod {b[at + 4] & 63} bsid {b[at + 5] >> 3} acmod {b[at + 6] >> 5} len {len}");
                o.Write(b, at, len); at += len; n++;
                if (!next) break;
            }
            else at++;
        }
        File.WriteAllBytes(outPath, o.ToArray());
        Console.WriteLine($"{n} frames, {o.Length} bytes");
    }

    static void Cut(string inPath, string outPath, int first, int count)
    {
        var b = File.ReadAllBytes(inPath);
        int at = 0, start = -1, n = 0;
        for (int i = 0; at + 5 <= b.Length && n < count; i++)
        {
            if (i == first) start = at;
            if (i >= first) n++;
            at += FrameBytes(b[at + 4]);
        }
        File.WriteAllBytes(outPath, b[start..at]);
        Console.WriteLine($"{n} frames, {at - start} bytes");
    }

    static int FrameBytes(byte b4)
    {
        int fscod = b4 >> 6, code = b4 & 0x3F;
        if (fscod == 3 || code > 37) return 0;
        int[] kbps = [32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384, 448, 512, 576, 640];
        int r = kbps[code >> 1];
        return fscod switch { 0 => r * 4, 1 => (r * 320 / 147 + (code & 1)) * 2, _ => r * 6 };
    }

    // 6 channels in WAVE order L R C LFE Ls Rs, each its own sine; channel mask 0x3F.
    static void Tones(string outPath, double seconds, int[] pick)
    {
        int ch = pick.Length;
        const int rate = 48000;
        int n = (int)(rate * seconds);
        double[] hz = [440, 660, 880, 60, 330, 1320];
        double[] amp = [0.5, 0.4, 0.3, 0.5, 0.25, 0.2];
        using var w = new BinaryWriter(File.Create(outPath));
        int dataBytes = n * ch * 2;
        w.Write("RIFF"u8); w.Write(4 + 8 + 40 + 8 + dataBytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(40);
        w.Write((ushort)0xFFFE); w.Write((ushort)ch); w.Write(rate); w.Write(rate * ch * 2); w.Write((ushort)(ch * 2)); w.Write((ushort)16);
        w.Write((ushort)22); w.Write((ushort)16); w.Write(Mask(ch));
        w.Write(new Guid("00000001-0000-0010-8000-00aa00389b71").ToByteArray());
        w.Write("data"u8); w.Write(dataBytes);
        var noise = new Random(1);
        for (int i = 0; i < n; i++)
        {
            // A short fade in and out, so the start and end are no clicks.
            double env = Math.Min(1, Math.Min(i, n - 1 - i) / 2400.0);
            double noiseValue = noise.NextDouble() * 2 - 1;
            foreach (int c in pick)
            {
                double v = amp[c] * env * Math.Sin(2 * Math.PI * hz[c] * i / rate);
                // Ls: sharp bursts, so the encoder switches blocks; Rs: noise on top, so many mantissa sizes are used.
                if (c == 4 && i % 14400 >= 4800) v = 0;
                if (c == 5) v += 0.1 * env * noiseValue;
                w.Write((short)Math.Round(32767 * v));
            }
        }
    }
}
