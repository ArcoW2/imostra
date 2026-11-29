using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// Whether folders are there (docs/plans/executed/07-PLAN-preload.md 3.8): a drive pulled out, a share gone, a folder deleted or
/// moved. The pages ask for the folders their panes show (<see cref="Check"/>); a pane on one that is not there keeps
/// what it showed, striped, and so does the tree's row of it. Drives coming and going are told to the pages
/// (<see cref="DriveWatch"/>), which then ask again.
/// </summary>
static class Availability
{
    /// <summary>How long one folder's check may take; longer: not known, left as the page had it. Chosen, not measured.</summary>
    const int LimitMs = 2000;

    /// <summary>For each folder on disk or a share, and every folder above it up to its drive or share: whether it is
    /// there. Below a folder not there nothing is asked (not there either); a check without an answer in time ends
    /// its path's checks (not known).</summary>
    public static async Task<JsonObject> Check(IEnumerable<string> paths)
    {
        var found = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var above = true;
            foreach (var folder in Chain(path))
            {
                if (!found.TryGetValue(folder, out var there))
                {
                    if (!above) there = false;
                    else if (await There(folder) is { } answer) there = answer;
                    else break;
                    found[folder] = there;
                }
                above = there;
            }
        }
        var result = new JsonObject();
        foreach (var (folder, there) in found) result[folder] = there;
        return result;
    }

    /// <summary>A folder and the ones above it, its drive or share first (E:\, E:\a, E:\a\b; \\server\share, ...);
    /// nothing for what is no folder on disk or a share (a shell place, a machine).</summary>
    internal static List<string> Chain(string path)
    {
        if (string.IsNullOrEmpty(path) || path.StartsWith(@"\\?\") || !Path.IsPathFullyQualified(path)) return [];
        var root = Path.GetPathRoot(path) ?? "";
        if (root.StartsWith(@"\\") && root.TrimEnd('\\')[2..].IndexOf('\\') < 0) return [];   // \\server: a machine
        var chain = new List<string> { root };
        var at = root.TrimEnd('\\');
        foreach (var part in path[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
            chain.Add(at = at + "\\" + part);
        return chain;
    }

    // There, not there, or null: no answer in time.
    static async Task<bool?> There(string folder)
    {
        if (NetworkGuard.IsNetwork(folder) && !await NetworkGuard.Reachable(folder)) return false;
        var check = Task.Run(() =>
        {
            try { return Directory.Exists(folder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
        });
        return await Task.WhenAny(check, Task.Delay(LimitMs)) == check ? check.Result : null;
    }

    /// <summary>Every window's pages check their panes' folders again (event checkAvailable; on the window's thread);
    /// `drives`: a drive came or went, This PC is read again too.</summary>
    public static void TellWindows(Imostra.Frame.AppHost app, bool drives = false)
    {
        foreach (var w in app.Windows.ToList()) w.Tell(new JsonObject { ["event"] = "checkAvailable", ["drives"] = drives });
    }

    /// <summary>Whether the drive or share of a path is there now (a picture read ahead stays while it is not).</summary>
    public static bool RootThere(string path)
    {
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root)) return true;
        if (NetworkGuard.IsNetwork(path)) return NetworkGuard.Reachable(path).GetAwaiter().GetResult();
        try { return Directory.Exists(root); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
    }
}

/// <summary>
/// Drives coming and going (a USB stick put in or pulled out, a card): Windows' WM_DEVICECHANGE for a volume, to a hidden
/// window of its own; `changed` runs on the window's thread.
/// </summary>
sealed class DriveWatch : NativeWindow
{
    static DriveWatch? watch;
    readonly Action changed;

    DriveWatch(Action changed) => this.changed = changed;

    /// <summary>Starts watching (on the window's thread, once).</summary>
    public static void Start(Action changed)
    {
        if (watch is not null) return;
        watch = new DriveWatch(changed);
        watch.CreateHandle(new CreateParams());
    }

    const int WmDeviceChange = 0x0219, DbtDeviceArrival = 0x8000, DbtDeviceRemoveComplete = 0x8004, DbtDevTypVolume = 2;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmDeviceChange && (m.WParam == DbtDeviceArrival || m.WParam == DbtDeviceRemoveComplete)
            && m.LParam != IntPtr.Zero && Marshal.ReadInt32(m.LParam, 4) == DbtDevTypVolume)
            changed();
        base.WndProc(ref m);
    }
}
