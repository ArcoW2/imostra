// From Foldex src/Shell/Viewers.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Imostra.Frame.Shell;

/// <summary>
/// The viewers a file can be shown in (docs/plans/executed/33-PLAN-preview-plugins.md 3.1), in this order: LexPen, when the
/// Windows preview handler of its type is LexPen's (3.3), Imostra's own viewer, else the Windows preview handler of its
/// type. Imostra: removed preview plugins (docs/plans/executed/05-PLAN-frame-trim.md 3.2). The one shown: the one asked for (the bar's
/// drop-down, preview.nextViewer), else the one kept for the extension (the setting previewViewers), else the first.
/// </summary>
static class Viewers
{
    public record Viewer(string Id, string Name);

    public const string Imostra = "imostra", Windows = "windows", LexPen = "lexpen";

    /// <summary>The viewers of a file. `windows`: the CLSID of its type's preview handler (PreviewHost.HandlerFor);
    /// `lexPen`: that handler is LexPen's (LexPenHandler.Is).</summary>
    public static List<Viewer> For(string path, Guid? windows, bool lexPen)
    {
        var list = new List<Viewer>();
        if (windows is not null && lexPen) list.Add(new(LexPen, "LexPen"));
        if (OwnPreview.KindOf(path) is not null) list.Add(new(Imostra, "Imostra"));
        if (windows is not null && !lexPen) list.Add(new(Windows, "Windows"));
        return list;
    }

    /// <summary>The viewer to show: `asked` when the file has it, else the one `kept` for its extension, else the first
    /// (LexPen, else Imostra's own, else Windows); null when there is none.</summary>
    public static string? Pick(IReadOnlyList<Viewer> viewers, string? asked, JsonObject? kept, string path)
    {
        bool Has(string? id) => id is not null && viewers.Any(v => v.Id == id);
        if (Has(asked)) return asked;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext.Length > 0 && kept?[ext] is JsonValue v && v.TryGetValue<string>(out var id) && Has(id)) return id;
        return viewers.FirstOrDefault()?.Id;
    }

    /// <summary>The old setting previewWindowsTypes (".pdf; .svg") as previewViewers: each extension Windows' handler.</summary>
    public static JsonObject FromWindowsTypes(string? types)
    {
        var o = new JsonObject();
        foreach (var t in (types ?? "").Split([';', ',', ' '], StringSplitOptions.RemoveEmptyEntries))
            o["." + t.TrimStart('*', '.').ToLowerInvariant()] = Windows;
        return o;
    }
}

/// <summary>
/// LexPen's preview handler (docs/plans/executed/33-PLAN-preview-plugins.md 3.3), registered the standard way: the Windows
/// preview handler of each type it shows, a local server whose program is LexPen.exe (CLSID\{clsid}\LocalServer32).
/// </summary>
static class LexPenHandler
{
    public static bool Is(Guid clsid) =>
        IsLexPen(Registry.ClassesRoot.OpenSubKey($@"CLSID\{clsid:B}\LocalServer32")?.GetValue("") as string);

    // The command of a local server ("C:\x\LexPen.exe" -Embedding, or unquoted, spaces and all): its program is LexPen.exe.
    internal static bool IsLexPen(string? command)
    {
        var text = (command ?? "").Trim();
        var exe = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        var program = text.StartsWith('"') ? text[1..].Split('"')[0] : exe >= 0 ? text[..(exe + 4)] : text;
        return Path.GetFileName(program).Equals("LexPen.exe", StringComparison.OrdinalIgnoreCase);
    }
}

// Imostra: removed preview plugins (docs/plans/executed/05-PLAN-frame-trim.md 3.2): the Lister record and ListerDetect.
