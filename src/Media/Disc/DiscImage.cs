using System.Buffers.Binary;
using System.Text;

namespace Imostra.Media.Disc;

/// <summary>
/// A disc image (.iso) read by position (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.1): ISO 9660 (with Joliet names when the
/// image has them) or, for an image without ISO 9660, UDF. The whole tree is read on Open (directories only, each in
/// one read); a file is its extents, so reading it is reading the image at an offset. Nothing is extracted. The read
/// function gives the bytes at an offset (fewer at the end of the image), so it works for a file on disk, a share or
/// http ranges. A corrupt image gives null or an empty listing, never an exception.
/// </summary>
sealed class DiscImage
{
    /// <summary>A file or folder inside: its path (backslash-separated, no leading backslash, no ";1"), its size and
    /// where its bytes are in the image. An extent at offset -1 is unrecorded (zeros).</summary>
    public sealed record Entry(string Path, bool Folder, long Size, DateTime? Modified,
        IReadOnlyList<(long Offset, long Length)> Extents)
    {
        public string Name => Path[(Path.LastIndexOf('\\') + 1)..];
    }

    public enum Kind { Iso9660, Joliet, Udf }

    const int Sector = 2048;
    const int MaxEntries = 1_000_000;   // [chosen, not measured]: a guard against a corrupt tree, far above a real disc
    const int MaxDepth = 64;            // [chosen, not measured]

    readonly Func<long, int, Task<byte[]>> read;
    public long Length { get; }
    public Kind Format { get; private set; }
    public string? Label { get; private set; }

    readonly Dictionary<string, Entry> byPath = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, List<Entry>> children = new(StringComparer.OrdinalIgnoreCase);

    DiscImage(Func<long, int, Task<byte[]>> read, long length)
    {
        this.read = read;
        Length = length;
        children[""] = [];
    }

    /// <summary>The image read through `read` (offset, count: the bytes there, fewer at the end); null when it is
    /// neither ISO 9660 nor UDF, or unreadable.</summary>
    public static async Task<DiscImage?> Open(Func<long, int, Task<byte[]>> read, long length)
    {
        try
        {
            var image = new DiscImage(read, length);
            if (await image.Iso9660()) return image;
            image = new DiscImage(read, length);
            if (await image.Udf()) return image;
        }
        catch (Exception) { }
        return null;
    }

    /// <summary>The children of a folder inside ("" is the root), folders first then files, each by name; empty for a
    /// path that is no folder.</summary>
    public IReadOnlyList<Entry> List(string folderInside) =>
        children.TryGetValue(Clean(folderInside), out var list) ? list : [];

    /// <summary>The file or folder at a path inside (case does not matter); null when there is none.</summary>
    public Entry? Find(string pathInside) => byPath.GetValueOrDefault(Clean(pathInside));

    /// <summary>Every entry, in no particular order.</summary>
    public IEnumerable<Entry> All => byPath.Values;

    /// <summary>A seekable read-only stream over a file's extents.</summary>
    public Stream OpenRead(Entry e) => new ExtentStream(read, e.Extents, e.Size);

    static string Clean(string path) => path.Replace('/', '\\').Trim('\\');

    void Add(string parent, Entry e)
    {
        if (byPath.Count >= MaxEntries) throw new InvalidDataException("too many entries");
        if (!byPath.TryAdd(e.Path, e)) return;
        children[parent].Add(e);
        if (e.Folder) children[e.Path] = [];
    }

