using Imostra.Media;

namespace Imostra.Tests;

/// <summary>The Convert dialog's checks on the host (docs/plans/19-PLAN-convert.md 3.2, 3.7): the folder typed, a name
/// numbered when it is there.</summary>
public class ConvertOpsTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("imostra-convertops-").FullName;

    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    [Fact]
    public void AFolderIsCheckedAsTyped()
    {
        // Inside each picture's own folder, or one on a drive that is there: fine, made on Convert when it is not there.
        Assert.Null(ConvertOps.FolderProblem("small"));
        Assert.Null(ConvertOps.FolderProblem(@"web\small"));
        Assert.Null(ConvertOps.FolderProblem(Path.Combine(dir, "not there yet")));
        // A name Windows cannot make, a reserved name, a path to a file, a drive that is not there.
        Assert.NotNull(ConvertOps.FolderProblem("a|b"));
        Assert.NotNull(ConvertOps.FolderProblem(@"web\CON"));
        Assert.NotNull(ConvertOps.FolderProblem("dot."));
        Assert.NotNull(ConvertOps.FolderProblem(""));
        Assert.NotNull(ConvertOps.FolderProblem("C:nothing"));
        var file = Path.Combine(dir, "a file");
        File.WriteAllText(file, "x");
        Assert.NotNull(ConvertOps.FolderProblem(file));
        var missing = Enumerable.Range('A', 26).Select(c => $"{(char)c}:\\").FirstOrDefault(d => !Directory.Exists(d));
        if (missing is not null) Assert.NotNull(ConvertOps.FolderProblem(missing + "x"));
    }

    [Fact]
    public async Task APreviewIsMadeInMemoryAndServedByItsKey()
    {
        var png = Path.Combine(dir, "p.png");
        using (var image = new ImageMagick.MagickImage("plasma:fractal", 160, 120)) image.Write(png, ImageMagick.MagickFormat.Png);
        var how = new System.Text.Json.Nodes.JsonObject { ["type"] = "TIFF", ["size"] = new System.Text.Json.Nodes.JsonObject { ["kind"] = "width", ["w"] = 80 } };
        var got = await ConvertOps.Preview(new System.Text.Json.Nodes.JsonObject { ["source"] = png, ["how"] = how });
        Assert.Equal((80, 60, "TIFF"), (got["width"]!.GetValue<int>(), got["height"]!.GetValue<int>(), got["type"]!.GetValue<string>()));
        // The browser shows no TIFF: served as a PNG; full screen gets the TIFF itself as a file.
        var served = ConvertOps.Served(got["key"]!.GetValue<string>());
        Assert.Equal("image/png", served!.Value.Type);
        var file = ConvertOps.PreviewFile(got["key"]!.GetValue<string>(), "p.png");
        Assert.Equal(".tif", Path.GetExtension(file));
        Assert.Equal(got["bytes"]!.GetValue<int>(), (int)new FileInfo(file!).Length);
        Assert.Empty(Directory.GetFiles(dir, "*.tif"));   // nothing written beside the picture
        // A picture that cannot be read: why.
        var bad = await ConvertOps.Preview(new System.Text.Json.Nodes.JsonObject { ["source"] = Path.Combine(dir, "none.jpg"), ["how"] = how.DeepClone() });
        Assert.NotNull(bad["why"]);
    }

    [Fact]
    public void ANameThereIsNumbered()
    {
        var a = Path.Combine(dir, "IMG.jpg");
        File.WriteAllText(a, "x");
        Assert.Equal(Path.Combine(dir, "IMG (2).jpg"), ConvertOps.Numbered(a));
        File.WriteAllText(Path.Combine(dir, "IMG (2).jpg"), "x");
        Assert.Equal(Path.Combine(dir, "IMG (3).jpg"), ConvertOps.Numbered(a));
    }
}
