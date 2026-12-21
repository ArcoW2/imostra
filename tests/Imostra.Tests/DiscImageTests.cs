using System.Buffers.Binary;
using System.Text;
using Imostra.Media.Disc;

namespace Imostra.Tests;

// The disc image reader (src/Media/Disc/DiscImage.cs, docs/plans/executed/27-PLAN-iso-and-dvd.md 3.1) on small images made
// here: ISO 9660 with and without Joliet names (a folder, a file, a file in two extents, a directory over two sectors),
// and a UDF-only image (file entry and extended file entry, short, long and embedded allocation, 8 and 16 bit names).
public class DiscImageTests
{
    const int S = 2048;

    static byte[] Pattern(int length, int seed)
    {
        var b = new byte[length];
        for (var i = 0; i < length; i++) b[i] = (byte)(i * 7 + seed + i / 251);
        return b;
    }

    /// <summary>A read function over the bytes; `chunk` caps what one call gives, as a share may.</summary>
    static Func<long, int, Task<byte[]>> Reader(byte[] image, int chunk = int.MaxValue) => (offset, count) =>
    {
        if (offset >= image.Length) return Task.FromResult(Array.Empty<byte>());
        var n = (int)Math.Min(Math.Min(count, chunk), image.Length - offset);
        return Task.FromResult(image.AsSpan((int)offset, n).ToArray());
    };

    // ---- ISO 9660 ----

    static readonly byte[] Hello = Pattern(100, 1);
    static readonly byte[] BigFirst = Pattern(S, 2);
    static readonly byte[] BigSecond = Pattern(1000, 3);
    static readonly byte[] Inner = Pattern(5000, 4);

