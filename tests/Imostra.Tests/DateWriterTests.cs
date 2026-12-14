using System.Text;
using Imostra.Media;

namespace Imostra.Tests;

// The in-place date writer (docs/plans/16-PLAN-change-date-taken.md 3.7) on files made here: a TIFF in both byte
// orders with a GPS IFD that must stay as it was, a JPEG with EXIF and an XMP packet in several date forms, an MP4
// with version 0 and 1 boxes, a file it does not know; the RAW's sidecar date taken (3.4); a RAW written in place.
public class DateWriterTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("imostra-dates-").FullName;
    public void Dispose() => Directory.Delete(dir, true);

    static readonly TimeSpan Hour = TimeSpan.FromHours(1), DayAndHour = TimeSpan.FromHours(25);

    // A TIFF: IFD0 with DateTime, the EXIF IFD with DateTimeOriginal and DateTimeDigitized, a GPS IFD with its date.
    internal static byte[] Tiff(bool le)
    {
        var b = new List<byte>();
        void U16(int v) { if (le) { b.Add((byte)v); b.Add((byte)(v >> 8)); } else { b.Add((byte)(v >> 8)); b.Add((byte)v); } }
        void U32(uint v) { if (le) for (var k = 0; k < 4; k++) b.Add((byte)(v >> 8 * k)); else for (var k = 3; k >= 0; k--) b.Add((byte)(v >> 8 * k)); }
        void Entry(int tag, int type, uint count, uint value) { U16(tag); U16(type); U32(count); U32(value); }
        b.AddRange(le ? "II"u8.ToArray() : "MM"u8.ToArray()); U16(42); U32(8);
        U16(3); Entry(0x0132, 2, 20, 98); Entry(0x8769, 4, 1, 50); Entry(0x8825, 4, 1, 80); U32(0);   // 8..50
        U16(2); Entry(0x9003, 2, 20, 118); Entry(0x9004, 2, 20, 138); U32(0);                          // 50..80
        U16(1); Entry(0x001D, 2, 11, 158); U32(0);                                                     // 80..98
        b.AddRange(Encoding.ASCII.GetBytes("2020:02:01 07:00:00\0" + "2020:02:01 08:05:00\0" + "2020:02:01 08:05:01\0" + "2020:02:01\0"));
        return [.. b];
    }

    const string Packet = """<?xpacket begin='' id='W5M0MpCehiHzreSzNTczkc9d'?><x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description xmp:CreateDate="2020-02-01T08:05:00" exif:DateTimeOriginal="2020-02-01"><photoshop:DateCreated>2020-02-01T08:05:00.12+01:00</photoshop:DateCreated><xmp:ModifyDate>2020-02-01T07:05:00Z</xmp:ModifyDate></rdf:Description></rdf:RDF></x:xmpmeta><?xpacket end='w'?>""";

    static byte[] Jpeg()
    {
        var b = new List<byte> { 0xFF, 0xD8 };
        void Segment(byte marker, byte[] data) { b.AddRange([0xFF, marker, (byte)((data.Length + 2) >> 8), (byte)(data.Length + 2)]); b.AddRange(data); }
        Segment(0xE1, [.. "Exif\0\0"u8.ToArray(), .. Tiff(true)]);
        Segment(0xE1, [.. Encoding.ASCII.GetBytes("http://ns.adobe.com/xap/1.0/\0"), .. Encoding.UTF8.GetBytes(Packet)]);
        b.AddRange([0xFF, 0xDA, 0x00, 0x02, 0x11, 0x22, 0xFF, 0xD9]);
        return [.. b];
    }

    static byte[] Box(string type, params byte[][] content)
    {
        var body = content.SelectMany(c => c).ToArray();
        var size = body.Length + 8;
        return [(byte)(size >> 24), (byte)(size >> 16), (byte)(size >> 8), (byte)size, .. Encoding.ASCII.GetBytes(type), .. body];
    }
    static byte[] Be(ulong v, int width) => Enumerable.Range(0, width).Select(k => (byte)(v >> 8 * (width - 1 - k))).ToArray();

    // Seconds since 1904 of 2020-02-01 07:05 UTC.
    static readonly ulong T = (ulong)(new DateTime(2020, 2, 1, 7, 5, 0, DateTimeKind.Utc) - new DateTime(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;

    static byte[] Mp4() =>
    [
        .. Box("ftyp", "isom"u8.ToArray(), new byte[8]),
        .. Box("moov",
            Box("mvhd", [0, 0, 0, 0], Be(T, 4), Be(T + 60, 4), new byte[80]),
            Box("trak",
                Box("tkhd", [1, 0, 0, 0], Be(T, 8), Be(T + 60, 8), new byte[60]),
                Box("mdia", Box("mdhd", [0, 0, 0, 0], Be(0, 4), Be(T, 4), new byte[12])))),
        .. Box("mdat", new byte[32]),
    ];

    string Make(string name, byte[] bytes)
    {
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    static Dictionary<string, string> Values(string path) =>
        DateWriter.Read(path).Fields.ToDictionary(f => f.Key, f => f.Text ?? f.Seconds.ToString());

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ATiffsDatesMoveTheGpsDateStays(bool le)
    {
        var path = Make("a.tif", Tiff(le));
        var before = DateWriter.Read(path);
        Assert.Null(before.Error);
        Assert.Equal(["exif:ifd0:0132", "exif:exif:9003", "exif:exif:9004"], before.Fields.Select(f => f.Key));
        Assert.Null(DateWriter.Write(path, before.Fields, DayAndHour, DayAndHour, _ => true));
        var after = Values(path);
        Assert.Equal("2020:02:02 08:00:00", after["exif:ifd0:0132"]);
        Assert.Equal("2020:02:02 09:05:00", after["exif:exif:9003"]);
        Assert.Equal("2020:02:02 09:05:01", after["exif:exif:9004"]);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(Tiff(le).Length, bytes.Length);
        Assert.Equal("2020:02:01", Encoding.ASCII.GetString(bytes, 158, 10));   // the GPS date
    }

    [Fact]
    public void OnlyTheDatesAskedMoveAndAWrittenOneIsNotMovedTwice()
    {
        var path = Make("b.tif", Tiff(true));
        var before = DateWriter.Read(path).Fields;
        Assert.Null(DateWriter.Write(path, before, Hour, Hour, k => k.EndsWith(":9003")));
        // Again from the same reading: the same values, not an hour more.
        Assert.Null(DateWriter.Write(path, before, Hour, Hour, k => k.EndsWith(":9003")));
        var after = Values(path);
        Assert.Equal("2020:02:01 09:05:00", after["exif:exif:9003"]);
        Assert.Equal("2020:02:01 07:00:00", after["exif:ifd0:0132"]);
    }

    [Fact]
    public void AJpegsExifAndXmpDatesMoveInTheFormTheyHad()
    {
        var path = Make("c.jpg", Jpeg());
        var before = DateWriter.Read(path).Fields;
        // On the clock a day and an hour on; in UTC two hours (a summer time change between, say).
        Assert.Null(DateWriter.Write(path, before, DayAndHour, TimeSpan.FromHours(2), _ => true));
        var after = Values(path);
        Assert.Equal("2020:02:02 09:05:00", after["exif:exif:9003"]);
        Assert.Equal("2020-02-02T09:05:00", after["xmp:CreateDate#1"]);
        Assert.Equal("2020-02-02", after["xmp:DateTimeOriginal#1"]);
        Assert.Equal("2020-02-02T09:05:00.12+01:00", after["xmp:DateCreated#1"]);
        Assert.Equal("2020-02-01T09:05:00Z", after["xmp:ModifyDate#1"]);
        Assert.Equal(Jpeg().Length, new FileInfo(path).Length);
    }

    [Fact]
    public void AnMp4sTimesMoveAnUnsetOneStays()
    {
        var path = Make("d.mp4", Mp4());
        var before = DateWriter.Read(path).Fields;
        Assert.Equal(["mp4:mvhd:c", "mp4:mvhd:m", "mp4:trak1:tkhd:c", "mp4:trak1:tkhd:m", "mp4:trak1:mdhd:c", "mp4:trak1:mdhd:m"], before.Select(f => f.Key));
        Assert.Null(DateWriter.Write(path, before, Hour, Hour, _ => true));
        var after = Values(path);
        Assert.Equal((T + 3600).ToString(), after["mp4:mvhd:c"]);
        Assert.Equal((T + 3660).ToString(), after["mp4:mvhd:m"]);
        Assert.Equal((T + 3600).ToString(), after["mp4:trak1:tkhd:c"]);   // version 1: 64 bits
        Assert.Equal("0", after["mp4:trak1:mdhd:c"]);
        Assert.Equal((T + 3600).ToString(), after["mp4:trak1:mdhd:m"]);
    }

    [Fact]
    public void AFileItDoesNotKnowIsLeftAlone()
    {
        var bytes = Encoding.ASCII.GetBytes("RIFF....WEBPVP8 nothing of use here");
        var path = Make("e.webp", bytes);
        var (fields, error) = DateWriter.Read(path);
        Assert.Empty(fields);
        Assert.NotNull(error);
        Assert.NotNull(DateWriter.Write(path, fields, Hour, Hour, _ => true));
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void ARawsSidecarKeepsItsDateTakenAndItsOtherNamesFollow()
    {
        var raw = Make("f.nef", Tiff(true));
        File.WriteAllText(Path.ChangeExtension(raw, ".xmp"), """
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmp:CreateDate="2000-01-01T00:00:00" xmp:Rating="3"/>
            </rdf:RDF></x:xmpmeta>
            """);
        var ms = (double)new DateTimeOffset(new DateTime(2026, 5, 1, 9, 30, 15, DateTimeKind.Local)).ToUnixTimeMilliseconds();
        Assert.Null(Sidecar.Write(raw, [new(Sidecar.Taken, ms)]));
        Assert.Equal(ms, Sidecar.Read(raw)[Sidecar.Taken]!.GetValue<double>());
        var text = File.ReadAllText(Path.ChangeExtension(raw, ".xmp"));
        Assert.Contains("DateTimeOriginal=\"2026-05-01T09:30:15\"", text);
        Assert.Contains("CreateDate=\"2026-05-01T09:30:15\"", text);
        Assert.Contains("Rating=\"3\"", text);
    }

    [Fact]
    public void ARawWrittenInItselfMovesItsDateTakenOnly()
    {
        var raw = Make("g.nef", Tiff(false));
        var old = (double)new DateTimeOffset(new DateTime(2020, 2, 1, 8, 5, 0, DateTimeKind.Local)).ToUnixTimeMilliseconds();
        var job = new DateChange.Job(raw, Sidecar.Taken, old, old + 3_600_000, 3_600_000);
        var (error, _) = DateChange.Do(job, new DateChange.Options(false, false, false, Original: true, KeepDates: true, Sidecars: true));
        Assert.Null(error);
        var after = Values(raw);
        Assert.Equal("2020:02:01 09:05:00", after["exif:exif:9003"]);
        Assert.Equal("2020:02:01 08:05:01", after["exif:exif:9004"]);
        Assert.False(File.Exists(Path.ChangeExtension(raw, ".xmp")));
    }

    [Fact]
    public void ARawWithTheSettingOnASidecarGetsItThere()
    {
        var raw = Make("h.nef", Tiff(true));
        var old = (double)new DateTimeOffset(new DateTime(2020, 2, 1, 8, 5, 0, DateTimeKind.Local)).ToUnixTimeMilliseconds();
        var job = new DateChange.Job(raw, Sidecar.Taken, old, old + 3_600_000, 3_600_000);
        var (error, _) = DateChange.Do(job, new DateChange.Options(false, false, false, Original: false, KeepDates: true, Sidecars: true));
        Assert.Null(error);
        Assert.Equal("2020:02:01 08:05:00", Values(raw)["exif:exif:9003"]);   // the RAW as it was
        Assert.Equal(old + 3_600_000, Sidecar.Read(raw)[Sidecar.Taken]!.GetValue<double>());
    }

    [Fact]
    public void TheCheckmarksSetTheFilesDatesElseTheyAreKept()
    {
        var a = Make("i.nef", Tiff(true));
        var b = Make("j.nef", Tiff(true));
        var then = new DateTime(2024, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        foreach (var p in new[] { a, b }) { File.SetCreationTimeUtc(p, then); File.SetLastWriteTimeUtc(p, then); }
        var old = (double)new DateTimeOffset(new DateTime(2020, 2, 1, 8, 5, 0, DateTimeKind.Local)).ToUnixTimeMilliseconds();
        Assert.Null(DateChange.Do(new DateChange.Job(a, Sidecar.Taken, old, old + 3_600_000, 3_600_000), new DateChange.Options(true, true, false, true, true, true)).Error);
        Assert.Null(DateChange.Do(new DateChange.Job(b, Sidecar.Taken, old, old + 3_600_000, 3_600_000), new DateChange.Options(false, false, false, true, true, true)).Error);
        var taken = DateTimeOffset.FromUnixTimeMilliseconds((long)old + 3_600_000).UtcDateTime;
        Assert.Equal(taken, File.GetCreationTimeUtc(a));
        Assert.Equal(taken, File.GetLastWriteTimeUtc(a));
        Assert.Equal(then, File.GetCreationTimeUtc(b));
        Assert.Equal(then, File.GetLastWriteTimeUtc(b));
    }

    [Theory]
    [InlineData("2020-02-01T08:05", "2020-02-01T09:05")]
    [InlineData("2020-02-01T23:30:00+02:00", "2020-02-02T00:30:00+02:00")]
    [InlineData("not a date", null)]
    public void AnXmpDateKeepsItsForm(string text, string? moved) => Assert.Equal(moved, DateWriter.XmpMoved(text, Hour, Hour));
}
