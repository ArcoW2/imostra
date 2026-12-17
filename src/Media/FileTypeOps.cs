using System.Text.Json.Nodes;
using Imostra.Frame;

namespace Imostra.Media;

/// <summary>
/// The File types dialog's requests and the kind found for an own extension (docs/plans/executed/23-PLAN-open-from-explorer.md
/// 3.1 - 3.5): the rows, Apply (the list kept, the registry written), Automatic's finding. Everything off the window's
/// thread; every window is told the kinds again after a change.
/// </summary>
static class FileTypeOps
{
#if DEBUG
    const bool Debug = true;
#else
    const bool Debug = false;
#endif

    static string Exe => Environment.ProcessPath ?? Application.ExecutablePath;

    public static bool Handle(AppHost app, Form window, JsonObject msg, Action<JsonObject> reply)
    {
        switch (msg["op"]?.GetValue<string>())
        {
            case "defaultApps":   // Settings > Apps > Default apps, Imostra's page (docs/plans/executed/23-PLAN-open-from-explorer.md 3.4)
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=Imostra") { UseShellExecute = true }); }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
                return true;
            case "fileTypes":
                _ = Task.Run(Rows).ContinueWith(t => window.BeginInvoke(() => reply(t.IsCompletedSuccessfully ? t.Result
                    : new JsonObject { ["event"] = "fileTypes", ["error"] = t.Exception?.InnerException?.Message })), TaskScheduler.Default);
                return true;
            case "fileTypesApply":
                _ = Task.Run(() => Apply(msg)).ContinueWith(t => window.BeginInvoke(() =>
                {
                    TellKinds(app);
                    reply(t.IsCompletedSuccessfully ? t.Result
                        : new JsonObject { ["event"] = "fileTypesApplied", ["error"] = t.Exception?.InnerException?.Message });
                }), TaskScheduler.Default);
                return true;
            case "explorerOrder":   // a pane following full screen from Explorer: its order (docs/plans/executed/23-PLAN-open-from-explorer.md 3.9)
                if (msg["items"] is JsonArray ordered) ExplorerShow.PaneOrder(ordered);
                return true;
            case "explorerProjects":   // the project for files from Explorer (3.6): the projects to choose from
                reply(new JsonObject { ["event"] = "explorerProjects", ["list"] = app.ProjectList(null) });
                return true;
            case "findKind":
                if (msg["path"]?.GetValue<string>() is { } path)
                    _ = Task.Run(() => FindKind(path)).ContinueWith(t =>
                    {
                        if (t.IsCompletedSuccessfully && t.Result) window.BeginInvoke(() => TellKinds(app));
                    }, TaskScheduler.Default);
                return true;
        }
        return false;
    }

    /// <summary>Every window's pages told the kinds and the extensions hidden again; their panes list again.</summary>
    public static void TellKinds(AppHost app)
    {
        var message = KindsMessage();
        foreach (var w in app.Windows) w.Tell((JsonObject)message.DeepClone());
    }

    public static JsonObject KindsMessage() =>
        new() { ["event"] = "mediaTypes", ["types"] = MediaTypes.ToJson(), ["hidden"] = MediaTypes.HiddenJson() };

