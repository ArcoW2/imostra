// compare: Imostra's Ac3Decoder against a reference WAV. Finds the lag (whole samples), then per channel the
// differences as they are and after the least squares gain. AC3REF_EDGE=n leaves n samples at either end out.
using Imostra.Media.Mts;

static partial class Program
{
    static short[] DecodeAll(string ac3Path, out int channels, out int bad)
    {
        var b = File.ReadAllBytes(ac3Path);
        var dec = new Ac3Decoder();
        var all = new List<short>();
        var pcm = new short[1536 * 6];
        bad = 0;
        channels = 0;
        for (int at = 0; at + 5 <= b.Length;)
        {
            int len = Ac3Decoder.FrameLength(b.AsSpan(at));
            if (len == 0) break;
            if (dec.Decode(b.AsSpan(at, len), pcm) == 0) bad++;
            channels = dec.Channels;
            all.AddRange(pcm.AsSpan(0, 1536 * channels));
            at += len;
        }
        return all.ToArray();
    }

    static void Compare(string ac3Path, string wavPath)
    {
        var ours = DecodeAll(ac3Path, out int ch, out int bad);
        var (rate, rch, raw) = ReadWav(wavPath);
        var refs = new short[raw.Length / 2];
        Buffer.BlockCopy(raw, 0, refs, 0, raw.Length);
        Console.WriteLine($"ours: {ours.Length / ch} samples x {ch} ch, {bad} bad frames; reference: {refs.Length / rch} x {rch} ch");
        int n = Math.Min(ours.Length / ch, refs.Length / rch);
        int edge = int.Parse(Environment.GetEnvironmentVariable("AC3REF_EDGE") ?? "0");
        // Lag: the shift of the reference against ours with the least squared difference on all channels.
        int bestLag = 0; double best = double.MaxValue;
        int margin = Math.Min(2000, n / 4);
        for (int lag = -Math.Min(1600, margin); lag <= Math.Min(1600, margin); lag++)
        {
            double e = 0;
            for (int i = margin; i < n - margin; i += 7)
            {
                if (i + lag < 0 || i + lag >= refs.Length / rch) continue;
                for (int c = 0; c < Math.Min(ch, rch); c++)
                {
                    double d = ours[i * ch + c] - refs[(i + lag) * rch + c];
                    e += d * d;
                }
            }
            if (e < best) { best = e; bestLag = lag; }
        }
        Console.WriteLine($"lag {bestLag} (reference sample i+lag matches ours i)");
        for (int c = 0; c < Math.Min(ch, rch); c++)
        {
            double sum2 = 0, ref2 = 0, cross = 0, max = 0; int count = 0;
            for (int i = Math.Max(0, -bestLag); i < n && i + bestLag < refs.Length / rch; i++)
            {
                if (i < edge || i >= n - edge) continue;
                double o = ours[i * ch + c], r = refs[(i + bestLag) * rch + c];
                sum2 += (o - r) * (o - r); ref2 += r * r; cross += o * r; count++;
                max = Math.Max(max, Math.Abs(o - r));
            }
            double g = cross / Math.Max(1, ref2), gsum2 = 0, gmax = 0;
            for (int i = Math.Max(0, -bestLag); i < n && i + bestLag < refs.Length / rch; i++)
            {
                if (i < edge || i >= n - edge) continue;
                double d = ours[i * ch + c] - g * refs[(i + bestLag) * rch + c];
                gsum2 += d * d; gmax = Math.Max(gmax, Math.Abs(d));
            }
            Console.WriteLine($"ch {c}: max abs diff {max}, rms diff {Math.Sqrt(sum2 / count):F2}, ref rms {Math.Sqrt(ref2 / count):F1}, over {count} samples; " +
                $"after gain ours/ref {g:F4}: max abs diff {gmax:F1}, rms diff {Math.Sqrt(gsum2 / count):F2}");
        }
    }
}
