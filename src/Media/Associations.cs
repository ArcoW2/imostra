using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Imostra.Media;

/// <summary>
/// Which extensions Explorer opens in Imostra, and "Open with Imostra" on folders (docs/plans/executed/23-PLAN-open-from-explorer.md
/// 3.4, 3.5), as LexPen's FileTypes and ExplorerMenu (..\LexPen\src\FileTypes.cs, ExplorerMenu.cs): registered for the
/// current user only (HKCU\Software\Classes, no admin), with Imostra listed under Settings > Apps > Default apps. A choice
/// of yours for another app (Explorer's UserChoice, which only Windows may write) is removed for an extension given to
/// Imostra, so Windows falls back to Imostra; what Windows still keeps elsewhere the caller names. Registry paths below
/// IMOSTRA_REGISTRY_ROOT for the tests (its parent stands for HKCU\Software).
/// </summary>
static class Associations
{
    const string Prefix = "Imostra.";
    const string FolderVerb = "Imostra.Open";

    internal static string Classes => Environment.GetEnvironmentVariable("IMOSTRA_REGISTRY_ROOT") is { Length: > 0 } root ? root : @"Software\Classes";
    internal static string Software => Classes.EndsWith(@"\Classes", StringComparison.OrdinalIgnoreCase) ? Classes[..^@"\Classes".Length] : @"Software";
    static string Capabilities => $@"{Software}\Imostra\Capabilities";
    static string RegisteredApplications => $@"{Software}\RegisteredApplications";
    static string FileExts => Environment.GetEnvironmentVariable("IMOSTRA_REGISTRY_ROOT") is { Length: > 0 }
        ? $@"{Software}\FileExts" : @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";

    /// <summary>Imostra's file type for a kind (image, raw, video, audio; auto or anything else: Media).</summary>
    public static string TypeOf(string kind) => Prefix + kind switch
    {
        "image" => "Picture", "raw" => "Raw", "video" => "Video", "audio" => "Sound", _ => "Media",
    };

    static string NameOf(string kind) => kind switch
    {
        "image" => "Picture", "raw" => "RAW picture", "video" => "Video", "audio" => "Sound", _ => "Media file",
    };

    /// <summary>The extensions Imostra opens now, as its Capabilities list them (also an own extension no longer in the
    /// list).</summary>
    public static HashSet<string> Registered()
    {
        using var associations = Registry.CurrentUser.OpenSubKey($@"{Capabilities}\FileAssociations");
        return new HashSet<string>(associations?.GetValueNames() ?? [], StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Gives Imostra (the exe <paramref name="exe"/>) the extensions of <paramref name="open"/> (extension ->
    /// kind), each with its file type, and takes Imostra off every other extension it had.</summary>
    public static void Apply(string exe, IReadOnlyDictionary<string, string> open)
    {
        foreach (var extension in Registered().Where(e => !open.ContainsKey(e))) TakeOff(extension);
        if (open.Count == 0)   // none: Imostra no longer listed under Default apps either
        {
            Registry.CurrentUser.DeleteSubKeyTree($@"{Software}\Imostra\Capabilities", throwOnMissingSubKey: false);
            using (var registered = Registry.CurrentUser.OpenSubKey(RegisteredApplications, writable: true))
                registered?.DeleteValue("Imostra", throwOnMissingValue: false);
            Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\Applications\Imostra.exe", throwOnMissingSubKey: false);
            DropUnusedTypes();
            Changed();
            return;
        }
        using (var caps = Registry.CurrentUser.CreateSubKey(Capabilities))
        {
            caps.SetValue("ApplicationName", "Imostra");
            caps.SetValue("ApplicationDescription", "Pictures, videos and sounds: browse, look, sort out");
        }
        using (var registered = Registry.CurrentUser.CreateSubKey(RegisteredApplications))
            registered.SetValue("Imostra", $@"Software\Imostra\Capabilities");
        using (var app = Registry.CurrentUser.CreateSubKey($@"{Classes}\Applications\Imostra.exe"))
        {
            app.SetValue("FriendlyAppName", "Imostra");
            using var command = app.CreateSubKey(@"shell\open\command");
            command.SetValue(null, $"\"{exe}\" --show \"%1\"");
        }
        foreach (var (extension, kind) in open)
        {
            var type = TypeOf(kind);
            using (var t = Registry.CurrentUser.CreateSubKey($@"{Classes}\{type}"))
            {
                t.SetValue(null, NameOf(kind));
                using (var icon = t.CreateSubKey("DefaultIcon")) icon.SetValue(null, $"\"{exe}\",0");
                using var command = t.CreateSubKey(@"shell\open\command");
                command.SetValue(null, $"\"{exe}\" --show \"%1\"");
            }
            using (var ext = Registry.CurrentUser.CreateSubKey($@"{Classes}\{extension}"))
            {
                // Another kind than before: the old file type goes from Open with.
                if (ext.GetValue(null) is string old && old != type && old.StartsWith(Prefix, StringComparison.Ordinal))
                    using (var progIds = ext.OpenSubKey("OpenWithProgids", writable: true)) progIds?.DeleteValue(old, throwOnMissingValue: false);
                ext.SetValue(null, type);
                using var withProgIds = ext.CreateSubKey("OpenWithProgids");
                withProgIds.SetValue(type, "");
            }
            using (var supported = Registry.CurrentUser.CreateSubKey($@"{Classes}\Applications\Imostra.exe\SupportedTypes"))
                supported.SetValue(extension, "");
            using (var associations = Registry.CurrentUser.CreateSubKey($@"{Capabilities}\FileAssociations"))
                associations.SetValue(extension, type);
            // Your choice of another app for it (only Windows may write it, but it may be removed): Windows then starts
            // the default above.
            foreach (var choice in new[] { "UserChoice", "UserChoiceLatest" })
                try { Registry.CurrentUser.DeleteSubKeyTree($@"{FileExts}\{extension}\{choice}", throwOnMissingSubKey: false); }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException) { }
        }
        DropUnusedTypes();
        Changed();
    }

    // Imostra's entries for an extension removed; another app's default stays.
    static void TakeOff(string extension)
    {
        using (var ext = Registry.CurrentUser.OpenSubKey($@"{Classes}\{extension}", writable: true))
            if (ext is not null)
            {
                if (ext.GetValue(null) is string type && type.StartsWith(Prefix, StringComparison.Ordinal)) ext.DeleteValue("", throwOnMissingValue: false);
                using var progIds = ext.OpenSubKey("OpenWithProgids", writable: true);
                foreach (var name in progIds?.GetValueNames() ?? [])
                    if (name.StartsWith(Prefix, StringComparison.Ordinal)) progIds!.DeleteValue(name);
            }
        using (var supported = Registry.CurrentUser.OpenSubKey($@"{Classes}\Applications\Imostra.exe\SupportedTypes", writable: true))
            supported?.DeleteValue(extension, throwOnMissingValue: false);
        using (var associations = Registry.CurrentUser.OpenSubKey($@"{Capabilities}\FileAssociations", writable: true))
            associations?.DeleteValue(extension, throwOnMissingValue: false);
    }

    // The file types of Imostra no extension uses any more go.
    static void DropUnusedTypes()
    {
        using var classes = Registry.CurrentUser.OpenSubKey(Classes);
        if (classes is null) return;
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in classes.GetSubKeyNames().Where(n => n.StartsWith('.')))
        {
            using var ext = classes.OpenSubKey(name);
            if (ext?.GetValue(null) is string type) used.Add(type);
            using var progIds = ext?.OpenSubKey("OpenWithProgids");
            foreach (var p in progIds?.GetValueNames() ?? []) used.Add(p);
        }
        foreach (var type in classes.GetSubKeyNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n != FolderVerb && !used.Contains(n)))
            Registry.CurrentUser.DeleteSubKeyTree($@"{Classes}\{type}", throwOnMissingSubKey: false);
    }

