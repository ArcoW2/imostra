namespace Imostra.Media.Dvd;

/// <summary>What the page plays next (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7): a run of cells of one program chain, read
/// as one VOB (`Path`, a Disc.SegmentPath); the still after it (0 none, 1 to 254 seconds, 255 until a button is run);
/// in a menu its buttons and the one selected; in a title its chapters' starts within the run, and where in the run
/// to start (`Start`, seconds: a title entered at a chapter is played as the whole run, wound to that chapter); its
/// playing time by the disc (`Length`, seconds: how long a run shown as its picture stays before its still). A run without sound (a
/// still menu) comes as its picture (`Frame`, JPEG): Media Foundation plays no such stream (Still).</summary>
sealed record Segment(string Path, int Still, bool Menu, Highlight? Highlight, SubPicture? Picture, IReadOnlyList<uint> Palette,
    int Width, int Height, bool Wide, IReadOnlyList<double> Chapters, byte[]? Frame, double Start = 0, double Length = 0);

/// <summary>
/// The DVD-Video virtual machine (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7): the disc's program followed as a player
/// follows it. Sixteen general registers and the system registers; the domains (first play, the video manager's
/// menus, a title set's menus, titles); a chain's commands run before it, after each cell that names one, and after
/// it; links, jumps and calls between chains, cells and domains; resume after a call. Command layouts as documented
/// (dvd.sourceforge.net/dvdinfo/vmi.html: types, opcodes, set and compare operations), the operand bit places as the
/// players read them, checked on the discs of 6.5. Not here: parental levels, angles, karaoke, the navigation timer.
/// </summary>
sealed class Vm(string dvd, Disc.Info info) : IDiscProgram
{
    public enum Domain { FirstPlay, VmgMenu, VtsMenu, Title, Stopped }

    public bool Stopped => domain == Domain.Stopped;
    public string Place => domain.ToString();
    public Highlight? Buttons(Segment seg) => seg.Highlight;
    public byte[]? Overlay(Segment seg) => seg.Picture is { } sp && seg.Highlight is { } hl
        ? Nav.Overlay(sp, hl, SelectedButton, false, seg.Palette, seg.Width, seg.Height) : null;

    readonly ushort[] gprm = new ushort[16];
    readonly ushort[] sprm = Defaults();
    Domain domain = Domain.FirstPlay;
    int vts;                 // the title set (0: the video manager)
    int pgcN;                // the chain's number in its table (0: first play)
    Pgc? pgc;
    int cell = 1;            // the cell playing, from 1
    int runTo;               // the last cell of the run playing
    (int Vts, int Pgc, int Cell, ushort[] Sprm)? resume;

    /// <summary>What was run, for the tests and the log.</summary>
    public List<string> Trace { get; } = [];

    public Domain Now => domain;
    public int SelectedButton => sprm[8] >> 10;

    /// <summary>The sound chosen (SPRM1, as the disc's SetSTN sets it): its number on the disc, from 0.</summary>
    public int Sound => sprm[1] & 0x7;

    static ushort[] Defaults()
    {
        var s = new ushort[24];
        s[0] = ('e' << 8) | 'n'; s[1] = 0; s[2] = 62; s[3] = 1; s[4] = 1; s[5] = 1; s[7] = 1; s[8] = 1 << 10;
        s[12] = ('N' << 8) | 'L'; s[13] = 15; s[14] = 0x0800; s[15] = 0x7cfc; s[16] = ('e' << 8) | 'n'; s[18] = ('e' << 8) | 'n'; s[20] = 1;
        return s;
    }

    // ---------- Links: where the program goes ----------

    enum Kind { Pgc, Cell, Tail, Resume, Stop, Program, Part, Title }
    sealed record Link(Kind Kind, Domain Domain = Domain.Stopped, int Vts = 0, int A = 0, int B = 0);

    /// <summary>The disc started: first play's chain, else the title menu, else the first title.</summary>
    public Segment? Start() =>
        Go(info.Vmg.FirstPlay is { } fp && (fp.Commands.Pre.Count > 0 || fp.Cells.Count > 0) ? new Link(Kind.Pgc, Domain.FirstPlay)
            : MenuPgc(Domain.VmgMenu, 0, 2) is int m ? new Link(Kind.Pgc, Domain.VmgMenu, 0, m) : new Link(Kind.Title, A: 1, B: 1));

