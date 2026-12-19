using System.Drawing;
using System.Drawing.Imaging;

namespace Imostra.Media.Dvd;

/// <summary>A menu button as the PCI of a navigation pack gives it: its number (from 1), its rectangle on the picture
/// (720 x 576 or 480), its colour scheme (1 to 3, 0 none), the buttons the arrow keys go to, its command and whether it
/// runs as soon as it is selected.</summary>
sealed record Button(int N, int X0, int Y0, int X1, int Y1, int Colour, int Up, int Down, int Left, int Right, ulong Command, bool Auto);

/// <summary>A VOBU's highlight (HLI): its buttons, the three colour schemes (8 bytes each: selection colours and
/// contrasts, action colours and contrasts), the button selected and the one run when shown, 0 when none.</summary>
sealed record Highlight(IReadOnlyList<Button> Buttons, IReadOnlyList<byte[]> Schemes, int ForceSelect, int ForceAction);

/// <summary>A subpicture decoded: its place and size on the picture, a code (0 to 3) per pixel, and the colour (an
/// index in the chain's palette) and contrast (0 clear to 15 solid) of each code.</summary>
sealed record SubPicture(int X, int Y, int Width, int Height, byte[] Codes, int[] Colours, int[] Contrasts);

/// <summary>
/// A menu's buttons and their shapes (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7), read from the VOB of the menu cell: the
/// PCI of its first navigation pack (the buttons), the subpicture unit after it (their shapes, run-length coded), and
/// the picture of both drawn for the page: the button selected (or run) in its scheme's colours, the rest as the
/// subpicture says. Layouts as documented at dvd.sourceforge.net/dvdinfo (pci_pkt.html, spu.html).
/// </summary>
static class Nav
{
    const int Sector = 2048;

    /// <summary>The highlight and the subpicture of `stream` (0 to 31) at the start of `vob`, nulls for what is not
    /// there; and whether it has sound (a still menu has none). At most `sectors` sectors are read.</summary>
    public static (Highlight? Highlight, SubPicture? Picture, bool Sound) Read(Stream vob, int stream, int sectors = 2048)
    {
        var sound = false;
        Highlight? hl = null;
        byte[]? spu = null;
        var got = 0;
        var buffer = new byte[Sector];
        var any = -1;                  // the subpicture stream found first, when `stream` is not there
        List<byte>? other = null;
        var otherSize = 0;
        vob.Position = 0;
        for (var n = 0; n < sectors; n++)
        {
            if (vob.ReadAtLeast(buffer, Sector, false) < Sector) break;
            if (!Start(buffer, 0, 0xba)) continue;
            var at = 14 + (buffer[13] & 7);
            while (at + 6 <= Sector && buffer[at] == 0 && buffer[at + 1] == 0 && buffer[at + 2] == 1)
            {
                var id = buffer[at + 3];
                var length = buffer[at + 4] << 8 | buffer[at + 5];
                var data = at + 6;
                if (id is >= 0xc0 and <= 0xdf) sound = true;
                if (id == 0xbf && hl is null && data < Sector && buffer[data] == 0 && data + 1 + 0x8e + 36 * 18 <= Sector)
                    hl = Pci(buffer.AsSpan(data + 1));
                else if (id == 0xbd && data + 3 < Sector)
                {
                    var payload = data + 3 + buffer[data + 2];
                    var end = Math.Min(Sector, data + length);
                    if (payload < end && buffer[payload] is >= 0x80 and <= 0xaf) sound = true;
                    if (payload < end && (buffer[payload] & 0xe0) == 0x20)
                    {
                        var sub = buffer[payload] & 0x1f;
                        var part = buffer.AsSpan(payload + 1, end - payload - 1);
                        if (sub == stream && got >= 0)
                        {
                            if (spu is null && part.Length >= 2) spu = new byte[part[0] << 8 | part[1]];
                            if (spu is not null)
                            {
                                var take = Math.Min(part.Length, spu.Length - got);
                                part[..take].CopyTo(spu.AsSpan(got));
                                got += take;
                            }
                        }
                        else if (any < 0 || any == sub)
                        {
                            any = sub;
                            if (other is null && part.Length >= 2) { other = []; otherSize = part[0] << 8 | part[1]; }
                            if (other is not null && other.Count < otherSize) other.AddRange(part[..Math.Min(part.Length, otherSize - other.Count)].ToArray());
                        }
                    }
                }
                at = data + length;
            }
            if (hl is not null && spu is not null && got >= spu.Length && sound) break;
        }
        if ((spu is null || got < spu.Length) && other is not null && other.Count >= otherSize) { spu = [.. other]; got = spu.Length; }
        return (hl, spu is not null && got >= spu.Length ? Decode(spu) : null, sound);
    }

