using System.Runtime.InteropServices;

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

    // PROPVARIANT: the type, 6 bytes reserved, then the value (a vector: its count, then its pointer).
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public long l;
        [FieldOffset(8)] public IntPtr p;
        [FieldOffset(8)] public uint count;
        [FieldOffset(16)] public IntPtr elems;
    }

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant value);

    [ComImport, Guid("cacaf262-9370-4615-a13b-9f5539da4c0a")]
    class WICImagingFactory;

    // The interfaces with every method before the ones called, in their order (the rest are not called).
    [ComImport, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICImagingFactory
    {
        [PreserveSig] int CreateDecoderFromFilename([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr vendor, uint access, int options, out IWICBitmapDecoder decoder);
        [PreserveSig] int CreateDecoderFromStream();
        [PreserveSig] int CreateDecoderFromFileHandle();
        [PreserveSig] int CreateComponentInfo();
        [PreserveSig] int CreateDecoder();
        [PreserveSig] int CreateEncoder(ref Guid container, IntPtr vendor, out IWICBitmapEncoder encoder);
        [PreserveSig] int CreatePalette();
        [PreserveSig] int CreateFormatConverter(out IWICFormatConverter converter);
        [PreserveSig] int CreateBitmapScaler();
        [PreserveSig] int CreateBitmapClipper();
        [PreserveSig] int CreateBitmapFlipRotator();
        [PreserveSig] int CreateStream(out IWICStream stream);
        [PreserveSig] int CreateColorContext();
        [PreserveSig] int CreateColorTransformer();
        [PreserveSig] int CreateBitmap();
        [PreserveSig] int CreateBitmapFromSource();
        [PreserveSig] int CreateBitmapFromSourceRect();
        [PreserveSig] int CreateBitmapFromMemory();
        [PreserveSig] int CreateBitmapFromHBITMAP();
        [PreserveSig] int CreateBitmapFromHICON();
        [PreserveSig] int CreateComponentEnumerator();
        [PreserveSig] int CreateFastMetadataEncoderFromDecoder(IWICBitmapDecoder decoder, out IWICFastMetadataEncoder encoder);
    }

    [ComImport, Guid("9edde9e7-8dee-47ea-99df-e6faf2ed44bf"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICBitmapDecoder
    {
        [PreserveSig] int QueryCapability();
        [PreserveSig] int Initialize();
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetDecoderInfo();
        [PreserveSig] int CopyPalette();
        [PreserveSig] int GetMetadataQueryReader();
        [PreserveSig] int GetPreview();
        [PreserveSig] int GetColorContexts();
        [PreserveSig] int GetThumbnail();
        [PreserveSig] int GetFrameCount(out uint count);
        [PreserveSig] int GetFrame(uint index, out IWICBitmapFrameDecode frame);
    }

    [ComImport, Guid("00000120-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICBitmapSource
    {
        [PreserveSig] int GetSize(out uint width, out uint height);
        [PreserveSig] int GetPixelFormat(out Guid format);
        [PreserveSig] int GetResolution(out double x, out double y);
        [PreserveSig] int CopyPalette(IntPtr palette);
        [PreserveSig] int CopyPixels(IntPtr rect, uint stride, uint size, IntPtr buffer);
    }

    [ComImport, Guid("3b16811b-6a43-4ec9-a813-3d930c13b940"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICBitmapFrameDecode : IWICBitmapSource
    {
        [PreserveSig] new int GetSize(out uint width, out uint height);
        [PreserveSig] new int GetPixelFormat(out Guid format);
        [PreserveSig] new int GetResolution(out double x, out double y);
        [PreserveSig] new int CopyPalette(IntPtr palette);
        [PreserveSig] new int CopyPixels(IntPtr rect, uint stride, uint size, IntPtr buffer);
    }

    [ComImport, Guid("00000301-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICFormatConverter : IWICBitmapSource
    {
        [PreserveSig] new int GetSize(out uint width, out uint height);
        [PreserveSig] new int GetPixelFormat(out Guid format);
        [PreserveSig] new int GetResolution(out double x, out double y);
        [PreserveSig] new int CopyPalette(IntPtr palette);
        [PreserveSig] new int CopyPixels(IntPtr rect, uint stride, uint size, IntPtr buffer);
        [PreserveSig] int Initialize(IWICBitmapSource source, ref Guid format, int dither, IntPtr palette, double alpha, int paletteType);
    }

    [ComImport, Guid("b84e2c09-78c9-4ac4-8bd3-524ae1663a2f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICFastMetadataEncoder
    {
        [PreserveSig] int Commit();
        [PreserveSig] int GetMetadataQueryWriter(out IWICMetadataQueryWriter writer);
    }

    [ComImport, Guid("a721791a-0def-4d06-bd91-2118bf1db10b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICMetadataQueryWriter
    {
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetLocation(uint max, IntPtr buffer, out uint length);
        [PreserveSig] int GetMetadataByName([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr value);
        [PreserveSig] int GetEnumerator(out IntPtr enumerator);
        [PreserveSig] int SetMetadataByName([MarshalAs(UnmanagedType.LPWStr)] string name, ref PropVariant value);
        [PreserveSig] int RemoveMetadataByName([MarshalAs(UnmanagedType.LPWStr)] string name);
    }

    [ComImport, Guid("00000103-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICBitmapEncoder
    {
        [PreserveSig] int Initialize(IWICStream stream, int cacheOption);
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetEncoderInfo();
        [PreserveSig] int SetColorContexts();
        [PreserveSig] int SetPalette();
        [PreserveSig] int SetThumbnail();
        [PreserveSig] int SetPreview();
        [PreserveSig] int CreateNewFrame(out IWICBitmapFrameEncode frame, IntPtr options);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("00000105-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICBitmapFrameEncode
    {
        [PreserveSig] int Initialize(IntPtr options);
        [PreserveSig] int SetSize(uint width, uint height);
        [PreserveSig] int SetResolution(double x, double y);
        [PreserveSig] int SetPixelFormat(ref Guid format);
        [PreserveSig] int SetColorContexts();
        [PreserveSig] int SetPalette();
        [PreserveSig] int SetThumbnail();
        [PreserveSig] int WritePixels();
        [PreserveSig] int WriteSource(IWICBitmapSource source, IntPtr rect);
        [PreserveSig] int Commit();
        [PreserveSig] int GetMetadataQueryWriter(out IWICMetadataQueryWriter writer);
    }

    [ComImport, Guid("feaa2a8d-b3f3-43e4-b25c-d1de990a1ae1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICMetadataBlockReader
    {
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetReaderByIndex(uint index, out IntPtr reader);
        [PreserveSig] int GetEnumerator(out IntPtr enumerator);
    }

    [ComImport, Guid("08fb9676-b444-41e8-8dbe-6a53a542bff1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICMetadataBlockWriter
    {
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetReaderByIndex(uint index, out IntPtr reader);
        [PreserveSig] int GetEnumerator(out IntPtr enumerator);
        [PreserveSig] int InitializeFromBlockReader(IWICMetadataBlockReader reader);
    }

    // IStream's methods, then IWICStream's own; only InitializeFromFilename is called.
    [ComImport, Guid("135ff860-22b7-4ddf-b0f6-218f4f299a43"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICStream
    {
        [PreserveSig] int Read();
        [PreserveSig] int Write();
        [PreserveSig] int Seek();
        [PreserveSig] int SetSize();
        [PreserveSig] int CopyTo();
        [PreserveSig] int Commit();
        [PreserveSig] int Revert();
        [PreserveSig] int LockRegion();
        [PreserveSig] int UnlockRegion();
        [PreserveSig] int Stat();
        [PreserveSig] int Clone();
        [PreserveSig] int InitializeFromIStream();
        [PreserveSig] int InitializeFromFilename([MarshalAs(UnmanagedType.LPWStr)] string name, uint access);
    }
}
