using System.Runtime.InteropServices;
using static Imostra.Media.Wic;

namespace Imostra.Media;

/// <summary>
/// A picture's GPS position written through WIC's metadata writer (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.5):
/// Windows' property system does not write GPS. The EXIF GPS fields (degrees, minutes, seconds; N/S, E/W) are set in
/// place when the file has room for them (WIC's fast metadata encoder); otherwise the file is written anew next to it,
/// its metadata copied whole, padding added and its pixels copied as they are, and it replaces the file only when both
/// decode to the same pixels: a lossy re-encode never goes through. JPEG and TIFF. Run on an STA thread.
/// </summary>
static class GpsWrite
{
    /// <summary>Sets (or with null removes) the position; null, or why it was not written.</summary>
    public static string? Set(string path, double? lat, double? lon)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var gps = ext is ".jpg" or ".jpeg" or ".jfif" ? "/app1/ifd/gps" : ext is ".tif" or ".tiff" ? "/ifd/gps" : null;
        if (gps is null) return "GPS can be written to JPEG and TIFF files only.";
        var factory = (IWICImagingFactory)new WICImagingFactory();
        try
        {
            if (InPlace(factory, path, gps, lat, lon)) return null;
            return Rewrite(factory, path, gps, lat, lon);
        }
        catch (COMException ex) { return $"GPS: {ex.Message}"; }
        finally { Marshal.ReleaseComObject(factory); }
    }

    // In place: only when the file's metadata has room (padding) for the fields.
    static bool InPlace(IWICImagingFactory factory, string path, string gps, double? lat, double? lon)
    {
        IWICBitmapDecoder? decoder = null;
        IWICFastMetadataEncoder? fast = null;
        IWICMetadataQueryWriter? writer = null;
        try
        {
            if (factory.CreateDecoderFromFilename(path, IntPtr.Zero, GenericRead | GenericWrite, CacheOnDemand, out decoder) < 0) return false;
            if (factory.CreateFastMetadataEncoderFromDecoder(decoder, out fast) < 0) return false;
            if (fast.GetMetadataQueryWriter(out writer) < 0) return false;
            if (!SetFields(writer, gps, lat, lon)) return false;
            return fast.Commit() >= 0;
        }
        finally
        {
            if (writer is not null) Marshal.ReleaseComObject(writer);
            if (fast is not null) Marshal.ReleaseComObject(fast);
            if (decoder is not null) Marshal.ReleaseComObject(decoder);
        }
    }

    // Written anew: metadata copied, padding added, the fields set, the pixels copied; kept only when lossless.
    static string? Rewrite(IWICImagingFactory factory, string path, string gps, double? lat, double? lon)
    {
        var temp = Path.Combine(Path.GetDirectoryName(path)!, "." + Path.GetFileName(path) + ".imostra-gps");
        IWICBitmapDecoder? decoder = null;
        IWICBitmapFrameDecode? frame = null;
        IWICStream? stream = null;
        IWICBitmapEncoder? encoder = null;
        IWICBitmapFrameEncode? frameOut = null;
        IWICMetadataQueryWriter? writer = null;
        try
        {
            Check(factory.CreateDecoderFromFilename(path, IntPtr.Zero, GenericRead, CacheOnLoad, out decoder));
            Check(decoder.GetFrameCount(out var frames));
            if (frames != 1) return "GPS: a file of several pictures is not rewritten.";
            Check(decoder.GetContainerFormat(out var format));
            Check(decoder.GetFrame(0, out frame));
            Check(factory.CreateStream(out stream));
            Check(stream.InitializeFromFilename(temp, GenericWrite));
            Check(factory.CreateEncoder(ref format, IntPtr.Zero, out encoder));
            Check(encoder.Initialize(stream, NoCache));
            Check(encoder.CreateNewFrame(out frameOut, IntPtr.Zero));
            Check(frameOut.Initialize(IntPtr.Zero));
            // Every metadata block as it is (EXIF, XMP, IPTC, ...), then room for later changes in place.
            if (frame is IWICMetadataBlockReader blocks && frameOut is IWICMetadataBlockWriter into) Check(into.InitializeFromBlockReader(blocks));
            Check(frameOut.GetMetadataQueryWriter(out writer));
            foreach (var pad in Padding(gps)) SetUInt(writer, pad, PaddingBytes);
            if (!SetFields(writer, gps, lat, lon)) return "GPS: the file's metadata cannot take it.";
            Check(frame.GetSize(out var w, out var h));
            Check(frameOut.SetSize(w, h));
            Check(frame.GetPixelFormat(out var pixelFormat));
            Check(frameOut.SetPixelFormat(ref pixelFormat));
            Check(frameOut.WriteSource((IWICBitmapSource)frame, IntPtr.Zero));
            Check(frameOut.Commit());
            Check(encoder.Commit());
        }
        catch (COMException ex)
        {
            Release(writer, frameOut, encoder, stream, frame, decoder);
            TryDelete(temp);
            return $"GPS: {ex.Message}";
        }
        Release(writer, frameOut, encoder, stream, frame, decoder);
        // Lossless or nothing: the new file's pixels must be the old one's.
        if (!SamePixels(factory, path, temp))
        {
            TryDelete(temp);
            return "GPS: Windows could not write it without changing the picture's pixels; the file is left as it was.";
        }
        try
        {
            File.SetAttributes(temp, File.GetAttributes(path));
            File.Replace(temp, path, null, ignoreMetadataErrors: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(temp);
            return $"GPS: {ex.Message}";
        }
        return null;
    }

    const uint PaddingBytes = 4096;   // room left for later changes in place; chosen, not measured

    static IEnumerable<string> Padding(string gps) => gps.StartsWith("/app1", StringComparison.Ordinal)
        ? ["/app1/ifd/PaddingSchema:Padding", "/app1/ifd/exif/PaddingSchema:Padding", "/xmp/PaddingSchema:Padding"]
        : ["/ifd/PaddingSchema:Padding", "/ifd/exif/PaddingSchema:Padding"];

    // The GPS fields: version, latitude and longitude with their N/S, E/W; null removes them.
    static bool SetFields(IWICMetadataQueryWriter writer, string gps, double? lat, double? lon)
    {
        if (lat is null || lon is null)
        {
            foreach (var tag in new[] { 1, 2, 3, 4 }) writer.RemoveMetadataByName($"{gps}/{{ushort={tag}}}");
            return true;
        }
        var version = new PropVariant { vt = VtVector | VtUi1 };
        var versionBytes = Marshal.AllocCoTaskMem(4);
        Marshal.Copy(new byte[] { 2, 2, 0, 0 }, 0, versionBytes, 4);
        version.count = 4;
        version.elems = versionBytes;
        try
        {
            if (writer.SetMetadataByName($"{gps}/{{ushort=0}}", ref version) < 0) return false;
        }
        finally { PropVariantClear(ref version); }
        return SetRef(writer, $"{gps}/{{ushort=1}}", lat.Value < 0 ? "S" : "N")
            && SetDms(writer, $"{gps}/{{ushort=2}}", lat.Value)
            && SetRef(writer, $"{gps}/{{ushort=3}}", lon.Value < 0 ? "W" : "E")
            && SetDms(writer, $"{gps}/{{ushort=4}}", lon.Value);
    }

    static bool SetRef(IWICMetadataQueryWriter writer, string name, string value)
    {
        var pv = new PropVariant { vt = VtLpstr, p = Marshal.StringToCoTaskMemAnsi(value) };
        try { return writer.SetMetadataByName(name, ref pv) >= 0; }
        finally { PropVariantClear(ref pv); }
    }

    // Three rationals (degrees/1, minutes/1, seconds/10000) as EXIF wants, each a ui8: numerator low, denominator high.
    static bool SetDms(IWICMetadataQueryWriter writer, string name, double value)
    {
        var (deg, min, sec) = InfoEdit.Dms(value);
        var rationals = new ulong[] { Rational((uint)deg, 1), Rational((uint)min, 1), Rational((uint)Math.Round(sec * 10000), 10000) };
        var pv = new PropVariant { vt = VtVector | VtUi8, count = 3, elems = Marshal.AllocCoTaskMem(3 * 8) };
        Marshal.Copy(rationals.Select(r => (long)r).ToArray(), 0, pv.elems, 3);
        try { return writer.SetMetadataByName(name, ref pv) >= 0; }
        finally { PropVariantClear(ref pv); }
    }

    static ulong Rational(uint numerator, uint denominator) => numerator | (ulong)denominator << 32;

    static void SetUInt(IWICMetadataQueryWriter writer, string name, uint value)
    {
        var pv = new PropVariant { vt = VtUi4, l = value };
        writer.SetMetadataByName(name, ref pv);   // a container without that schema: no padding there, nothing lost
    }

    // Both files decoded to 32-bit BGRA and compared byte for byte.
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
            Check(converter.Initialize((IWICBitmapSource)frame, ref bgra, 0, IntPtr.Zero, 0, 0));
            var data = new byte[checked((int)(w * h * 4))];
            var handle = GCHandle.Alloc(data, GCHandleType.Pinned);
            try { Check(converter.CopyPixels(IntPtr.Zero, w * 4, (uint)data.Length, handle.AddrOfPinnedObject())); }
            finally { handle.Free(); }
            return (w, h, data);
        }
        catch (COMException) { return null; }
        finally { Release(converter, frame, decoder); }
    }

    static void Release(params object?[] objects)
    {
        foreach (var o in objects) if (o is not null) Marshal.ReleaseComObject(o);
    }

    static void TryDelete(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
    const int CacheOnDemand = 0, CacheOnLoad = 1, NoCache = 2;
    const ushort VtUi1 = 17, VtUi4 = 19, VtUi8 = 21, VtLpstr = 30, VtVector = 0x1000;
    static readonly Guid Bgra32 = new("6fddc324-4e03-4bfe-b185-3d77768dc90f");   // GUID_WICPixelFormat32bppBGRA
}
