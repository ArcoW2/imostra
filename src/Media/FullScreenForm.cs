using System.Text.Json.Nodes;
using Imostra.Frame;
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
    readonly Form owner;
    Action<JsonObject> tellOwner;
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.Black };
    bool loaded;
    JsonObject? waiting;

    public FullScreenForm(AppHost app, Form owner, Action<JsonObject> tellOwner)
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
        core.WebMessageReceived += (_, m) =>
        {
            var json = m.WebMessageAsJson;
            BeginInvoke(() => OnMessage(json));
        };
        core.NavigationCompleted += (_, _) =>
        {
            loaded = true;
            if (waiting is not null) Send(waiting);
            waiting = null;
        };
        core.Navigate($"https://{WebFiles.Host}/fullscreen.html");
    }

    /// <summary>Shows `items` ({ id, kind }) from `index`; `tell` answers the page that asked (its pane's own page).</summary>
    public void Open(JsonArray items, int index, string pane, Action<JsonObject> tell)
    {
        tellOwner = tell;
        Bounds = Screen.FromControl(owner).Bounds;
        var screen = Bounds.Size;
        var dpi = DeviceDpi / 96.0;
        foreach (var item in items.OfType<JsonObject>())
        {
            var id = item["id"]!.GetValue<string>();
            item["thumb"] = MediaServer.ThumbUrl(id, Frame.Shell.Thumbnails.Sizes[^1]);
            item["url"] = MediaServer.FileUrl(id, screen.Width, screen.Height);
        }
        var values = SettingsFile.Load(AppHost.DataDir)["values"];
        Send(new JsonObject
        {
            ["event"] = "show", ["items"] = items, ["index"] = index, ["pane"] = pane,
            ["size"] = values?["fullScreenSize"]?.GetValue<string>() ?? "fit", ["dpi"] = dpi,
        });
        if (!Visible) Show(owner);
        Activate();
        web.Focus();
    }

    void Send(JsonObject msg)
    {
        if (!loaded) { waiting = msg; return; }
        web.CoreWebView2.PostWebMessageAsJson(msg.ToJsonString());
    }

    void OnMessage(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject msg) return;
        switch (msg["op"]?.GetValue<string>())
        {
            case "close":
                Hide();
                owner.Activate();
                tellOwner(new JsonObject { ["event"] = "fullScreenClosed", ["pane"] = msg["pane"]?.DeepClone(), ["id"] = msg["id"]?.DeepClone() });
                break;
            case "seen":
                // A picture shown: read ahead, it may now make room (plan 07 3.2).
                if (msg["id"]?.GetValue<string>() is { } seen) Preload.Seen(seen);
                break;
            case "size":
                // Kept as the setting, so the next full screen opens in it too.
                if (msg["size"]?.GetValue<string>() is "enlarge" or "shrink" or "fit" or "stretch")
                    app.SetSetting("fullScreenSize", msg["size"]!.DeepClone());
                break;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Hidden, not closed, until its window closes.
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
        base.OnFormClosing(e);
    }
}

/// <summary>The page's requests that are Imostra's own (src/web/media.js), before the frame's (MainForm.OnMessage).</summary>
static class MediaOps
{
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, FullScreenForm> screens = new();

    /// <summary>True when the request was Imostra's (and is answered).</summary>
    public static bool Handle(AppHost app, Form window, JsonObject msg, Action<JsonObject> post, Action<JsonObject> tell)
    {
        switch (msg["op"]?.GetValue<string>())
        {
            // What the panes show and which is active (plan 07 3.3): reading ahead follows it.
            case "preloadPane":
                Preload.Pane(msg["pane"]?.GetValue<string>() ?? "", msg["folder"]?.GetValue<string>() ?? "",
                    msg["ids"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToArray() ?? [], msg["focus"]?.GetValue<string>());
                return true;
            case "preloadPanes":
                Preload.Panes(msg["active"]?.GetValue<string>(), msg["panes"]?.AsArray().Select(n => n?.GetValue<string>()).OfType<string>().ToHashSet() ?? []);
                return true;
            // The preview shows a picture: seen (plan 07 3.2); the frame goes on and shows it.
            case "preview":
                if (msg["path"]?.GetValue<string>() is { } previewed) Preload.Seen(previewed);
                return false;
            case "mediaTypes":
                // Built from the codecs present, once, off the window's thread (3.13).
                _ = Task.Run(MediaTypes.ToJson).ContinueWith(t =>
                    window.BeginInvoke(() => post(new JsonObject { ["event"] = "mediaTypes", ["types"] = t.Result })), TaskScheduler.Default);
                return true;
            case "fullScreen":
            {
                var screen = screens.GetValue(window, w => new FullScreenForm(app, w, tell));
                screen.Open((JsonArray)msg["items"]!.DeepClone(), msg["index"]?.GetValue<int>() ?? 0, msg["pane"]?.GetValue<string>() ?? "", post);
                return true;
            }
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
        }
        return false;
    }
}
