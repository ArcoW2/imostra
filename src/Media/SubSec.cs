using System.Globalization;
using System.Runtime.InteropServices;
using static Imostra.Media.Wic;

namespace Imostra.Media;

/// <summary>
/// The fraction of a second a picture was taken (EXIF SubSecTimeOriginal, 0x9291), read through WIC's metadata reader:
/// Windows' System.Photo.DateTaken has it in when the file has one, but cannot tell none from .000, and a burst is told
/// by a different rule for each (docs/plans/executed/12-PLAN-accompanying-images.md 3.2). Kept in the media store with Windows'
/// properties as <see cref="Name"/> (Library.Props).
/// </summary>
static class SubSec
{
    /// <summary>The property's name in the media store; its raw value the fraction (0.37), none when the file has none.</summary>
    public const string Name = "Imostra.SubSecTaken";

    // Where EXIF's SubSecTimeOriginal is: in a JPEG's APP1, in a TIFF-based file's IFD0.
    static readonly string[] Queries = ["/app1/ifd/exif/{ushort=37521}", "/ifd/exif/{ushort=37521}"];

    /// <summary>The fraction (0 to below 1), or null: none in the file, or WIC cannot read it.</summary>
    public static double? Fraction(string path)
    {
        IWICBitmapDecoder? decoder = null;
        IWICBitmapFrameDecode? frame = null;
        IWICMetadataQueryReader? reader = null;
        try
        {
            var factory = (IWICImagingFactory)new WICImagingFactory();
            if (factory.CreateDecoderFromFilename(path, IntPtr.Zero, 0x80000000, 0, out decoder) < 0) return null;
            if (decoder.GetFrame(0, out frame) < 0 || frame.GetMetadataQueryReader(out reader) < 0) return null;
            foreach (var q in Queries)
            {
                var v = new PropVariant();
                if (reader.GetMetadataByName(q, ref v) < 0) continue;
                try
                {
                    var text = v.vt switch { 30 => Marshal.PtrToStringAnsi(v.p), 31 => Marshal.PtrToStringUni(v.p), _ => null };
                    return Parse(text);
                }
                finally { PropVariantClear(ref v); }
            }
            return null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException) { return null; }
        finally
        {
            foreach (var o in new object?[] { reader, frame, decoder }) if (o is not null) Marshal.ReleaseComObject(o);
        }
    }

    /// <summary>EXIF's digits ("37", " 5") as the fraction they are the decimals of (0.37, 0.5); null when none.</summary>
    internal static double? Parse(string? text)
    {
        var digits = new string((text ?? "").Where(char.IsAsciiDigit).ToArray());
        return digits.Length == 0 ? null : double.Parse("0." + digits, CultureInfo.InvariantCulture);
    }
}
