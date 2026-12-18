using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace Imostra.Media.Dvd;

/// <summary>
/// A DVD played as a DVD in full screen (docs/plans/27-PLAN-iso-and-dvd.md 3.7): one session per DVD opened, its
/// virtual machine (Vm) kept here, the page told what to play (a run of cells as a VOB link), the still after it, a
/// menu's buttons and their picture. The page sends what happens: the run ended, a key, a button pointed at or
/// clicked, the menu key. Off the window's thread: the answers read the disc.
/// </summary>
static class Player
{
    // A DVD with IFOs runs its program (Vm); one without plays its title sets' runs in order (Disc.Loose, `Next` the
    // one after the run playing).
    sealed class Session(Vm? vm, IReadOnlyList<string>? loose = null)
    {
        public Vm? Vm { get; } = vm;
        public IReadOnlyList<string>? Loose { get; } = loose;
        public int Next;
        public Segment? Now;
        public readonly object Gate = new();

        public Segment? NextLoose() =>
            Loose is { } runs && Next < runs.Count ? new Segment(runs[Next++], 0, false, null, null, [], 720, 576, false, [], null) : null;
    }

    static readonly ConcurrentDictionary<string, Session> sessions = new();
    static int lastId;

    /// <summary>The page's request answered: `do` start (with `path`), ended, key (`key`: up, down, left, right, next,
    /// previous, activate), select (`button`), activate (`button`, optional), menu (`title` true: the title menu).</summary>
    public static JsonObject Handle(JsonObject msg)
    {
        var what = msg["do"]?.GetValue<string>() ?? "";
        if (what == "start")
        {
            var path = Disc.Root(msg["path"]?.GetValue<string>() ?? "");
            var session = Disc.Read(path) is { } info ? new Session(new Vm(path, info))
                : Disc.Loose(path) is { Count: > 0 } runs ? new Session(null, runs) : null;
            if (session is null) return new JsonObject { ["error"] = "This DVD cannot be read." };
            var id = Interlocked.Increment(ref lastId).ToString(System.Globalization.CultureInfo.InvariantCulture);
            sessions[id] = session;
            lock (session.Gate) return Answer(id, session, session.Now = session.Vm?.Start() ?? session.NextLoose(), true);
        }
        var key = msg["session"]?.GetValue<string>() ?? "";
        if (!sessions.TryGetValue(key, out var s)) return new JsonObject { ["error"] = "This DVD is no longer open." };
        if (what == "close") { sessions.TryRemove(key, out _); return []; }
        lock (s.Gate)
        {
            var hl = s.Now?.Highlight;
            Segment? next = null;
            var moved = false;
            switch (what)
            {
                case "ended":
                    next = s.Vm is { } vm ? vm.Ended() : s.NextLoose();
                    moved = true;
                    break;
                case "menu" when s.Vm is not null:
                    next = s.Vm.Menu(msg["title"]?.GetValue<bool>() == true);
                    moved = next is not null;
                    break;
                case "select" when hl is not null:
                    next = s.Vm!.Select(msg["button"]?.GetValue<int>() ?? 0, hl);
                    moved = next is not null;
                    break;
                case "activate" when hl is not null:
                    if (msg["button"]?.GetValue<int>() is int b && b > 0) s.Vm!.Select(b, hl with { Buttons = hl.Buttons.Select(x => x with { Auto = false }).ToList() });
                    next = s.Vm!.Activate(hl);
                    moved = next is not null || s.Vm!.Now == Vm.Domain.Stopped;
                    break;
                case "key" when hl is not null:
                {
                    var current = hl.Buttons.FirstOrDefault(x => x.N == s.Vm!.SelectedButton);
                    var count = hl.Buttons.Count;
                    var to = (msg["key"]?.GetValue<string>(), current) switch
                    {
                        ("up", { } c) => c.Up, ("down", { } c) => c.Down, ("left", { } c) => c.Left, ("right", { } c) => c.Right,
                        // Tab and Shift+Tab: the buttons in their order, round (the user's ask, 3.7).
                        ("next", { } c) => c.N % count + 1, ("previous", { } c) => (c.N + count - 2) % count + 1,
                        _ => 1,
                    };
                    next = s.Vm!.Select(to, hl);
                    moved = next is not null;
                    break;
                }
            }
            if (moved) s.Now = next;
            return Answer(key, s, s.Now, moved);
        }
    }

    // What the page is told: the run to play (when it changed), its still, its buttons, the one selected, and their
    // picture; `stop` when the program ended.
    static JsonObject Answer(string id, Session s, Segment? seg, bool changed)
    {
        var answer = new JsonObject { ["session"] = id, ["changed"] = changed, ["domain"] = (s.Vm?.Now ?? Vm.Domain.Title).ToString() };
        if (seg is null) { answer["stop"] = true; return answer; }
        answer["url"] = StreamServer.Link(seg.Path, "video/mpeg");
        answer["still"] = seg.Still;
        answer["menu"] = seg.Menu;
        answer["width"] = seg.Width;
        answer["height"] = seg.Height;
        answer["chapters"] = new JsonArray(seg.Chapters.Select(c => (JsonNode)c).ToArray());
        answer["start"] = seg.Start;
        answer["length"] = seg.Length;
        answer["wide"] = seg.Wide;
        if (changed && seg.Frame is { } frame) answer["frame"] = "data:image/jpeg;base64," + Convert.ToBase64String(frame);
        if (seg.Highlight is { } hl)
        {
            answer["buttons"] = new JsonArray(hl.Buttons.Select(b => (JsonNode)new JsonObject
            {
                ["n"] = b.N, ["x0"] = b.X0, ["y0"] = b.Y0, ["x1"] = b.X1, ["y1"] = b.Y1,
            }).ToArray());
            answer["selected"] = s.Vm!.SelectedButton;
            if (seg.Picture is { } sp)
                answer["overlay"] = "data:image/png;base64," + Convert.ToBase64String(Nav.Overlay(sp, hl, s.Vm!.SelectedButton, false, seg.Palette, seg.Width, seg.Height));
        }
        return answer;
    }
}
