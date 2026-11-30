// From Foldex tests/Foldex.Tests/ViewersTests.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Text.Json.Nodes;
using Imostra.Frame.Shell;

namespace Imostra.Tests;

// The preview's viewers (docs/plans/executed/33-PLAN-preview-plugins.md 3.1-3.3): which a file has, which is shown, the old
// setting previewWindowsTypes as previewViewers.
public class ViewersTests
{
    static readonly Guid Office = Guid.Parse("84f66100-ff7c-4fb4-b0c0-02cd7fb668fe");

    static string[] Ids(List<Viewers.Viewer> list) => [.. list.Select(v => v.Id)];

    // In this order: LexPen when the type's handler is LexPen's, Imostra's own, else Windows'. Imostra: lister plugins
    // removed (docs/plans/executed/05-PLAN-frame-trim.md 3.2).
    [Fact]
    public void AFileHasItsViewersInOrder()
    {
        Assert.Equal(["imostra", "windows"], Ids(Viewers.For(@"C:\x\a.md", Office, false)));
        Assert.Equal(["lexpen", "imostra"], Ids(Viewers.For(@"C:\x\a.md", Office, true)));
        Assert.Equal(["imostra"], Ids(Viewers.For(@"C:\x\a.LOG", null, false)));
        Assert.Equal(["windows"], Ids(Viewers.For(@"C:\x\a.docx", Office, false)));
    }

    // LexPen's handler: a local server whose program is LexPen.exe, quoted or not, with arguments or not.
    [Fact]
    public void LexPensHandlerIsKnownByItsProgram()
    {
        Assert.True(LexPenHandler.IsLexPen("\"C:\\Win32App\\LexPen\\LexPen.exe\""));
        Assert.True(LexPenHandler.IsLexPen("\"C:\\Program Files\\LexPen\\lexpen.EXE\" -Embedding"));
        Assert.True(LexPenHandler.IsLexPen(@"C:\Program Files\LexPen\LexPen.exe -Embedding"));
        Assert.False(LexPenHandler.IsLexPen(@"C:\Windows\system32\prevhost.exe"));
        Assert.False(LexPenHandler.IsLexPen(@"C:\x\NotLexPen.exe"));
        Assert.False(LexPenHandler.IsLexPen(null));
    }

    // The one asked for, else the one kept for the extension, else the first; a kept viewer the file does not have
    // falls back to the order.
    [Fact]
    public void TheViewerShownIsAskedKeptOrFirst()
    {
        List<Viewers.Viewer> list = [new("imostra", "Imostra"), new("windows", "Windows")];
        var kept = new JsonObject { [".md"] = "windows", [".pdf"] = "windows", [".txt"] = "lexpen" };
        Assert.Equal("imostra", Viewers.Pick(list, "imostra", kept, @"C:\x\a.md"));
        Assert.Equal("windows", Viewers.Pick(list, null, kept, @"C:\x\a.MD"));
        Assert.Equal("windows", Viewers.Pick(list, "lexpen", kept, @"C:\x\a.md"));   // asked for one it has not
        Assert.Equal("imostra", Viewers.Pick(list, null, kept, @"C:\x\a.txt"));
        Assert.Equal("imostra", Viewers.Pick(list, null, null, @"C:\x\a.md"));
        Assert.Null(Viewers.Pick([], null, kept, @"C:\x\a.md"));
    }

    // previewWindowsTypes (".pdf; .svg") read as previewViewers: each extension Windows'; written back under the new name.
    [Fact]
    public void TheOldSettingBecomesTheViewersKept()
    {
        var shipped = File.ReadAllText(SettingsFile.DefaultsPath);
        var merged = SettingsFile.Merge(shipped, """{ "previewWindowsTypes": ".PDF; svg,*.docx" }""");
        Assert.Empty(merged["problems"]!.AsArray());
        var viewers = merged["values"]!["previewViewers"]!.AsObject();
        Assert.Equal("windows", viewers[".pdf"]!.GetValue<string>());
        Assert.Equal("windows", viewers[".svg"]!.GetValue<string>());
        Assert.Equal("windows", viewers[".docx"]!.GetValue<string>());
        var own = JsonNode.Parse(SettingsFile.Set(shipped, """{ "previewWindowsTypes": ".pdf" }""", "theme", JsonValue.Create("dark")))!.AsObject();
        Assert.False(own.ContainsKey("previewWindowsTypes"));
        Assert.Equal("windows", own["previewViewers"]![".pdf"]!.GetValue<string>());
        // Empty: nothing kept, nothing written.
        own = JsonNode.Parse(SettingsFile.Set(shipped, """{ "previewWindowsTypes": "" }""", "theme", JsonValue.Create("dark")))!.AsObject();
        Assert.False(own.ContainsKey("previewViewers"));
    }
}
