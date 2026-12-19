using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Imostra.Media.Bluray;

/// <summary>
/// A Blu-ray menu (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.12): the interactive graphics (IG) stream of a clip, PID 0x1400
/// to 0x141F. Its first display set read: the interactive composition (pages, button groups, buttons with their place,
/// neighbours, state pictures and commands), the palettes (Y, Cr, Cb, transparency) and the objects (run-length coded
/// pictures). A page drawn as one picture at the video's size: in each group the enabled button, the selected one in
/// its selected state, the others in their normal state; only the first picture of a state (no animation).
/// </summary>
static class Ig
{
    public sealed record Button(int Id, int X, int Y, int Up, int Down, int Left, int Right, bool Auto, int Normal, int Selected,
        int Activated, IReadOnlyList<Command> Commands);

    public sealed record Group(int DefaultValid, IReadOnlyList<Button> Buttons);

    public sealed record Page(int Id, int DefaultSelected, int DefaultActivated, int Palette, IReadOnlyList<Group> Groups)
    {
        public Button? Button(int id) => Groups.SelectMany(g => g.Buttons).FirstOrDefault(b => b.Id == id);
    }

    public sealed record Picture(int Width, int Height, byte[] Indexes);

    public sealed class Menu(int width, int height, IReadOnlyList<Page> pages, IReadOnlyDictionary<int, uint[]> palettes,
        IReadOnlyDictionary<int, Picture> objects)
    {
        public int Width => width;
        public int Height => height;
        public IReadOnlyList<Page> Pages => pages;
        public Page? Page(int id) => pages.FirstOrDefault(p => p.Id == id);
        public (int W, int H)? SizeOf(int obj) => objects.TryGetValue(obj, out var o) ? (o.Width, o.Height) : null;

        /// <summary>The page's buttons as one PNG at the video's size: each enabled one in its normal state, the selected
        /// one in its selected state.</summary>
        public byte[] Draw(Page page, IReadOnlySet<int> enabled, int selected)
        {
            var colours = palettes.TryGetValue(page.Palette, out var pal) ? pal : palettes.Values.FirstOrDefault() ?? new uint[256];
            var argb = new int[width * height];
            foreach (var b in page.Groups.SelectMany(g => g.Buttons).Where(b => enabled.Contains(b.Id)))
            {
                var id = b.Id == selected && b.Selected != 0xffff ? b.Selected : b.Normal;
                if (!objects.TryGetValue(id, out var o)) continue;
                for (var y = 0; y < o.Height; y++)
                {
                    var ty = b.Y + y;
                    if (ty < 0 || ty >= height) continue;
                    for (var x = 0; x < o.Width; x++)
                    {
                        var tx = b.X + x;
                        if (tx < 0 || tx >= width) continue;
                        var c = colours[o.Indexes[y * o.Width + x]];
                        if (c >> 24 != 0) argb[ty * width + tx] = (int)c;
                    }
                }
            }
            using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (var y = 0; y < height; y++) Marshal.Copy(argb, y * width, data.Scan0 + y * data.Stride, width);
            bitmap.UnlockBits(data);
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            return png.ToArray();
        }
    }

    // How much of a clip is read for its menu: a menu's first display set comes at its start [chosen, not measured].
    const int Head = 16 << 20;
    const int Look = 2 << 20;

    static readonly ConcurrentDictionary<string, Menu?> menus = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The menu of a clip (`00001`); null when it has no IG stream or it cannot be read.</summary>
    public static Menu? Read(string bd, string clip) => menus.GetOrAdd(bd + "|" + clip, _ =>
    {
        try
        {
            using var s = Bd.Open(bd, $@"STREAM\{clip}.m2ts");
            if (s is null) return null;
            // A film's clip has no IG stream: told by its start, so not all of the head is read for it.
            var look = new byte[(int)Math.Min(Look, s.Length)];
            s.ReadExactly(look);
            if (Stream(look).Length == 0) return null;
            var head = new byte[(int)Math.Min(Head, s.Length)];
            s.Position = 0;
            s.ReadExactly(head);
            return Parse(Stream(head));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException) { return null; }
    });

    /// <summary>A clip's first picture as JPEG (a still menu's); null when it cannot be read. An MPEG-2 picture (PID
    /// 0x1011) is decoded as a DVD's still menu is (Dvd.Still); Media Foundation's reader gives no frame of such a short
    /// clip without sound. Another as a video is framed.
    /// `Wide`: 16:9 (an MPEG-2 picture's aspect code 3; any other picture by its size).</summary>
    public static (byte[] Jpeg, bool Wide)? Frame(string bd, string clip)
    {
        using var s = Bd.Open(bd, $@"STREAM\{clip}.m2ts");
        if (s is null) return null;
        var head = new byte[(int)Math.Min(Look, s.Length)];
        s.ReadExactly(head);
        var es = Stream(head, 0x1011, 0x1011);
        if (Dvd.Still.FrameOf(es) is { } still)
        {
            var wide = true;
            for (var i = 0; i + 7 < es.Length; i++)
                if (es[i] == 0 && es[i + 1] == 0 && es[i + 2] == 1 && es[i + 3] == 0xb3) { wide = es[i + 7] >> 4 != 2; break; }
            return (still, wide);
        }
        s.Position = 0;
        using var bitmap = VideoFrame.Make(s, "menu.m2ts", 1920);
        if (bitmap is null) return null;
        using var jpeg = new MemoryStream();
        bitmap.Save(jpeg, ImageFormat.Jpeg);
        return (jpeg.ToArray(), bitmap.Width * 3 > bitmap.Height * 4);
    }