    /// <summary>The run playing ended (after its still): its last cell's command, else the next cell, else the
    /// chain's commands after it.</summary>
    public Segment? Ended()
    {
        if (pgc is null) return null;
        cell = runTo;
        var c = pgc.Cells[cell - 1];
        if (c.Command > 0 && c.Command <= pgc.Commands.Cell.Count && Run([pgc.Commands.Cell[c.Command - 1]]) is { } link) return Go(link);
        return Go(cell < pgc.Cells.Count ? new Link(Kind.Cell, A: cell + 1) : new Link(Kind.Tail));
    }

    /// <summary>A button selected (the arrow keys, the mouse); its command run when it is an auto-action button.</summary>
    public Segment? Select(int n, Highlight hl)
    {
        if (hl.Buttons.FirstOrDefault(b => b.N == n) is not { } b) return null;
        sprm[8] = (ushort)(n << 10);
        return b.Auto ? Activate(hl) : null;
    }

    /// <summary>The selected button's command run: where the program goes, or null when it stays.</summary>
    public Segment? Activate(Highlight hl)
    {
        if (hl.Buttons.FirstOrDefault(b => b.N == SelectedButton) is not { } b) return null;
        Trace.Add($"button {b.N}");
        return Run([b.Command]) is { } link ? Go(link) : null;
    }

    /// <summary>The menu key: a title set's root menu (from a title: resumed after), or the title menu (`title`).</summary>
    public Segment? Menu(bool title)
    {
        if (domain == Domain.Title) resume = (vts, pgcN, cell, sprm.ToArray());
        if (title) return MenuPgc(Domain.VmgMenu, 0, 2) is int m ? Go(new Link(Kind.Pgc, Domain.VmgMenu, 0, m)) : null;
        var v = vts > 0 ? vts : 1;
        return MenuPgc(Domain.VtsMenu, v, 3) is int r ? Go(new Link(Kind.Pgc, Domain.VtsMenu, v, r)) : null;
    }

    // The links followed until a run of cells is there to play (null: the program stopped).
    Segment? Go(Link? link)
    {
        for (var guard = 0; guard < 500 && link is not null; guard++) link = Follow(link);
        if (link is not null || domain == Domain.Stopped || pgc is null || pgc.Cells.Count == 0) { domain = Domain.Stopped; return null; }
        return Run(cell);
    }

    // One link: the state set, the commands it brings run; the next link, or null to play from `cell`.
    Link? Follow(Link l)
    {
        Trace.Add($"{l.Kind} {l.Domain} vts {l.Vts} {l.A} {l.B}");
        switch (l.Kind)
        {
            case Kind.Stop: domain = Domain.Stopped; pgc = null; return null;
            case Kind.Pgc:
            {
                var chain = Chain(l.Domain, l.Vts, l.A);
                if (chain is null) return new Link(Kind.Stop);
                (domain, vts, pgcN, pgc, cell) = (l.Domain, l.Vts, l.A, chain, 1);
                if (domain == Domain.Title) sprm[6] = (ushort)pgcN;
                if (Run(chain.Commands.Pre) is { } next) return next;
                return chain.Cells.Count == 0 ? new Link(Kind.Tail) : null;
            }
            case Kind.Program:
                if (pgc is null || l.A < 1 || l.A > pgc.ProgramMap.Count) return null;
                cell = pgc.ProgramMap[l.A - 1];
                return null;
            case Kind.Cell:
                if (pgc is null) return new Link(Kind.Stop);
                if (l.A > pgc.Cells.Count) return new Link(Kind.Tail);
                cell = Math.Max(1, l.A);
                return null;
            case Kind.Tail:
                if (pgc is null) return new Link(Kind.Stop);
                if (Run(pgc.Commands.Post) is { } after) return after;
                return pgc.Next > 0 ? new Link(Kind.Pgc, domain, vts, pgc.Next) : new Link(Kind.Stop);
            case Kind.Resume:
                if (resume is not { } r) return null;
                resume = null;
                Array.Copy(r.Sprm, 4, sprm, 4, 4);
                (domain, vts, pgcN, pgc, cell) = (Domain.Title, r.Vts, r.Pgc, Chain(Domain.Title, r.Vts, r.Pgc), r.Cell);
                return pgc is null ? new Link(Kind.Stop) : null;
            case Kind.Title:   // A: the title on the disc, B: its part
            {
                if (l.A < 1 || l.A > info.Vmg.Titles.Count) return new Link(Kind.Stop);
                var t = info.Vmg.Titles[l.A - 1];
                sprm[4] = (ushort)l.A;
                return new Link(Kind.Part, Domain.Title, t.Vts, t.VtsTitle, Math.Max(1, l.B));
            }
            case Kind.Part:   // Vts, A: the title in the set, B: its part
            {
                if (info.Sets.GetValueOrDefault(l.Vts) is not { } set || l.A < 1 || l.A > set.Parts.Count) return new Link(Kind.Stop);
                var parts = set.Parts[l.A - 1];
                if (l.B < 1 || l.B > parts.Count) return new Link(Kind.Stop);
                var part = parts[l.B - 1];
                sprm[5] = (ushort)l.A;
                sprm[7] = (ushort)l.B;
                var ttn = info.Vmg.Titles.ToList().FindIndex(t => t.Vts == l.Vts && t.VtsTitle == l.A) + 1;
                if (ttn > 0) sprm[4] = (ushort)ttn;
                var same = domain == Domain.Title && vts == l.Vts && pgcN == part.Pgc;
                if (!same && Follow(new Link(Kind.Pgc, Domain.Title, l.Vts, part.Pgc)) is { } next) return next;
                if (pgc is null) return new Link(Kind.Stop);
                return new Link(Kind.Program, A: part.Program);
            }
        }
        return null;
    }