    void Sort()
    {
        foreach (var list in children.Values)
            list.Sort((a, b) => a.Folder != b.Folder ? (a.Folder ? -1 : 1)
                : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
    }

    /// <summary>Reads `count` bytes at `offset`, fewer only at the end of the image.</summary>
    async Task<byte[]> At(long offset, int count)
    {
        if (offset < 0 || count <= 0 || offset >= Length) return [];
        count = (int)Math.Min(count, Length - offset);
        var first = await read(offset, count);
        if (first.Length >= count) return first.Length == count ? first : first[..count];
        var all = new byte[count];
        first.CopyTo(all, 0);
        var have = first.Length;
        while (have < count)
        {
            var more = await read(offset + have, count - have);
            if (more.Length == 0) break;
            more.AsSpan(0, Math.Min(more.Length, count - have)).CopyTo(all.AsSpan(have));
            have += more.Length;
        }
        return have == count ? all : all[..have];
    }

    // ---- ISO 9660 (ECMA-119), Joliet ----

    async Task<bool> Iso9660()
    {
        byte[]? primary = null, joliet = null;
        for (var s = 16; s < 16 + 32; s++)   // [chosen, not measured]: descriptors looked at before giving up
        {
            var d = await At((long)s * Sector, Sector);
            if (d.Length < Sector || Encoding.ASCII.GetString(d, 1, 5) != "CD001") break;
            if (d[0] == 255) break;
            if (d[0] == 1 && primary == null) primary = d;
            if (d[0] == 2 && joliet == null && d[88] == 0x25 && d[89] == 0x2f && d[90] is 0x40 or 0x43 or 0x45) joliet = d;
        }
        if (primary == null) return false;
        var descriptor = joliet ?? primary;
        Format = joliet != null ? Kind.Joliet : Kind.Iso9660;
        var block = BinaryPrimitives.ReadUInt16LittleEndian(descriptor.AsSpan(128));
        if (block is not (512 or 1024 or 2048)) block = Sector;
        Label = IsoName(descriptor.AsSpan(40, 32), joliet != null).Trim();
        var root = descriptor.AsSpan(156, 34);
        var rootLba = BinaryPrimitives.ReadUInt32LittleEndian(root[2..]);
        var rootSize = BinaryPrimitives.ReadUInt32LittleEndian(root[10..]);
        var seen = new HashSet<long>();
        await IsoFolder("", (long)rootLba * block, rootSize, block, joliet != null, seen, 0);
        Sort();
        return true;
    }

    async Task IsoFolder(string path, long offset, long size, int block, bool joliet, HashSet<long> seen, int depth)
    {
        if (depth > MaxDepth || !seen.Add(offset) || size <= 0 || size > 64L * 1024 * 1024) return;
        var data = await At(offset, (int)size);
        var folders = new List<(string Path, long Offset, long Size)>();
        string? multiName = null;
        var multi = new List<(long, long)>();
        long multiSize = 0;
        var at = 0;
        while (at < data.Length)
        {
            var len = data[at];
            if (len == 0) { at = (at / Sector + 1) * Sector; continue; }   // records do not cross a sector
            if (len < 34 || at + len > data.Length) break;
            var r = data.AsSpan(at, len);
            at += len;
            var nameLen = r[32];
            if (33 + nameLen > len) continue;
            var rawName = r.Slice(33, nameLen);
            if (nameLen == 1 && rawName[0] <= 1) continue;   // "." and ".."
            var flags = r[25];
            var lba = BinaryPrimitives.ReadUInt32LittleEndian(r[2..]);
            var extAttr = r[1];
            var length = BinaryPrimitives.ReadUInt32LittleEndian(r[10..]);
            var name = IsoName(rawName, joliet);
            var semi = name.IndexOf(';');
            if (semi >= 0) name = name[..semi];
            if (name.EndsWith('.')) name = name[..^1];
            if (name.Length == 0 || name.IndexOfAny(['\\', '/', '\0']) >= 0) continue;
            var full = path.Length == 0 ? name : path + "\\" + name;
            var start = (long)(lba + extAttr) * block;
            var folder = (flags & 0x02) != 0;
            if (folder)
            {
                Add(path, new Entry(full, true, 0, IsoDate(r.Slice(18, 7)), []));
                folders.Add((full, (long)lba * block, length));
                continue;
            }
            if (multiName != null && !string.Equals(multiName, full, StringComparison.OrdinalIgnoreCase))
            {
                multiName = null; multi.Clear(); multiSize = 0;   // a multi-extent file cut short
            }
            if (length > 0) multi.Add((start, length));
            multiSize += length;
            if ((flags & 0x80) != 0) { multiName = full; continue; }
            Add(path, new Entry(full, false, multiSize, IsoDate(r.Slice(18, 7)), multi.ToArray()));
            multiName = null; multi.Clear(); multiSize = 0;
        }
        foreach (var f in folders) await IsoFolder(f.Path, f.Offset, f.Size, block, joliet, seen, depth + 1);
    }

    static string IsoName(ReadOnlySpan<byte> raw, bool joliet) =>
        joliet ? Encoding.BigEndianUnicode.GetString(raw[..(raw.Length & ~1)]) : Encoding.Latin1.GetString(raw);

    static DateTime? IsoDate(ReadOnlySpan<byte> d)
    {
        if (d[1] is < 1 or > 12 || d[2] is < 1 or > 31 || d[3] > 23 || d[4] > 59 || d[5] > 59) return null;
        var offset = (sbyte)d[6];
        if (offset is < -48 or > 52) offset = 0;
        var utc = new DateTime(1900 + d[0], d[1], Math.Min(d[2], DateTime.DaysInMonth(1900 + d[0], d[1])), d[3], d[4], d[5],
            DateTimeKind.Utc).AddMinutes(-15 * offset);
        return utc.ToLocalTime();
    }

    // ---- UDF (ECMA-167, OSTA UDF) ----

    // A partition reference: its start in the image (a physical partition) or, for a metadata partition (UDF 2.50),
    // the extents of its metadata file, through which its blocks are found.
    sealed class Partition
    {
        public long Start;
        public List<(long Offset, long Length)>? Metadata;
    }

    readonly List<Partition> partitions = [];
    int udfBlock = Sector;

    async Task<bool> Udf()
    {
        var anchor = await At(256L * Sector, Sector);
        if (Tag(anchor, 0) != 2) return false;
        var vdsLength = BinaryPrimitives.ReadUInt32LittleEndian(anchor.AsSpan(16));
        var vdsAt = BinaryPrimitives.ReadUInt32LittleEndian(anchor.AsSpan(20));
        var vds = await At((long)vdsAt * Sector, (int)Math.Min(vdsLength, 64 * Sector));
        var starts = new Dictionary<int, long>();
        byte[]? lvd = null;
        for (var at = 0; at + Sector <= vds.Length; at += Sector)
        {
            var id = Tag(vds, at);
            if (id == 8 || id < 0) break;
            if (id == 5)
                starts[BinaryPrimitives.ReadUInt16LittleEndian(vds.AsSpan(at + 22))] =
                    (long)BinaryPrimitives.ReadUInt32LittleEndian(vds.AsSpan(at + 188)) * Sector;
            if (id == 6 && lvd == null) lvd = vds.AsSpan(at, Sector).ToArray();
        }
        if (lvd == null || starts.Count == 0) return false;
        udfBlock = (int)BinaryPrimitives.ReadUInt32LittleEndian(lvd.AsSpan(212));
        if (udfBlock != Sector) return false;   // DVD and Blu-ray use 2048; other sizes are not read
        Format = Kind.Udf;
        Label = DString(lvd.AsSpan(84, 128));
        var maps = BinaryPrimitives.ReadUInt32LittleEndian(lvd.AsSpan(268));
        var mapAt = 440;
        var metadataMaps = new List<(int Index, int Physical, uint File)>();
        var physical = new Dictionary<int, int>();   // partition number -> its map's index
        for (var i = 0; i < maps && mapAt + 2 <= lvd.Length; i++)
        {
            var type = lvd[mapAt];
            var len = lvd[mapAt + 1];
            if (len < 6 || mapAt + len > lvd.Length) break;
            if (type == 1)
            {
                var number = BinaryPrimitives.ReadUInt16LittleEndian(lvd.AsSpan(mapAt + 4));
                physical.TryAdd(number, i);
                partitions.Add(new Partition { Start = starts.GetValueOrDefault(number, -1) });
            }
            else
            {
                var ident = Encoding.ASCII.GetString(lvd, mapAt + 5, 23).TrimEnd('\0');
                partitions.Add(new Partition { Start = -1 });
                if (ident == "*UDF Metadata Partition" && len >= 44)
                    metadataMaps.Add((i, BinaryPrimitives.ReadUInt16LittleEndian(lvd.AsSpan(mapAt + 38)),
                        BinaryPrimitives.ReadUInt32LittleEndian(lvd.AsSpan(mapAt + 40))));
            }
            mapAt += len;
        }
        foreach (var m in metadataMaps)
        {
            var start = starts.GetValueOrDefault(m.Physical, -1);
            if (start < 0 || !physical.TryGetValue(m.Physical, out var reference)) continue;
            var fe = await At(start + (long)m.File * Sector, Sector);
            var file = await FileEntry(fe, start + (long)m.File * Sector, reference);
            if (file == null) continue;
            partitions[m.Index].Start = start;
            partitions[m.Index].Metadata = file.Value.Extents.ToList();
        }
        var fsd = BlockOf(lvd.AsSpan(248 + 4, 6));
        var fsdData = await At(fsd, Sector);
        if (Tag(fsdData, 0) != 256) return false;
        var rootIcb = BlockOf(fsdData.AsSpan(400 + 4, 6));
        var rootData = await At(rootIcb, Sector);
        var root = await FileEntry(rootData, rootIcb, BinaryPrimitives.ReadUInt16LittleEndian(fsdData.AsSpan(404 + 4)));
        if (root == null || !root.Value.Folder) return false;
        await UdfFolder("", root.Value, [rootIcb], 0);
        Sort();
        return true;
    }

    /// <summary>The image offset of a logical block (lb_addr: block, partition reference); -1 when it has none.</summary>
    long BlockOf(ReadOnlySpan<byte> lbAddr) =>
        Block(BinaryPrimitives.ReadUInt32LittleEndian(lbAddr), BinaryPrimitives.ReadUInt16LittleEndian(lbAddr[4..]));

    long Block(uint block, int partition)
    {
        if (partition >= partitions.Count) return -1;
        var p = partitions[partition];
        if (p.Metadata == null) return p.Start < 0 ? -1 : p.Start + (long)block * udfBlock;
        var at = (long)block * udfBlock;
        foreach (var (offset, length) in p.Metadata)
        {
            if (at < length) return offset < 0 ? -1 : offset + at;
            at -= length;
        }
        return -1;
    }

    /// <summary>A descriptor tag's identifier when its checksum holds; -1 when it does not.</summary>
    static int Tag(byte[] d, int at)
    {
        if (at + 16 > d.Length) return -1;
        byte sum = 0;
        for (var i = 0; i < 16; i++) if (i != 4) sum += d[at + i];
        return sum == d[at + 4] ? BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(at)) : -1;
    }

