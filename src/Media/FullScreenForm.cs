using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Frame.Shell;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Imostra.Media;

/// <summary>
/// Full screen (docs/plans/01-PLAN-foundation.md 3.12): a window without a border over the monitor its window is on,
/// showing one picture or video at a time from a pane's list (web/fullscreen.html), Left and Right going through it.
/// One per main window, made on first use and hidden in between, so the next one opens at once. Floating only: it
/// covers the screen and is never docked.
/// </summary>
sealed class FullScreenForm : Form
{
    readonly AppHost app;
    readonly Form? owner;   // none: opened from Explorer (docs/plans/executed/23-PLAN-open-from-explorer.md 3.8)
    Action<JsonObject> tellOwner;
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    bool loaded;
    readonly List<JsonObject> waiting = [];   // Imostra: all of them, in order (a list from Explorer comes right after its show, plan 23 3.9)

    public FullScreenForm(AppHost app, Form? owner, Action<JsonObject> tellOwner)
    {
        this.app = app;
        this.owner = owner;
        this.tellOwner = tellOwner;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        BackColor = Color.Black;
        KeyPreview = true;
        Text = "Imostra";
        Controls.Add(web);
        // Alt+Space (plan 08 3.6): a system key, which WebView2 hands to the window rather than the page; the page
        // told to show or hide the information, the key kept from Windows' system menu.
        web.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Space || !e.Alt || e.Control || e.Shift) return;
            e.Handled = true;
            e.SuppressKeyPress = true;
            Send(new JsonObject { ["event"] = "toggleInfo" });
        };
        _ = Start();
    }

    async Task Start()
    {
        await web.EnsureCoreWebView2Async(await app.WebEnvironment());
        var core = web.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        WebFiles.Serve(core);
        // A link to the web (a MIDI file's SoundFont page, docs/plans/executed/29-PLAN-midi.md 3.4) opens in the browser, as in the
        // main window; never a window of WebView2's own.
        core.NewWindowRequested += (_, n) =>
        {
            n.Handled = true;
            if (Uri.TryCreate(n.Uri, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.Host != WebFiles.Host)
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        };
        core.WebMessageReceived += (_, m) =>
        {
            var json = m.WebMessageAsJson;
            BeginInvoke(() => OnMessage(json));
        };
        core.NavigationCompleted += (_, _) =>
        {
            loaded = true;
            foreach (var m in waiting) Send(m);
            waiting.Clear();
        };
        core.Navigate($"https://{WebFiles.Host}/fullscreen.html");
    }

    /// <summary>Pictures whose sidecar changed (MediaOps.SidecarChanged): their new addresses, so the page shows the one
    /// shown again and does not keep the others as they were.</summary>
    internal void Changed(string[] ids)
    {
        var screen = Bounds.Size;
        Send(new JsonObject
        {
            ["event"] = "sidecarChanged",
            ["items"] = new JsonArray([.. ids.Select(id => (JsonNode)new JsonObject
            {
                ["id"] = id, ["url"] = MediaServer.FileUrl(id, screen.Width, screen.Height),
                ["thumb"] = MediaServer.ThumbUrl(id, Frame.Shell.Thumbnails.Sizes[^1]),
            })]),
        });
    }

    /// <summary>Shows `items` ({ id, kind }) from `index`; `tell` answers the page that asked (its pane's own page).</summary>
    public async void Open(JsonArray items, int index, string pane, Action<JsonObject> tell, bool map = false)
    {
        var ask = ++opens;
        tellOwner = tell;
        // From Explorer: on the screen the mouse is on, in the taskbar so Alt+Tab finds it (plan 23 3.8).
        Bounds = owner is null ? Screen.FromPoint(Cursor.Position).Bounds : Screen.FromControl(owner).Bounds;
        ShowInTaskbar = owner is null;
        var screen = Bounds.Size;
        var dpi = DeviceDpi / 96.0;
        // Nothing asks the disk here (plan 01 3.13): the files' dates come with the items (the pane's listing; on a
        // network share one date per file kept the window waiting long), the settings are read in the background.
        Addresses(items, screen);
        var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
        // The keys (keys.json merged with the user's): full screen runs a video's (video.*; docs/plans/21-PLAN-video-streaming.md 3.6).
        var keys = await Task.Run(() => KeysFile.Load(AppHost.DataDir));
        // A RAW's thumbnail address with its sidecar's date too (docs/plans/executed/13-PLAN-rotate.md 3.6), read in the background.
        var raws = items.OfType<JsonObject>().Where(i => RawOrientation.IsRaw(i["id"]!.GetValue<string>())).ToList();
        if (raws.Count > 0)
            await Task.Run(() =>
            {
                foreach (var item in raws)
                {
                    var id = item["id"]!.GetValue<string>();
                    var changed = item["changed"] is JsonValue c && c.TryGetValue<double>(out var ms) ? (long)ms : 0;
                    item["thumb"] = MediaServer.ThumbUrl(id, Frame.Shell.Thumbnails.Sizes[^1], Library.Stamp(id, changed));
                }
            });
        if (ask != opens || IsDisposed) return;   // opened again meanwhile: that one shows
        placesOnline = Places.Online(values);   // and the master switch
        Send(new JsonObject
        {
            ["event"] = "show", ["items"] = items, ["index"] = index, ["pane"] = pane,
            ["size"] = values?["fullScreenSize"]?.GetValue<string>() ?? "fit", ["dpi"] = dpi,
            ["settings"] = Settings(values), ["keys"] = keys["keys"]?.DeepClone(), ["infoOn"] = infoShown ?? Bool(values, "fullScreenInfo", true),
            ["map"] = map, ["mapThumb"] = Number(values, "mapThumbPx", 56, 24, 160),   // the map (docs/plans/executed/09-PLAN-map.md)
            // The information panel's colours and font (plan 11 3.1); from Explorer: a window's of Imostra, when one is open.
            ["look"] = ((owner as MainForm) ?? app.LastActive)?.Look?.DeepClone(),
        });
        if (!Visible) { if (owner is null) Show(); else Show(owner); }
        Activate();
        web.Focus();
    }

    // Each item's addresses: its picture, its thumbnail, whether the browser shows it itself.
    static void Addresses(JsonArray items, Size screen)
    {
        foreach (var item in items.OfType<JsonObject>())
        {
            var id = item["id"]!.GetValue<string>();
            var changed = item["changed"] is JsonValue c && c.TryGetValue<double>(out var ms) ? (long)ms : 0;
            item["thumb"] = MediaServer.ThumbUrl(id, Frame.Shell.Thumbnails.Sizes[^1], changed);
            item["url"] = MediaServer.FileUrl(id, screen.Width, screen.Height);
            item["browser"] = MediaServer.BrowserTypes.ContainsKey(MediaTypes.FormatOf(id));   // else the host's picture (plan 08 3.5)
            // A media server's item: from where the server serves it (docs/plans/executed/22-PLAN-media-server.md 3.4).
            if (MediaServers.Of(id) is { } media && MediaServers.Link(media) is { } served)
            {
                item["url"] = served;
                item["browser"] = true;
                item["server"] = true;
                if (media.Kind == "image") item["thumb"] = served;
            }
            // The pictures behind a stack's face (docs/plans/executed/25-PLAN-fullscreen-stack.md 3.1).
            if (item["stack"] is JsonArray stack) Addresses(stack, screen);
        }
    }

    /// <summary>From Explorer (docs/plans/executed/23-PLAN-open-from-explorer.md 3.9): the folder's items, in their order, come
    /// after the file shown; the page keeps showing that one.</summary>
    public void Relist(JsonArray items, string shown)
    {
        if (IsDisposed) return;
        Addresses(items, Bounds.Size);
        Send(new JsonObject { ["event"] = "list", ["items"] = items, ["id"] = shown });
    }

    public bool FromExplorer => owner is null;

    /// <summary>The information shown or not (Alt+Space, plan 08 3.6): for every full screen while Imostra runs; null
    /// until Alt+Space, the setting "fullScreenInfo" until then.</summary>
    static bool? infoShown;
    bool placesOnline;
    int opens;

    static bool Bool(JsonNode? values, string name, bool or) =>
        values?[name] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : or;
    static double Number(JsonNode? values, string name, double or, double min, double max) =>
        Math.Clamp(values?[name] is JsonValue v && v.TryGetValue<double>(out var d) ? d : or, min, max);
    static string Choice(JsonNode? values, string name, string or, params string[] allowed) =>
        values?[name] is JsonValue v && v.TryGetValue<string>(out var t) && (allowed.Length == 0 || allowed.Contains(t)) ? t : or;

    /// <summary>Full screen's settings as the page uses them (plan 08 3.7).</summary>
    static JsonObject Settings(JsonNode? values) => new()
    {
        ["levelFactor"] = 1 + Number(values, "fullScreenLevelPercent", 50, 5, 300) / 100,
        ["wheelFactor"] = 1 + Number(values, "fullScreenWheelPercent", 5, 1, 100) / 100,
        ["pixels"] = Choice(values, "fullScreenPixels", "smooth", "smooth", "squares"),
        ["zoomShow"] = Bool(values, "fullScreenZoomShow", true),
        ["zoomSeconds"] = Number(values, "fullScreenZoomSeconds", 1.5, 0.5, 30),
        ["overview"] = Bool(values, "fullScreenOverview", true),
        ["overviewPlace"] = Choice(values, "fullScreenOverviewPlace", "bottom-right",
            "top-left", "top-center", "top-right", "bottom-left", "bottom-center", "bottom-right"),
        ["overviewSeconds"] = Number(values, "fullScreenOverviewSeconds", 3, 0, 60),
        ["fields"] = values?["fullScreenInfoFields"]?.DeepClone(),
        ["infoEmpty"] = Bool(values, "fullScreenInfoEmpty", false),
        ["infoPlace"] = Choice(values, "fullScreenInfoPlace", "bottom", "top", "bottom", "left", "right"),
        ["infoAlign"] = Choice(values, "fullScreenInfoAlign", "start", "start", "center", "end"),
        ["infoColour"] = Choice(values, "fullScreenInfoColour", ""),
        ["infoBackground"] = Choice(values, "fullScreenInfoBackground", "band", "band", "shadow"),
        ["infoBandColour"] = Choice(values, "fullScreenInfoBandColour", ""),
        ["infoBandOpacity"] = Number(values, "fullScreenInfoBandOpacity", 50, 0, 100),
        ["infoSize"] = Number(values, "fullScreenInfoSize", 14, 8, 72),
        // The information panel (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.10).
        ["infoWidth"] = Number(values, "infoPanelWidth", 420, 260, 1600),
        ["infoKeepDates"] = Bool(values, "infoKeepDates", true),
        ["infoUnsaved"] = Choice(values, "infoUnsaved", "ask", "ask", "save"),
        // Delete (docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.4, 3.5).
        ["deleteAsk"] = Bool(values, "deleteAsk", true),
        ["deleteStack"] = Choice(values, "deleteStack", "frontOnly", "frontOnly", "ask", "wholeStack"),
    };

    /// <summary>What the information shows of a picture (plan 08 3.6): Windows' property values, from the media store
    /// (or read once and kept there), in the background.</summary>
    public static readonly string[] DetailNames =
    [
        "System.Photo.DateTaken", "System.Image.HorizontalSize", "System.Image.VerticalSize", "System.Size",
        "System.Photo.CameraManufacturer", "System.Photo.CameraModel", "System.Photo.LensModel",
        "System.Photo.ExposureTime", "System.Photo.FNumber", "System.Photo.ISOSpeed", "System.Photo.FocalLength",
        "System.GPS.LatitudeDecimal", "System.GPS.LongitudeDecimal", "System.GPS.LatitudeRef", "System.GPS.LongitudeRef",
        "System.Rating",
    ];

    async Task Details(string id)
    {
        if (!Path.IsPathFullyQualified(id) || !await NetworkGuard.Reachable(id)) return;
        var all = await Frame.Shell.StaWorker.Once("fullscreen details", () => Library.Props([id], DetailNames));
        var props = all[id] as JsonObject ?? [];
        Send(new JsonObject { ["event"] = "details", ["id"] = id, ["props"] = props.DeepClone() });
        if (Places.Position(props) is not { } at) return;
        var place = await Places.Find(at.Lat, at.Lon, placesOnline);
        if (place is not null) Send(new JsonObject { ["event"] = "place", ["id"] = id, ["place"] = place });
    }

    static readonly string[] GpsNames = ["System.GPS.LatitudeDecimal", "System.GPS.LongitudeDecimal", "System.GPS.LatitudeRef", "System.GPS.LongitudeRef"];

    /// <summary>The map's pictures' locations (docs/plans/executed/09-PLAN-map.md 3.1), through the media store, in batches as
    /// they are read; a picture without one is told too ([]), so the map can count them.</summary>
    async Task Locations(List<string> ids)
    {
        const int Batch = 40;   // [chosen, not measured]
        for (var i = 0; i < ids.Count; i += Batch)
        {
            var part = ids.Skip(i).Take(Batch).Where(Path.IsPathFullyQualified).ToList();
            if (part.Count == 0) continue;
            if (!await NetworkGuard.Reachable(part[0])) return;
            var all = await StaWorker.Once("map locations", () => Library.Props(part, GpsNames));
            var found = new JsonObject();
            foreach (var id in part)
                found[id] = all[id] is JsonObject props && Places.Position(props) is { } at ? new JsonArray(at.Lat, at.Lon) : new JsonArray();
            Send(new JsonObject { ["event"] = "locations", ["found"] = found });
        }
    }

    void Send(JsonObject msg)
    {
        if (!loaded) { waiting.Add(msg); return; }
        web.CoreWebView2.PostWebMessageAsJson(msg.ToJsonString());
    }

    void OnMessage(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject msg) return;
        switch (msg["op"]?.GetValue<string>())
        {
            case "close":
                Hide();
                // From Explorer (docs/plans/executed/23-PLAN-open-from-explorer.md 3.11): Enter shows Imostra there, Escape nothing.
                if (owner is null) { ExplorerShow.Closed(app, msg["how"]?.GetValue<string>(), msg["id"]?.GetValue<string>()); break; }
                owner.Activate();
                // `face`: the stack's face when a picture behind it was shown; Enter shows its group (plan 25 3.4).
                tellOwner(new JsonObject { ["event"] = "fullScreenClosed", ["pane"] = msg["pane"]?.DeepClone(), ["id"] = msg["id"]?.DeepClone(),
                    ["face"] = msg["face"]?.DeepClone(), ["how"] = msg["how"]?.DeepClone() });
                break;
            case "seen":
                // A picture shown: read ahead, it may now make room (plan 07 3.2).
                if (msg["id"]?.GetValue<string>() is { } seen)
                {
                    Preload.Seen(seen);
                    if (owner is null) ExplorerShow.Seen(seen);   // a window following it (plan 23 3.10)
                }
                break;
            case "infoRead":
            case "infoSave":
                // The information panel (docs/plans/executed/11-PLAN-fullscreen-info-panel.md), as the windows' pages ask it.
                _ = InfoOps.Answer(app, msg).ContinueWith(t => BeginInvoke(() => Send(t.Result)), TaskScheduler.Default);
                break;
            case "setSetting":
                // The panel's width, kept as a setting (3.10).
                try { app.SetSetting(msg["name"]!.GetValue<string>(), msg["value"]?.DeepClone()); }
                catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or InvalidOperationException) { }
                break;
            case "turn":
                // The picture shown, by the Ctrl+E chords (plan 13 3.9): shown again turned, or a note why not.
                if (msg["id"]?.GetValue<string>() is { } turnId)
                    _ = TurnOps.Run(app, [turnId], msg["how"]?.GetValue<string>(), this).ContinueWith(t => BeginInvoke(() =>
                    {
                        var refused = t.Result["refused"]?.AsArray().FirstOrDefault()?["error"]?.GetValue<string>();
                        var screen = Bounds.Size;
                        Send(new JsonObject
                        {
                            ["event"] = "turned", ["id"] = turnId, ["error"] = refused,
                            ["dropped"] = t.Result["trimmed"]?.AsArray().FirstOrDefault()?["dropped"]?.GetValue<string>(),
                            ["url"] = MediaServer.FileUrl(turnId, screen.Width, screen.Height),
                            ["thumb"] = MediaServer.ThumbUrl(turnId, Frame.Shell.Thumbnails.Sizes[^1]),
                        });
                    }), TaskScheduler.Default);
                break;
            case "unreadable":
                // A picture that could not be read (docs/plans/executed/07-PLAN-preload.md 3.8): not there any more, it says so, and
                // every window's panes check whether their folders are there.
                if (msg["id"]?.GetValue<string>() is { } unreadable)
                    _ = Task.Run(() => File.Exists(unreadable)).ContinueWith(t =>
                    {
                        if (t.IsCompletedSuccessfully && t.Result) return;
                        BeginInvoke(() =>
                        {
                            Send(new JsonObject { ["event"] = "gone", ["id"] = unreadable });
                            Availability.TellWindows(app);
                        });
                    }, TaskScheduler.Default);
                break;
            case "info":
                infoShown = msg["on"]?.GetValue<bool>() ?? false;
                break;
            case "copyText":
                if (msg["text"]?.GetValue<string>() is { Length: > 0 } text)
                    try { Clipboard.SetText(text); } catch (System.Runtime.InteropServices.ExternalException) { }   // held by another program
                break;
            case "details":
                if (msg["id"]?.GetValue<string>() is { } detailsOf) _ = Details(detailsOf);
                break;
            // A DVD played as a DVD (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7): its program in the host, off this thread.
            case "dvd":
            {
                var req = msg["req"]?.DeepClone();
                _ = Task.Run(() => Dvd.Player.Handle(msg)).ContinueWith(t => BeginInvoke(() =>
                {
                    var answer = t.IsCompletedSuccessfully ? t.Result : new JsonObject { ["error"] = t.Exception?.InnerException?.Message ?? "failed" };
                    answer["event"] = "answer";
                    answer["req"] = req;
                    Send(answer);
                }), TaskScheduler.Default);
                break;
            }
            // Delete (docs/plans/executed/31-PLAN-delete-in-fullscreen.md 3.2): the files shown, deleted as the Imostra window it came
            // from deletes them (Windows' file operation over that window; from Explorer over this one); the page told
            // which are gone.
            case "delete":
            {
                var req = msg["req"]?.DeepClone();
                var list = msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToList() ?? [];
                var over = owner is { IsHandleCreated: true, IsDisposed: false } ? owner.Handle : Handle;
                _ = Deleting.Run(app, over, list, msg["permanent"]?.GetValue<bool>() == true).ContinueWith(t => BeginInvoke(() =>
                {
                    var answer = t.IsCompletedSuccessfully ? t.Result : new JsonObject { ["error"] = t.Exception?.InnerException?.Message ?? "the delete failed" };
                    answer["event"] = "answer";
                    answer["req"] = req;
                    Send(answer);
                }), TaskScheduler.Default);
                break;
            }
            // A SoundFont for MIDI files chosen (docs/plans/executed/29-PLAN-midi.md 3.4).
            case "midiSoundFontPick":
                Send(new JsonObject { ["event"] = "answer", ["req"] = msg["req"]?.DeepClone(), ["file"] = Midi.Pick(app, this) });
                break;
            case "locations":
                if (msg["ids"] is JsonArray ids) _ = Locations(ids.Select(n => n?.GetValue<string>()).OfType<string>().ToList());
                break;
            case "pixels":
                // P in full screen (plan 08 3.1): kept as the setting, as the size mode is.
                if (msg["pixels"]?.GetValue<string>() is "smooth" or "squares")
                    app.SetSetting("fullScreenPixels", msg["pixels"]!.DeepClone());
                break;
            case "size":
                // Kept as the setting, so the next full screen opens in it too.
                if (msg["size"]?.GetValue<string>() is "enlarge" or "shrink" or "fit" or "stretch")
                    app.SetSetting("fullScreenSize", msg["size"]!.DeepClone());
                break;
        }
    }

    // Alt+Space is the information's key (plan 08 3.6), not Windows' system menu of this window.
    protected override void WndProc(ref Message m)
    {
        const int WmSysCommand = 0x0112, ScKeyMenu = 0xF100;
        if (m.Msg == WmSysCommand && ((int)m.WParam & 0xFFF0) == ScKeyMenu && (int)m.LParam == ' ') return;
        base.WndProc(ref m);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Hidden, not closed, until its window closes.
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            // Alt+F4, the taskbar: as Escape. The page closes too (its "close" hides this window again and tells the
            // owner or Explorer, plan 23 3.11), so a video or a DVD stops; it played on, hidden, before.
            if (loaded) Send(new JsonObject { ["event"] = "close" });
            else if (owner is null) ExplorerShow.Closed(app, "escape", null);
            return;
        }
        base.OnFormClosing(e);
    }
}