    // The dialog's rows (3.1): the known extensions and your own, with Show, Open and the app Windows opens each with.
    static JsonObject Rows()
    {
        MediaTypes.Reload();   // filetypes.json changed by hand meanwhile: as it is now
        var list = MediaTypes.List;
        var registered = Associations.Registered();
        var exe = Exe;
        var rows = new JsonArray();
        void Add(string ext, string kind, FileTypes.Own? own)
        {
            var (name, ours) = Associations.OpensWith(ext, exe);
            var row = new JsonObject
            {
                ["extension"] = ext, ["kind"] = kind, ["own"] = own is not null,
                ["show"] = !list.Hidden.Contains(ext), ["open"] = registered.Contains(ext),
                ["opensWith"] = name, ["imostra"] = ours,
            };
            if (own is not null) { row["found"] = own.Found; row["like"] = own.Like; }
            rows.Add(row);
        }
        // A codec's pattern (".am?") is no extension a file has: not listed, never registered.
        foreach (var (ext, kind) in MediaTypes.Codec.Where(k => k.Key.IndexOfAny(['*', '?']) < 0).OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            if (!list.Own.ContainsKey(ext)) Add(ext, kind.ToString().ToLowerInvariant(), null);
        foreach (var (ext, own) in list.Own) Add(ext, own.Kind, own);
        return new JsonObject
        {
            ["event"] = "fileTypes", ["rows"] = rows, ["folderEntry"] = Associations.HasFolderEntry(), ["debug"] = Debug,
        };
    }

    // Apply (3.1, 3.4): { own: { ext: kind }, hidden: [ext], open: [ext], folderEntry }.
    static JsonObject Apply(JsonObject msg)
    {
        var before = FileTypes.Load(AppHost.DataDir);
        var data = new FileTypes.Data();
        if (msg["own"] is JsonObject own)
            foreach (var (text, value) in own)
            {
                if (FileTypes.Normal(text) is not { } ext || MediaTypes.Codec.ContainsKey(ext)) continue;
                var asked = value?.GetValue<string>() ?? "auto";
                var kind = FileTypes.Kinds.Contains(asked) ? asked : "auto";
                // Automatic as before: what it found stays, unless Find again ("auto:again") forgets it.
                data.Own[ext] = asked != "auto:again" && before.Own.TryGetValue(ext, out var was) && was.Kind == kind ? was : new FileTypes.Own(kind);
            }
        foreach (var h in msg["hidden"]?.AsArray() ?? [])
            if (h?.GetValue<string>() is { } t && FileTypes.Normal(t) is { } ext && (MediaTypes.Codec.ContainsKey(ext) || data.Own.ContainsKey(ext)))
                data.Hidden.Add(ext);
        FileTypes.Save(AppHost.DataDir, data);
        MediaTypes.Reload();

        var answer = new JsonObject { ["event"] = "fileTypesApplied" };
        if (Debug)
        {
            answer["refused"] = "A debug build does not register itself with Windows (it would register the debug exe): Show and your own extensions are applied, Open with Imostra and the folder entry are not.";
            return answer;
        }
        var open = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in msg["open"]?.AsArray() ?? [])
        {
            if (o?.GetValue<string>() is not { } t || FileTypes.Normal(t) is not { } ext) continue;
            if (MediaTypes.Codec.TryGetValue(ext, out var kind)) open[ext] = kind.ToString().ToLowerInvariant();
            else if (data.Own.TryGetValue(ext, out var mine)) open[ext] = mine.Kind;
        }
        var exe = Exe;
        Associations.Apply(exe, open);
        if (msg["folderEntry"]?.GetValue<bool>() is { } folders) Associations.FolderEntry(exe, folders);
        // What Windows still opens with another app (associations it protects): named; its Default apps page opened when
        // asked (op "defaultApps"), as it takes long to come.
        var kept = open.Keys.Where(ext => !Associations.OpensWith(ext, exe).Ours).Order(StringComparer.OrdinalIgnoreCase).ToList();
        answer["kept"] = new JsonArray([.. kept.Select(k => (JsonNode)k)]);
        return answer;
    }

    /// <summary>Automatic (3.2): the kind of an own extension found from this file, kept, when it is not known yet;
    /// true when the list changed.</summary>
    internal static bool FindKind(string path)
    {
        var ext = Path.GetExtension(path);
        if (!MediaTypes.List.Own.TryGetValue(ext, out var own) || own.Kind != "auto" || own.Found is not null) return false;
        var (kind, like) = FileTypes.Find(path);
        lock (FindGate)
        {
            var data = FileTypes.Load(AppHost.DataDir);
            if (!data.Own.TryGetValue(ext, out var now) || now.Kind != "auto" || now.Found is not null) return false;
            data.Own[ext] = now with { Found = kind == MediaTypes.Kind.None ? "none" : kind.ToString().ToLowerInvariant(), Like = like };
            FileTypes.Save(AppHost.DataDir, data);
            MediaTypes.Reload();
        }
        return true;
    }

    static readonly Lock FindGate = new();
}
