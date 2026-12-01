using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using static Imostra.Media.Wic;

namespace Imostra.Media;

/// <summary>
/// How each kind of file is turned (docs/plans/executed/13-PLAN-rotate.md 3.11, Settings > Media, Rotating): per kind a way, from
/// the ways that kind can be turned without loss: its image (the pixels, Turn's lossless routes), its orientation tag
/// only, the orientation in a .xmp sidecar beside it, or ask every time. Run on an STA thread.
/// </summary>
static class TurnWays
{
    public enum Way { Image, Orientation, Sidecar, Ask, Skip }

    /// <summary>A kind of file: its setting, its name in the question, the ways it offers (the first its default when
    /// asked), its default.</summary>
    public sealed record Kind(string Setting, string Name, Way[] Ways, Way Default);

    // The rows of Settings > Media, Rotating, in their order. A JPEG whose sides are not whole blocks: changing its image
    // drops the partial edge blocks the turn would move (3.4, 3.5).
    public static readonly Kind JpegExif = new("turnJpegExif", "JPEG with EXIF", [Way.Image, Way.Orientation, Way.Sidecar], Way.Image);
    public static readonly Kind JpegNoExif = new("turnJpegNoExif", "JPEG without EXIF", [Way.Image, Way.Orientation, Way.Sidecar], Way.Image);
    public static readonly Kind JpegPartial = new("turnJpegPartial", "JPEG whose sides are not whole blocks", [Way.Image, Way.Orientation, Way.Sidecar], Way.Ask);
    public static readonly Kind Png = new("turnPng", "PNG", [Way.Image, Way.Orientation, Way.Sidecar], Way.Image);
    public static readonly Kind Tiff = new("turnTiff", "TIFF", [Way.Image, Way.Orientation, Way.Sidecar], Way.Image);
    public static readonly Kind Bmp = new("turnBmp", "BMP", [Way.Image, Way.Sidecar], Way.Image);
    public static readonly Kind Raw = new("turnRaw", "RAW", [Way.Orientation, Way.Sidecar], Way.Sidecar);
    public static readonly Kind Heic = new("turnHeic", "HEIC, WebP or AVIF", [Way.Orientation, Way.Sidecar], Way.Orientation);
    public static readonly Kind[] All = [JpegExif, JpegNoExif, JpegPartial, Png, Tiff, Bmp, Raw, Heic];

    static readonly string[] JpegTypes = [".jpg", ".jpeg", ".jpe", ".jfif"];

    /// <summary>The kind a file is turned as for this turn; null for a file no row covers (a GIF: refused).</summary>
    public static Kind? KindOf(string path, Turn.How how)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (JpegTypes.Contains(ext))
        {
            if (how != Turn.How.Correct && Turn.MovesPartialEdges(path, how)) return JpegPartial;
            return HasExif(path) ? JpegExif : JpegNoExif;
        }
        if (ext is ".png") return Png;
        if (ext is ".tif" or ".tiff") return Tiff;
        if (ext is ".bmp" or ".dib") return Bmp;
        if (RawOrientation.IsRaw(path)) return Raw;
        if (ext is ".heic" or ".heif" or ".webp" or ".avif") return Heic;
        return null;
    }

    /// <summary>The way a kind is set to (Settings > Media, Rotating); a value the row does not offer: Ask.</summary>
    public static Way SetFor(Kind kind, JsonNode? values)
    {
        var text = values?[kind.Setting] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        if (text is null) return kind.Default;
        return Enum.TryParse<Way>(text, true, out var way) && (way == Way.Ask || kind.Ways.Contains(way)) ? way : Way.Ask;
    }

    /// <summary>The words of a way in the question and the settings.</summary>
    public static string Words(Way way) => way switch
    {
        Way.Image => "Change the image (its pixels, without loss)",
        Way.Orientation => "Change the orientation only",
        Way.Sidecar => "In a sidecar (name.xmp beside it)",
        Way.Ask => "Ask every time",
        _ => "Skip",
    };

    // A JPEG's EXIF block: WIC finds its APP1 IFD.
    static bool HasExif(string path)
    {
        IWICBitmapDecoder? decoder = null;
        IWICBitmapFrameDecode? frame = null;
        IWICMetadataQueryReader? reader = null;
        try
        {
            var factory = (IWICImagingFactory)new WICImagingFactory();
            if (factory.CreateDecoderFromFilename(path, IntPtr.Zero, 0x80000000, 0, out decoder) < 0) return false;
            if (decoder.GetFrame(0, out frame) < 0 || frame.GetMetadataQueryReader(out reader) < 0) return false;
            var v = new PropVariant();
            if (reader.GetMetadataByName("/app1/ifd", ref v) < 0) return false;
            PropVariantClear(ref v);
            return true;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException) { return false; }
        finally
        {
            foreach (var o in new object?[] { reader, frame, decoder }) if (o is not null) Marshal.ReleaseComObject(o);
        }
    }
}