    readonly record struct UdfFile(bool Folder, long Size, DateTime? Modified, (long Offset, long Length)[] Extents);

    /// <summary>A file entry (tag 261) or extended file entry (tag 266) at image offset `at`: its type, size, time
    /// and extents. `partition` is the reference short allocation descriptors are in.</summary>
    async Task<UdfFile?> FileEntry(byte[] fe, long at, int partition)
    {
        var tag = Tag(fe, 0);
        if (fe.Length < Sector) return null;
        if (tag != 261 && tag != 266) return null;
        var extended = tag == 266;
        var fileType = fe[16 + 11];
        var adType = fe[16 + 18] & 7;
        var size = (long)BinaryPrimitives.ReadUInt64LittleEndian(fe.AsSpan(56));
        var modified = UdfTime(fe.AsSpan(extended ? 92 : 84, 12));
        var eaLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(fe.AsSpan(extended ? 208 : 168));
        var adLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(fe.AsSpan(extended ? 212 : 172));
        var adAt = (extended ? 216 : 176) + eaLength;
        if (adAt + adLength > fe.Length || eaLength < 0 || adLength < 0) return null;
        var folder = fileType == 4;
        var extents = new List<(long, long)>();
        if (adType == 3)
            extents.Add((at + adAt, Math.Min(adLength, size)));
        else
            await Allocations(fe.AsSpan(adAt, adLength).ToArray(), adType, partition, extents, 0);
        // The extents hold the size, rounded up to blocks: cut the last ones to it.
        var cut = new List<(long, long)>();
        var left = size;
        foreach (var (o, l) in extents)
        {
            if (left <= 0) break;
            var take = Math.Min(l, left);
            cut.Add((o, take));
            left -= take;
        }
        return new UdfFile(folder, size, modified, cut.ToArray());
    }

