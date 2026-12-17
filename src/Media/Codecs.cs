using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ImageMagick;

namespace Imostra.Media;

/// <summary>
/// The one place that picks the codec per format and use (docs/plans/19-PLAN-convert.md 3.11). Imostra brings Magick.NET
/// (ImageMagick, Q16), so it reads and writes the same formats on every PC: Convert and the fingerprints always go
/// through it; showing uses Windows' codecs where the PC has them and Magick.NET where it has none (<see cref="Picture"/>,
/// asked by RawOrientation.Make when Windows gave nothing). HEIC is the one type Magick.NET cannot write: Windows' HEIF
/// encoder writes it where it is installed (3.3). libjpeg-turbo stays for lossless JPEG transforms (LosslessJpeg).
/// </summary>
static class Codecs
{
    /// <summary>Magick.NET's and ImageMagick's versions, for About.</summary>
    public static string Version => $"{typeof(MagickImage).Assembly.GetName().Version?.ToString(3)} (ImageMagick {MagickNET.ImageMagickVersion.Split(' ').ElementAtOrDefault(1)})";

    // The extensions of each format Imostra offers, read by Magick.NET (checked on 2026-12-04, Magick.NET 15.1.1).
    static readonly (MagickFormat Format, string[] Exts)[] Formats =
    [
        (MagickFormat.Jpeg, [".jpg", ".jpeg", ".jpe", ".jfif"]), (MagickFormat.Png, [".png"]), (MagickFormat.Tiff, [".tif", ".tiff"]),
        (MagickFormat.WebP, [".webp"]), (MagickFormat.Heic, [".heic", ".heif"]), (MagickFormat.Avif, [".avif"]),
        (MagickFormat.Jxl, [".jxl"]), (MagickFormat.Bmp, [".bmp"]), (MagickFormat.Gif, [".gif"]),
        // Read only (no Convert to them), where Windows has no codec: Photoshop's merged picture; drawings (SVG through
        // librsvg, Windows' metafiles), drawn at the size asked. EPS, AI and PS need Ghostscript, which is not shipped.
        (MagickFormat.Psd, [".psd"]), (MagickFormat.Psb, [".psb"]),
        (MagickFormat.Svg, [".svg"]), (MagickFormat.Svgz, [".svgz"]), (MagickFormat.Emf, [".emf"]), (MagickFormat.Wmf, [".wmf"]),
    ];

    static readonly HashSet<string> Vectors = new(StringComparer.OrdinalIgnoreCase) { ".svg", ".svgz", ".emf", ".wmf" };

    /// <summary>The extensions Magick.NET reads: the formats above and every RAW type (through LibRaw).</summary>
    public static IReadOnlyCollection<string> ReadExtensions { get; } =
        Formats.SelectMany(f => f.Exts).Concat(MediaTypes.RawTypes).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static bool CanRead(string path) => ReadExtensions.Contains(Path.GetExtension(path));

    /// <summary>The types Convert writes, by their name in the Type list, with the extension a new file gets. HEIC only
    /// where Windows' HEIF encoder is installed.</summary>
    public static IReadOnlyList<(string Name, string Ext)> WriteTypes => writeTypes.Value;
    static readonly Lazy<IReadOnlyList<(string, string)>> writeTypes = new(() =>
    {
        var list = new List<(string, string)> { ("JPEG", ".jpg"), ("PNG", ".png"), ("TIFF", ".tif"), ("WebP", ".webp") };
        if (HeifEncoder()) list.Add(("HEIC", ".heic"));
        list.AddRange([("AVIF", ".avif"), ("JPEG XL", ".jxl"), ("BMP", ".bmp"), ("GIF", ".gif")]);
        return list;
    });

    // GUID_ContainerFormatHeif: whether WIC can make its encoder on this PC.
    static readonly Guid HeifContainer = new("e1e62521-6787-405b-a339-500715b5763f");