    static int Record(byte[] img, int at, byte[] name, int lba, int size, byte flags)
    {
        var len = 33 + name.Length + (name.Length % 2 == 0 ? 1 : 0);
        img[at] = (byte)len;
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(at + 2), lba);
        BinaryPrimitives.WriteInt32BigEndian(img.AsSpan(at + 6), lba);
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(at + 10), size);
        BinaryPrimitives.WriteInt32BigEndian(img.AsSpan(at + 14), size);
        new byte[] { 120, 5, 6, 7, 8, 9, 0 }.CopyTo(img, at + 18);   // 2020-05-06 07:08:09 GMT
        img[at + 25] = flags;
        img[at + 28] = 1;
        img[at + 32] = (byte)name.Length;
        name.CopyTo(img, at + 33);
        return at + len;
    }

    static void Descriptor(byte[] img, int sector, byte type, string label, bool joliet, int rootLba, int rootSize)
    {
        var at = sector * S;
        img[at] = type;
        Encoding.ASCII.GetBytes("CD001").CopyTo(img, at + 1);
        img[at + 6] = 1;
        var id = joliet ? Encoding.BigEndianUnicode.GetBytes(label.PadRight(16)) : Encoding.ASCII.GetBytes(label.PadRight(32));
        id.CopyTo(img, at + 40);
        BinaryPrimitives.WriteInt16LittleEndian(img.AsSpan(at + 128), S);
        BinaryPrimitives.WriteInt16BigEndian(img.AsSpan(at + 130), S);
        if (joliet) Encoding.ASCII.GetBytes("%/E").CopyTo(img, at + 88);
        Record(img, at + 156, [0], rootLba, rootSize, 2);
    }

    // Sectors: 16 primary, 17 Joliet, 18 end; 20-21 root, 22 folder (ISO names); 23-24 root, 25 folder (Joliet);
    // 30 hello; 32 the big file's second extent, 34 its first; 40-42 the inner file.
    static byte[] IsoImage(bool joliet)
    {
        var img = new byte[44 * S];
        Descriptor(img, 16, 1, "TESTDISC", false, 20, 2 * S);
        if (joliet) Descriptor(img, 17, 2, "Test disc", true, 23, 2 * S);
        img[(joliet ? 18 : 17) * S] = 255;
        Encoding.ASCII.GetBytes("CD001").CopyTo(img, (joliet ? 18 : 17) * S + 1);
        Hello.CopyTo(img, 30 * S);
        BigSecond.CopyTo(img, 32 * S);
        BigFirst.CopyTo(img, 34 * S);
        Inner.CopyTo(img, 40 * S);

        void Tree(int root, int folder, Func<string, byte[]> name)
        {
            var at = root * S;
            at = Record(img, at, [0], root, 2 * S, 2);
            at = Record(img, at, [1], root, 2 * S, 2);
            at = Record(img, at, name("BIG.BIN;1"), 34, S, 0x80);
            at = Record(img, at, name("BIG.BIN;1"), 32, BigSecond.Length, 0);
            Record(img, at, name(joliet ? "Folder One" : "FOLDER_1"), folder, S, 2);
            // The second sector of the root: a record does not cross a sector, the rest of the first is zeros.
            Record(img, (root + 1) * S, name(joliet ? "A long file name.txt;1" : "ALONGFIL.TXT;1"), 30, Hello.Length, 0);
            at = folder * S;
            at = Record(img, at, [0], folder, S, 2);
            at = Record(img, at, [1], root, 2 * S, 2);
            Record(img, at, name(joliet ? "Inner file.dat;1" : "INNER.DAT."), 40, Inner.Length, 0);
        }
        Tree(20, 22, Encoding.ASCII.GetBytes);
        if (joliet) Tree(23, 25, Encoding.BigEndianUnicode.GetBytes);
        return img;
    }

    static byte[] ReadAll(DiscImage image, DiscImage.Entry e)
    {
        using var s = image.OpenRead(e);
        var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    [Fact]
    public async Task IsoListsFoldersFirstThenFilesWithoutVersions()
    {
        var image = (await DiscImage.Open(Reader(IsoImage(false)), 44 * S))!;
        Assert.Equal(DiscImage.Kind.Iso9660, image.Format);
        Assert.Equal("TESTDISC", image.Label);
        Assert.Equal(["FOLDER_1", "ALONGFIL.TXT", "BIG.BIN"], image.List("").Select(e => e.Path));
        Assert.True(image.List("")[0].Folder);
        Assert.Equal(["FOLDER_1\\INNER.DAT"], image.List("folder_1").Select(e => e.Path));
        Assert.Equal(Hello.Length, image.Find("alongfil.txt")!.Size);
        Assert.Equal(new DateTime(2020, 5, 6, 7, 8, 9, DateTimeKind.Utc).ToLocalTime(), image.Find("ALONGFIL.TXT")!.Modified);
        Assert.Null(image.Find("nothing"));
        Assert.Empty(image.List("nothing"));
    }

    [Fact]
    public async Task JolietNamesArePreferred()
    {
        var image = (await DiscImage.Open(Reader(IsoImage(true)), 44 * S))!;
        Assert.Equal(DiscImage.Kind.Joliet, image.Format);
        Assert.Equal("Test disc", image.Label);
        Assert.Equal(["Folder One", "A long file name.txt", "BIG.BIN"], image.List("").Select(e => e.Name));
        var inner = image.Find("/folder one/INNER FILE.DAT")!;
        Assert.Equal("Folder One\\Inner file.dat", inner.Path);
        Assert.Equal(Inner, ReadAll(image, inner));
    }

    [Fact]
    public async Task MultiExtentFileIsOneFileInItsOrder()
    {
        var image = (await DiscImage.Open(Reader(IsoImage(true)), 44 * S))!;
        var big = image.Find("BIG.BIN")!;
        Assert.Equal(S + BigSecond.Length, big.Size);
        Assert.Equal([(34L * S, (long)S), (32L * S, (long)BigSecond.Length)], big.Extents);
        Assert.Equal(BigFirst.Concat(BigSecond).ToArray(), ReadAll(image, big));
    }

    [Fact]
    public async Task StreamSeeksAndReadsAcrossExtents()
    {
        // Reads capped at 300 bytes a call: the reader asks again for the rest.
        var image = (await DiscImage.Open(Reader(IsoImage(true), 300), 44 * S))!;
        using var s = image.OpenRead(image.Find("BIG.BIN")!);
        Assert.True(s.CanSeek);
        Assert.False(s.CanWrite);
        s.Seek(S - 10, SeekOrigin.Begin);
        var piece = new byte[30];
        s.ReadExactly(piece);
        Assert.Equal(BigFirst[^10..].Concat(BigSecond[..20]).ToArray(), piece);
        s.Seek(-5, SeekOrigin.End);
        var end = new byte[10];
        Assert.Equal(5, s.ReadAtLeast(end, 5, false));
        Assert.Equal(BigSecond[^5..], end[..5]);
        Assert.Equal(0, s.Read(end, 0, 10));
    }

    // ---- UDF ----

    static void Tag(byte[] img, int at, int id)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(at), (ushort)id);
        BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(at + 2), 2);
        byte sum = 0;
        for (var i = 0; i < 16; i++) if (i != 4) sum += img[at + i];
        img[at + 4] = sum;
    }

    const int Part = 300;   // the partition's first sector

    static int Block(int block) => (Part + block) * S;

    static void LongAd(byte[] img, int at, int length, int block)
    {
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(at), length);
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(at + 4), block);
        BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(at + 8), 0);
    }

    /// <summary>A file entry (or extended one) at a block: its type (4 folder, 5 file), size, allocation type and
    /// descriptors.</summary>
    static void FileEntry(byte[] img, int block, bool extended, int fileType, long size, int adType, byte[] ads)
    {
        var at = Block(block);
        img[at + 16 + 11] = (byte)fileType;
        img[at + 16 + 18] = (byte)adType;
        BinaryPrimitives.WriteInt64LittleEndian(img.AsSpan(at + 56), size);
        var time = at + (extended ? 92 : 84);
        BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(time), 0x1000 | 60);   // local time, UTC+1
        BinaryPrimitives.WriteInt16LittleEndian(img.AsSpan(time + 2), 2021);
        new byte[] { 3, 4, 13, 14, 15 }.CopyTo(img, time + 4);
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(at + (extended ? 212 : 172)), ads.Length);
        ads.CopyTo(img, at + (extended ? 216 : 176));
        Tag(img, at, extended ? 266 : 261);
    }

    static byte[] ShortAd(params (int Length, int Block)[] ads)
    {
        var b = new byte[8 * ads.Length];
        for (var i = 0; i < ads.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8 * i), ads[i].Length);
            BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8 * i + 4), ads[i].Block);
        }
        return b;
    }

    /// <summary>File identifier descriptors: (name, folder, ICB block); a null name is the parent.</summary>
    static int Fids(byte[] img, int block, params (string? Name, bool Folder, int Icb, bool Wide)[] fids)
    {
        var at = Block(block);
        var start = at;
        foreach (var (name, folder, icb, wide) in fids)
        {
            var id = name == null ? [] : wide
                ? new byte[] { 16 }.Concat(Encoding.BigEndianUnicode.GetBytes(name)).ToArray()
                : new byte[] { 8 }.Concat(Encoding.Latin1.GetBytes(name)).ToArray();
            img[at + 18] = (byte)((folder ? 2 : 0) | (name == null ? 8 : 0));
            img[at + 19] = (byte)id.Length;
            LongAd(img, at + 20, S, icb);
            id.CopyTo(img, at + 38);
            Tag(img, at, 257);
            at += (38 + id.Length + 3) & ~3;
        }
        return at - start;
    }

    // A 16-bit name: e acute and a CJK character (U+00E9, U+4E2D).
    static readonly string WideName = "Caf" + (char)0xe9 + " " + (char)0x4e2d + ".bin";
    static readonly byte[] UdfHello = Pattern(5000, 5);
    static readonly byte[] UdfWide = Pattern(10, 6);
    static readonly byte[] Embedded = Encoding.ASCII.GetBytes("small file kept in its entry");

    // Blocks of the partition (from sector 300): 0 file set, 1 root entry, 2 root folder, 3 folder entry (extended),
    // 4 folder, 5 hello entry (long ads, two extents), 6 embedded entry, 7 wide-name entry; data at 10, 20, 30.
    static byte[] UdfImage()
    {
        var img = new byte[(Part + 40) * S];
        Encoding.ASCII.GetBytes("BEA01").CopyTo(img, 16 * S + 1);
        Encoding.ASCII.GetBytes("NSR02").CopyTo(img, 17 * S + 1);
        Encoding.ASCII.GetBytes("TEA01").CopyTo(img, 18 * S + 1);
        // Anchor at 256: the volume descriptors at 257 to 259.
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(256 * S + 16), 3 * S);
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(256 * S + 20), 257);
        Tag(img, 256 * S, 2);
        // Partition descriptor: number 0, from sector 300.
        BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(257 * S + 22), 0);
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(257 * S + 188), Part);
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(257 * S + 192), 40);
        Tag(img, 257 * S, 5);
        // Logical volume descriptor: identifier, block size, file set at block 0, one type 1 map.
        var lvd = 258 * S;
        var label = new byte[] { 8 }.Concat(Encoding.ASCII.GetBytes("UDF disc")).ToArray();
        label.CopyTo(img, lvd + 84);
        img[lvd + 84 + 127] = (byte)label.Length;
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(lvd + 212), S);
        LongAd(img, lvd + 248, S, 0);
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(lvd + 264), 6);
        BinaryPrimitives.WriteInt32LittleEndian(img.AsSpan(lvd + 268), 1);
        img[lvd + 440] = 1;
        img[lvd + 441] = 6;
        Tag(img, lvd, 6);
        Tag(img, 259 * S, 8);
        // File set descriptor: the root's entry at block 1.
        LongAd(img, Block(0) + 400, S, 1);
        Tag(img, Block(0), 256);

        var root = Fids(img, 2, (null, true, 1, false), ("Folder", true, 3, false), ("Hello.txt", false, 5, false),
            (WideName, false, 7, true));
        FileEntry(img, 1, false, 4, root, 0, ShortAd((root, 2)));
        var folder = Fids(img, 4, (null, true, 1, false), ("Embedded.txt", false, 6, false));
        FileEntry(img, 3, true, 4, folder, 0, ShortAd((folder, 4)));
        var longAds = new byte[32];
        LongAd(longAds, 0, S, 10);
        LongAd(longAds, 16, 2 * S, 20);   // the last extent holds more than the file: it is cut to the size
        FileEntry(img, 5, false, 5, UdfHello.Length, 1, longAds);
        UdfHello.AsSpan(0, S).CopyTo(img.AsSpan(Block(10)));
        UdfHello.AsSpan(S).CopyTo(img.AsSpan(Block(20)));
        FileEntry(img, 6, false, 5, Embedded.Length, 3, Embedded);
        FileEntry(img, 7, true, 5, UdfWide.Length, 0, ShortAd((UdfWide.Length, 30)));
        UdfWide.CopyTo(img, Block(30));
        return img;
    }

    [Fact]
    public async Task UdfOnlyImageIsListed()
    {
        var img = UdfImage();
        var image = (await DiscImage.Open(Reader(img), img.Length))!;
        Assert.Equal(DiscImage.Kind.Udf, image.Format);
        Assert.Equal("UDF disc", image.Label);
        Assert.Equal(["Folder", WideName, "Hello.txt"], image.List("").Select(e => e.Name));
        Assert.Equal(["Folder\\Embedded.txt"], image.List("FOLDER").Select(e => e.Path));
        Assert.Equal(UdfHello.Length, image.Find("hello.txt")!.Size);
        Assert.Equal(new DateTime(2021, 3, 4, 12, 14, 15, DateTimeKind.Utc).ToLocalTime(), image.Find("Hello.txt")!.Modified);
    }

    [Fact]
    public async Task UdfFilesReadFromTheirExtents()
    {
        var img = UdfImage();
        var image = (await DiscImage.Open(Reader(img, 700), img.Length))!;
        var hello = image.Find("Hello.txt")!;
        Assert.Equal([((long)Block(10), (long)S), ((long)Block(20), (long)UdfHello.Length - S)], hello.Extents);
        Assert.Equal(UdfHello, ReadAll(image, hello));
        Assert.Equal(Embedded, ReadAll(image, image.Find("Folder\\Embedded.txt")!));
        Assert.Equal(UdfWide, ReadAll(image, image.Find(WideName.ToUpperInvariant())!));
    }

    [Fact]
    public async Task IsoIsReadBeforeUdf()
    {
        // An image with both: the ISO 9660 tree is the one listed.
        var img = UdfImage();
        var iso = IsoImage(false);
        iso.AsSpan(16 * S, 28 * S).CopyTo(img.AsSpan(16 * S));   // sectors 16 to 43; UDF from 256 on as it was
        var image = (await DiscImage.Open(Reader(img), img.Length))!;
        Assert.Equal(DiscImage.Kind.Iso9660, image.Format);
        Assert.NotNull(image.Find("BIG.BIN"));
    }

    [Fact]
    public async Task CorruptImagesGiveNullOrNothing()
    {
        Assert.Null(await DiscImage.Open(Reader(new byte[100]), 100));
        Assert.Null(await DiscImage.Open(Reader(Pattern(300 * S, 9)), 300 * S));
        Assert.Null(await DiscImage.Open((_, _) => throw new IOException("gone"), 1_000_000));

        // A root whose size runs past the end, and a folder that holds itself.
        var iso = IsoImage(false);
        BinaryPrimitives.WriteInt32LittleEndian(iso.AsSpan(16 * S + 156 + 10), 100 * S);
        var image = await DiscImage.Open(Reader(iso), iso.Length);
        Assert.NotNull(image);
        var loop = IsoImage(false);
        Record(loop, 22 * S + 112, Encoding.ASCII.GetBytes("SELF"), 22, S, 2);
        image = await DiscImage.Open(Reader(loop), loop.Length);
        Assert.NotNull(image);
        Assert.NotNull(image!.Find("FOLDER_1\\SELF"));
        Assert.Empty(image.List("FOLDER_1\\SELF"));

        // A UDF image cut short, and one whose descriptors do not check.
        var udf = UdfImage();
        Assert.Null(await DiscImage.Open(Reader(udf[..(258 * S)]), 258 * S));
        udf[Block(0) + 4] ^= 0xff;
        Assert.Null(await DiscImage.Open(Reader(udf), udf.Length));
    }
}
