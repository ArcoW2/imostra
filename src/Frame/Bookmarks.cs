// From Foldex src/Bookmarks.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Imostra.Frame;

/// <summary>One bookmark (docs/plans/executed/26-PLAN-bookmarks.md 3.1): a folder or an item (a file), with what it was given.
/// Each entry stands on its own: the same location can be another entry too (on the other tab, or twice on one), so an
/// entry is known by its Id. Location and Id are always there; Name and Icon null when not set, Key and KeyNew null
/// without a key.
/// A folder of bookmarks (docs/plans/executed/27-PLAN-bookmark-folders.md 3.1) is an entry too: Group its name (never null for
/// one), Items what it holds, bookmarks and folders, to any depth; no location. Named Group in the code, so it is never
/// taken for a folder on disk. What a folder holds is on its tab: its QuickAccess is the folder's.</summary>
sealed class Bookmark
{
    public string Id = "", Location = "";
    public bool Item, QuickAccess, Root;
    /// <summary>Not shown in the list (Manage's Shown box): left out of the Bookmarks menu only, a folder with what it
    /// holds; its keys and F1 keep it.</summary>
    public bool Hidden;
    public string? Name, Icon, Key, KeyNew, Group;
    public List<Bookmark>? Items;

    public bool IsGroup => Group is not null;

    public Bookmark Copy()
    {
        var c = (Bookmark)MemberwiseClone();
        c.Items = Items?.Select(i => i.Copy()).ToList();
        return c;
    }

    /// <summary>A new entry's id: short, and never one the list has.</summary>
    public static string NewId() => Guid.NewGuid().ToString("N")[..12];

    /// <summary>As bookmarks.json writes it: only what is set.</summary>
    public JsonObject ToJson()
    {
        if (IsGroup)
        {
            var g = new JsonObject { ["id"] = Id, ["folder"] = Group };
            if (QuickAccess) g["quickAccess"] = true;
            if (Hidden) g["hidden"] = true;
            g["items"] = new JsonArray((Items ?? []).Select(i => (JsonNode)i.ToJson()).ToArray());
            return g;
        }
        var o = new JsonObject { ["id"] = Id, ["location"] = Location };
        if (Item) o["item"] = true;
        if (QuickAccess) o["quickAccess"] = true;
        if (!string.IsNullOrEmpty(Name)) o["name"] = Name;
        if (!string.IsNullOrEmpty(Icon)) o["icon"] = Icon;
        if (!string.IsNullOrEmpty(Key)) o["key"] = Key;
        if (!string.IsNullOrEmpty(KeyNew)) o["keyNew"] = KeyNew;
        if (Root) o["root"] = true;
        if (Hidden) o["hidden"] = true;
        return o;
    }

    /// <summary>An entry of bookmarks.json (or of the page); a plain string is a location; an object with `folder` a
    /// folder with its items. Null without a location (and not a folder).</summary>
    public static Bookmark? From(JsonNode? n)
    {
        if (n is JsonValue v && v.TryGetValue<string>(out var s)) return string.IsNullOrWhiteSpace(s) ? null : new() { Location = s };
        if (n is not JsonObject o) return null;
        string? Text(string key) => o[key] is JsonValue t && t.TryGetValue<string>(out var x) && x.Length > 0 ? x : null;
        bool Flag(string key) => o[key] is JsonValue t && t.TryGetValue<bool>(out var x) && x;
        if (o["folder"] is JsonValue f && f.TryGetValue<string>(out var group))
            return new()
            {
                Id = Text("id") ?? "", Group = group, QuickAccess = Flag("quickAccess"), Hidden = Flag("hidden"),
                Items = o["items"] is JsonArray items ? items.Select(From).OfType<Bookmark>().ToList() : [],
            };
        if (o["location"]?.GetValue<string>() is not { } location || string.IsNullOrWhiteSpace(location)) return null;
        return new()
        {
            Id = Text("id") ?? "", Location = location, Item = Flag("item"), QuickAccess = Flag("quickAccess"), Root = Flag("root"), Hidden = Flag("hidden"),
            Name = Text("name"), Icon = Text("icon"), Key = Text("key"), KeyNew = Text("keyNew"),
        };
    }
}

/// <summary>
/// The bookmarks (docs/plans/executed/26-PLAN-bookmarks.md 3.1): one list in your order, bookmarks.json in Imostra's data folder,
/// for every project and window; the ones with QuickAccess are the shortcuts of a tree's Quick access area, the others
/// the Bookmarks menu. Written whole through a temporary file; a file that cannot be read counts as empty. A location
/// may come more than once, each entry with an id of its own. Known folders are kept by their shell names
/// (shell:Downloads), so a moved Documents folder is still found.
/// </summary>
static class Bookmarks
{
    public const string FileName = "bookmarks.json";

