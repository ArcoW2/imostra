// speed <in.ac3>: decode time of Imostra's Ac3Decoder, per second of audio (Release build, one thread, after a warm-up
// pass; the best of 5 passes over the whole file).
using System.Diagnostics;
using Imostra.Media.Mts;

static partial class Program
{
    static void Speed(string ac3Path)
    {
        var b = File.ReadAllBytes(ac3Path);
        var frames = new List<(int at, int len)>();
        for (int at = 0; at + 5 <= b.Length;)
        {
            int len = Ac3Decoder.FrameLength(b.AsSpan(at));
            if (len == 0) break;
            frames.Add((at, len)); at += len;
        }
        var pcm = new short[1536 * 6];
        double best = double.MaxValue;
        int rate = 0, ch = 0;
        for (int pass = 0; pass < 6; pass++)
        {
            var dec = new Ac3Decoder();
            var sw = Stopwatch.StartNew();
            foreach (var (at, len) in frames) dec.Decode(b.AsSpan(at, len), pcm);
            sw.Stop();
            rate = dec.SampleRate; ch = dec.Channels;
            if (pass > 0) best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
        }
        double seconds = frames.Count * 1536.0 / rate;
        Console.WriteLine($"{frames.Count} frames, {seconds:F1} s of {ch}-channel {rate} Hz audio: best {best:F1} ms, {best / seconds:F3} ms per second of audio");
    }
}
