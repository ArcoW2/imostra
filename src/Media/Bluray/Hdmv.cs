using Imostra.Media.Dvd;

namespace Imostra.Media.Bluray;

/// <summary>A navigation command (12 bytes): its operation word, destination and source operand.</summary>
sealed record Command(uint Op, uint Dst, uint Src)
{
    public int Group => (int)(Op >> 27) & 3;
    public int SubGroup => (int)(Op >> 24) & 7;
    public bool ImmDst => (Op & 0x00800000) != 0;
    public bool ImmSrc => (Op & 0x00400000) != 0;
    public int Branch => (int)(Op >> 16) & 0xf;
    public int Compare => (int)(Op >> 8) & 0xf;
    public int Set => (int)Op & 0x1f;
}

/// <summary>
/// The HDMV program of a Blu-ray (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.12): the disc's movie objects run as a player
/// runs them. 4096 general registers and the player registers; branch (goto, break), jump and call objects and titles,
/// resume; play a playlist (from a play item or a mark), link within it; compare; set (move, arithmetic, bits) and set
/// system (streams, button and page, enable and disable buttons). An object runs until it plays a playlist; the
/// playlist played, it goes on after that command. A menu is a playlist whose clip has an IG stream: its page's
/// buttons, drawn over the picture, run their commands in the object's place. The command layout as libbluray reads it
/// (group, sub-group, immediate flags, branch, compare and set options). Not here: effects, animations and button
/// sounds, pop-up menus, the navigation timer, angles, BD-J.
/// </summary>
sealed class Hdmv(string bd, Bd.Info info) : IDiscProgram
{
    readonly uint[] gpr = new uint[4096];
    readonly uint[] psr = Defaults();

    int obj = -1;            // the movie object running
    int pc;                  // its next command
    (int Obj, int Pc, int Playlist, int Item)? resume;
    int playlist = -1, item;
    Ig.Menu? menu;           // the IG stream of the clip playing, when it has one
    readonly HashSet<int> enabled = [];
    bool stopped;

    /// <summary>What was run, for the tests and the log.</summary>
    public List<string> Trace { get; } = [];

    public int SelectedButton => (int)psr[10];
    public bool Stopped => stopped;
    public string Place => stopped ? "Stopped" : menu is not null ? "Menu" : "Title";
    public Highlight? Buttons(Segment seg) => Highlight();

    static uint[] Defaults()
    {
        var p = new uint[128];
        p[1] = 1; p[2] = 0x0fff; p[3] = 1; p[13] = 0xff; p[16] = 0x656e67; p[17] = 0x656e67; p[18] = 0x656e67; p[20] = 1;
        p[10] = 1;
        return p;
    }

    // ---------- Where the program goes ----------

    enum Kind { Next, Goto, Stop, JumpObject, JumpTitle, CallObject, CallTitle, Resume, Play, Link, Terminate }
    readonly record struct Step(Kind Kind, int A = 0, int B = -1, int C = -1);

    /// <summary>The disc started: first playback's object, else the top menu's, else the first title.</summary>
    public Segment? Start()
    {
        if (info.FirstPlayback is { Java: false } fp) return Enter(fp.Object);
        if (info.TopMenu is { Java: false } top) return Enter(top.Object);
        return Title(1);
    }

    /// <summary>The play item playing ended (after its still): the next item, else the object goes on.</summary>
    public Segment? Ended()
    {
        if (playlist >= 0 && info.Playlists.TryGetValue(playlist, out var pl) && item + 1 < pl.Items.Count) return Play(playlist, item + 1, 0);
        playlist = -1;
        menu = null;
        return Continue();
    }

    /// <summary>The menu key: the top menu (the title playing resumed after it when the top menu's object resumes).</summary>
    public Segment? Menu(bool title)
    {
        if (info.TopMenu is not { Java: false } top) return null;
        if (obj >= 0 && menu is null) resume = (obj, pc, playlist, item);
        return Enter(top.Object);
    }

    /// <summary>A button selected (the arrow keys, the mouse); its commands run when it is an auto-action button.</summary>
    public Segment? Select(int n, Highlight hl)
    {
        if (menu?.Page((int)psr[11]) is not { } page || page.Button(n) is not { } b || !enabled.Contains(n)) return null;
        psr[10] = (uint)n;
        return b.Auto ? Activate(hl) : null;
    }

    /// <summary>The selected button's commands run: where the program goes, or null when it stays (the overlay drawn
    /// again for what they changed).</summary>
    public Segment? Activate(Highlight hl)
    {
        if (menu?.Page((int)psr[11]) is not { } page || page.Button((int)psr[10]) is not { } b) return null;
        Trace.Add($"button {b.Id}");
        var step = Run(b.Commands, 0, out _);
        if (step.Kind == Kind.Next && Auto() is { } auto) step = auto;
        return step.Kind == Kind.Next ? null : Go(step);
    }