    // A chain of a domain by its number.
    Pgc? Chain(Domain d, int set, int n) => d switch
    {
        Domain.FirstPlay => info.Vmg.FirstPlay,
        Domain.VmgMenu => info.Vmg.Menus.FirstOrDefault()?.Pgcs.ElementAtOrDefault(n - 1)?.Pgc,
        Domain.VtsMenu => info.Sets.GetValueOrDefault(set)?.Menus.FirstOrDefault()?.Pgcs.ElementAtOrDefault(n - 1)?.Pgc,
        Domain.Title => info.Sets.GetValueOrDefault(set)?.Pgcs.ElementAtOrDefault(n - 1)?.Pgc,
        _ => null,
    };

    // The entry chain of a menu type (2 title, 3 root, 4 subpicture, 5 audio, 6 angle, 7 chapter); null when none.
    int? MenuPgc(Domain d, int set, int type)
    {
        var table = d == Domain.VmgMenu ? info.Vmg.Menus.FirstOrDefault() : info.Sets.GetValueOrDefault(set)?.Menus.FirstOrDefault();
        if (table is null) return null;
        for (var i = 0; i < table.Pgcs.Count; i++) if (table.Pgcs[i].Entry && table.Pgcs[i].MenuType == type) return i + 1;
        return null;
    }

    // ---------- The run of cells played ----------

