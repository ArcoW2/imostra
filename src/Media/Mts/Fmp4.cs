using System.Buffers.Binary;
using System.Text;

namespace Imostra.Media.Mts;

/// <summary>A sample of a piece: its decode time, length and composition offset in its track's time scale.</summary>
readonly record struct Sample(long Time, int Duration, byte[] Data, bool Key, int Offset = 0);

/// <summary>
/// Fragmented MP4 for the page's Media Source (docs/plans/executed/22-PLAN-media-server.md 3.6): a header (`ftyp`, `moov` with
/// H.264 as `avc1` and the sound as FLAC, `fLaC`) and pieces (`moof` + `mdat` per track). Track 1 the picture at
/// 90 kHz, track 2 the sound at its own rate.
/// </summary>
static class Fmp4
{
    /// <summary>`pixelWidth`:`pixelHeight` the shape of a pixel (`pasp`); the track is shown that much wider.</summary>
    public static byte[] Header(byte[] sps, byte[] pps, int width, int height, int pixelWidth, int pixelHeight, Flac? sound,
        int minBlock, int maxBlock)
    {
        var avcc = Box("avcC", [1, sps[1], sps[2], sps[3], 0xFF, 0xE1], U16(sps.Length), sps, [1], U16(pps.Length), pps);
        var pasp = Box("pasp", U32((uint)pixelWidth), U32((uint)pixelHeight));
        var avc1 = Box("avc1", new byte[6], U16(1), new byte[16], U16(width), U16(height), U32(0x480000), U32(0x480000),
            new byte[4], U16(1), new byte[32], U16(0x18), U16(0xFFFF), avcc, pasp);
        var tracks = new List<byte[]>
        {
            Trak(1, MpegTs.Ticks, "vide", Full("vmhd", 0, 1, new byte[8]), avc1, width * pixelWidth / pixelHeight, height, 0),
        };
        var trex = new List<byte[]> { Trex(1) };
        if (sound is not null)
        {
            var flac = Box("fLaC", new byte[6], U16(1), new byte[8], U16(sound.Channels), U16(sound.Bits), new byte[4],
                U32((uint)sound.Rate << 16), Full("dfLa", 0, 0, sound.StreamInfo(minBlock, maxBlock)));
            tracks.Add(Trak(2, sound.Rate, "soun", Full("smhd", 0, 0, new byte[4]), flac, 0, 0, 0x100));
            trex.Add(Trex(2));
        }
        var mvhd = Full("mvhd", 0, 0, new byte[8], U32(1000), U32(0), U32(0x10000), U16(0x100), new byte[10], Matrix(),
            new byte[24], U32(3));
        return Concat(Box("ftyp", Ascii("isom"), U32(0x200), Ascii("isomiso6avc1mp41")),
            Box("moov", [mvhd, .. tracks, Box("mvex", [.. trex])]));
    }

    /// <summary>A piece of one track: its samples, the first decode time as `tfdt`.</summary>
    public static byte[] Piece(int track, uint sequence, IReadOnlyList<Sample> samples)
    {
        byte[] Moof(int offset)
        {
            var entries = new byte[samples.Count * 16];
            for (var i = 0; i < samples.Count; i++)
            {
                var s = samples[i];
                var e = entries.AsSpan(i * 16);
                BinaryPrimitives.WriteUInt32BigEndian(e, (uint)s.Duration);
                BinaryPrimitives.WriteUInt32BigEndian(e[4..], (uint)s.Data.Length);
                BinaryPrimitives.WriteUInt32BigEndian(e[8..], s.Key ? 0x02000000u : 0x01010000u);
                BinaryPrimitives.WriteInt32BigEndian(e[12..], s.Offset);
            }
            // trun version 1 (signed offsets): data offset, duration, size, flags and composition offset per sample.
            var trun = Full("trun", 1, 0xF01, U32((uint)samples.Count), U32((uint)offset), entries);
            var traf = Box("traf", Full("tfhd", 0, 0x020000, U32((uint)track)), Full("tfdt", 1, 0, U64((ulong)samples[0].Time)), trun);
            return Box("moof", Full("mfhd", 0, 0, U32(sequence)), traf);
        }
        var moof = Moof(0);
        moof = Moof(moof.Length + 8);
        var size = samples.Sum(s => s.Data.Length);
        var output = new byte[moof.Length + 8 + size];
        moof.CopyTo(output, 0);
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(moof.Length), (uint)(8 + size));
        Encoding.ASCII.GetBytes("mdat").CopyTo(output, moof.Length + 4);
        var at = moof.Length + 8;
        foreach (var s in samples) { s.Data.CopyTo(output, at); at += s.Data.Length; }
        return output;
    }

    static byte[] Trak(int id, int scale, string handler, byte[] mediaHeader, byte[] entry, int width, int height, int volume)
    {
        var tkhd = Full("tkhd", 0, 3, new byte[8], U32((uint)id), new byte[20], U16(volume), new byte[2], Matrix(),
            U32((uint)width << 16), U32((uint)height << 16));
        var mdhd = Full("mdhd", 0, 0, new byte[8], U32((uint)scale), U32(0), U16(0x55c4), U16(0));
        var hdlr = Full("hdlr", 0, 0, new byte[4], Ascii(handler), new byte[12], [0]);
        var dinf = Box("dinf", Full("dref", 0, 0, U32(1), Full("url ", 0, 1)));
        var stbl = Box("stbl", Full("stsd", 0, 0, U32(1), entry), Full("stts", 0, 0, new byte[4]),
            Full("stsc", 0, 0, new byte[4]), Full("stsz", 0, 0, new byte[8]), Full("stco", 0, 0, new byte[4]));
        return Box("trak", tkhd, Box("mdia", mdhd, hdlr, Box("minf", mediaHeader, dinf, stbl)));
    }

    static byte[] Trex(int id) => Full("trex", 0, 0, U32((uint)id), U32(1), U32(0), U32(0), U32(0));

    static byte[] Matrix() => Concat(U32(0x10000), U32(0), U32(0), U32(0), U32(0x10000), U32(0), U32(0), U32(0), U32(0x40000000));

    static byte[] Box(string type, params byte[][] parts)
    {
        var body = Concat(parts);
        return Concat(U32((uint)(8 + body.Length)), Ascii(type), body);
    }

    static byte[] Full(string type, int version, int flags, params byte[][] parts) =>
        Box(type, [U32((uint)((version << 24) | flags)), .. parts]);

    static byte[] Concat(params byte[][] parts)
    {
        var o = new byte[parts.Sum(p => p.Length)];
        var at = 0;
        foreach (var p in parts) { p.CopyTo(o, at); at += p.Length; }
        return o;
    }

    static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);
    static byte[] U16(int v) => [(byte)(v >> 8), (byte)v];
    static byte[] U32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; }
    static byte[] U64(ulong v) { var b = new byte[8]; BinaryPrimitives.WriteUInt64BigEndian(b, v); return b; }
}