    static readonly JsonDocumentOptions Options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>The list as kept; null when bookmarks.json is not there yet (Start makes it).</summary>
    public static List<Bookmark>? Load(string dataDir)
    {
        var path = Path.Combine(dataDir, FileName);
        if (!File.Exists(path)) return null;
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(path), documentOptions: Options);
            var read = root?["bookmarks"]?.AsArray().Select(Bookmark.From).OfType<Bookmark>().ToList() ?? [];
            // Entries without an id (a bookmarks.json from before ids) get theirs written once, so they keep them.
            if (All(read).Any(b => b.Id == ""))
                try { return Save(dataDir, read); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return Clean(read);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return [];
        }
    }

    /// <summary>The first list, when bookmarks.json is not there yet: plan 23's quickaccess.json (each a quick access
    /// shortcut), then its favourite-folders.json (each a bookmark of the menu; a folder in both is on both tabs);
    /// neither there either: Explorer's pinned folders (`pinned`, asked only then), as shortcuts. Not written here.</summary>
    public static List<Bookmark> Start(string dataDir, Func<List<string>> pinned)
    {
        var quick = OldList(dataDir, "quickaccess.json");
        var favourites = OldList(dataDir, "favourite-folders.json");
        if (quick is null && favourites is null) quick = pinned();
        return Clean((quick ?? []).Select(f => new Bookmark { Location = f, QuickAccess = true })
            .Concat((favourites ?? []).Select(f => new Bookmark { Location = f })));
    }

    // A list of plan 23 ({ "folders": [paths] }); null when its file is not there.
    static List<string>? OldList(string dataDir, string name)
    {
        var path = Path.Combine(dataDir, name);
        if (!File.Exists(path)) return null;
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(path), documentOptions: Options);
            return root?["folders"]?.AsArray().Select(n => n?.GetValue<string>() ?? "").ToList() ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return [];
        }
    }

    public static List<Bookmark> Save(string dataDir, IEnumerable<Bookmark> bookmarks)
    {
        var list = Clean(bookmarks);
        var path = Path.Combine(dataDir, FileName);
        Directory.CreateDirectory(dataDir);
        var json = new JsonObject { ["bookmarks"] = new JsonArray(list.Select(b => (JsonNode)b.ToJson()).ToArray()) };
        File.WriteAllText(path + ".tmp", "// Bookmarks and quick access (docs/plans/executed/26-PLAN-bookmarks.md). Written by Imostra.\n" +
            json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        File.Move(path + ".tmp", path, true);
        return list;
    }

    /// <summary>The entries as kept: a bookmark without a location left out; each entry with an id of its own (none, or
    /// one that came before: a new one); a name that is empty or the location's own name dropped; a folder without a
    /// name called "New folder"; what a folder holds on the folder's tab, at any depth.</summary>
    public static List<Bookmark> Clean(IEnumerable<Bookmark> bookmarks) => Clean(bookmarks, new HashSet<string>(), null);

    static List<Bookmark> Clean(IEnumerable<Bookmark> bookmarks, HashSet<string> ids, bool? tab)
    {
        var list = new List<Bookmark>();
        foreach (var b in bookmarks)
        {
            if (!b.IsGroup && string.IsNullOrWhiteSpace(b.Location)) continue;
            var c = b.Copy();
            if (string.IsNullOrEmpty(c.Id) || !ids.Add(c.Id)) ids.Add(c.Id = Bookmark.NewId());
            if (tab is { } quick) c.QuickAccess = quick;
            if (c.IsGroup)
            {
                if (string.IsNullOrWhiteSpace(c.Group)) c.Group = "New folder";
                c.Items = Clean(c.Items ?? [], ids, c.QuickAccess);
            }
            else if (string.IsNullOrWhiteSpace(c.Name) || c.Name == OwnName(c.Location)) c.Name = null;
            list.Add(c);
        }
        return list;
    }

    /// <summary>Every entry, at any depth (folders and what they hold), in the order of the list.</summary>
    public static IEnumerable<Bookmark> All(IEnumerable<Bookmark> list) =>
        list.SelectMany(b => b.IsGroup ? [b, .. All(b.Items ?? [])] : new[] { b });

    /// <summary>The list without the entry with that id (at any depth; a folder with what it holds).</summary>
    public static List<Bookmark> Without(List<Bookmark> list, string id) =>
        list.Where(b => b.Id != id).Select(b => b.IsGroup ? WithItems(b, Without(b.Items ?? [], id)) : b).ToList();

    static Bookmark WithItems(Bookmark b, List<Bookmark> items)
    {
        var c = b.Copy();
        c.Items = items;
        return c;
    }

    /// <summary>A location's own name: the last part of its path (a known folder's where it is now).</summary>
    public static string OwnName(string location)
    {
        var path = Resolve(location).TrimEnd('\\');
        var at = path.LastIndexOf('\\');
        return at >= 0 && at < path.Length - 1 ? path[(at + 1)..] : path;
    }

    /// <summary>Whether two locations are the same one (a known folder's shell name and its path too).</summary>
    public static bool Same(string a, string b) =>
        string.Equals(Resolve(a).TrimEnd('\\'), Resolve(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    /// <summary>A location dropped on the Quick access area: a new shortcut at `at`, counted among the area's top-level
    /// entries (past the last: after it), or (`group`: a quick access folder's id) among what that folder holds. The
    /// bookmarks of the menu keep their places.</summary>
    public static List<Bookmark> ToQuickAccess(List<Bookmark> list, string location, bool item, int at, string? group = null)
    {
        var entry = new Bookmark { Id = Bookmark.NewId(), Location = Known(location), Item = item, QuickAccess = true };
        if (group is not null && All(list).Any(b => b.Id == group && b.IsGroup)) return InGroup(list, group, entry, at);
        var rest = list.ToList();
        var shortcuts = rest.Where(b => b.QuickAccess).ToList();
        var index = Math.Max(0, at) < shortcuts.Count ? rest.IndexOf(shortcuts[Math.Max(0, at)])
            : shortcuts.Count > 0 ? rest.IndexOf(shortcuts[^1]) + 1 : rest.Count;
        rest.Insert(Math.Clamp(index, 0, rest.Count), entry);
        return rest;
    }

    // An entry put into the folder with that id, at `at` among what it holds.
    static List<Bookmark> InGroup(List<Bookmark> list, string group, Bookmark entry, int at) => list.Select(b =>
    {
        if (!b.IsGroup) return b;
        List<Bookmark> items = b.Id == group ? [.. b.Items ?? []] : InGroup(b.Items ?? [], group, entry, at);
        if (b.Id == group) items.Insert(Math.Clamp(at, 0, items.Count), entry);
        return WithItems(b, items);
    }).ToList();

    /// <summary>A location added at the end, as a new entry (a quick access shortcut or a bookmark of the menu).</summary>
    public static List<Bookmark> Add(List<Bookmark> list, string location, bool item, bool quickAccess) =>
        [.. list, new Bookmark { Id = Bookmark.NewId(), Location = Known(location), Item = item, QuickAccess = quickAccess }];

    /// <summary>The bookmarks of a location on one tab (quick access, or the bookmarks of the menu) taken off, inside
    /// folders too.</summary>
    public static List<Bookmark> RemoveFrom(List<Bookmark> list, string location, bool quickAccess) => list
        .Where(b => b.IsGroup || b.QuickAccess != quickAccess || !Same(b.Location, location))
        .Select(b => b.IsGroup && b.QuickAccess == quickAccess ? WithItems(b, RemoveFrom(b.Items ?? [], location, quickAccess)) : b).ToList();

    // The known folders by their shell names; their paths asked of Windows (they can be moved, to OneDrive for one).
    static readonly (string Shell, Guid Id)[] KnownFolders =
    [
        ("shell:Desktop", new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641")),
        ("shell:Downloads", new("374DE290-123F-4565-9164-39C4925E467B")),
        ("shell:Personal", new("FDD39AD0-238F-46AF-ADB4-6C85480369C7")),
        ("shell:My Pictures", new("33E28130-4E1E-4676-835A-98395C3BC3BB")),
        ("shell:My Music", new("4BD8D571-6D19-48D3-BE97-422220080E43")),
        ("shell:My Video", new("18989B1D-99B5-455B-841C-AB7C74E4DDFC")),
    ];

    [DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

    static string? KnownPath(Guid id)
    {
        if (SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out var p) < 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>A known folder's shell name to its path; anything else as it is.</summary>
    public static string Resolve(string folder)
    {
        foreach (var (shell, id) in KnownFolders)
            if (string.Equals(folder, shell, StringComparison.OrdinalIgnoreCase)) return KnownPath(id) ?? folder;
        return folder;
    }

    /// <summary>A path that is a known folder by its shell name; anything else as it is.</summary>
    public static string Known(string folder)
    {
        foreach (var (shell, id) in KnownFolders)
            if (KnownPath(id) is { } path && string.Equals(path.TrimEnd('\\'), folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return shell;
        return folder;
    }

    /// <summary>Explorer's pinned Quick access folders, in its order (its Home folder's items with System.Home.IsPinned;
    /// pinned files and the folders Windows adds as frequent left out). Run on an STA thread.</summary>
    public static List<string> ExplorerPinned()
    {
        var list = new List<string>();
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is null) return list;
            dynamic shell = Activator.CreateInstance(type)!;
            dynamic? home = shell.Namespace("shell:::{679f85cb-0220-4080-b29b-5540cc05aab6}");
            if (home is null) return list;
            foreach (dynamic item in home.Items())
            {
                if (!(bool)item.IsFolder) continue;
                object pinned = item.ExtendedProperty("System.Home.IsPinned");
                string path = item.Path;
                if (pinned is true && !string.IsNullOrEmpty(path) && !path.StartsWith("::")) list.Add(Known(path));
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        return list;
    }
}