/// <summary>The page's requests that are Imostra's own (src/web/media.js), before the frame's (MainForm.OnMessage).</summary>
static class MediaOps
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, FullScreenForm> screens = new();

    /// <summary>Pictures whose sidecar changed (Library.SidecarChanged, any thread): every full screen shows them again.</summary>
    public static void SidecarChanged(string[] ids)
    {
        foreach (var (_, screen) in screens)
            if (screen.IsHandleCreated && !screen.IsDisposed) screen.BeginInvoke(() => screen.Changed(ids));
    }

    // A request's answer: its values with the event and the request's number.
    static JsonObject Answer(JsonObject msg, JsonObject value)
    {
        value["event"] = "answer";
        value["req"] = msg["req"]?.DeepClone();
        return value;
    }

    static JsonObject GroupingsMessage()
    {
        var defaults = Path.Combine(AppHost.DefaultsDir, Groupings.Name);
        var values = SettingsFile.Load(AppHost.DataDir)["values"];
        Groupings.CarryOver(AppHost.DataDir, defaults, values?["rawWithJpegOnce"]?.GetValueKind() != System.Text.Json.JsonValueKind.False);
        return new JsonObject { ["event"] = "groupings", ["groupings"] = Groupings.Load(AppHost.DataDir, defaults) };
    }

    /// <summary>True when the request was Imostra's (and is answered).</summary>
    public static bool Handle(AppHost app, Form window, JsonObject msg, Action<JsonObject> post, Action<JsonObject> tell)
    {
        // The file types list (docs/plans/executed/23-PLAN-open-from-explorer.md 3.1 - 3.5).
        if (FileTypeOps.Handle(app, window, msg, post)) return true;
        switch (msg["op"]?.GetValue<string>())
        {
            // What the panes show and which is active (plan 07 3.3): reading ahead follows it.
            case "preloadPane":
                Preload.Pane(msg["pane"]?.GetValue<string>() ?? "", msg["folder"]?.GetValue<string>() ?? "",
                    msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToArray() ?? [], msg["focus"]?.GetValue<string>());
                return true;
            case "preloadPanes":
                // Its work first too (docs/plans/executed/06-PLAN-reading-priorities.md 3.1): the pools rank by the active pane.
                Reading.Active(msg["active"]?.GetValue<string>() is { } activePane ? $"{window.Handle}:{activePane}" : null);
                Preload.Panes(msg["active"]?.GetValue<string>(), msg["panes"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToHashSet() ?? []);
                return true;
            // The preview shows a picture: seen (plan 07 3.2); the frame goes on and shows it.
            case "preview":
                if (msg["path"]?.GetValue<string>() is { } previewed) Preload.Seen(previewed);
                return false;
            // Whether the folders a page's panes show are there (docs/plans/executed/07-PLAN-preload.md 3.8), off the window's thread.
            case "available":
                _ = Availability.Check(msg["paths"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToList() ?? [])
                    .ContinueWith(t => window.BeginInvoke(() => post(new JsonObject { ["event"] = "answer", ["req"] = msg["req"]?.DeepClone(),
                        ["available"] = t.IsCompletedSuccessfully ? t.Result : new JsonObject() })), TaskScheduler.Default);
                return true;
            // The information panel / Edit info pane (docs/plans/executed/11-PLAN-fullscreen-info-panel.md): read and save, off
            // the window's thread.
            case "infoRead":
            case "infoSave":
                _ = InfoOps.Answer(app, msg).ContinueWith(t => window.BeginInvoke(() => post(t.Result)), TaskScheduler.Default);
                return true;
            // Change date taken (docs/plans/16-PLAN-change-date-taken.md; DateChange): the new dates written, off the
            // window's thread.
            case "datesChange":
                _ = DateChange.Run(app, msg).ContinueWith(t => window.BeginInvoke(() => post(Answer(msg, t.IsCompletedSuccessfully ? t.Result
                    : new JsonObject { ["error"] = t.Exception?.InnerException?.Message ?? "the change failed" }))), TaskScheduler.Default);
                return true;
            // Convert (docs/plans/19-PLAN-convert.md; ConvertOps): the types, the destination checked, the run and its
            // progress, all off the window's thread.
            case "convertTypes":
                _ = ConvertOps.Types().ContinueWith(t => window.BeginInvoke(() => post(Answer(msg, t.IsCompletedSuccessfully ? t.Result : new JsonObject()))), TaskScheduler.Default);
                return true;
            // Sound and video (docs/plans/executed/30-PLAN-convert-sound-video.md 3.2): what ffmpeg's build writes, read once.
            case "convertMediaTypes":
                _ = Task.Run(MediaConverting.Types).ContinueWith(t => window.BeginInvoke(() => post(Answer(msg, t.IsCompletedSuccessfully ? t.Result
                    : new JsonObject { ["why"] = t.Exception?.InnerException?.Message ?? "ffmpeg's types cannot be read" }))), TaskScheduler.Default);
                return true;
            case "convertCheck":
                _ = ConvertOps.Check(msg).ContinueWith(t => window.BeginInvoke(() => post(Answer(msg, t.IsCompletedSuccessfully ? t.Result : new JsonObject()))), TaskScheduler.Default);
                return true;
            case "convertRun":
                post(Answer(msg, ConvertOps.Start(app, msg)));
                return true;
            case "convertProgress":
                post(Answer(msg, ConvertOps.Progress(msg)));
                return true;
            case "convertPreview":
                _ = ConvertOps.Preview(msg).ContinueWith(t => window.BeginInvoke(() => post(Answer(msg, t.IsCompletedSuccessfully ? t.Result
                    : new JsonObject { ["why"] = t.Exception?.InnerException?.Message ?? "the preview failed" }))), TaskScheduler.Default);
                return true;
            // The preview full screen: the converted picture as a file in a temporary folder, shown as full screen shows
            // a file (Esc back to the dialog).
            case "convertFullScreen":
            {
                string? file;
                try { file = ConvertOps.PreviewFile(msg["key"]?.GetValue<string>() ?? "", msg["name"]?.GetValue<string>() ?? "preview"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { file = null; }
                if (file is not null)
                {
                    var screen = screens.GetValue(window, w => new FullScreenForm(app, w, tell));
                    screen.Open(new JsonArray(new JsonObject { ["id"] = file, ["kind"] = "image" }), 0, "", post);
                }
                post(Answer(msg, new JsonObject { ["shown"] = file is not null }));
                return true;
            }
            // A SoundFont for MIDI files chosen (docs/plans/executed/29-PLAN-midi.md 3.4): from a preview's notice or Settings.
            case "midiSoundFontPick":
                post(Answer(msg, new JsonObject { ["file"] = Midi.Pick(app, window) }));
                return true;
            case "convertStop":
                ConvertOps.Stop(msg);
                post(Answer(msg, new JsonObject()));
                return true;
            // Turning and flipping the selected pictures (docs/plans/executed/13-PLAN-rotate.md 3.2), in the background.
            case "turn":
                _ = TurnOps.Run(app, msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToList() ?? [], msg["how"]?.GetValue<string>(), window)
                    .ContinueWith(t => window.BeginInvoke(() =>
                    {
                        var answer = t.Result;
                        answer["event"] = "answer";
                        answer["req"] = msg["req"]?.DeepClone();
                        post(answer);
                    }), TaskScheduler.Default);
                return true;
            // How many files each item's group has (a scrap's mark for a group held in part, docs/plans/executed/05-PLAN-frame-trim.md
            // 3.4), off the window's thread: { counts: { id: n } }.
            case "groupCounts":
            {
                var ids = msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToList() ?? [];
                _ = Task.Run(() =>
                {
                    var counts = new JsonObject();
                    foreach (var id in ids)
                        try { counts[id] = Groups.Files(id).Count; }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
                    return counts;
                }).ContinueWith(t => window.BeginInvoke(() => post(new JsonObject
                {
                    ["event"] = "answer", ["req"] = msg["req"]?.DeepClone(), ["counts"] = t.IsCompletedSuccessfully ? t.Result : new JsonObject(),
                })), TaskScheduler.Default);
                return true;
            }
            // The bursts among a pane's pictures (docs/plans/executed/12-PLAN-accompanying-images.md 3.2), off the window's thread.
            case "bursts":
            {
                var ids = msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToList() ?? [];
                var rule = Bursts.Rule.Of(msg);   // the Same burst line's (web/groupings.js groupingBurstRule)
                _ = StaWorker.Once("bursts", () => Bursts.Of(ids, rule)).ContinueWith(t => window.BeginInvoke(() => post(new JsonObject
                {
                    ["event"] = "answer", ["req"] = msg["req"]?.DeepClone(),
                    ["bursts"] = t.IsCompletedSuccessfully ? new JsonArray([.. t.Result.Select(b => (JsonNode)new JsonArray([.. b.Select(id => (JsonNode)id)]))]) : new JsonArray(),
                })), TaskScheduler.Default);
                return true;
            }
            // Grouping sets (docs/plans/executed/26-PLAN-grouping-sets.md 3.1, 3.8): read (the setting of before carried over
            // once), and written by Manage groupings, every window getting them again; off the window's thread.
            case "groupings":
                _ = Task.Run(GroupingsMessage).ContinueWith(t => window.BeginInvoke(() => post(t.Result)), TaskScheduler.Default);
                return true;
            // A stack's members scored for its main picture's choices (docs/plans/executed/26-PLAN-grouping-sets.md 3.4).
            case "groupValues":
                _ = GroupValues.Of(msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToList() ?? [])
                    .ContinueWith(t => window.BeginInvoke(() => post(new JsonObject { ["event"] = "answer", ["req"] = msg["req"]?.DeepClone(),
                        ["values"] = t.IsCompletedSuccessfully ? t.Result : new JsonObject() })), TaskScheduler.Default);
                return true;
            case "groupingsSave":
            {
                var sets = msg["groupings"]?.DeepClone() ?? new JsonObject();
                _ = Task.Run(() =>
                {
                    Groupings.Save(AppHost.DataDir, sets, Path.Combine(AppHost.DefaultsDir, Groupings.Name));
                    return GroupingsMessage();
                }).ContinueWith(t => window.BeginInvoke(() =>
                {
                    if (t.IsCompletedSuccessfully) foreach (var w in app.Windows) w.Tell((JsonObject)t.Result.DeepClone());
                    else post(new JsonObject { ["event"] = "groupingsFailed", ["error"] = t.Exception?.InnerException?.Message ?? "not written" });
                }), TaskScheduler.Default);
                return true;
            }
            case "mediaTypes":
                // Built from the codecs present, once, off the window's thread (3.13).
                // With the extensions whose Show is off (docs/plans/executed/23-PLAN-open-from-explorer.md 3.3).
                _ = Task.Run(FileTypeOps.KindsMessage).ContinueWith(t => window.BeginInvoke(() => post(t.Result)), TaskScheduler.Default);
                return true;
            case "fullScreen":
            {
                var screen = screens.GetValue(window, w => new FullScreenForm(app, w, tell));
                screen.Open((JsonArray)msg["items"]!.DeepClone(), msg["index"]?.GetValue<int>() ?? 0, msg["pane"]?.GetValue<string>() ?? "", post,
                    msg["map"]?.GetValue<bool>() == true);
                return true;
            }
            // DVDs and Blu-rays (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.5, 3.11): which folders and images are discs
            // (`dvds`: both), which of them Blu-rays (`bluray`); off the window's thread.
            case "dvds":
            {
                var ids = msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToList() ?? [];
                _ = Task.Run(() =>
                    {
                        var bd = ids.Where(Bluray.Bd.Is).ToList();
                        var dvd = ids.Except(bd).Where(Dvd.Disc.Is);
                        return (Discs: new JsonArray(bd.Concat(dvd).Select(id => (JsonNode)id).ToArray()), Bd: new JsonArray(bd.Select(id => (JsonNode)id).ToArray()));
                    })
                    .ContinueWith(t => window.BeginInvoke(() => post(new JsonObject { ["event"] = "answer", ["req"] = msg["req"]?.DeepClone(),
                        ["dvds"] = t.IsCompletedSuccessfully ? t.Result.Discs : new JsonArray(),
                        ["bluray"] = t.IsCompletedSuccessfully ? t.Result.Bd : new JsonArray() })), TaskScheduler.Default);
                return true;
            }
            // Esc twice in the window (media.js): closed as its close button does.
            case "closeWindow":
                window.BeginInvoke(window.Close);
                return true;
            case "mediaStatus":
                _ = Task.Run(Library.Status).ContinueWith(t =>
                    window.BeginInvoke(() => post(new JsonObject { ["event"] = "mediaStatus", ["status"] = t.Result })), TaskScheduler.Default);
                return true;
            case "mediaClean":
                _ = Task.Run(() => { Library.Maintain(); Writer.Flush(); });
                return true;
            case "mediaEmpty":
                _ = Task.Run(Library.Empty);
                return true;
            case "mapEmpty":   // Settings > Media > Map > Empty (docs/plans/executed/09-PLAN-map.md 3.8)
                _ = Task.Run(MapTiles.Empty);
                return true;
        }
        return false;
    }
}

/// <summary>The information panel's requests (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.2, 3.6, 3.7), answered as
/// { event: "answer", req, ... } for the page that asked.</summary>
static class InfoOps
{
    public static async Task<JsonObject> Answer(AppHost app, JsonObject msg)
    {
        var ids = msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToList() ?? [];
        JsonObject result;
        try
        {
            var sidecars = !Sidecar.InRaw((await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"]);   // plan 14
            if (msg["op"]?.GetValue<string>() == "infoSave")
            {
                result = await InfoEdit.SaveMany(ids, msg["changes"] as JsonObject ?? [], msg["keepDates"]?.GetValue<bool>() != false, sidecars);
                // Every window asks the saved files' values and thumbnails again (a RAW's sidecar keeps the RAW's date).
                var failed = result["errors"]?.AsArray().Select(e => e?["id"]?.GetValue<string>()).ToHashSet() ?? [];
                var saved = new JsonArray([.. ids.Where(id => !failed.Contains(id)).Select(id => (JsonNode)id)]);
                if (saved.Count > 0)
                    foreach (var w in app.Windows.ToList())
                        w.BeginInvoke(() => w.Tell(new JsonObject { ["event"] = "mediaChanged", ["ids"] = saved.DeepClone() }));
            }
            else
            {
                result = await InfoEdit.ReadMany(ids, sidecars);
                await AddPlace(result);
            }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            result = new JsonObject { ["error"] = ex.Message };
        }
        result["event"] = "answer";
        result["req"] = msg["req"]?.DeepClone();
        return result;
    }

    /// <summary>How long the panel waits for a place name asked online; later, it is kept for the next time [chosen,
    /// not measured].</summary>
    const int PlaceWaitMs = 2000;

    // The place of the GPS position (plan 09), read-only after the decimal longitude: the name kept, or asked online
    // when allowed; else why it is unknown. Several pictures: only when they share the position.
    static async Task AddPlace(JsonObject read)
    {
        var gps = read["groups"]?.AsArray().OfType<JsonObject>().FirstOrDefault(g => g["title"]?.GetValue<string>() == "GPS");
        if (gps?["fields"] is not JsonArray fields) return;
        double? Value(string name) => fields.OfType<JsonObject>().FirstOrDefault(f => f["name"]?.GetValue<string>() == name)?["value"] is JsonValue v
            && v.TryGetValue<double>(out var d) ? d : null;
        if (Value(InfoEdit.GpsLat) is not { } lat || Value(InfoEdit.GpsLon) is not { } lon) return;
        var online = Places.Online((await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"]);
        var find = Places.Find(lat, lon, online);
        var name = await Task.WhenAny(find, Task.Delay(PlaceWaitMs)) == find ? find.Result : null;
        var text = name
            ?? (!online ? "unknown (Allow Imostra to go online, App > Internet, and Look up place names online, to look it up)"
                : find.IsCompleted ? "not found" : "being looked up; shown the next time");
        var at = fields.OfType<JsonObject>().ToList().FindIndex(f => f["name"]?.GetValue<string>() == InfoEdit.GpsLon);
        fields.Insert(at + 1, new JsonObject
        {
            ["name"] = "place", ["title"] = "Place", ["kind"] = "text", ["shown"] = text, ["value"] = name, ["writable"] = false,
            ["reason"] = "Found from the GPS position (plan 09)",
        });
    }
}

/// <summary>Turning and flipping pictures (docs/plans/executed/13-PLAN-rotate.md): one after another on an STA thread of its own;
/// the files' dates kept as the setting infoKeepDates says; every window told which files changed.</summary>
static class TurnOps
{
    /// <summary>Turns the pictures, each the way Settings > Media, Rotating says for its kind (docs/plans/executed/13-PLAN-rotate.md
    /// 3.11); the kinds set to ask are asked first, one question per kind, over `owner`. Cancel: nothing turned.</summary>
    public static async Task<JsonObject> Run(AppHost app, IReadOnlyList<string> ids, string? how, Form owner)
    {
        if (!Enum.TryParse<Turn.How>(how, true, out var h)) return new JsonObject { ["error"] = $"no such turn: {how}" };
        var values = (await Task.Run(() => SettingsFile.Load(AppHost.DataDir)))["values"];
        var keepDates = values?["infoKeepDates"]?.GetValue<bool>() != false;
        // Each file's kind and way, read off the window's thread.
        var plan = await StaWorker.Once("turn", () => ids.Select(id =>
        {
            var kind = TurnWays.KindOf(id, h);
            // What changing its image drops: a JPEG whose sides are not whole blocks (3.5).
            var dropped = kind == TurnWays.JpegPartial ? Turn.EdgeDropped(id, h) : null;
            return (Id: id, Kind: kind, Way: kind is null ? TurnWays.Way.Image : TurnWays.SetFor(kind, values), Dropped: dropped);
        }).ToList());
        if (h != Turn.How.Correct)
            foreach (var group in plan.Where(p => p.Way == TurnWays.Way.Ask && p.Kind is not null).GroupBy(p => p.Kind!).ToList())
            {
                var files = group.Select(p => (p.Id, p.Dropped)).ToList();
                var chosen = owner.IsDisposed ? null : (string?)owner.Invoke(() => Ask(app, owner, group.Key, files, h));
                if (chosen is null) return new JsonObject { ["done"] = new JsonArray(), ["refused"] = new JsonArray(), ["cancelled"] = true };
                var way = Enum.Parse<TurnWays.Way>(chosen);
                plan = plan.Select(p => p.Kind == group.Key && p.Way == TurnWays.Way.Ask ? p with { Way = way } : p).ToList();
            }
        var result = await StaWorker.Once("turn", () =>
        {
            var done = new JsonArray();
            var refused = new JsonArray();
            var trimmed = new JsonArray();
            var skipped = 0;
            foreach (var (id, _, way, dropped) in plan)
            {
                if (way == TurnWays.Way.Skip) { skipped++; continue; }
                var error = Turn.Do(id, h, keepDates, way);
                if (error is null)
                {
                    done.Add(id);
                    MediaServer.Bump(id);
                    if (way == TurnWays.Way.Image && dropped is not null) trimmed.Add(new JsonObject { ["id"] = id, ["dropped"] = dropped });
                }
                else refused.Add(new JsonObject { ["id"] = id, ["error"] = error });
            }
            return new JsonObject { ["done"] = done, ["refused"] = refused, ["skipped"] = skipped, ["trimmed"] = trimmed };
        });
        if (result["done"]!.AsArray().Count > 0)
        {
            var changed = new JsonObject { ["event"] = "mediaChanged", ["ids"] = result["done"]!.DeepClone() };
            foreach (var w in app.Windows.ToList()) w.BeginInvoke(() => w.Tell((JsonObject)changed.DeepClone()));
        }
        return result;
    }

    // Shown names at most, the rest counted.
    const int NamesShown = 10;   // [chosen, not measured]

    // The question for the files of one kind set to Ask every time: how to turn them, its row's ways to choose from.
    static string? Ask(AppHost app, Form owner, TurnWays.Kind kind, List<(string Id, string? Dropped)> files, Turn.How how)
    {
        var partial = kind == TurnWays.JpegPartial;
        var names = files.Take(NamesShown).Select(f => Path.GetFileName(f.Id) + (partial && f.Dropped is not null ? $": {f.Dropped}" : "")).ToList();
        if (files.Count > NamesShown) names.Add($"and {files.Count - NamesShown} more");
        var why = partial
            ? "\n\nTheir sides are not whole blocks of the JPEG. Changing their image drops the partial blocks at that edge"
              + " (gone for good; the rest is turned without loss). The orientation or a sidecar drops nothing."
            : "";
        var q = new AskForm.Question
        {
            Heading = $"{Verb(how)}: {files.Count} {kind.Name} file{(files.Count == 1 ? "" : "s")}",
            Text = string.Join("\n", names) + why + "\n\nHow? (Settings > Media, Rotating, sets it for good.)",
            Sign = AskForm.Sign.Question,
            Choices = kind.Ways.Select((w, k) => (w.ToString(), partial && w == TurnWays.Way.Image ? "Change the image, its edge dropped" : TurnWays.Words(w),
                // Dropping pixels is never the choice made for you: for the partial row the orientation is.
                partial ? w == TurnWays.Way.Orientation : k == 0)).ToList(),
            Buttons = [("turn", "Turn", null), ("skip", "Skip these", null), (null, "Cancel", null)],
        };
        var (answer, picked) = AskForm.Ask(app, owner, q);
        return answer switch
        {
            "turn" => picked.FirstOrDefault() ?? kind.Ways[0].ToString(),
            "skip" => nameof(TurnWays.Way.Skip),
            _ => null,
        };
    }

    static string Verb(Turn.How how) => how switch
    {
        Turn.How.Left => "Rotate left",
        Turn.How.Right => "Rotate right",
        Turn.How.Half => "Rotate 180",
        Turn.How.FlipHorizontal => "Flip horizontal",
        Turn.How.FlipVertical => "Flip vertical",
        _ => "Correct orientation",
    };
}