    async Task Allocations(byte[] ads, int adType, int partition, List<(long, long)> extents, int depth)
    {
        var step = adType == 0 ? 8 : adType == 1 ? 16 : adType == 2 ? 20 : 0;
        if (step == 0 || depth > 16) return;
        for (var i = 0; i + step <= ads.Length; i += step)
        {
            var raw = BinaryPrimitives.ReadUInt32LittleEndian(ads.AsSpan(i));
            var length = raw & 0x3fffffff;
            var type = raw >> 30;
            if (length == 0) break;
            var block = BinaryPrimitives.ReadUInt32LittleEndian(ads.AsSpan(i + 4));
            var part = adType == 0 ? partition : BinaryPrimitives.ReadUInt16LittleEndian(ads.AsSpan(i + 8));
            if (adType == 2) part = BinaryPrimitives.ReadUInt16LittleEndian(ads.AsSpan(i + 16));
            if (adType == 2) block = BinaryPrimitives.ReadUInt32LittleEndian(ads.AsSpan(i + 12));
            var offset = Block(block, part);
            if (type == 3)
            {
                // The rest of the descriptors are in an allocation extent descriptor (tag 258).
                var next = await At(offset, (int)Math.Min(length, 64 * Sector));
                if (Tag(next, 0) != 258) return;
                var l = (int)BinaryPrimitives.ReadUInt32LittleEndian(next.AsSpan(20));
                await Allocations(next.AsSpan(24, Math.Min(l, next.Length - 24)).ToArray(), adType, partition, extents, depth + 1);
                return;
            }
            extents.Add((type == 0 ? offset : -1, length));
        }
    }

