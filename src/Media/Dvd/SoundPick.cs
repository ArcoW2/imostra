namespace Imostra.Media.Dvd;

/// <summary>
/// A DVD's video with one of its sounds alone (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7): Media Foundation's MPEG source
/// shows one sound of a program stream, and not the first (seen: a disc with AC-3 0x80 and 0x81 played 0x81), so the
/// sound a title plays with (Vm, SPRM1) is renumbered as the first of its kind (AC-3 0x80, DTS 0x88, LPCM 0xA0, MPEG
/// 0xC0) and the other sounds made padding. Each 2048-byte pack is changed in place, the same length, so winding still
/// works.
/// </summary>
sealed class SoundPick(Stream inner, int sound) : Stream
{
    const int Pack = 2048;
    readonly byte[] sector = new byte[Pack];
    long held = -1;   // the pack in `sector`
    long position;

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => inner.Length;
    public override long Position { get => position; set => position = value; }

    public override long Seek(long offset, SeekOrigin origin) => position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => position + offset,
        _ => Length + offset,
    };

    public override int Read(byte[] buffer, int offset, int count)
    {
        var done = 0;
        while (count > 0 && position < Length)
        {
            var n = position / Pack;
            if (n != held)
            {
                inner.Position = n * Pack;
                var got = inner.ReadAtLeast(sector, Pack, throwOnEndOfStream: false);
                if (got == 0) break;
                Array.Clear(sector, got, Pack - got);
                if (got == Pack) Pick(sector, sound);
                held = n;
            }
            var at = (int)(position - n * Pack);
            var take = (int)Math.Min(Math.Min(count, Pack - at), Length - position);
            Array.Copy(sector, at, buffer, offset, take);
            (position, offset, count, done) = (position + take, offset + take, count - take, done + take);
        }
        return done;
    }

    /// <summary>One pack's sound packets: those of sound `sound` renumbered the first of their kind, the others padding.</summary>
    internal static void Pick(byte[] p, int sound)
    {
        if (p[0] != 0 || p[1] != 0 || p[2] != 1 || p[3] != 0xBA) return;
        var at = 14 + (p[13] & 7);   // an MPEG-2 pack header and its stuffing
        while (at + 6 <= p.Length && p[at] == 0 && p[at + 1] == 0 && p[at + 2] == 1)
        {
            var id = p[at + 3];
            var next = at + 6 + (p[at + 4] << 8 | p[at + 5]);
            if (id == 0xBD && at + 9 < p.Length)   // private stream 1: its first payload byte names the sound
            {
                var sub = at + 9 + p[at + 8];
                if (sub < p.Length && p[sub] is >= 0x80 and <= 0xAF)
                {
                    if ((p[sub] & 7) == sound) p[sub] &= 0xF8;
                    else p[at + 3] = 0xBE;
                }
            }
            else if (id is >= 0xC0 and <= 0xDF)   // MPEG audio
            {
                if ((id & 0x1F) == sound) p[at + 3] = 0xC0;
                else p[at + 3] = 0xBE;
            }
            at = next;
        }
    }

    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
