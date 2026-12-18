using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// A file opened from Explorer in full screen, and a folder from Explorer's menu (docs/plans/executed/23-PLAN-open-from-explorer.md
/// 3.5 - 3.11). Full screen opens alone, without a main window: the file shows at once, its folder is listed in the
/// background and handed on in the order of the Explorer window it came from, else in Imostra's order (a window that
/// follows: its pane's; none: by name). Enter shows the target window on the file shown last; Escape shows nothing.
/// </summary>
static class ExplorerShow
{
    static FullScreenForm? screen;
    static MainForm? following;
    static string folder = "";
    static int asks;
    static bool explorerOrder;   // the order came from Explorer's window: a following pane's does not change it
    static List<string>? shownOrder;   // that order

    /// <summary>Full screen from Explorer is shown now.</summary>
    public static bool Showing => screen is { IsDisposed: false, Visible: true };

    public static async void Open(AppHost app, string path)
    {
        var ask = ++asks;
        // The window in front now is the one the start came from (Explorer's, when it was): asked before Imostra's own
        // window takes the front.
        var front = GetForegroundWindow();
        folder = Path.GetDirectoryName(path) ?? "";
        screen ??= new FullScreenForm(app, null, _ => { });
        following = null;
        explorerOrder = false;
        shownOrder = null;
        var changed = await Task.Run(() => { try { return new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeMilliseconds(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return 0L; } });
        if (ask != asks) return;
        // An own extension Automatic has not found yet: found first, so the file shows as what it is (3.8).
        if (MediaTypes.List.Own.TryGetValue(Path.GetExtension(path), out var own) && own.Kind == "auto" && own.Found is null
            && await Task.Run(() => FileTypeOps.FindKind(path)))
            FileTypeOps.TellKinds(app);
        if (ask != asks) return;
        screen.Open(new JsonArray(Item(path, changed)), 0, "explorer", _ => { });
        var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
        if (ask != asks) return;
        if (values?["explorerFollow"]?.GetValue<bool>() == true)
        {
            following = app.ExplorerTarget(ProjectId(values), folder, openIfNone: ProjectId(values) > 0, out _);
            following?.Tell(new JsonObject { ["event"] = "explorerFocus", ["folder"] = folder, ["id"] = path, ["order"] = true });
            screen.Activate();   // a window opened for it comes behind full screen
        }
        // The default grouping set's stacks (docs/plans/executed/26-PLAN-grouping-sets.md 3.9); a following pane's replace them
        // (PaneOrder).
        var list = await Task.Run(() => List(folder, path,
            Groupings.SetOf(Groupings.Load(AppHost.DataDir, Path.Combine(AppHost.DefaultsDir, Groupings.Name)), null)));
        var order = await (IsExplorer(front) ? StaWorker.Once("explorerOrder", () => ExplorerOrder.Of(front, folder)) : Task.FromResult<List<string>?>(null));
        if (ask != asks || list is null) return;
        if (order is { Count: > 0 })
        {
            var at = order.Select((p, i) => (p, i)).ToDictionary(t => t.p, t => t.i, StringComparer.OrdinalIgnoreCase);
            list = [.. list.OrderBy(x => at.TryGetValue(x.Path, out var i) ? i : int.MaxValue)];
            explorerOrder = true;
            shownOrder = order;
        }
        screen.Relist(new JsonArray([.. list.Select(Item)]), path);
    }

    /// <summary>A folder from Explorer's menu (3.5): in the target window, its pane there, brought to the front.</summary>
    public static async void OpenFolder(AppHost app, string path)
    {
        var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
        var target = app.ExplorerTarget(ProjectId(values), path, openIfNone: true, out var opened);
        if (target is null) return;
        if (!opened) target.Show([path]);
        AppHost.BringToFront(target);
    }

    /// <summary>A file shown in full screen: the window following it moves its cursor there (3.10).</summary>
    public static void Seen(string id)
    {
        if (following is { IsDisposed: false } w) w.Tell(new JsonObject { ["event"] = "explorerFocus", ["folder"] = folder, ["id"] = id });
    }

    /// <summary>A following pane's steps (Imostra's order, 3.9; its stacks, bursts too when it groups them, plan 25 3.1):
    /// its grouping always, its order when Explorer's was not found.</summary>
    public static void PaneOrder(JsonArray items)
    {
        if (screen is not { IsDisposed: false, Visible: true }) return;
        var steps = new List<Step>();
        foreach (var x in items.OfType<JsonObject>())
            if (Of(x) is var (id, changed) && string.Equals(Path.GetDirectoryName(id), folder, StringComparison.OrdinalIgnoreCase))
                steps.Add(new Step(id, changed, [.. (x["stack"] as JsonArray ?? []).OfType<JsonObject>().Select(Of).OfType<(string, long)>()], x["burst"]?.GetValue<bool>() == true));
        if (steps.Count == 0) return;
        if (explorerOrder && shownOrder is { } order)
        {
            // Explorer's order kept: the pane's steps placed by their face's place in Explorer's window.
            var at = order.Select((p, i) => (p, i)).ToDictionary(t => t.p, t => t.i, StringComparer.OrdinalIgnoreCase);
            steps = [.. steps.OrderBy(x => at.TryGetValue(x.Path, out var i) ? i : int.MaxValue)];
        }
        screen.Relist(new JsonArray([.. steps.Select(Item)]), "");

        static (string, long)? Of(JsonObject x) => x["id"]?.GetValue<string>() is { } id
            ? (id, x["changed"] is JsonValue c && c.TryGetValue<double>(out var ms) ? (long)ms : 0) : null;
    }

    /// <summary>Full screen closed (3.11): Enter shows the target window on the file shown last; Escape (and Alt+F4)
    /// nothing, and Imostra ends when it has no window.</summary>
    public static async void Closed(AppHost app, string? how, string? id)
    {
        asks++;   // a listing still going is not wanted any more
        var followed = following;
        following = null;
        if (how != "enter" || id is null)
        {
            app.ExitIfNoWindow();
            return;
        }
        var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
        var target = followed is { IsDisposed: false } ? followed : app.ExplorerTarget(ProjectId(values), folder, openIfNone: true, out _);
        if (target is null) { app.ExitIfNoWindow(); return; }
        // A picture behind a stack's face: its group shown too (plan 25 3.4).
        target.Tell(new JsonObject { ["event"] = "explorerFocus", ["folder"] = folder, ["id"] = id, ["enter"] = true });
        AppHost.BringToFront(target);
        target.Activate();
    }

    static int ProjectId(JsonNode? values) =>
        values?["explorerProject"] is JsonValue v && v.TryGetValue<double>(out var d) ? (int)d : 0;

    /// <summary>A step: a file, and the pictures behind it when it is a stack's face (plan 25 3.1).</summary>
    internal sealed record Step(string Path, long Changed, List<(string Path, long Changed)> Stack, bool Burst = false);

    static JsonObject Item(string path, long changed)
    {
        var kind = MediaTypes.Of(path) switch { MediaTypes.Kind.Video => "video", MediaTypes.Kind.Audio => "audio", _ => "image" };
        return new JsonObject { ["id"] = path, ["kind"] = kind, ["changed"] = changed };
    }

    static JsonObject Item(Step step)
    {
        var item = Item(step.Path, step.Changed);
        if (step.Stack.Count > 0) item["stack"] = new JsonArray([.. step.Stack.Select(x => Item(x.Path, x.Changed))]);
        if (step.Burst) item["burst"] = true;
        return item;
    }

    /// <summary>The folder's steps (3.9), as a media pane shows them: every picture, video and sound whose group (the
    /// files of one name) has one with its extension shown; the files a grouping of `set` puts behind a face not steps
    /// of their own but its stack (docs/plans/executed/26-PLAN-grouping-sets.md 3.9; plan 25 3.1); the file opened always, in its
    /// face's stack when it is behind one. By name, as numbers count (Explorer's and Imostra's default). Bursts are the
    /// following pane's (PaneOrder): a pane groups them only when its burst switch is on.</summary>
    internal static List<Step>? List(string folder, string opened, System.Text.Json.Nodes.JsonObject? set)
    {
        List<FileInfo> files;
        try
        {
            if (NetworkGuard.IsNetwork(folder) && !NetworkGuard.Reachable(folder).GetAwaiter().GetResult()) return null;
            files = [.. new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System })];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        return Steps(files.Select(f => (f.FullName, new DateTimeOffset(f.LastWriteTimeUtc).ToUnixTimeMilliseconds())), opened, set, MediaTypes.Of, MediaTypes.Hidden);
    }

