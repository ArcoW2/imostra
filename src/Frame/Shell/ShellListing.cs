// From Foldex src/Shell/ShellListing.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Imostra.Frame.Shell;

/// <summary>
/// What a location holds (docs/plans/02-PLAN-ui-technology.md 3.1). A location is a parsing name: a folder on disk
/// (its path) or a shell folder ("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}" for This PC, "shell:RecycleBinFolder").
/// Folders on disk are read with .NET (fast, with size and dates); everything else as shell items. Each entry is
/// { id: its parsing name, name, folder, size, modified (ms since 1970), icon, hidden, own, link }; the page never sees a
/// PIDL. `foldersOnly` (a folder pane, plan 03 3.5) leaves files out; a junction or symbolic link to a folder is a folder,
/// marked as a link.
/// A slow location (a large Recycle Bin: the shell's own enumerator is the slow part, plan 02 3.7) is handed over in
/// batches while it is read, and stops when it is cancelled.
/// </summary>
static class ShellListing
{
    /// <summary>`Target`: the folder listed instead of the location, when the location is a link that may not be
    /// listed itself.</summary>
    public sealed record Result(JsonArray Entries, string? Error, bool Denied, long Milliseconds, string Kind, long IconMs = 0,
        bool Cancelled = false, string? Target = null);

    /// <summary>Lists a location. `batch` gets the entries read so far every few hundred milliseconds (on this thread);
    /// the result holds the rest.</summary>
    public static Result List(string location, Action<JsonArray>? batch = null, CancellationToken cancel = default,
        bool foldersOnly = false, bool tree = false)
    {
        var clock = Stopwatch.StartNew();
        var batcher = new Batcher(batch);
        try
        {
            // At or in an archive Windows' shell does not open: read by 7z.dll (docs/plans/executed/45-PLAN-archives-as-folders.md 3.9).
            if (Archives.ArchiveOf(location) is { } archive && !Archives.ByShell(archive))
            {
                var (entries, error, password) = Archives.ListBySevenZip(location, foldersOnly, tree);
                return new Result(entries, error, false, clock.ElapsedMilliseconds, password ? "password" : "7-zip");
            }
            if (Path.IsPathFullyQualified(location) && Directory.Exists(location))
            {
                var icons = new Stopwatch();
                string? target = null;
                try { ListFolder(location, icons, batcher, cancel, foldersOnly, tree); }
                catch (UnauthorizedAccessException) when (LinkTarget(location) is string to)
                {
                    // A compatibility link such as C:\Documents and Settings denies listing to everyone, administrators
                    // included; its target is the folder meant (docs/plans/executed/05-PLAN-elevation.md 3.1).
                    target = to;
                    ListFolder(to, icons, batcher, cancel, foldersOnly, tree);
                }
                return new Result(batcher.Rest, null, false, clock.ElapsedMilliseconds, "disk", icons.ElapsedMilliseconds,
                    cancel.IsCancellationRequested, target);
            }
            // Imostra: a media server refuses a folder seen for the first time (E_INVALIDARG, "Value does not fall within the
            // expected range") and lists it a moment later: tried again after ShellRetryMs, while nothing of it is out yet.
            for (var attempt = 1; ; attempt++)
                try
                {
                    ListShell(location, batcher, cancel, foldersOnly, tree);
                    break;
                }
                catch (ArgumentException) when (attempt < ShellTries && !batcher.Started && !cancel.IsCancellationRequested)
                {
                    Thread.Sleep(ShellRetryMs);
                }
            return new Result(batcher.Rest, null, false, clock.ElapsedMilliseconds, "shell", 0, cancel.IsCancellationRequested);
        }
        catch (UnauthorizedAccessException ex) { return new Result(batcher.Rest, ex.Message, true, clock.ElapsedMilliseconds, "disk"); }
        catch (Exception ex) when (ex is IOException or COMException or ArgumentException)
        {
            return new Result(batcher.Rest, ex.Message, ex.HResult == unchecked((int)0x80070005), clock.ElapsedMilliseconds, "shell");
        }
    }

