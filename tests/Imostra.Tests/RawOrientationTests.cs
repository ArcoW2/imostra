using System.Xml.Linq;
using Imostra.Frame.Shell;
using Imostra.Media;

namespace Imostra.Tests;

/// <summary>A RAW turned (docs/plans/executed/13-PLAN-rotate.md 3.6): its orientation in a .xmp sidecar, or in its own two bytes;
/// never its pixels. On a copy of a Minolta MRW of the test folder (D:\prive\_TestImg); without it, nothing to check.</summary>
public class RawOrientationTests
{
    const string Source = @"D:\prive\_TestImg\withRaw\PICT3808.MRW";

    static string? Copy()
    {
        if (!File.Exists(Source)) return null;
        var dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imostra-raw-" + Guid.NewGuid().ToString("N"))).FullName;
        var path = Path.Combine(dir, Path.GetFileName(Source));
        File.Copy(Source, path);
        return path;
    }

    static Task<T> Sta<T>(Func<T> f) => StaWorker.Once("test", f);

    [Fact]
    public async Task ARawTurnedGoesToItsSidecarTheRawUntouched()
    {
        if (Copy() is not { } path) return;
        try
        {
            var before = File.ReadAllBytes(path);
            var error = await Sta(() => Turn.Do(path, Turn.How.Right, keepDates: true));
            Assert.True(error is null, error);
            Assert.Equal(before, File.ReadAllBytes(path));
            Assert.Equal(6, RawOrientation.FromSidecar(path));
            // Imostra's picture of it turned: taller than wide.
            using var bmp = await Sta(() => RawOrientation.Make(path, 256));
            Assert.NotNull(bmp);
            Assert.True(bmp!.Height > bmp.Width, $"{bmp.Width} x {bmp.Height}");
            // Turned again: the sidecar's orientation is the start.
            Assert.Null(await Sta(() => Turn.Do(path, Turn.How.Right, keepDates: true)));
            Assert.Equal(3, RawOrientation.FromSidecar(path));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public async Task AnExistingSidecarKeepsWhatElseItHas()
    {
        if (Copy() is not { } path) return;
        try
        {
            File.WriteAllText(RawOrientation.SidecarOf(path), """
                <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmp:Rating="4"/></rdf:RDF></x:xmpmeta>
                """);
            Assert.Null(await Sta(() => Turn.Do(path, Turn.How.Left, keepDates: true)));
            Assert.Equal(8, RawOrientation.FromSidecar(path));
            var rating = XDocument.Load(RawOrientation.SidecarOf(path)).Descendants().Attributes(XName.Get("Rating", "http://ns.adobe.com/xap/1.0/")).FirstOrDefault()?.Value;
            Assert.Equal("4", rating);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public async Task ARawTurnedInItselfChangesTwoBytesOnlyOrIsPutBack()
    {
        if (Copy() is not { } path) return;
        try
        {
            Assert.NotNull(RawOrientation.OrientationOffset(path));
            var before = File.ReadAllBytes(path);
            var error = await Sta(() => Turn.Do(path, Turn.How.Right, keepDates: true, rawInFile: true));
            var after = File.ReadAllBytes(path);
            // Windows reads an MRW's orientation elsewhere: not read back, so refused and put back byte for byte.
            if (error is not null)
            {
                Assert.Equal(before, after);
                return;
            }
            Assert.Equal(before.Length, after.Length);
            Assert.InRange(before.Zip(after).Count(p => p.First != p.Second), 1, 2);
            Assert.Equal(6, await Sta(() => RawOrientation.OwnOrientation(path)));
            Assert.False(File.Exists(RawOrientation.SidecarOf(path)));
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }
}