    static bool HeifEncoder()
    {
        try
        {
            var factory = (Wic.IWICImagingFactory)new Wic.WICImagingFactory();
            try
            {
                var container = HeifContainer;
                if (factory.CreateEncoder(ref container, IntPtr.Zero, out var encoder) < 0 || encoder is null) return false;
                Marshal.ReleaseComObject(encoder);
                return true;
            }
            finally { Marshal.ReleaseComObject(factory); }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { return false; }
    }

    /// <summary>The whole picture at full size, turned upright by its own orientation (a RAW developed: LibRaw turns it).
    /// For Convert and the fingerprints.</summary>
    public static MagickImage Read(string path)
    {
        var image = new MagickImage(path);
        image.AutoOrient();
        return image;
    }

    /// <summary>A RAW's embedded preview, the camera's own JPEG kept in the file, as it is stored (not turned); null when
    /// it has none.</summary>
    public static byte[]? RawPreview(string path)
    {
        var settings = new MagickReadSettings();
        settings.SetDefine("dng:read-thumbnail", "true");
        using var image = new MagickImage();
        image.Ping(path, settings);
        return image.GetProfile("dng:thumbnail")?.ToByteArray() is { Length: > 0 } data ? data : null;
    }

    /// <summary>A RAW's own orientation (1 to 8) from its TIFF header (RawOrientation.OrientationOffset); 1 when it has
    /// none Imostra can find.</summary>
    public static int RawOwnOrientation(string path)
    {
        try
        {
            if (RawOrientation.OrientationOffset(path) is not { } at) return 1;
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            f.Position = at.At;
            var b = new byte[2];
            f.ReadExactly(b);
            var o = at.Little ? b[0] | b[1] << 8 : b[0] << 8 | b[1];
            return o is >= 1 and <= 8 ? o : 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException) { return 1; }
    }

    /// <summary>Magick.NET's picture of a file at most `size` on its long side, upright by its own orientation, for
    /// showing where Windows has no codec: with the orientation it was turned by, so a sidecar's turn can be put on top
    /// (RawOrientation.Make). A RAW: its embedded preview when that is large enough, else developed. Null when Magick.NET
    /// cannot read it.</summary>
    public static (Bitmap Bitmap, int Own)? Picture(string path, int size)
    {
        // An own extension read as the known one it is like (docs/plans/executed/23-PLAN-open-from-explorer.md 3.3).
        var format = MediaTypes.FormatOf(path);
        if (!ReadExtensions.Contains(format)) return null;
        try
        {
            MagickImage image;
            int own;
            if (RawOrientation.IsRaw(path))
            {
                own = RawOwnOrientation(path);
                MagickImage? preview = RawPreview(path) is { } bytes ? new MagickImage(bytes) : null;
                if (preview is not null && Math.Max(preview.Width, preview.Height) >= size)
                {
                    image = preview;   // stored as the sensor lies: turned here by the RAW's own orientation
                    image.Orientation = (ImageMagick.Orientation)own;
                    image.AutoOrient();
                }
                else
                {
                    preview?.Dispose();
                    image = new MagickImage(path);   // developed: LibRaw turns it by the RAW's own orientation
                }
            }
            else
            {
                var settings = new MagickReadSettings();
                if (!format.Equals(Path.GetExtension(path), StringComparison.OrdinalIgnoreCase)
                    && Enum.TryParse<MagickFormat>(format.TrimStart('.'), true, out var like)) settings.Format = like;
                if (format.ToLowerInvariant() is ".jpg" or ".jpeg" or ".jpe" or ".jfif")
                    settings.SetDefine(MagickFormat.Jpeg, "size", $"{size}x{size}");   // decoded smaller, faster
                if (Vectors.Contains(format))
                {
                    // A drawing has no pixels of its own: drawn at the density that makes its long side `size`.
                    var info = new MagickImageInfo(path, settings);
                    var side = Math.Max(info.Width, info.Height);
                    if (side > 0) settings.Density = new Density(Math.Clamp(96.0 * size / side, 1, 2400));   // its size is read at 96 dpi
                    settings.BackgroundColor = MagickColors.Transparent;
                }
                image = new MagickImage(path, settings);
                own = (int)image.Orientation is >= 1 and <= 8 and var o ? o : 1;
                image.AutoOrient();
            }
            using (image)
            {
                if (Math.Max(image.Width, image.Height) > size) image.Thumbnail(new MagickGeometry((uint)size, (uint)size));
                return (ToBitmap(image), own);
            }
        }
        catch (MagickException) { return null; }
    }

    // A System.Drawing bitmap of the picture: 8 bits per channel, straight alpha (as Thumbnails.Make gives).
    static Bitmap ToBitmap(MagickImage image)
    {
        image.Depth = 8;
        var pixels = image.ToByteArray(MagickFormat.Bgra);
        int w = (int)image.Width, h = (int)image.Height;
        var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < h; y++) Marshal.Copy(pixels, y * w * 4, data.Scan0 + y * data.Stride, w * 4);
        }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }
}
