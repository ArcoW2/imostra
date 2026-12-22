using Imostra.Media;
using Xunit;

namespace Imostra.Tests;

/// <summary>Which sidecars go along when files are deleted (docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.5; Deleting.WithSidecars).</summary>
public sealed class DeletingTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("imostra-delete-").FullName;

    public void Dispose() => Directory.Delete(folder, true);

    string Make(string name)
    {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, "x");
        return path;
    }

    static string[] Names(IEnumerable<string> paths) => [.. paths.Select(Path.GetFileName).OfType<string>().Order(StringComparer.OrdinalIgnoreCase)];

    [Fact]
    public void AJpegDeletedAloneLeavesTheSidecarOfItsRaw()
    {
        var jpg = Make("d.jpg");
        Make("d.cr2");
        Make("d.xmp");
        Assert.Equal(["d.jpg"], Names(Deleting.WithSidecars([jpg])));
    }

    [Fact]
    public void ARawTakesItsOwnSidecarAlsoWhenItsJpegStays()
    {
        Make("d.jpg");
        var raw = Make("d.cr2");
        Make("d.xmp");
        Assert.Equal(["d.cr2", "d.xmp"], Names(Deleting.WithSidecars([raw])));
    }

    [Fact]
    public void TheLastPictureOfANameTakesItsOtherFiles()
    {
        var jpg = Make("e.jpg");
        Make("e.txt");
        Make("e.xmp");
        Make("ee.txt");
        Assert.Equal(["e.jpg", "e.txt", "e.xmp"], Names(Deleting.WithSidecars([jpg])));
    }

    [Fact]
    public void AWholeStackTakesEveryFileOfItsName()
    {
        var jpg = Make("f.jpg");
        var raw = Make("f.cr2");
        Make("f.xmp");
        Assert.Equal(["f.cr2", "f.jpg", "f.xmp"], Names(Deleting.WithSidecars([jpg, raw])));
    }
}