    async Task UdfFolder(string path, UdfFile folder, HashSet<long> seen, int depth)
    {
        if (depth > MaxDepth || folder.Size > 64L * 1024 * 1024) return;
        using var stream = new ExtentStream(read, folder.Extents, folder.Size);
        var data = new byte[folder.Size];
        var have = 0;
        while (have < data.Length)
        {
            var n = await stream.ReadAsync(data.AsMemory(have));
            if (n == 0) break;
            have += n;
        }
        var subfolders = new List<(string, UdfFile)>();
        var at = 0;
        while (at + 38 <= have)
        {
            if (Tag(data, at) != 257) break;
            var chars = data[at + 18];
            var nameLen = data[at + 19];
            var iuLen = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 36));
            var total = (38 + iuLen + nameLen + 3) & ~3;
            if (at + 38 + iuLen + nameLen > have) break;
            var icb = BlockOf(data.AsSpan(at + 20 + 4, 6));
            var icbPartition = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 20 + 8));
            var name = DString(data.AsSpan(at + 38 + iuLen, nameLen), sized: false);
            at += total;
            if ((chars & 0x0c) != 0 || name.Length == 0 || icb < 0) continue;   // deleted, parent
            if (name.IndexOfAny(['\\', '/', '\0']) >= 0) continue;
            var fe = await FileEntry(await At(icb, Sector), icb, icbPartition);
            if (fe == null) continue;
            var full = path.Length == 0 ? name : path + "\\" + name;
            if (fe.Value.Folder)
            {
                Add(path, new Entry(full, true, 0, fe.Value.Modified, []));
                if (seen.Add(icb)) subfolders.Add((full, fe.Value));
            }
            else Add(path, new Entry(full, false, fe.Value.Size, fe.Value.Modified, fe.Value.Extents));
        }
        foreach (var (p, f) in subfolders) await UdfFolder(p, f, seen, depth + 1);
    }

    /// <summary>OSTA compressed unicode: a compression id (8 or 254: one byte a character; 16 or 255: two, big-endian),
    /// then the characters. A field of fixed size (`sized`) has its used length in its last byte.</summary>
    static string DString(ReadOnlySpan<byte> d, bool sized = true)
    {
        if (d.Length == 0) return "";
        if (sized)
        {
            var used = d[^1];
            d = used <= d.Length - 1 ? d[..used] : d[..^1];
            if (d.Length == 0) return "";
        }
        var id = d[0];
        var body = d[1..];
        var s = id switch
        {
            8 or 254 => Encoding.Latin1.GetString(body),
            16 or 255 => Encoding.BigEndianUnicode.GetString(body[..(body.Length & ~1)]),
            _ => "",
        };
        return s.TrimEnd('\0');
    }

    static DateTime? UdfTime(ReadOnlySpan<byte> t)
    {
        var typeZone = BinaryPrimitives.ReadUInt16LittleEndian(t);
        var year = BinaryPrimitives.ReadInt16LittleEndian(t[2..]);
        int month = t[4], day = t[5], hour = t[6], minute = t[7], second = t[8];
        if (year is < 1 or > 9999 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)
            || hour > 23 || minute > 59 || second > 59) return null;
        var time = new DateTime(year, month, day, hour, minute, second);
        var zone = typeZone & 0xfff;
        if ((typeZone >> 12) != 1 || zone == 0x801) return DateTime.SpecifyKind(time, DateTimeKind.Local);
        var minutes = zone >= 0x800 ? zone - 0x1000 : zone;
        return DateTime.SpecifyKind(time.AddMinutes(-minutes), DateTimeKind.Utc).ToLocalTime();
    }

    /// <summary>A file's bytes over its extents, read through the image's read function a buffer at a time.</summary>
    sealed class ExtentStream : Stream
    {
        const int BufferSize = 64 * 1024;   // [chosen, not measured]

        readonly Func<long, int, Task<byte[]>> read;
        readonly (long Offset, long Length)[] extents;
        readonly long length;
        long position;
        byte[] buffer = [];
        long bufferAt = -1;   // the file position of buffer[0]

        public ExtentStream(Func<long, int, Task<byte[]>> read, IReadOnlyList<(long Offset, long Length)> extents, long length)
        {
            this.read = read;
            this.extents = extents.ToArray();
            this.length = Math.Min(length, this.extents.Sum(e => e.Length));
        }

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => position; set => position = Math.Clamp(value, 0, length); }

        public override long Seek(long offset, SeekOrigin origin) => Position = origin switch
        {
            SeekOrigin.Begin => offset,
            SeekOrigin.Current => position + offset,
            _ => length + offset,
        };

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        public override int Read(Span<byte> span)
        {
            var temp = new byte[span.Length];
            var n = Read(temp, 0, temp.Length);
            temp.AsSpan(0, n).CopyTo(span);
            return n;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
            ReadAsync(buffer.AsMemory(offset, count), token).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> into, CancellationToken token = default)
        {
            var done = 0;
            while (done < into.Length && position < length)
            {
                if (bufferAt < 0 || position < bufferAt || position >= bufferAt + buffer.Length)
                {
                    await Fill();
                    if (buffer.Length == 0) break;
                }
                var from = (int)(position - bufferAt);
                var n = Math.Min(into.Length - done, buffer.Length - from);
                buffer.AsMemory(from, n).CopyTo(into[done..]);
                done += n;
                position += n;
            }
            return done;
        }

        /// <summary>Fills the buffer from the position on, within the extent the position is in.</summary>
        async Task Fill()
        {
            long at = 0;
            foreach (var (offset, len) in extents)
            {
                if (position < at + len)
                {
                    var into = position - at;
                    var count = (int)Math.Min(BufferSize, Math.Min(len - into, length - position));
                    byte[] data;
                    if (offset < 0) data = new byte[count];
                    else
                    {
                        data = await read(offset + into, count);
                        if (data.Length > count) data = data[..count];
                    }
                    buffer = data;
                    bufferAt = position;
                    return;
                }
                at += len;
            }
            buffer = [];
            bufferAt = -1;
        }

        public override void Flush() { }
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