    // The PES payloads of the first PID in [low, high], one after another, out of a transport stream (192-byte packets
    // of a clip, or 188); by default the IG stream's.
    internal static byte[] Stream(byte[] ts, int low = 0x1400, int high = 0x141f)
    {
        var size = ts.Length > 196 && ts[4] == 0x47 && ts[196] == 0x47 ? 192 : 188;
        var skip = size - 188;
        var o = new MemoryStream();
        int pid = -1;
        var pesHeader = false;
        for (var p = 0; p + size <= ts.Length; p += size)
        {
            var at = p + skip;
            if (ts[at] != 0x47) continue;
            var id = (ts[at + 1] & 0x1f) << 8 | ts[at + 2];
            if (id < low || id > high || pid >= 0 && id != pid) continue;
            pid = id;
            var start = (ts[at + 1] & 0x40) != 0;
            var data = at + 4;
            var adaptation = ts[at + 3] >> 4 & 3;
            if (adaptation == 2) continue;
            if (adaptation == 3) data += 1 + ts[at + 4];
            var end = at + 188;
            if (start)
            {
                // The PES header: 00 00 01, stream id, length (2), flags (2), header length, the header.
                if (data + 9 > end || ts[data] != 0 || ts[data + 1] != 0 || ts[data + 2] != 1) continue;
                data += 9 + ts[data + 8];
                pesHeader = true;
            }
            if (!pesHeader || data >= end) continue;
            o.Write(ts, data, end - data);
        }
        return o.ToArray();
    }

    // The segments of the first display set: PDS 0x14, ODS 0x15, ICS 0x18, END 0x80; each type (1), length (2), data.
    internal static Menu? Parse(byte[] b)
    {
        var palettes = new Dictionary<int, uint[]>();
        var objectData = new Dictionary<int, MemoryStream>();
        MemoryStream? ics = null;
        int width = 1920, height = 1080;
        for (var p = 0; p + 3 <= b.Length;)
        {
            var type = b[p];
            var length = b[p + 1] << 8 | b[p + 2];
            var d = p + 3;
            if (d + length > b.Length) break;
            p = d + length;
            switch (type)
            {
                case 0x14:   // palette: id, version, entries of index, Y, Cr, Cb, T
                {
                    var pal = new uint[256];
                    for (var e = d + 2; e + 5 <= d + length; e += 5) pal[b[e]] = Colour(b[e + 1], b[e + 2], b[e + 3], b[e + 4], height);
                    palettes[b[d]] = pal;
                    break;
                }
                case 0x15:   // object: id (2), version, sequence flags; the first fragment its length (3), then data
                {
                    var id = b[d] << 8 | b[d + 1];
                    var first = (b[d + 3] & 0x80) != 0;
                    if (first) objectData[id] = new MemoryStream();
                    if (objectData.TryGetValue(id, out var ms)) ms.Write(b, d + (first ? 7 : 4), length - (first ? 7 : 4));
                    break;
                }
                case 0x18:   // composition: video size (2+2), rate, number (2), state, sequence flags, the first its length (3)
                {
                    width = b[d] << 8 | b[d + 1];
                    height = b[d + 2] << 8 | b[d + 3];
                    var first = (b[d + 8] & 0x80) != 0;
                    if (first) { if (ics is not null) goto done; ics = new MemoryStream(); }
                    ics?.Write(b, d + (first ? 12 : 9), length - (first ? 12 : 9));
                    break;
                }
                case 0x80:
                    if (ics is not null) goto done;
                    break;
            }
        }
        done:
        if (ics is null) return null;
        var objects = new Dictionary<int, Picture>();
        foreach (var (id, ms) in objectData) if (Decode(ms.ToArray()) is { } pic) objects[id] = pic;
        return new Menu(width, height, Pages(ics.ToArray()), palettes, objects);
    }

