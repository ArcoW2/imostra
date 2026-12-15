using Imostra.Media.Mts;

namespace Imostra.Tests;

// AC-3 decoding (src/Media/Mts/Ac3Decoder.cs) against Windows' own Dolby Digital decoder. The data in ac3\ is made by
// tools/ac3-reference (its README says how): *.ac3 are syncframes, *.pcm Windows' decoding of the same frames (16-bit,
// interleaved, Windows' channel order, which is the WAVE order Ac3Decoder puts out).
//   camera-stereo: 4 frames of a camera's AVCHD file (2/0, rematrixing, dither, compr E2)
//   own-5.1: 2 frames of 3/2 + LFE from the tool's small encoder (coupling, block switching, delta bit allocation, D25/D45)
//   own-coupling-2.0: 3 frames of 2/0 from the same (coupling with phase flags, rematrixing, block switching)
// Windows' decoder puts its output 32 samples later than Ac3Decoder (measured, the same for every stream); and it applies
// the compr word, which Ac3Decoder does not: for compr E2 its output is 1/1.0213 of Ac3Decoder's (measured).
public class Ac3DecoderTests
{
    const int WindowsLag = 32;

    static byte[] Data(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ac3", name));

    static short[] Reference(string name)
    {
        var b = Data(name);
        var s = new short[b.Length / 2];
        Buffer.BlockCopy(b, 0, s, 0, b.Length);
        return s;
    }

    static (short[] pcm, Ac3Decoder decoder) DecodeAll(byte[] stream)
    {
        var decoder = new Ac3Decoder();
        var all = new List<short>();
        var pcm = new short[Ac3Decoder.SamplesPerFrame * 6];
        for (int at = 0; at < stream.Length;)
        {
            int len = Ac3Decoder.FrameLength(stream.AsSpan(at));
            Assert.True(len > 0);
            Assert.Equal(Ac3Decoder.SamplesPerFrame, decoder.Decode(stream.AsSpan(at, len), pcm));
            all.AddRange(pcm.AsSpan(0, Ac3Decoder.SamplesPerFrame * decoder.Channels));
            at += len;
        }
        return (all.ToArray(), decoder);
    }

    // Per channel: the least squares gain ours/reference, then the largest and the rms difference after that gain.
    static (double gain, double max, double rms)[] Compare(short[] ours, short[] reference, int channels)
    {
        int n = Math.Min(ours.Length, reference.Length) / channels - WindowsLag;
        var result = new (double, double, double)[channels];
        for (int c = 0; c < channels; c++)
        {
            double cross = 0, ref2 = 0;
            for (int i = 0; i < n; i++)
            {
                double o = ours[i * channels + c], r = reference[(i + WindowsLag) * channels + c];
                cross += o * r; ref2 += r * r;
            }
            double gain = cross / ref2, max = 0, sum2 = 0;
            for (int i = 0; i < n; i++)
            {
                double d = ours[i * channels + c] - gain * reference[(i + WindowsLag) * channels + c];
                max = Math.Max(max, Math.Abs(d)); sum2 += d * d;
            }
            result[c] = (gain, max, Math.Sqrt(sum2 / n));
        }
        return result;
    }

    [Fact]
    public void AFramesLengthComesFromItsHeader()
    {
        static int Length(byte fscodFrmsizecod) => Ac3Decoder.FrameLength([0x0B, 0x77, 0, 0, fscodFrmsizecod]);
        Assert.Equal(768, Length(0x14));                // 48 kHz, 192 kbps (the camera's)
        Assert.Equal(1792, Length(0x1E));               // 48 kHz, 448 kbps
        Assert.Equal(128, Length(0x00));                // 48 kHz, 32 kbps
        Assert.Equal(138, Length(0x40));                // 44.1 kHz, 32 kbps: 69 words
        Assert.Equal(140, Length(0x41));                // 44.1 kHz, 32 kbps, odd code: 70 words
        Assert.Equal(2788, Length(0x65));               // 44.1 kHz, 640 kbps, odd code: 1394 words
        Assert.Equal(3840, Length(0xA5));               // 32 kHz, 640 kbps
        Assert.Equal(0, Length(0xC0));                  // fscod 3 is reserved
        Assert.Equal(0, Length(0x26));                  // frmsizecod 38 is no rate
        Assert.Equal(0, Ac3Decoder.FrameLength([0x0B, 0x78, 0, 0, 0x14]));
        Assert.Equal(0, Ac3Decoder.FrameLength([0x0B, 0x77, 0, 0]));
        Assert.Equal(768, Ac3Decoder.FrameLength(Data("camera-stereo.ac3")));
    }

    [Fact]
    public void ACamerasStereoMatchesWindows()
    {
        var (ours, decoder) = DecodeAll(Data("camera-stereo.ac3"));
        Assert.Equal(2, decoder.Channels);
        Assert.Equal(48000, decoder.SampleRate);
        foreach (var (gain, max, rms) in Compare(ours, Reference("camera-stereo.pcm"), 2))
        {
            // Measured: gain 1.0213 (compr), max 43.6, rms 10.7; the rest is dither, random in both decoders.
            Assert.InRange(gain, 1.019, 1.024);
            Assert.True(max < 80, $"max {max}");
            Assert.True(rms < 16, $"rms {rms}");
        }
    }

    [Fact]
    public void FiveOneMatchesWindows()
    {
        var (ours, decoder) = DecodeAll(Data("own-5.1.ac3"));
        Assert.Equal(6, decoder.Channels);
        foreach (var (gain, max, _) in Compare(ours, Reference("own-5.1.pcm"), 6))
        {
            // Measured: no gain, at most 1 apart (rounding).
            Assert.InRange(gain, 0.9995, 1.0005);
            Assert.True(max <= 2, $"max {max}");
        }
    }

    [Fact]
    public void CouplingWithPhaseFlagsMatchesWindows()
    {
        var (ours, decoder) = DecodeAll(Data("own-coupling-2.0.ac3"));
        Assert.Equal(2, decoder.Channels);
        foreach (var (gain, max, _) in Compare(ours, Reference("own-coupling-2.0.pcm"), 2))
        {
            Assert.InRange(gain, 0.9995, 1.0005);
            Assert.True(max <= 2, $"max {max}");
        }
    }

    [Fact]
    public void ABadFrameGivesSilenceAndTheNextOneDecodes()
    {
        var stream = Data("camera-stereo.ac3");
        var (clean, _) = DecodeAll(stream);
        stream[768 + 300] ^= 0x10;                      // frame 1: its CRC no longer holds
        var decoder = new Ac3Decoder();
        var pcm = new short[Ac3Decoder.SamplesPerFrame * 6];
        const int frame = Ac3Decoder.SamplesPerFrame * 2;
        Assert.Equal(Ac3Decoder.SamplesPerFrame, decoder.Decode(stream.AsSpan(0, 768), pcm));
        pcm.AsSpan().Fill(1);
        Assert.Equal(0, decoder.Decode(stream.AsSpan(768, 768), pcm));
        Assert.True(pcm.AsSpan(0, frame).IndexOfAnyExcept((short)0) < 0);
        Assert.Equal(2, decoder.Channels);
        Assert.Equal(Ac3Decoder.SamplesPerFrame, decoder.Decode(stream.AsSpan(1536, 768), pcm));
        Assert.Equal(Ac3Decoder.SamplesPerFrame, decoder.Decode(stream.AsSpan(2304, 768), pcm));
        // The frame after next is as without the bad frame, but for dither (random).
        double sum2 = 0;
        for (int i = 0; i < frame; i++) { double d = pcm[i] - clean[3 * frame + i]; sum2 += d * d; }
        Assert.True(Math.Sqrt(sum2 / frame) < 16, $"rms {Math.Sqrt(sum2 / frame)}");
        // A frame cut short is bad too.
        Assert.Equal(0, decoder.Decode(stream.AsSpan(0, 700), pcm));
    }
}
