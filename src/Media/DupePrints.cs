using System.IO.Hashing;
using ImageMagick;

namespace Imostra.Media;

/// <summary>
/// A picture's fingerprint for the duplicate engine (docs/plans/20-PLAN-duplicate-engine.md 3.3): the hash of its bytes,
/// its size upright, its bit depth, two perceptual hashes (a DCT hash and a gradient hash, 64 bits each) of a small grey
/// version in each of the eight turns (<see cref="Lie.Index"/>), and a colour grid. The hash of its pixels is taken only
/// where a pair needs it (<see cref="DupePrints.Pixels"/>). With them what the quality score (3.7) asks of the file: its
/// type, whether it is lossless, a JPEG's quality as estimated from its quantization tables, whether it has a colour
/// profile; and the time zone offset of its date taken, which Windows' properties do not give (3.9). A picture that
/// cannot be decoded has the byte hash only.
/// </summary>
sealed record DupePrint(int Width, int Height, int Depth, UInt128 Bytes, ulong[] PHash, ulong[] DHash, byte[] Colour, string? Offset,
    string Type = "", bool Lossless = false, int Quality = 0, bool Profile = false)
{
    public bool Decoded => PHash.Length == 8;

    /// <summary>The hash of its pixels as it lies upright (not turned), once taken; null before.</summary>
    public UInt128? Pixels { get; set; }

    /// <summary>Width over height, upright.</summary>
    public double Aspect => Height == 0 ? 0 : (double)Width / Height;

    // One print is one file's: equal only to itself (its pixel hash is filled in later, so a value's hash would change).
    public bool Equals(DupePrint? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
}

static class DupePrints
{
    /// <summary>The fingerprints' version: part of the engine's (3.2, The same every time). A print kept by another
    /// version is made again.</summary>
    public const int Version = 1;

    /// <summary>The side of the small grey version the perceptual hashes and the colour grid are taken from.</summary>
    const int Small = 64;

    /// <summary>The colour grid's cells per side.</summary>
    public const int Cells = 4;

    // ---------- Making one ----------

    /// <summary>The fingerprint of a file, read and decoded now (Magick.NET only, plan 19 3.11, so it is the same on every PC).</summary>
    public static DupePrint Make(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var hash = XxHash128.HashToUInt128(bytes);
        try
        {
            using var image = Decode(path, bytes, out var width, out var height, out var depth);
            var offset = image.GetExifProfile()?.GetValue(ExifTag.OffsetTimeOriginal)?.Value;
            var raw = RawOrientation.IsRaw(path);
            var type = raw ? "RAW" : image.Format.ToString().ToUpperInvariant();
            var lossless = raw || image.Format is MagickFormat.Png or MagickFormat.Tiff or MagickFormat.Bmp or MagickFormat.Bmp3;
            var quality = !raw && image.Format == MagickFormat.Jpeg ? (int)image.Quality : 0;
            var profile = image.GetColorProfile() is not null;
            image.Resize(new MagickGeometry(Small, Small) { IgnoreAspectRatio = true });
            image.Depth = 8;
            var rgb = image.ToByteArray(MagickFormat.Rgb);
            var grey = new double[Small * Small];
            for (var i = 0; i < grey.Length; i++) grey[i] = 0.299 * rgb[i * 3] + 0.587 * rgb[i * 3 + 1] + 0.114 * rgb[i * 3 + 2];
            var p = new ulong[8];
            var d = new ulong[8];
            foreach (var t in Lie.All)
            {
                var g = t.Apply(grey, Small);
                p[t.Index] = PHash(g, Small);
                d[t.Index] = DHash(g, Small);
            }
            return new DupePrint(width, height, depth, hash, p, d, ColourGrid(rgb, Small), offset, type, lossless, quality, profile);
        }
        catch (MagickException) { return Undecoded(hash); }
    }

    static DupePrint Undecoded(UInt128 hash) => new(0, 0, 0, hash, [], [], [], null);

    /// <summary>The picture decoded whole and upright, with its size upright and its bit depth. A RAW: its embedded
    /// preview (the camera's own JPEG of the shot) turned by its sidecar's orientation or its own, its size the RAW's;
    /// without a preview, developed. Any other: by its EXIF orientation.</summary>
    static MagickImage Decode(string path, byte[] bytes, out int width, out int height, out int depth)
    {
        if (RawOrientation.IsRaw(path))
        {
            var orientation = RawOrientation.FromSidecar(path) ?? Codecs.RawOwnOrientation(path);
            if (Codecs.RawPreview(path) is { } preview)
            {
                var image = new MagickImage(preview);
                image.Orientation = (ImageMagick.Orientation)orientation;
                image.AutoOrient();
                // The RAW's own size (the preview may be smaller), lying as the upright preview does.
                var info = new MagickImageInfo(path);
                (width, height) = ((int)info.Width, (int)info.Height);
                if (width > height != image.Width > image.Height) (width, height) = (height, width);
                depth = 16;
                return image;
            }
            var developed = new MagickImage(path);
            developed.AutoOrient();
            (width, height, depth) = ((int)developed.Width, (int)developed.Height, 16);
            return developed;
        }
        var picture = new MagickImage(bytes);
        picture.AutoOrient();
        (width, height, depth) = ((int)picture.Width, (int)picture.Height, picture.Depth > 8 ? 16 : 8);
        return picture;
    }

    /// <summary>The hash of a picture's pixels, upright, then turned so (the turn a pair's perceptual hashes found): in
    /// one pixel form (3.3), 8 bits per channel or 16 as decoded, an alpha channel only when it is not opaque everywhere,
    /// the values as stored. Null when it cannot be decoded.</summary>
    public static UInt128? PixelHash(string path, Lie turn)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            using var image = Decode(path, bytes, out _, out _, out var depth);
            if (turn.Mirrored) image.Flop();
            if (turn.Degrees != 0) image.Rotate(turn.Degrees);
            var alpha = image.HasAlpha && !image.IsOpaque;
            image.Depth = (uint)depth;
            var pixels = image.ToByteArray(alpha ? MagickFormat.Rgba : MagickFormat.Rgb);
            var hash = new XxHash128();
            hash.Append(BitConverter.GetBytes(image.Width));
            hash.Append(BitConverter.GetBytes(image.Height));
            hash.Append([(byte)depth, (byte)(alpha ? 4 : 3)]);
            hash.Append(pixels);
            return hash.GetCurrentHashAsUInt128();
        }
        catch (Exception ex) when (ex is MagickException or IOException or UnauthorizedAccessException) { return null; }
    }

    // ---------- The hashes ----------

    /// <summary>The DCT hash: the grey grid made 32 x 32, its 2D DCT, the 8 x 8 lowest frequencies after the first row
    /// and column, each bit set when above their median.</summary>
    internal static ulong PHash(double[] grey, int n)
    {
        const int N = 32;
        var g = Resample(grey, n, n, N, N);
        var cos = new double[N * N];
        for (var u = 0; u < N; u++)
            for (var x = 0; x < N; x++) cos[u * N + x] = Math.Cos((2 * x + 1) * u * Math.PI / (2 * N));
        var coef = new double[64];
        for (var v = 1; v <= 8; v++)
            for (var u = 1; u <= 8; u++)
            {
                double sum = 0;
                for (var y = 0; y < N; y++)
                {
                    double row = 0;
                    for (var x = 0; x < N; x++) row += g[y * N + x] * cos[u * N + x];
                    sum += row * cos[v * N + y];
                }
                coef[(v - 1) * 8 + (u - 1)] = sum;
            }
        var sorted = (double[])coef.Clone();
        Array.Sort(sorted);
        var median = (sorted[31] + sorted[32]) / 2;
        ulong bits = 0;
        for (var i = 0; i < 64; i++) if (coef[i] > median) bits |= 1UL << i;
        return bits;
    }

    /// <summary>The gradient hash: the grey grid made 9 x 8, each bit set when a cell is darker than the one right of it.</summary>
    internal static ulong DHash(double[] grey, int n)
    {
        var g = Resample(grey, n, n, 9, 8);
        ulong bits = 0;
        for (var y = 0; y < 8; y++)
            for (var x = 0; x < 8; x++)
                if (g[y * 9 + x] < g[y * 9 + x + 1]) bits |= 1UL << (y * 8 + x);
        return bits;
    }

    /// <summary>A grid scaled to another size by the mean of the area each new cell covers.</summary>
    internal static double[] Resample(double[] src, int sw, int sh, int dw, int dh)
    {
        var d = new double[dw * dh];
        double fx = (double)sw / dw, fy = (double)sh / dh;
        for (var y = 0; y < dh; y++)
            for (var x = 0; x < dw; x++)
            {
                double x0 = x * fx, x1 = x0 + fx, y0 = y * fy, y1 = y0 + fy, sum = 0;
                for (var sy = (int)y0; sy < Math.Min(sh, (int)Math.Ceiling(y1)); sy++)
                {
                    var wy = Math.Min(y1, sy + 1) - Math.Max(y0, sy);
                    for (var sx = (int)x0; sx < Math.Min(sw, (int)Math.Ceiling(x1)); sx++)
                        sum += src[sy * sw + sx] * wy * (Math.Min(x1, sx + 1) - Math.Max(x0, sx));
                }
                d[y * dw + x] = sum / (fx * fy);
            }
        return d;
    }

    /// <summary>The mean colour (red, green, blue) of each cell of a <see cref="Cells"/> x <see cref="Cells"/> grid.</summary>
    static byte[] ColourGrid(byte[] rgb, int n)
    {
        var grid = new byte[Cells * Cells * 3];
        var cell = n / Cells;
        for (var cy = 0; cy < Cells; cy++)
            for (var cx = 0; cx < Cells; cx++)
                for (var c = 0; c < 3; c++)
                {
                    long sum = 0;
                    for (var y = cy * cell; y < (cy + 1) * cell; y++)
                        for (var x = cx * cell; x < (cx + 1) * cell; x++) sum += rgb[(y * n + x) * 3 + c];
                    grid[(cy * Cells + cx) * 3 + c] = (byte)Math.Round((double)sum / (cell * cell));
                }
        return grid;
    }

    // ---------- Kept in the media store ----------

    static readonly Lru<string, DupePrint> memory = new(p => 200 + p.Colour.Length);

    /// <summary>A file's fingerprint: from memory, the media store, else made and kept (with the engine's version), made
    /// again when the file changed. Null when the file is not there. Off the window's thread.</summary>
    public static DupePrint? Of(string path)
    {
        FileInfo info;
        try
        {
            info = new FileInfo(path);
            if (!info.Exists) return null;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
        var (size, changed) = (info.Length, Library.Stamp(path, info.LastWriteTimeUtc.Ticks));
        var key = Library.MemoryKey(path, size, changed, -1);
        if (memory.Get(key) is { } kept) return kept;
        if (Library.Known(path, size, changed) is { } k && k.Store.GetPrint(k.Entry.Id) is { } blob && Read(blob) is { } stored)
        {
            memory.Put(key, stored);
            return stored;
        }
        DupePrint made;
        try { made = Make(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        memory.Put(key, made);
        Keep(path, size, changed, made);
        return made;
    }

    /// <summary>The hash of a file's pixels turned so: the upright one kept with its fingerprint once taken.</summary>
    public static UInt128? Pixels(string path, DupePrint print, Lie turn)
    {
        if (turn != Lie.None) return PixelHash(path, turn);
        if (print.Pixels is { } kept) return kept;
        if (PixelHash(path, Lie.None) is not { } hash) return null;
        print.Pixels = hash;
        try
        {
            var info = new FileInfo(path);
            if (info.Exists) Keep(path, info.Length, Library.Stamp(path, info.LastWriteTimeUtc.Ticks), print);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return hash;
    }

    static void Keep(string path, long size, long changed, DupePrint print)
    {
        var blob = Write(print);
        Writer.Do(Library.StoresFor(path, true).Write, s => s.PutPrint(s.Upsert(path, size, changed, null), blob));
    }

    /// <summary>Fingerprints of many files, read in parallel through the reading pools (one pool per drive or share, so a
    /// network folder holds up only its own work) and decoded at most one per core. Null for a file not there.</summary>
    public static async Task<Dictionary<string, DupePrint?>> Many(IReadOnlyList<string> paths, string owner, CancellationToken cancel)
    {
        using var stop = cancel.Register(() => Reading.Drop(owner));
        var tasks = paths.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => (Path: p, Task: Reading.Run(p, owner, Reading.Kind.ReadAhead, () => cancel.IsCancellationRequested ? null : Reading.Decode(() => Of(p)))))
            .ToList();
        var result = new Dictionary<string, DupePrint?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, task) in tasks)
        {
            try { result[path] = await task.ConfigureAwait(false); }
            catch (TaskCanceledException) { cancel.ThrowIfCancellationRequested(); }
        }
        cancel.ThrowIfCancellationRequested();
        return result;
    }

    // The store's blob: the version first, so another version reads as none.
    internal static byte[] Write(DupePrint p)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Version);
        w.Write(p.Width); w.Write(p.Height); w.Write(p.Depth);
        w.Write((ulong)(p.Bytes >> 64)); w.Write((ulong)p.Bytes);
        w.Write(p.PHash.Length);
        foreach (var h in p.PHash) w.Write(h);
        foreach (var h in p.DHash) w.Write(h);
        w.Write(p.Colour.Length); w.Write(p.Colour);
        w.Write(p.Offset ?? "");
        w.Write(p.Type); w.Write(p.Lossless); w.Write(p.Quality); w.Write(p.Profile);
        w.Write(p.Pixels.HasValue);
        if (p.Pixels is { } px) { w.Write((ulong)(px >> 64)); w.Write((ulong)px); }
        w.Flush();
        return ms.ToArray();
    }

    internal static DupePrint? Read(byte[] blob)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(blob));
            if (r.ReadInt32() != Version) return null;
            var (w, h, depth) = (r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            var bytes = new UInt128(r.ReadUInt64(), r.ReadUInt64());
            var n = r.ReadInt32();
            var p = new ulong[n];
            var d = new ulong[n];
            for (var i = 0; i < n; i++) p[i] = r.ReadUInt64();
            for (var i = 0; i < n; i++) d[i] = r.ReadUInt64();
            var colour = r.ReadBytes(r.ReadInt32());
            var offset = r.ReadString();
            var print = new DupePrint(w, h, depth, bytes, p, d, colour, offset.Length == 0 ? null : offset,
                r.ReadString(), r.ReadBoolean(), r.ReadInt32(), r.ReadBoolean());
            if (r.ReadBoolean()) print.Pixels = new UInt128(r.ReadUInt64(), r.ReadUInt64());
            return print;
        }
        catch (EndOfStreamException) { return null; }
    }
}
