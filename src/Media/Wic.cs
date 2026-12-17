using System.Runtime.InteropServices;

namespace Imostra.Media;

/// <summary>
/// The Windows Imaging Component's interfaces as Imostra uses them (GpsWrite: GPS through the metadata writer;
/// Turn: lossless turns and flips, docs/plans/executed/13-PLAN-rotate.md 3.4), each with every method before the ones called,
/// in their order (the rest are not called).
/// </summary>
static class Wic
{
    // PROPVARIANT: the type, 6 bytes reserved, then the value (a vector: its count, then its pointer).
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    internal struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public long l;
        [FieldOffset(8)] public IntPtr p;
        [FieldOffset(8)] public uint count;
        [FieldOffset(16)] public IntPtr elems;
    }

    [DllImport("ole32.dll")]
    internal static extern int PropVariantClear(ref PropVariant value);

    /// <summary>Whether one of Windows' decoders reads the file, found from its content, not its extension (a file type
    /// Imostra finds by itself, docs/plans/executed/23-PLAN-open-from-explorer.md 3.2).</summary>
    internal static bool CanDecode(string path)
    {
        IWICImagingFactory? factory = null;
        IWICBitmapDecoder? decoder = null;
        try
        {
            factory = (IWICImagingFactory)new WICImagingFactory();
            return factory.CreateDecoderFromFilename(path, IntPtr.Zero, 0x80000000 /* GENERIC_READ */, 0 /* on demand */, out decoder) >= 0 && decoder is not null;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { return false; }
        finally
        {
            if (decoder is not null) Marshal.ReleaseComObject(decoder);
            if (factory is not null) Marshal.ReleaseComObject(factory);
        }
    }

    [ComImport, Guid("cacaf262-9370-4615-a13b-9f5539da4c0a")]
    internal class WICImagingFactory;

    // The interfaces with every method before the ones called, in their order (the rest are not called).
    [ComImport, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICImagingFactory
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
        [PreserveSig] int CreateBitmapFlipRotator(out IWICBitmapFlipRotator rotator);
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
    internal interface IWICBitmapDecoder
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
    internal interface IWICBitmapSource
    {
        [PreserveSig] int GetSize(out uint width, out uint height);
        [PreserveSig] int GetPixelFormat(out Guid format);
        [PreserveSig] int GetResolution(out double x, out double y);
        [PreserveSig] int CopyPalette(IntPtr palette);
        [PreserveSig] int CopyPixels(IntPtr rect, uint stride, uint size, IntPtr buffer);
    }

    [ComImport, Guid("3b16811b-6a43-4ec9-a813-3d930c13b940"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICBitmapFrameDecode : IWICBitmapSource
    {
        [PreserveSig] new int GetSize(out uint width, out uint height);
        [PreserveSig] new int GetPixelFormat(out Guid format);
        [PreserveSig] new int GetResolution(out double x, out double y);
        [PreserveSig] new int CopyPalette(IntPtr palette);
        [PreserveSig] new int CopyPixels(IntPtr rect, uint stride, uint size, IntPtr buffer);
        [PreserveSig] int GetMetadataQueryReader(out IWICMetadataQueryReader reader);
    }

    // A frame's metadata read by its query path (SubSec: the fraction of a second a picture was taken).
    [ComImport, Guid("30989668-e1c9-4597-b395-458eedb808df"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICMetadataQueryReader
    {
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetLocation(uint max, IntPtr buffer, out uint length);
        [PreserveSig] int GetMetadataByName([MarshalAs(UnmanagedType.LPWStr)] string name, ref PropVariant value);
    }

    [ComImport, Guid("00000301-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICFormatConverter : IWICBitmapSource
    {
        [PreserveSig] new int GetSize(out uint width, out uint height);
        [PreserveSig] new int GetPixelFormat(out Guid format);
        [PreserveSig] new int GetResolution(out double x, out double y);
        [PreserveSig] new int CopyPalette(IntPtr palette);
        [PreserveSig] new int CopyPixels(IntPtr rect, uint stride, uint size, IntPtr buffer);
        [PreserveSig] int Initialize(IWICBitmapSource source, ref Guid format, int dither, IntPtr palette, double alpha, int paletteType);
    }

    [ComImport, Guid("5009834f-2d6a-41ce-9e1b-17c5aff7a782"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICBitmapFlipRotator : IWICBitmapSource
    {
        [PreserveSig] new int GetSize(out uint width, out uint height);
        [PreserveSig] new int GetPixelFormat(out Guid format);
        [PreserveSig] new int GetResolution(out double x, out double y);
        [PreserveSig] new int CopyPalette(IntPtr palette);
        [PreserveSig] new int CopyPixels(IntPtr rect, uint stride, uint size, IntPtr buffer);
        [PreserveSig] int Initialize(IWICBitmapSource source, int options);
    }

    // An encoder frame's options (BitmapTransform: the JPEG encoder's lossless turn).
    [ComImport, Guid("22f55882-280b-11d0-a8a9-00a0c90c2004"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyBag2
    {
        [PreserveSig] int Read();
        [PreserveSig] int Write(uint count, IntPtr props, IntPtr values);   // PROPBAG2s and VARIANTs, made by hand (Turn)
    }

    [ComImport, Guid("b84e2c09-78c9-4ac4-8bd3-524ae1663a2f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICFastMetadataEncoder
    {
        [PreserveSig] int Commit();
        [PreserveSig] int GetMetadataQueryWriter(out IWICMetadataQueryWriter writer);
    }

    [ComImport, Guid("a721791a-0def-4d06-bd91-2118bf1db10b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICMetadataQueryWriter
    {
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetLocation(uint max, IntPtr buffer, out uint length);
        [PreserveSig] int GetMetadataByName([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr value);
        [PreserveSig] int GetEnumerator(out IntPtr enumerator);
        [PreserveSig] int SetMetadataByName([MarshalAs(UnmanagedType.LPWStr)] string name, ref PropVariant value);
        [PreserveSig] int RemoveMetadataByName([MarshalAs(UnmanagedType.LPWStr)] string name);
    }

    [ComImport, Guid("00000103-a8f2-4877-ba0a-fd2b6645fb94"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICBitmapEncoder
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
    internal interface IWICBitmapFrameEncode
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
    internal interface IWICMetadataBlockReader
    {
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetReaderByIndex(uint index, out IntPtr reader);
        [PreserveSig] int GetEnumerator(out IntPtr enumerator);
    }

    [ComImport, Guid("08fb9676-b444-41e8-8dbe-6a53a542bff1"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICMetadataBlockWriter
    {
        [PreserveSig] int GetContainerFormat(out Guid format);
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetReaderByIndex(uint index, out IntPtr reader);
        [PreserveSig] int GetEnumerator(out IntPtr enumerator);
        [PreserveSig] int InitializeFromBlockReader(IWICMetadataBlockReader reader);
    }

    // IStream's methods, then IWICStream's own; only InitializeFromFilename is called.
    [ComImport, Guid("135ff860-22b7-4ddf-b0f6-218f4f299a43"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IWICStream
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