    /// <summary>The buttons' picture over the menu (PNG at the video's size), the selected one in its selected state.</summary>
    public byte[]? Overlay(Segment seg) => menu?.Page((int)psr[11]) is { } page ? menu.Draw(page, enabled, (int)psr[10]) : null;

    // ---------- Objects and titles ----------

    Segment? Title(int n)
    {
        // 0: the top menu, 0xffff: first playback.
        var entry = n == 0 ? info.TopMenu : n == 0xffff ? info.FirstPlayback : n >= 1 && n <= info.Titles.Count ? info.Titles[n - 1] : null;
        if (entry is not { Java: false }) { stopped = true; return null; }
        if (n >= 1 && n <= info.Titles.Count) psr[4] = (uint)n;
        return Enter(entry.Object);
    }

    Segment? Enter(int o)
    {
        if (o < 0 || o >= info.Objects.Count) { stopped = true; return null; }
        Trace.Add($"object {o}");
        (obj, pc, playlist, menu) = (o, 0, -1, null);
        return Continue();
    }

    // The object run on from `pc` until it plays something or ends.
    Segment? Continue()
    {
        for (var guard = 0; guard < 100; guard++)
        {
            if (obj < 0 || obj >= info.Objects.Count) { stopped = true; return null; }
            var step = Run(info.Objects[obj].Commands, pc, out var at);
            pc = at;
            if (step.Kind == Kind.Next)
            {
                // The object ran out: back to where a call left, else the top menu, else the end.
                if (resume is not null) step = new Step(Kind.Resume);
                else if (info.TopMenu is { Java: false } top && top.Object != obj) step = new Step(Kind.JumpObject, top.Object);
                else { stopped = true; return null; }
            }
            if (Go(step) is { } seg) return seg;
            if (stopped) return null;
        }
        stopped = true;
        return null;
    }

    // A step taken: the segment to play, or null when the object goes on (or the program stopped).
    Segment? Go(Step s)
    {
        Trace.Add($"{s.Kind} {s.A} {s.B} {s.C}");
        switch (s.Kind)
        {
            case Kind.Stop: stopped = true; return null;
            case Kind.JumpObject: return Enter(s.A);
            case Kind.JumpTitle: return Title(s.A);
            case Kind.CallObject: resume = (obj, pc, -1, 0); return Enter(s.A);
            case Kind.CallTitle: resume = (obj, pc, -1, 0); return Title(s.A);
            case Kind.Resume:
            {
                if (resume is not { } r) return Continue();
                resume = null;
                (obj, pc) = (r.Obj, r.Pc);
                return r.Playlist >= 0 ? Play(r.Playlist, r.Item, 0) : Continue();
            }
            case Kind.Play: return PlayFrom(s.A, s.B, s.C);
            case Kind.Link: return playlist >= 0 ? PlayFrom(playlist, s.B, s.C) : null;
            case Kind.Terminate: playlist = -1; menu = null; return Continue();
        }
        return null;
    }

    // A playlist from its start, a play item (`at` >= 0) or a mark (`mark` >= 0).
    Segment? PlayFrom(int pl, int at, int mark)
    {
        if (!info.Playlists.TryGetValue(pl, out var list) || list.Items.Count == 0) return Continue();
        if (mark >= 0 && mark < list.Marks.Count)
        {
            var m = list.Marks[mark];
            var i = Math.Clamp(m.Item, 0, list.Items.Count - 1);
            return Play(pl, i, Math.Max(0, (m.Time - (double)list.Items[i].In) / 45000));
        }
        return Play(pl, Math.Clamp(at < 0 ? 0 : at, 0, list.Items.Count - 1), 0);
    }

    // The selected button run when it is an auto-action one (a menu's first page is often one hidden such button that
    // sets the page to show: Pa Witter's disc); again while its commands select another auto-action button. Null when
    // nothing left the menu.
    Step? Auto()
    {
        for (var guard = 0; guard < 8; guard++)
        {
            if (menu?.Page((int)psr[11]) is not { } page || page.Button((int)psr[10]) is not { Auto: true } b || !enabled.Contains(b.Id)) return null;
            var (p0, b0) = (psr[11], psr[10]);
            Trace.Add($"auto {b.Id}");
            var step = Run(b.Commands, 0, out _);
            if (step.Kind != Kind.Next) return step;
            if (psr[11] == p0 && psr[10] == b0) return null;
        }
        return null;
    }