    Segment Run(int from)
    {
        var chain = pgc!;
        // In a title the run also takes the cells before `from` that play straight into it, so the control line
        // shows the whole title and a chapter chosen in a menu is a place in it.
        var head = from;
        if (domain == Domain.Title)
            while (head > 1)
            {
                var p = chain.Cells[head - 2];
                var c = chain.Cells[head - 1];
                if (p.Command > 0 || p.StillTime > 0 || c.FirstSector != p.LastSector + 1 || c.BlockType == 1) break;
                head--;
            }
        var last = from;
        while (true)
        {
            var c = chain.Cells[last - 1];
            if (c.Command > 0 || c.StillTime > 0 || last == chain.Cells.Count) break;
            var n = chain.Cells[last];
            if (n.FirstSector != c.LastSector + 1 || n.BlockType == 1) break;
            last++;
        }
        cell = from;
        runTo = last;
        var first = chain.Cells[head - 1];
        var end = chain.Cells[last - 1];
        var menu = domain is Domain.VmgMenu or Domain.VtsMenu;
        // In a title the sound chosen (SPRM1) is the chain's sound of that number: the stream its audio control names
        // (bit 15 set: there is one; bits 8 to 12 its stream on the disc).
        var stream = 0;
        if (domain == Domain.Title && Sound < chain.AudioControl.Count && (chain.AudioControl[Sound] & 0x8000) != 0)
            stream = (chain.AudioControl[Sound] >> 8) & 0x1f;
        var path = Disc.SegmentPath(dvd, domain == Domain.VmgMenu ? 0 : vts, menu, first.FirstSector, end.LastSector, stream);
        var attributes = domain == Domain.VmgMenu ? info.Vmg.MenuAttributes
            : menu ? info.Sets.GetValueOrDefault(vts)?.MenuAttributes : info.Sets.GetValueOrDefault(vts)?.TitleAttributes;
        var (w, h, wide) = attributes is { } a ? (a.Video.Width, a.Video.Height, a.Video.Wide) : (720, 576, false);
        Highlight? hl = null;
        SubPicture? sp = null;
        byte[]? frame = null;
        if (menu && Disc.OpenVirtual(path) is { } s)
            using (s)
            {
                (hl, sp, var sound) = Nav.Read(s, sprm[2] & 0x1f);
                if (!sound) frame = Still.Frame(s);
            }
        if (hl is not null)
        {
            if (hl.ForceSelect > 0) sprm[8] = (ushort)(hl.ForceSelect << 10);
            if (hl.Buttons.All(b => b.N != SelectedButton) && hl.Buttons.Count > 0) sprm[8] = 1 << 10;
        }
        // A title's chapters that start in this run, and `from`, in seconds from the run's start.
        double Into(int c)
        {
            var at = TimeSpan.Zero;
            for (var i = head; i < c; i++) at += chain.Cells[i - 1].Time.Span;
            return at.TotalSeconds;
        }
        var chapters = new List<double>();
        if (domain == Domain.Title)
            foreach (var start in chain.ProgramMap)
                if (start >= head && start <= last) chapters.Add(Into(start));
        return new Segment(path, end.StillTime, menu, hl, sp, chain.Palette, w, h, wide, chapters, frame, Into(from), Into(last + 1));
    }

    // ---------- Commands ----------

    // A list of commands run from its first line: the link one of them makes, or null.
    Link? Run(IReadOnlyList<ulong> commands)
    {
        var line = 0;
        for (var steps = 0; line < commands.Count && steps < 1000; steps++)
        {
            var (link, jumpTo, stop) = One(commands[line]);
            if (link is not null) return link;
            if (stop) break;
            line = jumpTo is int g ? g - 1 : line + 1;
        }
        return null;
    }

    // One command: a link, a line to go to (Goto), or the end of the list (Break).
    (Link? Link, int? Goto, bool Break) One(ulong c)
    {
        uint Bits(int start, int count) => (uint)((c >> (start - count + 1)) & ((1UL << count) - 1));
        ushort Reg(uint r) => (r & 0x80) != 0 ? sprm[Math.Min(23, r & 0x1f)] : gprm[r & 0x0f];
        ushort RegOrData(uint immediate, int start) => immediate != 0 ? (ushort)Bits(start, 16) : Reg(Bits(start - 8, 8));
        bool Compare(uint op, ushort a, ushort b) => op switch
        {
            0 => true, 1 => (a & b) != 0, 2 => a == b, 3 => a != b, 4 => a >= b, 5 => a > b, 6 => a <= b, _ => a < b,
        };
        var type = Bits(63, 3);
        Trace.Add($"  {c:X16}");
        switch (type)
        {
            case 0:
                if (!Compare(Bits(54, 3), Reg(Bits(39, 8)), RegOrData(Bits(55, 1), 31))) return (null, null, false);
                return Bits(51, 4) switch
                {
                    1 or 3 => (null, (int)Bits(7, 8), false),   // Goto; SetTmpPML (no parental levels here): its Goto
                    2 => (null, null, true),
                    _ => (null, null, false),
                };
            case 1:
                if (Bits(60, 1) == 0)
                    return Compare(Bits(54, 3), Reg(Bits(39, 8)), RegOrData(Bits(55, 1), 31)) ? (Linked(c, Bits(51, 4)), null, false) : (null, null, false);
                return Compare(Bits(54, 3), Reg(Bits(15, 8)), Reg(Bits(7, 8))) ? (Jump(c, Bits(51, 4)), null, false) : (null, null, false);
            case 2:
                if (!Compare(Bits(54, 3), Reg(Bits(15, 8)), Reg(Bits(7, 8)))) return (null, null, false);
                SetSystem(c, Bits(59, 4), Bits(60, 1) != 0);
                return (Linked(c, Bits(51, 4)), null, false);
            case 3:
                if (!Compare(Bits(54, 3), gprm[Bits(43, 4)], RegOrData(Bits(55, 1), 15))) return (null, null, false);
                Set(Bits(59, 4), Bits(35, 4), RegOrData(Bits(60, 1), 31), Bits(19, 4));
                return (Linked(c, Bits(51, 4)), null, false);
            case 4:
                Set(Bits(59, 4), Bits(51, 4), RegOrData(Bits(60, 1), 47), Bits(39, 4));
                return Compare(Bits(54, 3), gprm[Bits(51, 4)], RegOrData(Bits(55, 1), 31)) ? (SubLink(c), null, false) : (null, null, false);
            case 5:
                if (!Compare(Bits(54, 3), gprm[Bits(51, 4)], RegOrData(Bits(55, 1), 31))) return (null, null, false);
                Set(Bits(59, 4), Bits(51, 4), RegOrData(Bits(60, 1), 47), Bits(39, 4));
                return (SubLink(c), null, false);
            case 6:
                if (Compare(Bits(54, 3), gprm[Bits(51, 4)], RegOrData(Bits(55, 1), 31)))
                    Set(Bits(59, 4), Bits(51, 4), RegOrData(Bits(60, 1), 47), Bits(39, 4));
                return (SubLink(c), null, false);
        }
        return (null, null, false);
    }

