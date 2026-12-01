// From Foldex tests/Foldex.Tests/ProgramTests.cs at d7e916d; plan numbers in it are Foldex's plans.
namespace Imostra.Tests;

public class ProgramTests
{
    [Fact]
    public void NewWindowSwitchesAreTakenOut()
    {
        var (newWindow, paths) = Program.ParseArgs(["-n", @"C:\Temp", "--new-window", @"D:\"]);
        Assert.True(newWindow);
        Assert.Equal([@"C:\Temp", @"D:\"], paths);
    }

    // Imostra: profiles removed (docs/plans/executed/05-PLAN-frame-trim.md 3.2): --profile and a profile's pipe name.
    [Fact]
    public void WithoutSwitchesEverythingIsAPath()
    {
        var (newWindow, paths) = Program.ParseArgs([@"C:\Temp"]);
        Assert.False(newWindow);
        Assert.Equal([@"C:\Temp"], paths);
    }

    [Theory]
    [InlineData("shell:RecycleBinFolder")]
    [InlineData("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}")]
    [InlineData(@"C:\Windows")]
    public void ShellNamesAndFullPathsStayAsTheyAre(string arg)
    {
        Assert.Equal(arg, Program.FullName(arg));
    }

    [Fact]
    public void RelativePathsBecomeFull()
    {
        Assert.Equal(Path.Combine(Environment.CurrentDirectory, "sub"), Program.FullName("sub"));
    }

    [Fact]
    public void PipeNameIsPerUserAndExeIgnoringCase()
    {
        var a = Program.PipeName(@"C:\Apps\Imostra.exe", "S-1-5-21-1");
        Assert.Equal(a, Program.PipeName(@"c:\apps\IMOSTRA.EXE", "S-1-5-21-1"));
        Assert.NotEqual(a, Program.PipeName(@"C:\Dev\Imostra.exe", "S-1-5-21-1"));
        Assert.NotEqual(a, Program.PipeName(@"C:\Apps\Imostra.exe", "S-1-5-21-2"));
        Assert.StartsWith("Imostra-S-1-5-21-1-", a);
    }
}
