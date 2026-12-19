// From Foldex src/Shell/Archives.cs at 03600ea (plan 45, archives as folders, carried over by Imostra plan 27 3.2); plan numbers in it are Foldex's plans.
using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Microsoft.Win32;

namespace Imostra.Frame.Shell;

/// <summary>Archives as folders (docs/plans/executed/45-PLAN-archives-as-folders.md): with the setting archivesAsFolders on, an
/// archive is a virtual folder in every pane and tree. An archive is a file of an archive type (Types); Windows' shell
/// reads the types it has a folder handler for (3.2), the second reader the others (3.9). A path at or under an archive
/// is listed past the folder cache (3.4).</summary>
static class Archives
{
    /// <summary>The setting archivesAsFolders (AppHost.ConfigureCache).</summary>
    public static volatile bool On;

    /// <summary>The extensions taken as archives. Other files the shell opens as folders (a library, a saved search) are
    /// no archives; and a document that is a zip inside (docx, jar) stays a file.</summary>
    static readonly HashSet<string> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".cab", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".xz", ".txz", ".zst", ".lzma", ".z",
        ".lzh", ".lha", ".arj", ".iso", ".wim", ".cpio", ".rpm", ".deb",
    };

    static readonly ConcurrentDictionary<string, string?> shellTypes = new(StringComparer.OrdinalIgnoreCase);

    // Windows' own zip folder: the one archive folder of the shell that takes changes (3.6; looked at: items in a zip
    // can be deleted and dropped into, items in a 7z or tar through ArchiveFolder only copied).
    const string CompressedFolder = "{E88DCCE0-B7B3-11D1-A9F0-00AA0060FA31}";

    /// <summary>Whether Windows' shell opens files of this extension as a folder: the type's ProgID has a CLSID that is
    /// registered as a shell folder (CompressedFolder for zip, CABFolder, ArchiveFolder on Windows 11). Read once per
    /// extension a session.</summary>
    public static bool ShellOpens(string extension) => ShellFolderOf(extension) is not null;

    /// <summary>Whether an archive at or above a location takes changes (copy in, delete) through the shell: only a zip
    /// opened by Windows' own zip folder; any other is read-only (3.6).</summary>
    public static bool Writable(string location) => ArchiveOf(location) is { } archive
        && string.Equals(ShellFolderOf(Path.GetExtension(archive)), CompressedFolder, StringComparison.OrdinalIgnoreCase);

    // The CLSID of the shell folder that opens files of this extension, or null.
    static string? ShellFolderOf(string extension) => shellTypes.GetOrAdd(extension, ext =>
    {
        try
        {
            using var type = Registry.ClassesRoot.OpenSubKey(ext);
            if (type?.GetValue(null) is not string progId || progId.Length == 0) return null;
            using var clsid = Registry.ClassesRoot.OpenSubKey(progId + @"\CLSID");
            if (clsid?.GetValue(null) is not string id || id.Length == 0) return null;
            using var folder = Registry.ClassesRoot.OpenSubKey($@"CLSID\{id}\ShellFolder");
            return folder is null ? null : id;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return null; }
    });

    /// <summary>Whether a file of this extension can be shown as a folder: a reader opens it (3.2).</summary>
    // Imostra: a disc image (.iso) by Imostra's own reader, 7-Zip or not (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.2).
    public static bool Opens(string extension) => Types.Contains(extension)
        && (Imostra.Media.Disc.DiscImages.Opens(extension) || ShellOpens(extension) || SevenZip.Opens(extension));

    // ---------- The second reader, 7z.dll (3.9): the types the shell does not open, read-only ----------

    /// <summary>Passwords given for archives this session (3.8), by archive path; never written anywhere.</summary>
    static readonly ConcurrentDictionary<string, string> passwords = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A password for an archive read by 7z.dll, kept for the session; what was read without it forgotten.</summary>
    public static void SetPassword(string archive, string password)
    {
        passwords[archive] = password;
        read.TryRemove(archive, out _);
    }

    // What 7z.dll read of an archive, kept while the file is unchanged (a few archives): every walk into it, every
    // size and every extraction would otherwise read its index again.
    static readonly ConcurrentDictionary<string, (DateTime Stamp, List<SevenZip.Item> Items)> read = new(StringComparer.OrdinalIgnoreCase);

    static List<SevenZip.Item>? ItemsOf(string archive, out bool needsPassword)
    {
        needsPassword = false;
        var stamp = File.GetLastWriteTimeUtc(archive);
        if (read.TryGetValue(archive, out var known) && known.Stamp == stamp) return known.Items;
        // Imostra: a disc image listed by Imostra's own reader (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.2).
        var items = Imostra.Media.Disc.DiscImages.Opens(Path.GetExtension(archive)) ? Imostra.Media.Disc.DiscImages.Items(archive)
            : SevenZip.Items(archive, passwords.GetValueOrDefault(archive), out needsPassword);
        if (items is null) return null;
        if (read.Count >= 8) read.Clear();
        read[archive] = (stamp, items);
        return items;
    }

    /// <summary>A location at or in an archive read by 7z.dll, listed (3.4, 3.9): its direct items, folders made up from
    /// the paths where the archive has no entry of its own. Error "wants a password" with `needsPassword` (3.8).</summary>
    public static (JsonArray Entries, string? Error, bool NeedsPassword) ListBySevenZip(string location, bool foldersOnly, bool tree)
    {
        var archive = ArchiveOf(location)!;
        var items = ItemsOf(archive, out var needsPassword);
        if (items is null) return ([], needsPassword ? "This archive wants a password." : "7-Zip could not read this archive.", needsPassword);
        var inside = location.TrimEnd('\\').Length > archive.Length ? location.TrimEnd('\\')[(archive.Length + 1)..] : "";
        var prefix = inside.Length == 0 ? "" : inside + "\\";
        var children = new Dictionary<string, (bool Folder, SevenZip.Item? Own, bool Subs, bool Files)>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (!item.Path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || item.Path.Length == prefix.Length) continue;
            var rest = item.Path[prefix.Length..];
            var cut = rest.IndexOf('\\');
            var name = cut < 0 ? rest : rest[..cut];
            var had = children.GetValueOrDefault(name);
            if (cut < 0) children[name] = (item.Folder || had.Folder, item, had.Subs, had.Files);
            else children[name] = (true, had.Own, had.Subs || rest.IndexOf('\\', cut + 1) >= 0 || item.Folder, had.Files || !item.Folder && rest.IndexOf('\\', cut + 1) < 0);
        }
        var entries = new JsonArray();
        foreach (var (name, c) in children.OrderBy(c => c.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (foldersOnly && !c.Folder) continue;
            var entry = new JsonObject
            {
                ["id"] = Path.Combine(location.TrimEnd('\\'), name), ["name"] = name, ["folder"] = c.Folder,
                ["size"] = c.Folder ? null : (long?)c.Own?.Size,
                ["modified"] = c.Own?.Modified is DateTime m ? new DateTimeOffset(m).ToUnixTimeMilliseconds() : null,
                ["icon"] = ShellIcons.Of(name, c.Folder), ["hidden"] = false, ["link"] = false,
                ["inArchive"] = true, ["canDelete"] = false, ["canRename"] = false,
            };
            if (c.Folder && (foldersOnly || tree)) entry["subs"] = c.Subs;
            if (c.Folder && tree && !foldersOnly) entry["files"] = c.Files;
            entries.Add(entry);
        }
        return (entries, null, false);
    }

    /// <summary>The unpacked size of an item inside an archive, as its reader knows it; null when not known.</summary>
    public static double? SizeOf(string item)
    {
        if (ArchiveOf(item) is not { } archive) return null;
        if (ByShell(archive)) return ShellProps.Values([item], ["System.Size"])[item]?["System.Size"]?[1]?.GetValue<double>();
        var inside = item.TrimEnd('\\')[(archive.Length + 1)..];
        return ItemsOf(archive, out _)?.FirstOrDefault(i => i.Path.Equals(inside, StringComparison.OrdinalIgnoreCase)) is { Folder: false } found
            ? found.Size : null;
    }

    /// <summary>What Windows can copy for these items (3.6, 3.9): an item in an archive read by 7z.dll extracted first to
    /// a temp folder of its own (a folder with all it holds), its copy given; any other id as it is. Null with what
    /// failed. Kept until Imostra ends (a paste may come much later).</summary>
    public static (List<string>? Paths, string? Error) CopiesFor(IReadOnlyList<string> ids)
    {
        var paths = new List<string>();
        foreach (var id in ids)
        {
            if (ArchiveOf(id) is not { } archive || ByShell(archive) || !Inside(id)) { paths.Add(id); continue; }
            var items = ItemsOf(archive, out var wants);
            if (items is null) return (null, wants ? $"{Path.GetFileName(archive)} wants a password" : $"7-Zip could not read {Path.GetFileName(archive)}");
            var inside = id.TrimEnd('\\')[(archive.Length + 1)..];
            var dir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
            var top = Path.Combine(dir, Path.GetFileName(inside));
            var under = items.Where(i => i.Path.Equals(inside, StringComparison.OrdinalIgnoreCase)
                || i.Path.StartsWith(inside + "\\", StringComparison.OrdinalIgnoreCase)).ToList();
            if (under.Count == 0) return (null, $"{Path.GetFileName(inside)} is not in {Path.GetFileName(archive)}");
            foreach (var item in under)
            {
                var to = Path.Combine(dir, item.Path[(inside.Length - Path.GetFileName(inside).Length)..]);
                if (item.Folder) { Directory.CreateDirectory(to); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                if (!ExtractOne(archive, item.Path, to, out var needs))
                    return (null, needs ? $"{Path.GetFileName(archive)} wants a password" : $"{item.Path} could not be extracted");
            }
            if (under.All(i => i.Folder) || under.Any(i => i.Path.Length > inside.Length)) Directory.CreateDirectory(top);
            paths.Add(top);
        }
        return (paths, null);
    }

    // Imostra: one file out of an archive the shell does not read: a disc image by Imostra's own reader
    // (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.2), any other by 7z.dll.
    static bool ExtractOne(string archive, string inside, string target, out bool needsPassword)
    {
        needsPassword = false;
        return Imostra.Media.Disc.DiscImages.Opens(Path.GetExtension(archive)) ? Imostra.Media.Disc.DiscImages.Extract(archive, inside, target)
            : SevenZip.Extract(archive, inside, target, passwords.GetValueOrDefault(archive), out needsPassword);
    }

    /// <summary>Whether the item could not be extracted for want of a password, by 7z.dll (its last Extract).</summary>
    [ThreadStatic] public static bool WantedPassword;

    /// <summary>Whether this file is shown as a folder now (the setting on, an archive type that a reader opens).</summary>
    public static bool Is(FileSystemInfo info) => On && info is FileInfo && Opens(info.Extension);

    /// <summary>The archive a location is at or under (`D:\x\a.zip` for `D:\x\a.zip\docs`), or null; null too while
    /// the setting is off. Only parts with an archive's extension are looked at on disk.</summary>
    public static string? ArchiveOf(string location)
    {
        if (!On || !Path.IsPathFullyQualified(location) || location.StartsWith(@"\\?\")) return null;
        var path = location.TrimEnd('\\');
        for (var end = path.Length; end > 0; end = path.LastIndexOf('\\', end - 1))
        {
            var part = path[..end];
            if (Opens(Path.GetExtension(part)) && File.Exists(part)) return part;
            if (end <= 3) break;
        }
        return null;
    }

    /// <summary>Whether a location is at or under an archive whose types the shell reads (or not: the second reader).</summary>
    // Imostra: a disc image never (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.2).
    public static bool ByShell(string archive) => !Imostra.Media.Disc.DiscImages.Opens(Path.GetExtension(archive)) && ShellOpens(Path.GetExtension(archive));

    /// <summary>Whether a location is an item inside an archive (not the archive itself).</summary>
    public static bool Inside(string location) =>
        ArchiveOf(location) is { } archive && !archive.Equals(location.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    // ---------- A file inside an archive previewed (3.7): extracted to a temp folder of this process ----------

    /// <summary>The temp folder of this process's extractions: Temp\foldex-archive\&lt;process id&gt;.</summary>
    static string TempRoot => Path.Combine(Path.GetTempPath(), "foldex-archive", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));

    const uint FofSilent = 0x4;
    static readonly ConcurrentDictionary<string, string> extractedFor = new();   // a preview pane's extraction now
    static readonly ConcurrentQueue<string> toDelete = new();

    /// <summary>A file inside an archive copied out to a folder of its own under TempRoot, through Windows' own copy
    /// (IFileOperation, as FileOps), on the calling thread (STA); its path, or null when it could not be. Kept as
    /// the pane's extraction: the pane's earlier one is let go. Silent (`owner` zero): an item that wants a password
    /// fails, nothing asked. With `owner` (Extract with password..., 3.8): Windows' own dialogs, owned by that window,
    /// so the shell asks for the password itself.</summary>
    public static string? Extract(string item, string pane, IntPtr owner = default)
    {
        var dir = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        Release(pane);
        extractedFor[pane] = dir;
        WantedPassword = false;
        if (ArchiveOf(item) is { } archive && !ByShell(archive))
        {
            // Read by 7z.dll (3.9), with the password given this session, if any (3.8).
            var target = Path.Combine(dir, Path.GetFileName(item.TrimEnd('\\')));
            var ok = ExtractOne(archive, item.TrimEnd('\\')[(archive.Length + 1)..], target, out var wants);
            WantedPassword = wants;
            return ok ? target : null;
        }
        try
        {
            FileOps.Perform("copy", [item], dir, owner, owner == IntPtr.Zero
                ? FofSilent | Native.FofNoConfirmation | Native.FofNoConfirmMkDir | Native.FofNoErrorUi
                : Native.FofNoConfirmation | Native.FofNoConfirmMkDir, null, null);
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        var file = Path.Combine(dir, Path.GetFileName(item.TrimEnd('\\')));
        return File.Exists(file) ? file : null;
    }

    /// <summary>A preview pane's extraction let go (it shows another file, or none): deleted, now or, while a viewer
    /// still holds it, at the next try.</summary>
    public static void Release(string pane)
    {
        if (extractedFor.TryRemove(pane, out var dir)) toDelete.Enqueue(dir);
        for (var n = toDelete.Count; n > 0 && toDelete.TryDequeue(out var d); n--)
        {
            try { if (Directory.Exists(d)) Directory.Delete(d, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { toDelete.Enqueue(d); }
        }
    }

    /// <summary>The temp folders of extractions deleted: this process's at its end; at a start, those of processes
    /// that no longer run (one that ended without cleaning up).</summary>
    public static void CleanUp(bool atStart)
    {
        var all = Path.GetDirectoryName(TempRoot)!;
        if (!Directory.Exists(all)) return;
        foreach (var dir in Directory.EnumerateDirectories(all))
        {
            var mine = dir.Equals(TempRoot, StringComparison.OrdinalIgnoreCase);
            if (atStart ? mine || Running(Path.GetFileName(dir)) : !mine) continue;
            try { Directory.Delete(dir, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        static bool Running(string id)
        {
            if (!int.TryParse(id, out var pid)) return false;
            try { using var p = System.Diagnostics.Process.GetProcessById(pid); return !p.HasExited; }
            catch (ArgumentException) { return false; }
        }
    }

    /// <summary>An archive's entry as a folder: `folder` and `archive` set (its size, date and icon stay the file's);
    /// in a tree an expander without looking inside (`subs`, and `files` when the tree shows files).</summary>
    public static void Mark(JsonObject entry, bool foldersOnly, bool tree)
    {
        entry["folder"] = true;
        entry["archive"] = true;
        if (foldersOnly || tree) entry["subs"] = true;
        if (tree && !foldersOnly) entry["files"] = true;
    }
}