    // Imostra: a shell listing refused (E_INVALIDARG) tried again: this often, this long apart [chosen, not measured].
    const int ShellTries = 3, ShellRetryMs = 100;

    // Collects entries and hands them over in batches, by time, so a fast folder goes in one piece and a slow one
    // shows as it comes.
    internal sealed class Batcher(Action<JsonArray>? batch)
    {
        const int EveryMs = 250;
        readonly Stopwatch since = Stopwatch.StartNew();

        public JsonArray Rest { get; private set; } = [];
        public bool Started { get; private set; }   // Imostra: an entry added (a listing tried again would repeat it)

        public void Add(JsonObject entry)
        {
            Started = true;
            Rest.Add(entry);
            if (batch is null || since.ElapsedMilliseconds < EveryMs) return;
            batch(Rest);
            Rest = [];
            since.Restart();
        }
    }

    /// <summary>The folder a junction or symbolic link finally points to, or null when the path is no link.</summary>
    internal static string? LinkTarget(string path)
    {
        try
        {
            var dir = new DirectoryInfo(path);
            if ((dir.Attributes & FileAttributes.ReparsePoint) == 0) return null;
            return dir.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Where a folder really is: each link on its way replaced by the folder it points to
    /// (D:\king_trunk\king_trunk\Databases, king_trunk a link to D:\king_trunk: D:\king_trunk\Databases).</summary>
    internal static string RealPath(string path)
    {
        var full = Path.GetFullPath(path).TrimEnd('\\');
        var root = Path.GetPathRoot(full) ?? "";
        var real = root.TrimEnd('\\');
        foreach (var part in full[root.Length..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            real = real + "\\" + part;
            if (LinkTarget(real) is { } to) real = to.TrimEnd('\\');
        }
        return real.Length == 0 ? full : real;
    }

    /// <summary>Whether `folder` is `above` itself or a folder in it (paths as RealPath gives them).</summary>
    internal static bool InOrSame(string folder, string above) =>
        folder.Equals(above, StringComparison.OrdinalIgnoreCase) || folder.StartsWith(above + "\\", StringComparison.OrdinalIgnoreCase);

    static readonly EnumerationOptions All = new()
    {
        IgnoreInaccessible = false, AttributesToSkip = 0, RecurseSubdirectories = false, ReturnSpecialDirectories = false,
    };

    // `tree`: a tree's listing (plan 18), whose folders say whether they have subfolders and, with files shown, files
    // (for their expanders); a list of folders only says so too, as before.
    static void ListFolder(string path, Stopwatch icons, Batcher batcher, CancellationToken cancel, bool foldersOnly, bool tree)
    {
        var dir = new DirectoryInfo(path);
        foreach (var info in foldersOnly && !Archives.On ? dir.EnumerateDirectories("*", All) : dir.EnumerateFileSystemInfos("*", All))
        {
            if (cancel.IsCancellationRequested) return;
            var folder = (info.Attributes & FileAttributes.Directory) != 0;
            var archive = Archives.Is(info);
            if (foldersOnly && !folder && !archive) continue;
            var entry = DiskEntry(info, icons);
            if (archive) Archives.Mark(entry, foldersOnly, tree);
            if (folder && (foldersOnly || tree))
            {
                var (subs, files) = Contents(info.FullName, tree && !foldersOnly);
                entry["subs"] = subs;
                if (tree && !foldersOnly) entry["files"] = files;
            }
            batcher.Add(entry);
        }
    }

    /// <summary>A file or folder on disk as a listing gives it, with the own columns.</summary>
    internal static JsonObject DiskEntry(FileSystemInfo info, Stopwatch? icons = null)
    {
        var folder = (info.Attributes & FileAttributes.Directory) != 0;
        icons?.Start();
        var icon = ShellIcons.Of(info.FullName, folder);
        icons?.Stop();
        var entry = new JsonObject
        {
            ["id"] = info.FullName,
            ["name"] = info.Name,
            ["folder"] = folder,
            ["size"] = folder ? null : ((FileInfo)info).Length,
            ["modified"] = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds(),
            ["icon"] = icon,
            ["hidden"] = (info.Attributes & FileAttributes.Hidden) != 0,
            ["own"] = !folder && ShellIcons.HasOwn(info.FullName),
            ["link"] = (info.Attributes & FileAttributes.ReparsePoint) != 0,
        };
        OwnColumns(entry, info, folder);
        return entry;
    }

    /// <summary>Entries for items named by their parsing names (a scrap, docs/plans/executed/06-PLAN-search-and-scrap.md 3.1): a
    /// file or folder on disk as a listing gives it, another item as Describe does; an item that is not there (any
    /// more) is left out.</summary>
    public static JsonArray Entries(IEnumerable<string> ids)
    {
        var entries = new JsonArray();
        foreach (var id in ids)
        {
            if (!Path.IsPathFullyQualified(id))
            {
                foreach (var e in Describe([id])) entries.Add(e!.DeepClone());
                continue;
            }
            try
            {
                FileSystemInfo info = Directory.Exists(id) ? new DirectoryInfo(id) : new FileInfo(id);
                if (!info.Exists) continue;
                var entry = DiskEntry(info);
                if (Archives.Is(info)) Archives.Mark(entry, false, false);
                entries.Add(entry);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return entries;
    }

    /// <summary>The own columns of plan 11 3.1 that the listing reads anyway: created, accessed, the attributes as
    /// letters, the extension, the shell's type name, a link's target, and the folder it is in.</summary>
    static void OwnColumns(JsonObject entry, FileSystemInfo info, bool folder)
    {
        entry["created"] = new DateTimeOffset(info.CreationTimeUtc).ToUnixTimeMilliseconds();
        entry["accessed"] = new DateTimeOffset(info.LastAccessTimeUtc).ToUnixTimeMilliseconds();
        entry["attributes"] = Attributes(info.Attributes);
        entry["ext"] = folder ? "" : info.Extension.TrimStart('.');
        entry["type"] = TypeName(folder ? null : info.Extension);
        entry["path"] = Path.GetDirectoryName(info.FullName.TrimEnd('\\'));
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            try { entry["target"] = info.LinkTarget; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Attributes as letters, as Explorer's column: R H S A, then C (compressed), E (encrypted), L (a link),
    /// O (offline).</summary>
    public static string Attributes(FileAttributes a) => string.Concat(
        (a & FileAttributes.ReadOnly) != 0 ? "R" : "", (a & FileAttributes.Hidden) != 0 ? "H" : "",
        (a & FileAttributes.System) != 0 ? "S" : "", (a & FileAttributes.Archive) != 0 ? "A" : "",
        (a & FileAttributes.Compressed) != 0 ? "C" : "", (a & FileAttributes.Encrypted) != 0 ? "E" : "",
        (a & FileAttributes.ReparsePoint) != 0 ? "L" : "", (a & FileAttributes.Offline) != 0 ? "O" : "");

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> typeNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The shell's type name of an extension ("Text Document"); null: a folder ("File folder"). Asked once per
    /// extension.</summary>
    public static string TypeName(string? extension) => typeNames.GetOrAdd(extension ?? "\\", ext =>
    {
        var info = new ShFileInfo();
        var folder = ext == "\\";
        Native.SHGetFileInfo(folder ? "folder" : "x" + ext, folder ? Native.FileAttributeDirectory : Native.FileAttributeNormal,
            ref info, (uint)Marshal.SizeOf<ShFileInfo>(), Native.ShgfiTypeName | Native.ShgfiUseFileAttributes);
        return info.szTypeName ?? "";
    });

    /// <summary>For a tree's expander: whether a folder has subfolders and (`files`) files, each true, "hidden" (only
    /// hidden ones) or false, read in one pass that stops once both are settled. A link that refuses its own listing
    /// (C:\Documents and Settings) answers for the folder it opens (its target); otherwise unknown (no access) counts as
    /// true, so the folder can still be opened and show why not.</summary>
    internal static (JsonNode Subs, JsonNode? Files) Contents(string path, bool files)
    {
        try
        {
            bool subVisible = false, subHidden = false, fileVisible = false, fileHidden = false;
            var dir = new DirectoryInfo(path);
            foreach (var item in files ? dir.EnumerateFileSystemInfos("*", All) : dir.EnumerateDirectories("*", All))
            {
                var hidden = (item.Attributes & FileAttributes.Hidden) != 0;
                if ((item.Attributes & FileAttributes.Directory) != 0)
                {
                    if (hidden) subHidden = true;
                    else subVisible = true;
                }
                else if (hidden) fileHidden = true;
                else fileVisible = true;
                if (subVisible && (fileVisible || !files)) break;
            }
            JsonNode Mark(bool visible, bool hiddenOnly) => visible ? true : hiddenOnly ? "hidden" : false;
            return (Mark(subVisible, subHidden), files ? Mark(fileVisible, fileHidden) : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return LinkTarget(path) is { } target && !target.Equals(path, StringComparison.OrdinalIgnoreCase)
                ? Contents(target, files) : (true, files ? true : null);
        }
    }

    // Imostra: Network, a place in it or a machine (PlaceCache), or a media server (This PC\uuid:..., Network's SSDP
    // devices).
    static bool Remote(string location) => PlaceCache.Handles(location) || location.Contains(@"\uuid:", StringComparison.OrdinalIgnoreCase)
        || location.Contains("//uuid:", StringComparison.OrdinalIgnoreCase);

    static void ListShell(string location, Batcher batcher, CancellationToken cancel, bool foldersOnly, bool tree)
    {
        var parent = Native.Item(location);
        var hr = parent.BindToHandler(IntPtr.Zero, Native.BhidEnumItems, Native.IidIEnumShellItems, out var ptr);
        if (hr < 0) Marshal.ThrowExceptionForHR(hr);
        var items = (IEnumShellItems)Marshal.GetObjectForIUnknown(ptr);
        Marshal.Release(ptr);
        Dictionary<string, Imostra.Media.MediaServers.Item>? served = null;   // Imostra: a media server's items (plan 22)
        var inArchive = Archives.ArchiveOf(location) is not null;   // its items previewed from a copy (plan 45 3.7)
        while (!cancel.IsCancellationRequested && items.Next(1, out var item, out var fetched) == 0 && fetched == 1)
        {
            item.GetAttributes(Native.SfgaoFolder | Native.SfgaoFileSystem | Native.SfgaoStream | Native.SfgaoHidden | Native.SfgaoLink
                | (foldersOnly || tree ? Native.SfgaoHasSubfolder : 0) | (inArchive ? Native.SfgaoCanRename | Native.SfgaoCanDelete : 0), out var attrs);
            // A zip file is a folder and a stream to the shell: Imostra shows it as a file.
            var folder = (attrs & Native.SfgaoFolder) != 0 && (attrs & Native.SfgaoStream) == 0;
            if (foldersOnly && !folder)
            {
                Marshal.ReleaseComObject(item);
                continue;
            }
            long? size = null;
            long? modified = null;
            FileSystemInfo? fsInfo = null;
            if ((attrs & Native.SfgaoFileSystem) != 0)
                try
                {
                    var fsPath = Native.DisplayName(item, Sigdn.FileSysPath);
                    var info = folder ? (FileSystemInfo)new DirectoryInfo(fsPath) : new FileInfo(fsPath);
                    if (info.Exists)
                    {
                        if (info is FileInfo f) size = f.Length;
                        modified = new DateTimeOffset(info.LastWriteTimeUtc).ToUnixTimeMilliseconds();
                        fsInfo = info;
                    }
                }
                catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException) { }
            var entry = new JsonObject
            {
                ["id"] = Native.IdOf(item),
                ["name"] = Native.DisplayName(item, Sigdn.NormalDisplay),
                ["folder"] = folder,
                ["size"] = size,
                ["modified"] = modified,
                ["icon"] = ShellIcons.Of(item),
                ["hidden"] = (attrs & Native.SfgaoHidden) != 0,
                ["link"] = (attrs & Native.SfgaoLink) != 0,
                // Imostra: a folder on the network or of a media server whose provider does not say it has subfolders may
                // still have them (a media server answers so before it was browsed): "maybe" (the tree's expander faint).
                ["subs"] = folder && (foldersOnly || tree)
                    ? (attrs & Native.SfgaoHasSubfolder) != 0 ? (JsonNode)true : fsInfo is null && Remote(location) ? "maybe" : false
                    : null,
                // Whether a shell folder has files is not known without listing it: it may, so it gets an expander.
                ["files"] = folder && tree && !foldersOnly ? true : null,
            };
            if (inArchive)
            {
                // An item in an archive: its unpacked size and date as the shell has them (plan 45 6.6).
                entry["inArchive"] = true;
                // What the shell lets be done with it (3.6): a zip's items deleted, not renamed; a 7z's neither.
                entry["canDelete"] = (attrs & Native.SfgaoCanDelete) != 0;
                entry["canRename"] = (attrs & Native.SfgaoCanRename) != 0;
                var id0 = entry["id"]!.GetValue<string>();
                if (ShellProps.Values([id0], ["System.Size", "System.DateModified"])[id0] is JsonObject props)
                {
                    if (!folder && props["System.Size"]?[1]?.GetValue<double>() is double bytes) entry["size"] = (long)bytes;
                    if (props["System.DateModified"]?[1]?.GetValue<double>() is double ms) entry["modified"] = (long)ms;
                }
            }
            // A drive in This PC: its total and free size (plan 11 3.1); a file system item: the own columns.
            var id = entry["id"]!.GetValue<string>();
            if (id.Length == 3 && id[1] == ':' && id[2] == '\\')
                try
                {
                    var drive = new DriveInfo(id);
                    if (drive.IsReady)
                    {
                        entry["total"] = drive.TotalSize;
                        entry["free"] = drive.AvailableFreeSpace;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            else if (fsInfo is not null) OwnColumns(entry, fsInfo, folder);
            // Imostra: a media server's item: what it is and where the server serves it (docs/plans/executed/22-PLAN-media-server.md).
            else if (!folder && fsInfo is null) Imostra.Media.MediaServers.Describe(location, item, entry, ref served, cancel);
            batcher.Add(entry);
            Marshal.ReleaseComObject(item);
        }
        Marshal.ReleaseComObject(items);
        Marshal.ReleaseComObject(parent);
    }

    /// <summary>Entries for single items (the top of a folder pane's tree: This PC, the user's folder, Network, the
    /// Recycle Bin), as a listing gives them.</summary>
    public static JsonArray Describe(IEnumerable<string> ids)
    {
        var entries = new JsonArray();
        foreach (var id in ids)
            try
            {
                var item = Native.Item(id);
                item.GetAttributes(Native.SfgaoFolder | Native.SfgaoStream, out var attrs);
                entries.Add(new JsonObject
                {
                    ["id"] = id,
                    ["name"] = Native.DisplayName(item, Sigdn.NormalDisplay),
                    ["folder"] = (attrs & Native.SfgaoFolder) != 0 && (attrs & Native.SfgaoStream) == 0,
                    ["icon"] = ShellIcons.Of(item),
                });
                Marshal.ReleaseComObject(item);
            }
            catch (Exception ex) when (ex is COMException or ArgumentException or IOException or UnauthorizedAccessException) { }   // not on this PC
        return entries;
    }

    /// <summary>The name a location is shown by ("This PC", "Recycle Bin", or the folder's own name).</summary>
    public static string NameOf(string location)
    {
        if (Archives.ArchiveOf(location) is { } archive && !Archives.ByShell(archive)) return Path.GetFileName(location.TrimEnd('\\'));   // 3.9
        try { return Native.DisplayName(Native.Item(location), Sigdn.NormalDisplay); }
        catch (Exception ex) when (ex is COMException or ArgumentException or IOException or UnauthorizedAccessException) { return location; }
    }
}