    // Y, Cr, Cb and transparency as ARGB: BT.709 for HD, BT.601 below 720 lines.
    static uint Colour(int y, int cr, int cb, int t, int height)
    {
        double Y = 1.164 * (y - 16), Cr = cr - 128, Cb = cb - 128;
        double r, g, bl;
        if (height >= 720) { r = Y + 1.793 * Cr; g = Y - 0.213 * Cb - 0.533 * Cr; bl = Y + 2.112 * Cb; }
        else { r = Y + 1.596 * Cr; g = Y - 0.392 * Cb - 0.813 * Cr; bl = Y + 2.017 * Cb; }
        static uint C(double v) => (uint)Math.Clamp((int)Math.Round(v), 0, 255);
        return (uint)t << 24 | C(r) << 16 | C(g) << 8 | C(bl);
    }

    // An object's data: width (2), height (2), then run-length lines. A non-zero byte is one pixel; 00 then a flag byte:
    // 00 ends the line; else a length (6 bits, 14 with 0x40) of colour 0, or (0x80) of the colour in the next byte.
    internal static Picture? Decode(byte[] d)
    {
        if (d.Length < 4) return null;
        var w = d[0] << 8 | d[1];
        var h = d[2] << 8 | d[3];
        if (w == 0 || h == 0 || w > 4096 || h > 4096) return null;
        var px = new byte[w * h];
        int x = 0, y = 0;
        for (var i = 4; i < d.Length && y < h;)
        {
            var c = d[i++];
            int run, colour;
            if (c != 0) { run = 1; colour = c; }
            else
            {
                if (i >= d.Length) break;
                var f = d[i++];
                if (f == 0) { x = 0; y++; continue; }
                run = f & 0x3f;
                if ((f & 0x40) != 0) { if (i >= d.Length) break; run = run << 8 | d[i++]; }
                colour = 0;
                if ((f & 0x80) != 0) { if (i >= d.Length) break; colour = d[i++]; }
            }
            for (var k = 0; k < run && x < w; k++) px[y * w + x++] = (byte)colour;
        }
        return new Picture(w, h, px);
    }

    // The interactive composition: stream and UI model (1), when the stream model is 0 two timeouts (5 each), the user
    // timeout (3), the pages.
    static List<Page> Pages(byte[] b)
    {
        var p = 0;
        var model = b[p++];
        if ((model & 0x80) == 0) p += 10;
        p += 3;
        var count = b[p++];
        var pages = new List<Page>();
        for (var n = 0; n < count; n++)
        {
            var id = b[p];
            p += 2 + 8;   // id, version, UO mask
            p = SkipEffects(b, p);   // in effects
            p = SkipEffects(b, p);   // out effects
            p += 1;   // animation rate
            var defaultSelected = b[p] << 8 | b[p + 1];
            var defaultActivated = b[p + 2] << 8 | b[p + 3];
            var palette = b[p + 4];
            var groups = b[p + 5];
            p += 6;
            var list = new List<Group>();
            for (var g = 0; g < groups; g++)
            {
                var defaultValid = b[p] << 8 | b[p + 1];
                var buttons = b[p + 2];
                p += 3;
                var bl = new List<Button>();
                for (var k = 0; k < buttons; k++)
                {
                    int U(int at) => b[at] << 8 | b[at + 1];
                    var bid = U(p);
                    var auto = (b[p + 4] & 0x80) != 0;
                    int x = U(p + 5), y = U(p + 7), up = U(p + 9), down = U(p + 11), left = U(p + 13), right = U(p + 15);
                    var normal = U(p + 17);
                    // normal start (2), end (2), flags (1); selected sound (1), start (2), end (2), flags (1); activated sound
                    // (1), start (2), end (2)
                    var selected = U(p + 23);
                    var activated = U(p + 29);
                    p += 33;
                    var ncmds = U(p);
                    p += 2;
                    var cmds = new List<Command>();
                    for (var c = 0; c < ncmds; c++, p += 12)
                        cmds.Add(new Command((uint)(b[p] << 24 | b[p + 1] << 16 | b[p + 2] << 8 | b[p + 3]),
                            (uint)(b[p + 4] << 24 | b[p + 5] << 16 | b[p + 6] << 8 | b[p + 7]),
                            (uint)(b[p + 8] << 24 | b[p + 9] << 16 | b[p + 10] << 8 | b[p + 11])));
                    bl.Add(new Button(bid, x, y, up, down, left, right, auto, normal, selected, activated, cmds));
                }
                list.Add(new Group(defaultValid, bl));
            }
            pages.Add(new Page(id, defaultSelected, defaultActivated, palette, list));
        }
        return pages;
    }

    // An effect sequence: windows (9 bytes each), effects: duration (3), palette (1), objects: id (2), window (1), flags
    // (1), x and y (2 each), 8 more when cropped.
    static int SkipEffects(byte[] b, int p)
    {
        var windows = b[p++];
        p += 9 * windows;
        var effects = b[p++];
        for (var e = 0; e < effects; e++)
        {
            p += 4;
            var objects = b[p++];
            for (var o = 0; o < objects; o++)
            {
                var cropped = (b[p + 3] & 0x80) != 0;
                p += 8 + (cropped ? 8 : 0);
            }
        }
        return p;
    }
}