    static bool Start(byte[] b, int at, byte id) => b[at] == 0 && b[at + 1] == 0 && b[at + 2] == 1 && b[at + 3] == id;

    /// <summary>The highlight of a PCI (its bytes from PCI_GI on); null when the VOBU has none (hli_ss 0).</summary>
    internal static Highlight? Pci(ReadOnlySpan<byte> pci)
    {
        if ((pci[0x60 + 1] & 3) == 0) return null;
        var mode = pci[0x6e] << 8 | pci[0x6f];
        var groups = Math.Max(1, (mode >> 12) & 3);
        var count = Math.Min(pci[0x71], 36 / groups);
        var schemes = new List<byte[]>();
        for (var i = 0; i < 3; i++) schemes.Add(pci.Slice(0x76 + 8 * i, 8).ToArray());
        var buttons = new List<Button>();
        for (var i = 0; i < count; i++)
        {
            var b = pci.Slice(0x8e + 18 * i, 18);
            var command = 0UL;
            for (var k = 10; k < 18; k++) command = command << 8 | b[k];
            buttons.Add(new Button(i + 1,
                (b[0] & 0x3f) << 4 | b[1] >> 4, (b[3] & 0x3f) << 4 | b[4] >> 4,
                (b[1] & 3) << 8 | b[2], (b[4] & 3) << 8 | b[5],
                b[0] >> 6, b[6] & 0x3f, b[7] & 0x3f, b[8] & 0x3f, b[9] & 0x3f, command, (b[3] >> 6) == 1));
        }
        return new Highlight(buttons, schemes, pci[0x74], pci[0x75]);
    }

    /// <summary>A subpicture unit decoded: its first display control sequence's colours, contrasts, area and field
    /// offsets, then its two fields' run-length lines. Null when it does not add up.</summary>
    internal static SubPicture? Decode(byte[] spu)
    {
        try
        {
            int U16(int at) => spu[at] << 8 | spu[at + 1];
            var colours = new int[4];
            var contrasts = new int[4];
            int x0 = 0, x1 = -1, y0 = 0, y1 = -1, top = 0, bottom = 0;
            var i = U16(2) + 4;
            while (i < spu.Length && spu[i] != 0xff)
            {
                switch (spu[i++])
                {
                    case 0x00: case 0x01: case 0x02: break;
                    case 0x03:
                        colours[3] = spu[i] >> 4; colours[2] = spu[i] & 15; colours[1] = spu[i + 1] >> 4; colours[0] = spu[i + 1] & 15;
                        i += 2;
                        break;
                    case 0x04:
                        contrasts[3] = spu[i] >> 4; contrasts[2] = spu[i] & 15; contrasts[1] = spu[i + 1] >> 4; contrasts[0] = spu[i + 1] & 15;
                        i += 2;
                        break;
                    case 0x05:
                        x0 = spu[i] << 4 | spu[i + 1] >> 4; x1 = (spu[i + 1] & 15) << 8 | spu[i + 2];
                        y0 = spu[i + 3] << 4 | spu[i + 4] >> 4; y1 = (spu[i + 4] & 15) << 8 | spu[i + 5];
                        i += 6;
                        break;
                    case 0x06:
                        top = U16(i); bottom = U16(i + 2);
                        i += 4;
                        break;
                    case 0x07:
                        i += U16(i);
                        break;
                    default: return null;
                }
            }
            int w = x1 - x0 + 1, h = y1 - y0 + 1;
            if (w <= 0 || h <= 0 || w > 1920 || h > 1088) return null;
            var codes = new byte[w * h];
            var at = new[] { top * 2, bottom * 2 };   // in nibbles, per field
            int Nibble(int field) { var n = at[field]++; return (spu[n >> 1] >> ((n & 1) == 0 ? 4 : 0)) & 15; }
            for (var y = 0; y < h; y++)
            {
                var f = y & 1;
                for (var x = 0; x < w;)
                {
                    var v = Nibble(f);
                    if (v < 4) { v = v << 4 | Nibble(f); if (v < 0x10) { v = v << 4 | Nibble(f); if (v < 0x40) v = v << 4 | Nibble(f); } }
                    var run = v >> 2;
                    if (run == 0) run = w - x;
                    var code = (byte)(v & 3);
                    for (var k = 0; k < run && x < w; k++) codes[y * w + x++] = code;
                }
                if ((at[f] & 1) != 0) at[f]++;
            }
            return new SubPicture(x0, y0, w, h, codes, colours, contrasts);
        }
        catch (IndexOutOfRangeException) { return null; }
    }