    // A play item played: its clip as one video (a still menu as its picture), its marks as chapters, its menu.
    Segment? Play(int pl, int i, double start)
    {
        var list = info.Playlists[pl];
        var it = list.Items[i];
        (playlist, item) = (pl, i);
        psr[6] = (uint)pl;
        psr[7] = (uint)i;
        Trace.Add($"play {pl} item {i} clip {it.Clip} at {start:F1}");
        var chapters = list.Marks.Where(m => m.Type == 1 && m.Item == i).Select(m => Math.Max(0, (m.Time - (double)it.In) / 45000)).ToList();
        var path = Bd.ClipPath(bd, it.Clip);
        menu = Ig.Read(bd, it.Clip);
        var still = it.StillMode switch { 2 => 255, 1 => Math.Min(254, it.StillTime), _ => 0 };
        var length = (it.Out - (double)it.In) / 45000;
        byte[]? frame = null;
        var wide = true;
        if (menu is not null)
        {
            PageStart(0);
            // A menu whose clip is short (a still): its picture, shown as long as the clip plays and its still.
            if (length < 1 && Ig.Frame(bd, it.Clip) is var (jpeg, w169)) (frame, wide) = (jpeg, w169);
        }
        var (w, h) = menu is { } mm ? (mm.Width, mm.Height) : (1920, 1080);
        var seg = new Segment(path, still, menu is not null, null, null, [], w, h, wide, chapters, frame, start, length);
        if (menu is not null && Auto() is { } step) return Go(step) is { } moved ? moved : stopped ? null : seg;
        return seg;
    }

    /// <summary>The buttons the page shows, for the keys and the mouse (null outside a menu).</summary>
    public Highlight? Highlight()
    {
        if (menu?.Page((int)psr[11]) is not { } page) return null;
        var buttons = page.Groups.SelectMany(g => g.Buttons).Where(b => enabled.Contains(b.Id))
            .Select(b => (Button: b, Size: menu.SizeOf(b.Normal) ?? menu.SizeOf(b.Selected) ?? (0, 0)))
            .Select(x => new Dvd.Button(x.Button.Id, x.Button.X, x.Button.Y, x.Button.X + x.Size.W, x.Button.Y + x.Size.H, 0,
                x.Button.Up, x.Button.Down, x.Button.Left, x.Button.Right, 0, x.Button.Auto)).ToList();
        return new Highlight(buttons, [], 0, 0);
    }

    // A page shown: in each button group its default valid button enabled, the selected button its default (or the
    // one selected when it is there, else the first).
    void PageStart(int id)
    {
        if (menu is null) return;
        var page = menu.Page(id) ?? menu.Pages.FirstOrDefault();
        if (page is null) return;
        psr[11] = (uint)page.Id;
        enabled.Clear();
        foreach (var g in page.Groups)
            if (g.Buttons.FirstOrDefault(b => b.Id == g.DefaultValid) is { } d) enabled.Add(d.Id);
        if (page.DefaultSelected != 0xffff && enabled.Contains(page.DefaultSelected)) psr[10] = (uint)page.DefaultSelected;
        else if (!enabled.Contains((int)psr[10])) psr[10] = (uint)(enabled.Count > 0 ? page.Groups.SelectMany(g => g.Buttons).First(b => enabled.Contains(b.Id)).Id : 0);
    }

    // ---------- The commands ----------

    uint Read(uint reg) => (reg & 0x80000000) != 0 ? psr[reg & 0x7f] : gpr[reg & 0xfff];

    void Write(uint reg, uint value)
    {
        if ((reg & 0x80000000) == 0) gpr[reg & 0xfff] = value;   // player registers are not set by the program's arithmetic
    }

    // An operand: immediate, else the register's value; set stream and set button page keep their flags and read the
    // register numbers inside them.
    uint Operand(bool imm, uint value, int kind)
    {
        if (imm) return value;
        return kind switch
        {
            1 => (value & 0xf000f000) | (Read(value & 0xfff) & 0xfff) | ((Read((value >> 16) & 0xfff) & 0xfff) << 16),
            2 => (value & 0xc0000000) | (Read(value & 0xfff) & 0x3fffffff),
            _ => Read(value),
        };
    }