    /// <summary><see cref="List"/> without the disk, for the tests.</summary>
    internal static List<Step> Steps(IEnumerable<(string Path, long Changed)> files, string opened, System.Text.Json.Nodes.JsonObject? set,
        Func<string, MediaTypes.Kind> kindOf, IReadOnlySet<string> hidden)
    {
        // The media files of the groups with an extension shown, and the file opened.
        var media = new List<(string Path, long Changed)>();
        foreach (var group in files.GroupBy(f => Path.GetFileNameWithoutExtension(f.Path), StringComparer.OrdinalIgnoreCase))
        {
            var mine = group.Where(f => kindOf(f.Path) != MediaTypes.Kind.None).ToList();
            var shown = mine.Any(f => !hidden.Contains(Path.GetExtension(f.Path)));
            media.AddRange(mine.Where(f => shown || string.Equals(f.Path, opened, StringComparison.OrdinalIgnoreCase)));
        }
        media.Sort((a, b) => StrCmpLogicalW(Path.GetFileName(a.Path), Path.GetFileName(b.Path)));
        var changed = media.ToDictionary(f => f.Path, f => f.Changed, StringComparer.OrdinalIgnoreCase);
        var stacks = Groupings.Stacks(set, [.. media.Select(f => f.Path)], (_, _) => null, bursts: false);
        var behind = stacks.SelectMany(st => st.Behind).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var byFace = stacks.ToDictionary(st => st.Face, StringComparer.OrdinalIgnoreCase);
        var steps = new List<Step>();
        foreach (var f in media)
        {
            if (behind.Contains(f.Path)) continue;
            var stack = byFace.TryGetValue(f.Path, out var st) ? st.Behind.Select(b => (b, changed[b])).ToList() : [];
            steps.Add(new Step(f.Path, f.Changed, stack, st?.Shots > 0));
        }
        return steps;
    }