    /// <summary>"Open with Imostra" on folders and drives (3.5), written or removed.</summary>
    public static void FolderEntry(string exe, bool on)
    {
        foreach (var kind in new[] { "Directory", "Drive" })
        {
            var key = $@"{Classes}\{kind}\shell\{FolderVerb}";
            if (!on) { Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false); continue; }
            using var verb = Registry.CurrentUser.CreateSubKey(key);
            verb.SetValue(null, "Open with Imostra");
            verb.SetValue("Icon", $"\"{exe}\",0");
            using var command = verb.CreateSubKey("command");
            command.SetValue(null, $"\"{exe}\" --open \"%1\"");
        }
        Changed();
    }

    /// <summary>Whether the folder entry is there.</summary>
    public static bool HasFolderEntry()
    {
        using var verb = Registry.CurrentUser.OpenSubKey($@"{Classes}\Directory\shell\{FolderVerb}");
        return verb is not null;
    }

    /// <summary>The registered commands follow the exe (a new publish moved it): each command of Imostra's rewritten when
    /// it names another exe.</summary>
    public static void Follow(string exe)
    {
        var any = false;
        void Fix(string key, string command)
        {
            using var k = Registry.CurrentUser.OpenSubKey(key, writable: true);
            if (k?.GetValue(null) is string now && now != command) { k.SetValue(null, command); any = true; }
        }
        foreach (var type in new[] { "image", "raw", "video", "audio", "auto" }.Select(TypeOf).Distinct())
            Fix($@"{Classes}\{type}\shell\open\command", $"\"{exe}\" --show \"%1\"");
        Fix($@"{Classes}\Applications\Imostra.exe\shell\open\command", $"\"{exe}\" --show \"%1\"");
        foreach (var kind in new[] { "Directory", "Drive" })
            Fix($@"{Classes}\{kind}\shell\{FolderVerb}\command", $"\"{exe}\" --open \"%1\"");
        if (any) Changed();
    }

    static void Changed()
    {
        if (Environment.GetEnvironmentVariable("IMOSTRA_REGISTRY_ROOT") is not { Length: > 0 })
            SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>The app Windows starts now for an extension: its name, and whether it is <paramref name="exe"/>; null
    /// for none. Asks Windows itself (AssocQueryString), so a choice of yours counts.</summary>
    public static (string? Name, bool Ours) OpensWith(string extension, string exe)
    {
        static string? Ask(int what, string extension)
        {
            var size = 1024u;
            var result = new StringBuilder((int)size);
            return AssocQueryString(0x40 /* ASSOCF_NOTRUNCATE */, what, extension, "open", result, ref size) == 0 && result.Length > 0 ? result.ToString() : null;
        }
        var path = Ask(2 /* ASSOCSTR_EXECUTABLE */, extension);
        if (path is null || string.Equals(Path.GetFileName(path), "OpenWith.exe", StringComparison.OrdinalIgnoreCase)) return (null, false);
        if (path.Contains("%1")) return ("Runs itself", false);
        bool ours;
        try { ours = string.Equals(Path.GetFullPath(path), Path.GetFullPath(exe), StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { ours = false; }
        return (Ask(4 /* ASSOCSTR_FRIENDLYAPPNAME */, extension) ?? Path.GetFileNameWithoutExtension(path), ours);
    }

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int AssocQueryString(int flags, int what, string assoc, string? extra, StringBuilder result, ref uint size);
}
