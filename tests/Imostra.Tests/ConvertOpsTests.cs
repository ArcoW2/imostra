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
    public void ANameThereIsNumbered()
    {
        var a = Path.Combine(dir, "IMG.jpg");
        File.WriteAllText(a, "x");
        Assert.Equal(Path.Combine(dir, "IMG (2).jpg"), ConvertOps.Numbered(a));
        File.WriteAllText(Path.Combine(dir, "IMG (2).jpg"), "x");
        Assert.Equal(Path.Combine(dir, "IMG (3).jpg"), ConvertOps.Numbered(a));
    }
}