    /// <summary>The subpicture over a frame of `width` x `height` as a PNG: the selected button's rectangle in its
    /// scheme's selection colours (action colours when `action`), the rest in the subpicture's own. `palette` is the
    /// chain's (0x00YYCrCb).</summary>
    public static byte[] Overlay(SubPicture sp, Highlight? hl, int selected, bool action, IReadOnlyList<uint> palette, int width, int height)
    {
        var button = hl?.Buttons.FirstOrDefault(b => b.N == selected);
        int[]? bc = null, bk = null;
        if (button is { Colour: >= 1 and <= 3 } && hl!.Schemes[button.Colour - 1] is { } s)
        {
            var o = action ? 4 : 0;
            bc = [s[o + 1] & 15, s[o + 1] >> 4, s[o] & 15, s[o] >> 4];
            bk = [s[o + 3] & 15, s[o + 3] >> 4, s[o + 2] & 15, s[o + 2] >> 4];
        }
        var argb = palette.Select(Rgb).ToArray();
        var pixels = new int[width * height];
        for (var y = 0; y < sp.Height; y++)
        {
            var py = sp.Y + y;
            if (py < 0 || py >= height) continue;
            for (var x = 0; x < sp.Width; x++)
            {
                var px = sp.X + x;
                if (px < 0 || px >= width) continue;
                var c = sp.Codes[y * sp.Width + x];
                var inside = bc is not null && px >= button!.X0 && px <= button.X1 && py >= button.Y0 && py <= button.Y1;
                var colour = inside ? bc![c] : sp.Colours[c];
                var alpha = (inside ? bk![c] : sp.Contrasts[c]) * 17;
                if (alpha == 0 || colour >= argb.Length) continue;
                pixels[py * width + px] = alpha << 24 | argb[colour];
            }
        }
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        bitmap.UnlockBits(data);
        using var png = new MemoryStream();
        bitmap.Save(png, ImageFormat.Png);
        return png.ToArray();
    }

    // A palette entry (0x00YYCrCb) as RGB.
    static int Rgb(uint e)
    {
        double y = (e >> 16) & 0xff, cr = ((e >> 8) & 0xff) - 128.0, cb = (e & 0xff) - 128.0;
        static int C(double v) => (int)Math.Clamp(Math.Round(v), 0, 255);
        return C(y + 1.402 * cr) << 16 | C(y - 0.344 * cb - 0.714 * cr) << 8 | C(y + 1.772 * cb);
    }
}