    static uint B(ulong c, int start, int count) => (uint)((c >> (start - count + 1)) & ((1UL << count) - 1));

    // The link part of types 1 (link), 2 and 3: none, a link subinstruction, a chain, part, program or cell.
    Link? Linked(ulong c, uint op)
    {
        Button(B(c, 15, 6));
        return op switch
        {
            1 => Sub(B(c, 4, 5)),
            4 => new Link(Kind.Pgc, domain, vts, (int)B(c, 14, 15)),
            5 => domain == Domain.Title ? new Link(Kind.Part, Domain.Title, vts, sprm[5], (int)B(c, 9, 10)) : null,
            6 => new Link(Kind.Program, A: (int)B(c, 6, 7)),
            7 => new Link(Kind.Cell, A: (int)B(c, 7, 8)),
            _ => null,
        };
    }

    Link? SubLink(ulong c)
    {
        Button(B(c, 15, 6));
        return Sub(B(c, 4, 5));
    }

    void Button(uint n) { if (n > 0) sprm[8] = (ushort)(n << 10); }

    // A link subinstruction.
    Link? Sub(uint op)
    {
        if (pgc is null) return op == 0 ? null : new Link(Kind.Stop);
        var program = ProgramOf(cell);
        return op switch
        {
            0 => null,
            1 => new Link(Kind.Cell, A: cell),
            2 => new Link(Kind.Cell, A: cell + 1),
            3 => new Link(Kind.Cell, A: Math.Max(1, cell - 1)),
            5 => new Link(Kind.Program, A: program),
            6 => program < pgc.ProgramMap.Count ? new Link(Kind.Program, A: program + 1) : new Link(Kind.Tail),
            7 => new Link(Kind.Program, A: Math.Max(1, program - 1)),
            9 => new Link(Kind.Pgc, domain, vts, pgcN),
            10 => pgc.Next > 0 ? new Link(Kind.Pgc, domain, vts, pgc.Next) : null,
            11 => pgc.Previous > 0 ? new Link(Kind.Pgc, domain, vts, pgc.Previous) : null,
            12 => pgc.GoUp > 0 ? new Link(Kind.Pgc, domain, vts, pgc.GoUp) : null,
            13 => new Link(Kind.Tail),
            16 => new Link(Kind.Resume),
            _ => null,
        };
    }

    int ProgramOf(int c)
    {
        var p = 1;
        for (var i = 0; i < pgc!.ProgramMap.Count; i++) if (pgc.ProgramMap[i] <= c) p = i + 1;
        return p;
    }