    // The commands from `from` run until one leaves the list; `at` where it stopped (after that command).
    Step Run(IReadOnlyList<Command> commands, int from, out int at)
    {
        var i = from;
        for (var guard = 0; guard < 100000 && i < commands.Count; guard++)
        {
            var c = commands[i++];
            switch (c.Group)
            {
                case 0:   // branch
                {
                    var dst = Operand(c.ImmDst, c.Dst, 0);
                    var src = Operand(c.ImmSrc, c.Src, 0);
                    switch (c.SubGroup, c.Branch)
                    {
                        case (0, 0): break;   // nop
                        case (0, 1): i = (int)dst; break;   // goto
                        case (0, 2): at = i; return new Step(Kind.Stop);   // break
                        case (1, 0): at = i; return new Step(Kind.JumpObject, (int)dst);
                        case (1, 1): at = i; return new Step(Kind.JumpTitle, (int)dst);
                        case (1, 2): at = i; return new Step(Kind.CallObject, (int)dst);
                        case (1, 3): at = i; return new Step(Kind.CallTitle, (int)dst);
                        case (1, 4): at = i; return new Step(Kind.Resume);
                        case (2, 0): at = i; return new Step(Kind.Play, (int)dst);
                        case (2, 1): at = i; return new Step(Kind.Play, (int)dst, (int)src);
                        case (2, 2): at = i; return new Step(Kind.Play, (int)dst, -1, (int)src);
                        case (2, 3): at = i; return new Step(Kind.Terminate);
                        case (2, 4): at = i; return new Step(Kind.Link, 0, (int)dst);
                        case (2, 5): at = i; return new Step(Kind.Link, 0, -1, (int)dst);
                    }
                    break;
                }
                case 1:   // compare: the next command skipped when false
                {
                    var dst = Operand(c.ImmDst, c.Dst, 0);
                    var src = Operand(c.ImmSrc, c.Src, 0);
                    var ok = c.Compare switch
                    {
                        1 => (dst & ~src) == 0, 2 => dst == src, 3 => dst != src, 4 => dst >= src, 5 => dst > src, 6 => dst <= src, 7 => dst < src,
                        _ => true,
                    };
                    if (!ok) i++;
                    break;
                }
                case 2 when c.SubGroup == 0:   // set
                {
                    var src = Operand(c.ImmSrc, c.Src, 0);
                    var d = Read(c.Dst);
                    switch (c.Set)
                    {
                        case 1: Write(c.Dst, src); break;
                        case 2: { var old = d; Write(c.Dst, src); if (!c.ImmSrc) Write(c.Src, old); break; }
                        case 3: Write(c.Dst, (uint)Math.Min(uint.MaxValue, (ulong)d + src)); break;
                        case 4: Write(c.Dst, d > src ? d - src : 0); break;
                        case 5: Write(c.Dst, (uint)Math.Min(uint.MaxValue, (ulong)d * src)); break;
                        case 6: if (src != 0) Write(c.Dst, d / src); break;
                        case 7: if (src != 0) Write(c.Dst, d % src); break;
                        case 8: if (src != 0) Write(c.Dst, 1 + (uint)Random.Shared.NextInt64(src)); break;
                        case 9: Write(c.Dst, d & src); break;
                        case 10: Write(c.Dst, d | src); break;
                        case 11: Write(c.Dst, d ^ src); break;
                        case 12: Write(c.Dst, d | (1u << (int)(src & 31))); break;
                        case 13: Write(c.Dst, d & ~(1u << (int)(src & 31))); break;
                        case 14: Write(c.Dst, d << (int)(src & 31)); break;
                        case 15: Write(c.Dst, d >> (int)(src & 31)); break;
                    }
                    break;
                }
                case 2 when c.SubGroup == 1:   // set system
                    switch (c.Set)
                    {
                        case 1:   // set stream: the primary sound (PSR1)
                        {
                            var dst = Operand(c.ImmDst, c.Dst, 1);
                            if ((dst & 0x80000000) != 0) psr[1] = (dst >> 16) & 0xfff;
                            break;
                        }
                        case 3:   // set button page
                        {
                            var dst = Operand(c.ImmDst, c.Dst, 2);
                            var src = Operand(c.ImmSrc, c.Src, 2);
                            if ((src & 0x80000000) != 0) PageStart((int)(src & 0xff));
                            if ((dst & 0x80000000) != 0) psr[10] = dst & 0xffff;
                            break;
                        }
                        case 4:   // enable button: the others of its group disabled
                        {
                            var id = (int)Operand(c.ImmDst, c.Dst, 0) & 0xffff;
                            if (menu?.Page((int)psr[11])?.Groups.FirstOrDefault(g => g.Buttons.Any(b => b.Id == id)) is { } g)
                            {
                                foreach (var b in g.Buttons) enabled.Remove(b.Id);
                                enabled.Add(id);
                            }
                            break;
                        }
                        case 5:   // disable button
                            enabled.Remove((int)Operand(c.ImmDst, c.Dst, 0) & 0xffff);
                            break;
                    }
                    break;
            }
        }
        at = i;
        return new Step(Kind.Next);
    }
}
