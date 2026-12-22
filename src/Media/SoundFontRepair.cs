using System.Buffers.Binary;
using System.Text;

namespace Imostra.Media;

/// <summary>
/// A SoundFont (SF2) whose index MeltySynth refuses, read with it repaired (docs/plans/executed/29-PLAN-midi.md 6.4): an
/// instrument or preset without a zone (Timbres of Heaven 4.00's instrument 'Heart Beat') gets one empty zone, which
/// MeltySynth takes as a global zone with nothing under it: the instrument stays silent, the rest plays. Only the
/// index (the `pdta` list, small) is rebuilt in memory; the samples are read from the file in place. The file is not
/// changed.
/// </summary>
static class SoundFontRepair
{
    /// <summary>The SoundFont at `path` as a stream with its index repaired.</summary>
    public static Stream Open(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 64 * 1024);
        try
        {
            Span<byte> head = stackalloc byte[12];
            file.ReadExactly(head);
            if (Encoding.ASCII.GetString(head[..4]) != "RIFF" || Encoding.ASCII.GetString(head[8..12]) != "sfbk")
                throw new InvalidDataException("no SoundFont (sfbk)");
            // The top level: LIST chunks; the one of type pdta is the index.
            long at = 12, pdta = -1, pdtaSize = 0;
            Span<byte> chunk = stackalloc byte[12];
            while (at + 12 <= file.Length)
            {
                file.Position = at;
                file.ReadExactly(chunk);
                var size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..8]);
                if (Encoding.ASCII.GetString(chunk[..4]) == "LIST" && Encoding.ASCII.GetString(chunk[8..12]) == "pdta") { pdta = at; pdtaSize = size; break; }
                at += 8 + size + (size & 1);
            }
            if (pdta < 0) throw new InvalidDataException("no index (pdta)");
            var index = new byte[pdtaSize - 4];
            file.Position = pdta + 12;
            file.ReadExactly(index);
            var repaired = Repaired(index);
            var list = new byte[12 + repaired.Length];
            Encoding.ASCII.GetBytes("LIST").CopyTo(list, 0);
            BinaryPrimitives.WriteUInt32LittleEndian(list.AsSpan(4), (uint)(repaired.Length + 4));
            Encoding.ASCII.GetBytes("pdta").CopyTo(list, 8);
            repaired.CopyTo(list, 12);
            var after = pdta + 8 + pdtaSize + (pdtaSize & 1);
            var rest = Math.Max(0, file.Length - after);
            var header = head.ToArray();
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)) + repaired.Length - index.Length));
            return new Dvd.Disc.Joined(
            [
                (new MemoryStream(header, false), 0L, 12L),
                (file, 12L, pdta - 12),
                (new MemoryStream(list, false), 0L, list.Length),
                (file, after, rest),
            ]);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>The index's sub-chunks (phdr, pbag, pmod, pgen, inst, ibag, imod, igen, shdr) with an empty zone given to
    /// each preset and instrument that has none.</summary>
    internal static byte[] Repaired(byte[] index)
    {
        var parts = new List<(string Id, byte[] Data)>();
        for (var at = 0; at + 8 <= index.Length;)
        {
            var id = Encoding.ASCII.GetString(index, at, 4);
            var size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(index.AsSpan(at + 4)), (uint)(index.Length - at - 8));
            parts.Add((id, index.AsSpan(at + 8, size).ToArray()));
            at += 8 + size + (size & 1);
        }
        byte[] Part(string id) => parts.FirstOrDefault(p => p.Id == id).Data ?? throw new InvalidDataException($"no {id} in the index");
        void Set(string id, byte[] data) => parts[parts.FindIndex(p => p.Id == id)] = (id, data);
        // Presets: 38 bytes each, their first zone's number at 24; instruments: 22 bytes, at 20; a zone (bag): 4 bytes.
        var (phdr, pbag) = Fill(Part("phdr"), 38, 24, Part("pbag"));
        Set("phdr", phdr);
        Set("pbag", pbag);
        var (inst, ibag) = Fill(Part("inst"), 22, 20, Part("ibag"));
        Set("inst", inst);
        Set("ibag", ibag);
        using var o = new MemoryStream();
        foreach (var (id, data) in parts)
        {
            o.Write(Encoding.ASCII.GetBytes(id));
            Span<byte> size = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)data.Length);
            o.Write(size);
            o.Write(data);
            if ((data.Length & 1) != 0) o.WriteByte(0);
        }
        return o.ToArray();
    }

    // Headers (the last one the list's end) whose zones are the bags from theirs up to the next one's: a header with
    // none gets one bag, a copy of the bag where its zones would start (so it has no generators and no modulators).
    static (byte[] Headers, byte[] Bags) Fill(byte[] headers, int size, int field, byte[] bags)
    {
        var count = headers.Length / size;
        var bagCount = bags.Length / 4;
        if (count < 2) return (headers, bags);
        int First(int i) => BinaryPrimitives.ReadUInt16LittleEndian(headers.AsSpan(i * size + field));
        var added = new int[bagCount + 1];   // per bag, the empty ones put before it
        var any = false;
        for (var i = 0; i < count - 1; i++)
            if (First(i + 1) == First(i) && First(i) < bagCount) { added[First(i)]++; any = true; }
        if (!any) return (headers, bags);
        var newHeaders = (byte[])headers.Clone();
        var shift = 0;
        for (var i = 0; i < count; i++)
        {
            var first = First(i);
            BinaryPrimitives.WriteUInt16LittleEndian(newHeaders.AsSpan(i * size + field), checked((ushort)(first + shift)));
            if (i < count - 1 && First(i + 1) == first && first < bagCount) shift++;
        }
        using var o = new MemoryStream(bags.Length + shift * 4);
        for (var k = 0; k < bagCount; k++)
        {
            for (var n = 0; n < added[k]; n++) o.Write(bags, k * 4, 4);
            o.Write(bags, k * 4, 4);
        }
        return (newHeaders, o.ToArray());
    }
}
