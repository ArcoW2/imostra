using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using static Imostra.Media.Wic;

namespace Imostra.Media;

/// <summary>
/// Pictures turned and flipped without loss (docs/plans/executed/13-PLAN-rotate.md): the picture made upright as its orientation
/// tag says, then turned as asked, the tag set to normal. A JPEG through WIC's encoder turning its compressed blocks
/// (BitmapTransform), checked by turning the result back and comparing its pixels with the original's before it takes
/// the file's place; a turn that would move a JPEG's partial edge blocks drops them through libjpeg-turbo (LosslessJpeg),
/// checked the same way (Correct orientation refuses it). PNG, TIFF, BMP: the same pixels
/// written again. RAW, HEIC and the like: only the orientation tag (their pixels are never touched). The files' dates
/// kept. Run on an STA thread.
/// </summary>
static class Turn
{
    public enum How { Left, Right, Half, FlipHorizontal, FlipVertical, Correct }

    // A turn or flip as a 2x2 matrix on screen coordinates (x right, y down).
    internal readonly record struct M(int A, int B, int C, int D)
    {
        public static readonly M I = new(1, 0, 0, 1);
        public static readonly M R90 = new(0, -1, 1, 0);     // a quarter turn clockwise
        public static readonly M FlipH = new(-1, 0, 0, 1);
        public static readonly M FlipV = new(1, 0, 0, -1);
        public static M operator *(M p, M q) => new(p.A * q.A + p.B * q.C, p.A * q.B + p.B * q.D, p.C * q.A + p.D * q.C, p.C * q.B + p.D * q.D);
        public M Pow(int n) { var m = I; for (var k = 0; k < n; k++) m = this * m; return m; }
        public (int X, int Y) Of(int x, int y) => (A * x + B * y, C * x + D * y);
    }

    /// <summary>What a picture with EXIF orientation `o` needs to stand as meant (1 normal, 2 to 8 turned and/or mirrored).</summary>
    internal static M Upright(int o) => o switch
    {
        2 => M.FlipH,
        3 => M.R90.Pow(2),
        4 => M.FlipV,
        5 => new M(0, 1, 1, 0),     // transpose
        6 => M.R90,
        7 => new M(0, -1, -1, 0),   // transverse
        8 => M.R90.Pow(3),
        _ => M.I,
    };

    internal static M Of(How how) => how switch
    {
        How.Left => M.R90.Pow(3),
        How.Right => M.R90,
        How.Half => M.R90.Pow(2),
        How.FlipHorizontal => M.FlipH,
        How.FlipVertical => M.FlipV,
        _ => M.I,
    };

    /// <summary>WIC's options (rotation 0 to 3 quarter turns clockwise, 8 flip horizontal, 16 flip vertical) for a
    /// matrix: WIC turns first, then flips.</summary>
    internal static int WicOptions(M m)
    {
        if (m == M.FlipV) return 16;   // a flip alone, not a half turn and a flip: the JPEG encoder does that one losslessly
        for (var r = 0; r < 4; r++)
            foreach (var flip in new[] { false, true })
                if ((flip ? M.FlipH * M.R90.Pow(r) : M.R90.Pow(r)) == m) return r + (flip ? 8 : 0);
        throw new ArgumentException("not a turn or flip");
    }

    /// <summary>The orientation tag that says `m` (the inverse of Upright).</summary>
    internal static int TagOf(M m)
    {
        for (var o = 1; o <= 8; o++) if (Upright(o) == m) return o;
        return 1;
    }

