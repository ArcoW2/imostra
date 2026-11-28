// From Foldex src/WebFiles.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Reflection;
using Microsoft.Web.WebView2.Core;

namespace Imostra.Frame;

/// <summary>
/// The page's files (web\ in the project: index.html, the scripts, app.css): built into the exe as resources, so
/// nothing of the page lies next to it (as LexPen's). A window serves them at https://imostra.example/ from there. A
/// debug build serves the project's own web\ folder instead, so an edit applies on a reload, without a build.
/// </summary>
static class WebFiles
{
    public const string Host = "imostra.example";
    // The same files for the panes' pages in their frames, as another site, so the browser runs a pane in a process of
    // its own (docs/plans/executed/14-PLAN-floating-panes.md 3.0; as LexPen's).
    public const string PaneHost = "imostra-panes.example";
    const string Prefix = "web\\";   // the resource names: web\app.css (Imostra.csproj)

    static readonly Assembly Assembly = typeof(WebFiles).Assembly;
    static readonly Dictionary<string, string> Names = Assembly.GetManifestResourceNames()
        .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
        .ToDictionary(n => n[Prefix.Length..].Replace('\\', '/'), n => n, StringComparer.OrdinalIgnoreCase);

#if DEBUG
    static readonly string? ProjectWeb = AppHost.FindProjectFolder(AppContext.BaseDirectory, "web");
#else
    static readonly string? ProjectWeb = null;   // readonly, not const: a const null makes every test of it a warning
#endif

    static readonly Dictionary<string, string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8", [".js"] = "text/javascript; charset=utf-8", [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8", [".svg"] = "image/svg+xml", [".png"] = "image/png",
        [".woff2"] = "font/woff2", [".woff"] = "font/woff", [".ttf"] = "font/ttf", [".mjs"] = "text/javascript; charset=utf-8",
        [".wasm"] = "application/wasm",
        [".jpg"] = "image/jpeg",   // Imostra: the shipped world map (web/map, docs/plans/executed/09-PLAN-map.md 3.7)
    };

    /// <summary>The content type of a file by its extension.</summary>
    public static string ContentType(string path) => Types.GetValueOrDefault(Path.GetExtension(path), "application/octet-stream");

    /// <summary>The paths of all the page's files, as a URL names them ("app.css").</summary>
    public static IEnumerable<string> Paths => Names.Keys;

    /// <summary>One of the page's files ("app.css"), or null when there is none.</summary>
    public static Stream? Open(string path)
    {
        path = path.TrimStart('/');
        if (ProjectWeb is not null)
        {
            // Imostra: Imostra's own files in web\, the frame's in web\frame\, both served from the page's root.
            foreach (var folder in new[] { ProjectWeb, Path.Combine(ProjectWeb, "frame") })
            {
                var file = Path.GetFullPath(Path.Combine(folder, path));
                if (file.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(file)) return File.OpenRead(file);
            }
            return null;
        }
        return Resource(path);
    }

    /// <summary>One of the page's files from the exe's resources (a release build always; the tests).</summary>
    internal static Stream? Resource(string path) =>
        Names.TryGetValue(path.TrimStart('/'), out var name) ? Assembly.GetManifestResourceStream(name) : null;

    /// <summary>
    /// The browser's own right-click menu (Back, Refresh, Save as, ...) is not Imostra's: it shows only on a text field
    /// or a selection (Cut, Copy, Paste), never with Print. False: none shown.
    /// </summary>
    /// <summary>A text field's own edit menu (menu.js fieldMenu) reads the clipboard for Paste: Imostra's pages may,
    /// without a question; nothing else is granted.</summary>
    public static void ClipboardRead(CoreWebView2PermissionRequestedEventArgs p)
    {
        if (p.PermissionKind == CoreWebView2PermissionKind.ClipboardRead && Uri.TryCreate(p.Uri, UriKind.Absolute, out var uri)
            && (uri.Host.Equals(Host, StringComparison.OrdinalIgnoreCase) || uri.Host.Equals(PaneHost, StringComparison.OrdinalIgnoreCase)))
            p.State = CoreWebView2PermissionState.Allow;
    }

    public static bool BrowserMenu(CoreWebView2ContextMenuRequestedEventArgs m)
    {
        if (!m.ContextMenuTarget.IsEditable && !m.ContextMenuTarget.HasSelection) { m.Handled = true; return false; }
        foreach (var item in m.MenuItems.Where(i => i.Name == "print").ToList()) m.MenuItems.Remove(item);
        return true;
    }

    /// <summary>Makes a WebView2 serve the page at https://imostra.example/, and the panes' pages at
    /// https://imostra-panes.example/ (the same files).</summary>
    public static void Serve(CoreWebView2 core)
    {
        // Imostra: no folder mapping in a debug build either: the page's files come from two folders (Open).
        // Imostra: all source kinds for the page's host too: the panes' frames load thumbnails from it (~media).
        core.AddWebResourceRequestedFilter($"https://{Host}/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        // All source kinds: the panes' frames run in a process of their own, and the filter without them only catches
        // the main page's requests (as LexPen found: the frame's document loaded, its scripts did not).
        core.AddWebResourceRequestedFilter($"https://{PaneHost}/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        core.WebResourceRequested += (_, e) =>
        {
            var uri = new Uri(e.Request.Uri);
            if (!uri.Host.Equals(Host, StringComparison.OrdinalIgnoreCase) && !uri.Host.Equals(PaneHost, StringComparison.OrdinalIgnoreCase)) return;
            if (Imostra.Media.MediaServer.TryServe(core, e, uri)) return;   // Imostra: thumbnails and pictures by URL
            var path = Uri.UnescapeDataString(uri.AbsolutePath);
            var stream = Open(path);
            e.Response = stream is null
                ? core.Environment.CreateWebResourceResponse(null, 404, "Not Found", "")
                : core.Environment.CreateWebResourceResponse(stream, 200, "OK", $"Content-Type: {ContentType(path)}");
        };
    }
}