    // Type 1 jumps and calls.
    Link? Jump(ulong c, uint op)
    {
        switch (op)
        {
            case 1: return new Link(Kind.Stop);
            case 2: return new Link(Kind.Title, A: (int)B(c, 22, 7), B: 1);
            case 3: return new Link(Kind.Part, Domain.Title, vts, (int)B(c, 22, 7), 1);
            case 5: return new Link(Kind.Part, Domain.Title, vts, (int)B(c, 22, 7), (int)B(c, 41, 10));
            case 6:
            case 8:
                if (op == 8 && domain == Domain.Title)
                {
                    var rsm = (int)B(c, 31, 8);
                    resume = (vts, pgcN, rsm > 0 ? rsm : cell, sprm.ToArray());
                }
                switch (B(c, 23, 2))
                {
                    case 0: return new Link(Kind.Pgc, Domain.FirstPlay);
                    case 1: return MenuPgc(Domain.VmgMenu, 0, (int)B(c, 19, 4)) is int m ? new Link(Kind.Pgc, Domain.VmgMenu, 0, m) : null;
                    case 2:
                    {
                        // CallSS: the menu of the title set playing; JumpSS: of the set and title it names.
                        var set = op == 8 ? vts : (int)B(c, 30, 7);
                        if (op == 6 && B(c, 38, 7) is var t && t > 0) sprm[5] = (ushort)t;
                        return MenuPgc(Domain.VtsMenu, set, (int)B(c, 19, 4)) is int vm ? new Link(Kind.Pgc, Domain.VtsMenu, set, vm) : null;
                    }
                    default: return new Link(Kind.Pgc, Domain.VmgMenu, 0, (int)B(c, 46, 15));
                }
        }
        return null;
    }

    // Type 2: the system registers set.
    void SetSystem(ulong c, uint op, bool immediate)
    {
        switch (op)
        {
            case 1:   // SetSTN: sound, subpicture, angle; each a byte from byte 3, its top bit "set" (the Turkije disc's
                      // buttons: 51 00 00 81 sound 1, 51 00 00 80 sound 0)
                if (B(c, 39, 1) != 0) sprm[1] = immediate ? (ushort)B(c, 38, 7) : gprm[B(c, 35, 4)];
                if (B(c, 31, 1) != 0) sprm[2] = immediate ? (ushort)B(c, 30, 7) : gprm[B(c, 27, 4)];
                if (B(c, 23, 1) != 0) sprm[3] = immediate ? (ushort)B(c, 22, 7) : gprm[B(c, 19, 4)];
                break;
            case 2:   // SetNVTMR
                sprm[9] = immediate ? (ushort)B(c, 47, 16) : gprm[B(c, 35, 4)];
                sprm[10] = (ushort)B(c, 31, 16);
                break;
            case 3:   // SetGPRMMD (the counter mode not kept)
                gprm[B(c, 19, 4)] = immediate ? (ushort)B(c, 47, 16) : gprm[B(c, 35, 4)];
                break;
            case 4:   // SetAMXMD
                sprm[11] = immediate ? (ushort)B(c, 47, 16) : gprm[B(c, 35, 4)];
                break;
            case 6:   // SetHL_BTNN
                sprm[8] = immediate ? (ushort)B(c, 31, 16) : gprm[B(c, 23, 4)];
                break;
        }
    }

    // A general register set: mov, swp, add, sub, mul, div, mod, rnd, and, or, xor (16 bits, saturating).
    void Set(uint op, uint r, ushort value, uint other)
    {
        int a = gprm[r], b = value;
        gprm[r] = op switch
        {
            1 => value,
            2 => Swap(),
            3 => (ushort)Math.Min(0xffff, a + b),
            4 => (ushort)Math.Max(0, a - b),
            5 => (ushort)Math.Min(0xffff, a * b),
            6 => b == 0 ? (ushort)0xffff : (ushort)(a / b),
            7 => b == 0 ? (ushort)0xffff : (ushort)(a % b),
            8 => b == 0 ? (ushort)0 : (ushort)Random.Shared.Next(1, b + 1),
            9 => (ushort)(a & b),
            10 => (ushort)(a | b),
            11 => (ushort)(a ^ b),
            _ => gprm[r],
        };
        ushort Swap() { var t = gprm[other]; gprm[other] = gprm[r]; return t; }
    }
}