    /// <summary>Turns one file the way its kind has always been turned (the image of a JPEG, PNG, TIFF or BMP; a RAW's
    /// orientation in its sidecar or, `rawInFile`, in itself; the orientation of the others); null when done, else why not.</summary>
    public static string? Do(string path, How how, bool keepDates, bool rawInFile = false)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var way = ext is ".jpg" or ".jpeg" or ".jpe" or ".jfif" or ".png" or ".tif" or ".tiff" or ".bmp" or ".dib" ? TurnWays.Way.Image
            : RawOrientation.IsRaw(path) && !rawInFile ? TurnWays.Way.Sidecar : TurnWays.Way.Orientation;
        return Do(path, how, keepDates, way);
    }

    /// <summary>Turns one file the given way (docs/plans/executed/13-PLAN-rotate.md 3.11); null when done, else why not. Correct
    /// orientation always turns the image.</summary>
    public static string? Do(string path, How how, bool keepDates, TurnWays.Way way)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".gif") return "a GIF is not turned (it may have several frames)";
        if (way == TurnWays.Way.Skip) return "skipped";
        var pixels = ext is ".jpg" or ".jpeg" or ".jpe" or ".jfif" or ".png" or ".tif" or ".tiff" or ".bmp" or ".dib";
        if (how == How.Correct) way = TurnWays.Way.Image;
        DateTime created = default, modified = default;
        try { (created, modified) = (File.GetCreationTimeUtc(path), File.GetLastWriteTimeUtc(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
        var tag = Orientation(path);
        // A sidecar's orientation counts before the file's own.
        var side = RawOrientation.FromSidecar(path);
        var current = side ?? tag;
        var next = TagOf(Of(how) * Upright(current));
        string? error;
        switch (way)
        {
            case TurnWays.Way.Image:
                if (!pixels)
                    return how == How.Correct
                        ? RawOrientation.IsRaw(path) ? "a RAW's pixels are not turned; its orientation is left as it is"
                            : "its pixels are not turned (only a JPEG, PNG, TIFF or BMP); its orientation is left as it is"
                        : "its pixels are not turned (only a JPEG, PNG, TIFF or BMP)";
                var total = Of(how) * Upright(current);
                if (total == M.I && tag == 1 && side is null or 1) return how == How.Correct ? null : "nothing to turn";
                // A JPEG's partial edge blocks that this turn would move are dropped (the partial row's Change the image,
                // 3.5); Correct orientation refuses that (3.7).
                error = Pixels(path, total, jpeg: ext is not (".png" or ".tif" or ".tiff" or ".bmp" or ".dib"), dropEdge: how != How.Correct);
                // The pixels stand as meant now: a sidecar's orientation normal too.
                if (error is null && side is not null and not 1) error = RawOrientation.ToSidecar(path, 1);
                break;
            case TurnWays.Way.Sidecar:
                error = RawOrientation.ToSidecar(path, next);
                if (error is not null) return error;
                Library.InfoWritten(path);
                return null;
            case TurnWays.Way.Orientation:
                if (RawOrientation.IsRaw(path)) error = RawOrientation.ToRaw(path, next, () => Orientation(path));
                else
                {
                    error = InfoEdit.Write(path, new JsonObject { ["System.Photo.Orientation"] = next }, keepDates);
                    // Checked as every write: read back, else put back and refused.
                    if (error is null && Orientation(path) != next)
                    {
                        InfoEdit.Write(path, new JsonObject { ["System.Photo.Orientation"] = tag }, keepDates);
                        error = "Windows did not keep the orientation written";
                    }
                    if (error is not null)
                        return $"Windows cannot write the orientation of this {ext.TrimStart('.').ToUpperInvariant()} file ({error}); the file is left as it is";
                }
                // The sidecar counts first: kept the same.
                if (error is null && side is not null) error = RawOrientation.ToSidecar(path, next);
                if (error is not null) return error;
                Library.InfoWritten(path);
                return null;
            default:
                return "not turned: how was not chosen";
        }
        if (error is not null) return error;
        if (keepDates)
            try
            {
                File.SetCreationTimeUtc(path, created);
                File.SetLastWriteTimeUtc(path, modified);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"turned, but the dates could not be kept: {ex.Message}"; }
        Library.InfoWritten(path);
        return null;
    }

    /// <summary>Whether turning this JPEG's image would move its partial edge blocks (3.5).</summary>
    internal static bool MovesPartialEdges(string path, How how)
    {
        if (PartialEdges(path) is not { } edges) return false;
        var m = Of(how) * Upright(RawOrientation.FromSidecar(path) ?? Orientation(path));
        return edges.Right && !Stays(m.Of(1, 0)) || edges.Bottom && !Stays(m.Of(0, 1));
    }

    // A partial edge stays where it is (right or bottom) after a turn that sends it this way.
    static bool Stays((int X, int Y) d) => d is (1, 0) or (0, 1);

    /// <summary>What changing this JPEG's image for this turn drops (3.5), the edges named as the picture is shown now:
    /// "7 pixels from the right edge"; null when nothing.</summary>
    internal static string? EdgeDropped(string path, How how)
    {
        if (how == How.Correct || Frame(path) is not { } f) return null;
        var shown = Upright(RawOrientation.FromSidecar(path) ?? Orientation(path));
        var m = Of(how) * shown;
        static string Edge((int X, int Y) d) => d switch { (1, 0) => "right", (-1, 0) => "left", (0, 1) => "bottom", _ => "top" };
        static string Pixels(int n) => n == 1 ? "1 pixel" : $"{n} pixels";
        var parts = new List<string>();
        if (f.W % f.BlockW != 0 && !Stays(m.Of(1, 0))) parts.Add($"{Pixels(f.W % f.BlockW)} from the {Edge(shown.Of(1, 0))} edge");
        if (f.H % f.BlockH != 0 && !Stays(m.Of(0, 1))) parts.Add($"{Pixels(f.H % f.BlockH)} from the {Edge(shown.Of(0, 1))} edge");
        return parts.Count == 0 ? null : string.Join(" and ", parts);
    }

    static int Orientation(string path)
    {
        var read = InfoEdit.Read(path);
        var f = read["groups"]?.AsArray().SelectMany(g => g!["fields"]!.AsArray()).OfType<JsonObject>()
            .FirstOrDefault(x => x["name"]?.GetValue<string>() == "System.Photo.Orientation");
        return f?["value"] is JsonValue v && v.TryGetValue<double>(out var o) && o is >= 1 and <= 8 ? (int)o : 1;
    }

    // The pixels turned: a JPEG in its compressed blocks (WIC's encoder), the others decoded and written again with the
    // same pixel format. Written beside the file, checked, then put in its place.
    static string? Pixels(string path, M m, bool jpeg, bool dropEdge)
    {
        var options = WicOptions(m);
        var moves = false;
        if (jpeg && PartialEdges(path) is { } edges)
        {
            // The right or bottom edge has partial blocks: they cannot be moved losslessly; the turn is perfect only when
            // those edges stay at the right or bottom (3.5).
            moves = edges.Right && !Stays(m.Of(1, 0)) || edges.Bottom && !Stays(m.Of(0, 1));
            if (moves && !dropEdge)
                return $"its {(edges.Right ? "width" : "height")} is not a whole number of {(edges.Right ? edges.BlockW : edges.BlockH)}-pixel blocks: this turn cannot be done without loss";
        }
        var dir = Path.GetDirectoryName(path)!;
        var temp = Path.Combine(dir, "." + Path.GetFileName(path) + ".imostra-turn");
        var check = Path.Combine(dir, "." + Path.GetFileName(path) + ".imostra-check");
        var factory = (IWICImagingFactory)new WICImagingFactory();
        try
        {
            if (moves)
            {
                if (DropEdge(factory, path, m, temp, check) is { } dropFailed) return dropFailed;
                File.SetAttributes(temp, File.GetAttributes(path));
                File.Replace(temp, path, null, ignoreMetadataErrors: true);
                return null;
            }
            // A turn and a flip together (orientations 5 and 7) in two steps, each lossless; WIC's both at once is not.
            int[] Steps(int o) => (o & 3) != 0 && (o & 24) != 0 ? [o & 3, o & 24] : [o];
            if (Run(factory, path, temp, Steps(options), jpeg) is { } failed) return failed;
            // Lossless or nothing: the turned file turned back must give the original's pixels.
            if (Run(factory, temp, check, Steps(WicOptions(Inverse(m))), jpeg) is { } back) return $"the turn could not be checked: {back}";
            if (!SamePixels(factory, path, check)) return "Windows could not turn it without changing its pixels; the file is left as it is";
            File.SetAttributes(temp, File.GetAttributes(path));
            File.Replace(temp, path, null, ignoreMetadataErrors: true);
            return null;
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException) { return ex.Message; }
        finally
        {
            Marshal.ReleaseComObject(factory);
            TryDelete(temp);
            TryDelete(check);
        }
    }

    // The steps one after another, through a file between them.
    static string? Run(IWICImagingFactory factory, string from, string to, int[] steps, bool jpeg)
    {
        if (steps.Length == 1) return Write(factory, from, to, steps[0], jpeg);
        var between = to + ".step";
        try
        {
            return Write(factory, from, between, steps[0], jpeg) ?? Write(factory, between, to, steps[1], jpeg);
        }
        finally { TryDelete(between); }
    }

    // A JPEG whose turn would move its partial edge blocks, into `to`: libjpeg-turbo turns its blocks and drops those
    // (3.5), the orientation tag set to normal. Checked as every turn: the result turned back must decode to the
    // original's pixels cut to what is kept (both cut on whole blocks, without loss).
    static string? DropEdge(IWICImagingFactory factory, string path, M m, string to, string check)
    {
        var original = File.ReadAllBytes(path);
        var (turned, error) = LosslessJpeg.Turned(original, m, trim: true);
        if (turned is null) return error;
        LosslessJpeg.SetNormal(turned);
        var (back, backError) = LosslessJpeg.Turned(turned, Inverse(m), trim: false);
        if (back is null) return $"the turn could not be checked: {backError}";
        if (Frame(new MemoryStream(back)) is not { } kept) return "the turn could not be checked: its result has no frame";
        var (cut, cutError) = LosslessJpeg.Cropped(original, kept.W, kept.H);
        if (cut is null) return $"the turn could not be checked: {cutError}";
        var keptFile = check + ".kept";
        try
        {
            File.WriteAllBytes(check, back);
            File.WriteAllBytes(keptFile, cut);
            if (!SamePixels(factory, keptFile, check)) return "its edge could not be dropped without changing the rest; the file is left as it is";
            File.WriteAllBytes(to, turned);
            return null;
        }
        finally { TryDelete(keptFile); }
    }

    internal static M Inverse(M m) { for (var k = 1; k < 8; k++) if (m.Pow(k) * m == M.I) return m.Pow(k); return M.I; }

    // `from` turned into `to` (options as WIC's), its metadata copied and its orientation tag set to normal.
    static string? Write(IWICImagingFactory factory, string from, string to, int options, bool jpeg)
    {
        IWICBitmapDecoder? decoder = null;
        IWICBitmapFrameDecode? frame = null;
        IWICBitmapFlipRotator? rotator = null;
        IWICStream? stream = null;
        IWICBitmapEncoder? encoder = null;
        IWICBitmapFrameEncode? frameOut = null;
        IWICMetadataQueryWriter? writer = null;
        IPropertyBag2? bag = null;
        var bagOut = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            Check(factory.CreateDecoderFromFilename(from, IntPtr.Zero, GenericRead, CacheOnLoad, out decoder));
            Check(decoder.GetFrameCount(out var frames));
            if (frames != 1) return "a file of several pictures is not turned";
            Check(decoder.GetContainerFormat(out var format));
            Check(decoder.GetFrame(0, out frame));
            Check(factory.CreateStream(out stream));
            Check(stream.InitializeFromFilename(to, GenericWrite));
            Check(factory.CreateEncoder(ref format, IntPtr.Zero, out encoder));
            Check(encoder.Initialize(stream, NoCache));
            Marshal.WriteIntPtr(bagOut, IntPtr.Zero);
            Check(encoder.CreateNewFrame(out frameOut, bagOut));
            var bagPtr = Marshal.ReadIntPtr(bagOut);
            if (jpeg)
            {
                // The JPEG encoder turns the decoder's frame in its compressed blocks.
                bag = (IPropertyBag2)Marshal.GetObjectForIUnknown(bagPtr);
                // One PROPBAG2 (its name at offset 16 on x64) and one VARIANT (VT_UI1, the options in its value), by hand:
                // .NET's marshalling of them needs a type library Windows does not register.
                var prop = Marshal.AllocHGlobal(40);
                var variant = Marshal.AllocHGlobal(24);
                var name = Marshal.StringToCoTaskMemUni("BitmapTransform");
                try
                {
                    for (var k = 0; k < 40; k++) Marshal.WriteByte(prop, k, 0);
                    for (var k = 0; k < 24; k++) Marshal.WriteByte(variant, k, 0);
                    Marshal.WriteIntPtr(prop, 16, name);
                    Marshal.WriteInt16(variant, 0, 17);   // VT_UI1
                    Marshal.WriteByte(variant, 8, (byte)options);
                    Check(bag.Write(1, prop, variant));
                }
                finally
                {
                    Marshal.FreeHGlobal(prop);
                    Marshal.FreeHGlobal(variant);
                    Marshal.FreeCoTaskMem(name);
                }
            }
            Check(frameOut.Initialize(bagPtr));
            if (bagPtr != IntPtr.Zero) Marshal.Release(bagPtr);
            if (frame is IWICMetadataBlockReader blocks && frameOut is IWICMetadataBlockWriter into) into.InitializeFromBlockReader(blocks);
            Check(frameOut.GetMetadataQueryWriter(out writer));
            var pv = new PropVariant { vt = VtUi2, l = 1 };
            writer.SetMetadataByName(jpeg ? "/app1/ifd/{ushort=274}" : "/ifd/{ushort=274}", ref pv);   // none: nothing to set
            IWICBitmapSource source = frame;
            if (!jpeg)
            {
                Check(factory.CreateBitmapFlipRotator(out rotator));
                Check(rotator.Initialize(frame, options));
                source = rotator;
                Check(frame.GetPixelFormat(out var pixelFormat));
                Check(frameOut.SetPixelFormat(ref pixelFormat));
            }
            Check(frameOut.WriteSource(source, IntPtr.Zero));
            Check(frameOut.Commit());
            Check(encoder.Commit());
            return null;
        }
        catch (COMException ex) { return ex.Message; }
        finally
        {
            Marshal.FreeHGlobal(bagOut);
            foreach (var o in new object?[] { bag, writer, frameOut, encoder, stream, rotator, frame, decoder })
                if (o is not null) Marshal.ReleaseComObject(o);
        }
    }

    // A JPEG's block size (8 or 16 by its colour sampling) and whether its right or bottom edge has partial blocks:
    // from its frame header (SOF), read only.
    internal static (bool Right, bool Bottom, int BlockW, int BlockH)? PartialEdges(string path) =>
        Frame(path) is { } f && (f.W % f.BlockW != 0 || f.H % f.BlockH != 0)
            ? (f.W % f.BlockW != 0, f.H % f.BlockH != 0, f.BlockW, f.BlockH) : null;

    static (int W, int H, int BlockW, int BlockH)? Frame(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Frame(f);
    }

    // A JPEG's size and block size, from its frame header (SOF).
    internal static (int W, int H, int BlockW, int BlockH)? Frame(Stream f)
    {
        using var r = new BinaryReader(f, System.Text.Encoding.ASCII, leaveOpen: true);
        if (r.ReadByte() != 0xFF || r.ReadByte() != 0xD8) return null;
        while (f.Position < f.Length - 4)
        {
            if (r.ReadByte() != 0xFF) continue;
            var marker = r.ReadByte();
            while (marker == 0xFF) marker = r.ReadByte();
            if (marker is 0xD8 or 0x01 || marker is >= 0xD0 and <= 0xD7) continue;
            var length = r.ReadByte() << 8 | r.ReadByte();
            if (marker is >= 0xC0 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                r.ReadByte();   // precision
                var h = r.ReadByte() << 8 | r.ReadByte();
                var w = r.ReadByte() << 8 | r.ReadByte();
                int count = r.ReadByte(), maxH = 1, maxV = 1;
                for (var c = 0; c < count; c++)
                {
                    r.ReadByte();
                    var s = r.ReadByte();
                    maxH = Math.Max(maxH, s >> 4);
                    maxV = Math.Max(maxV, s & 15);
                    r.ReadByte();
                }
                return (w, h, 8 * maxH, 8 * maxV);
            }
            f.Seek(length - 2, SeekOrigin.Current);
        }
        return null;
    }

    static bool SamePixels(IWICImagingFactory factory, string a, string b)
    {
        var pa = Pixels(factory, a);
        var pb = Pixels(factory, b);
        return pa is not null && pb is not null && pa.Value.W == pb.Value.W && pa.Value.H == pb.Value.H && pa.Value.Data.AsSpan().SequenceEqual(pb.Value.Data);
    }

    static (uint W, uint H, byte[] Data)? Pixels(IWICImagingFactory factory, string path)
    {
        IWICBitmapDecoder? decoder = null;
        IWICBitmapFrameDecode? frame = null;
        IWICFormatConverter? converter = null;
        try
        {
            if (factory.CreateDecoderFromFilename(path, IntPtr.Zero, GenericRead, CacheOnLoad, out decoder) < 0) return null;
            Check(decoder.GetFrame(0, out frame));
            Check(frame.GetSize(out var w, out var h));
            Check(factory.CreateFormatConverter(out converter));
            var bgra = Bgra32;
            Check(converter.Initialize(frame, ref bgra, 0, IntPtr.Zero, 0, 0));
            var data = new byte[checked((int)(w * h * 4))];
            var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            try { Check(converter.CopyPixels(IntPtr.Zero, w * 4, (uint)data.Length, handle.AddrOfPinnedObject())); }
            finally { handle.Free(); }
            return (w, h, data);
        }
        catch (COMException) { return null; }
        finally
        {
            foreach (var o in new object?[] { converter, frame, decoder }) if (o is not null) Marshal.ReleaseComObject(o);
        }
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
    const int CacheOnLoad = 1, NoCache = 2;
    const ushort VtUi2 = 18;
    static readonly Guid Bgra32 = new("6fddc324-4e03-4bfe-b185-3d77768dc90f");
}