    static readonly Comparer<string> Logical = Comparer<string>.Create((a, b) => StrCmpLogicalW(a, b));

    static bool IsExplorer(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return false;
        var name = new System.Text.StringBuilder(64);
        return GetClassName(hwnd, name, name.Capacity) > 0 && name.ToString() is "CabinetWClass" or "ExploreWClass";
    }

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int size);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int StrCmpLogicalW(string a, string b);
}

/// <summary>
/// The order an Explorer window shows its folder in (docs/plans/executed/23-PLAN-open-from-explorer.md 3.9): its window among
/// Explorer's (ShellWindows, by its handle), its view (IShellBrowser, IFolderView), the items in the order shown
/// (SVGIO_FLAG_VIEWORDER). On an STA thread.
/// </summary>
static class ExplorerOrder
{
    public static List<string>? Of(IntPtr hwnd, string folder)
    {
        object? windows = null;
        try
        {
            windows = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"))!);
            dynamic all = windows!;
            int count = all.Count;
            for (var i = 0; i < count; i++)
            {
                object? window = null;
                try
                {
                    window = all.Item(i);
                    if (window is null) continue;
                    dynamic w = window;
                    if ((IntPtr)(long)w.HWND != hwnd) continue;
                    var items = ViewOrder(window);
                    if (items is null || items.Count == 0) return null;
                    // The window shows the file's folder (a search, a library: another order, not used).
                    return items.All(p => string.Equals(Path.GetDirectoryName(p), folder, StringComparison.OrdinalIgnoreCase)) ? items : null;
                }
                catch (Exception ex) when (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
                finally { if (window is not null && Marshal.IsComObject(window)) Marshal.ReleaseComObject(window); }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        finally { if (windows is not null && Marshal.IsComObject(windows)) Marshal.ReleaseComObject(windows); }
        return null;
    }

    static List<string>? ViewOrder(object window)
    {
        if (window is not IServiceProvider provider) return null;
        var topLevel = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");   // SID_STopLevelBrowser
        var browserId = typeof(IShellBrowser).GUID;
        if (provider.QueryService(ref topLevel, ref browserId, out var browserPtr) < 0 || browserPtr == IntPtr.Zero) return null;
        var browser = (IShellBrowser)Marshal.GetObjectForIUnknown(browserPtr);
        Marshal.Release(browserPtr);
        try
        {
            if (browser.QueryActiveShellView(out var viewPtr) < 0 || viewPtr == IntPtr.Zero) return null;
            var view = Marshal.GetObjectForIUnknown(viewPtr);
            Marshal.Release(viewPtr);
            try
            {
                if (view is not IFolderView folderView) return null;
                var arrayId = typeof(IShellItemArray).GUID;
                if (folderView.Items(0x2 /* SVGIO_ALLVIEW */ | 0x80000000 /* SVGIO_FLAG_VIEWORDER */, ref arrayId, out var arrayPtr) < 0 || arrayPtr == IntPtr.Zero) return null;
                var array = (IShellItemArray)Marshal.GetObjectForIUnknown(arrayPtr);
                Marshal.Release(arrayPtr);
                try
                {
                    array.GetCount(out var n);
                    var list = new List<string>((int)n);
                    for (uint k = 0; k < n; k++)
                    {
                        array.GetItemAt(k, out var item);
                        try
                        {
                            item.GetDisplayName(Sigdn.FileSysPath, out var name);
                            if (name == IntPtr.Zero) continue;
                            list.Add(Marshal.PtrToStringUni(name)!);
                            Marshal.FreeCoTaskMem(name);
                        }
                        catch (Exception ex) when (ex is COMException or ArgumentException) { }   // no path (a virtual item)
                        finally { Marshal.ReleaseComObject(item); }
                    }
                    return list;
                }
                finally { Marshal.ReleaseComObject(array); }
            }
            finally { Marshal.ReleaseComObject(view); }
        }
        finally { Marshal.ReleaseComObject(browser); }
    }

    [ComImport, Guid("6d5140c1-7436-11ce-8034-00aa006009fa"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider
    {
        [PreserveSig] int QueryService(ref Guid service, ref Guid riid, out IntPtr obj);
    }

    // IOleWindow's methods, then IShellBrowser's before QueryActiveShellView, in their order (never called).
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellBrowser
    {
        void GetWindow(); void ContextSensitiveHelp();
        void InsertMenusSB(); void SetMenuSB(); void RemoveMenusSB(); void SetStatusTextSB(); void EnableModelessSB();
        void TranslateAcceleratorSB(); void BrowseObject(); void GetViewStateStream(); void GetControlWindow(); void SendControlMsg();
        [PreserveSig] int QueryActiveShellView(out IntPtr view);
    }

    // IFolderView's methods before Items, in their order (never called).
    [ComImport, Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFolderView
    {
        void GetCurrentViewMode(); void SetCurrentViewMode(); void GetFolder(); void Item(); void ItemCount();
        [PreserveSig] int Items(uint flags, ref Guid riid, out IntPtr items);
    }
}
