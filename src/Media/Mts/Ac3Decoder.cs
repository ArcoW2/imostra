namespace Imostra.Media.Mts;

// TEMPORARY STUB, not to be committed: the real decoder comes from its own branch.
public sealed class Ac3Decoder
{
    static readonly int[] Words48 = [64, 64, 80, 80, 96, 96, 112, 112, 128, 128, 160, 160, 192, 192, 224, 224, 256, 256,
        320, 320, 384, 384, 448, 448, 512, 512, 640, 640, 768, 768, 896, 896, 1024, 1024, 1152, 1152, 1280, 1280];

    public static int FrameLength(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 5 || frame[0] != 0x0B || frame[1] != 0x77) return 0;
        var code = frame[4] & 0x3f;
        return frame[4] >> 6 == 0 && code < 38 ? Words48[code] * 2 : 0;
    }

    public int Decode(ReadOnlySpan<byte> frame, Span<short> pcm)
    {
        SampleRate = 48000;
        Channels = 2;
        pcm[..(1536 * 2)].Clear();
        return 1536;
    }

    public int SampleRate { get; private set; } = 48000;
    public int Channels { get; private set; } = 2;
}
