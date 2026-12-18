namespace Imostra.Media.Mts;

/// <summary>
/// AVCHD's LPCM sound (HDMV LPCM, stream type 0x80; docs/plans/executed/22-PLAN-media-server.md 3.6): each unit a 4-byte header
/// (the payload size; the channels and the rate; the bits per sample) and big-endian samples, the channels stored as
/// an even number. Taken as it is, into FLAC's channel order.
/// </summary>
static class Lpcm
{
    public sealed record Format(int Rate, int Channels, int Bits, int Stored, int[] Order);

    /// <summary>The format a unit's header gives; null when it is not one this reads.</summary>
    public static Format? Of(ReadOnlySpan<byte> unit)
    {
        if (unit.Length < 4) return null;
        var rate = (unit[2] & 0x0f) switch { 1 => 48000, 4 => 96000, 5 => 192000, _ => 0 };
        var bits = (unit[3] >> 6) switch { 1 => 16, 2 => 20, 3 => 24, _ => 0 };
        // The stored channels in their order (as the HDMV assignments name them), and for each of FLAC's channels the
        // stored channel it takes. Multichannel orders: [not yet checked] against a file.
        (int Channels, int[] Order)? layout = (unit[2] >> 4) switch
        {
            1 => (1, [0]),                        // mono
            3 => (2, [0, 1]),                     // L R
            4 => (3, [0, 1, 2]),                  // L R C
            7 => (4, [0, 1, 2, 3]),               // L R Ls Rs
            8 => (5, [0, 1, 2, 3, 4]),            // L R C Ls Rs
            9 => (6, [0, 1, 2, 5, 3, 4]),         // L R C Ls Rs LFE -> L R C LFE Ls Rs
            _ => null,
        };
        if (rate == 0 || bits == 0 || layout is not { } l) return null;
        return new Format(rate, l.Channels, bits, (l.Channels + 1) & ~1, l.Order);
    }

    /// <summary>The samples of a unit, interleaved in FLAC's order; their count per channel.</summary>
    public static int Read(ReadOnlySpan<byte> unit, Format f, List<int> into)
    {
        var size = f.Bits == 16 ? 2 : 3;
        var data = unit[4..];
        var count = data.Length / (size * f.Stored);
        for (var i = 0; i < count; i++)
        {
            var frame = data.Slice(i * size * f.Stored, size * f.Stored);
            for (var c = 0; c < f.Channels; c++)
            {
                var s = frame.Slice(f.Order[c] * size, size);
                into.Add(size == 2 ? (short)((s[0] << 8) | s[1])
                    : f.Bits == 24 ? ((s[0] << 24) | (s[1] << 16) | (s[2] << 8)) >> 8
                    : ((s[0] << 24) | (s[1] << 16) | (s[2] << 8)) >> 12);
            }
        }
        return count;
    }
}
