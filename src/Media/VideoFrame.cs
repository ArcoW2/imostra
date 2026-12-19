using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace Imostra.Media;

/// <summary>
/// A video's picture made by Imostra where there is no thumbnail for it. On disk (docs/plans/executed/23-PLAN-open-from-explorer.md
/// 3.3): Windows' video thumbnails come from the property handler of the file's extension, so a video under an own
/// extension (or one Windows has no handler for) gets none. On a media server (docs/plans/executed/22-PLAN-media-server.md 3.3):
/// the server gives none, so the video is opened from its address. Media Foundation opens it by its content (the source
/// resolver told the content need not match the extension); a frame 4 to 6 seconds into it (a shorter video: near its middle
/// frame) is read as RGB32 and made `size` on its long side. Off the window's thread.
/// </summary>
static class VideoFrame
{
    /// <summary>The frame of a video on disk.</summary>
    public static Bitmap? Make(string path, int size)
    {
        if (!Started()) return null;
        IntPtr stream = IntPtr.Zero;
        object? source = null, resolver = null;
        try
        {
            if (MFCreateFile(1 /* read */, 0 /* fail if not there */, 0, path, out stream) < 0) return null;
            // The name the resolver goes by first: the known extension an own one is like (MediaTypes.FormatOf).
            if (Marshal.GetObjectForIUnknown(stream) is IMFAttributes named)
            {
                var origin = OriginName;
                named.SetString(ref origin, "video" + MediaTypes.FormatOf(path));
            }
            if (MFCreateSourceResolver(out resolver) < 0 || resolver is not IMFSourceResolver r) return null;
            if (r.CreateObjectFromByteStream(stream, null, 0x1 /* media source */ | 0x10 /* content need not match the extension */,
                    IntPtr.Zero, out _, out source) < 0 || source is null) return null;
            return Frame(source, size);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException) { return null; }
        finally
        {
            if (source is IMFMediaSource m) m.Shutdown();
            if (source is not null) Marshal.ReleaseComObject(source);
            if (resolver is not null) Marshal.ReleaseComObject(resolver);
            if (stream != IntPtr.Zero) Marshal.Release(stream);
        }
    }

    /// <summary>The frame of a video at an http address (a media server's item): Media Foundation reads only the
    /// ranges it needs.</summary>
    public static Bitmap? Make(Uri url, int size)
    {
        if (!Started()) return null;
        object? source = null, resolver = null;
        try
        {
            if (MFCreateSourceResolver(out resolver) < 0 || resolver is not IMFSourceResolver r) return null;
            if (r.CreateObjectFromURL(url.AbsoluteUri, 0x1 /* media source */ | 0x10 /* content need not match the extension */,
                    IntPtr.Zero, out _, out source) < 0 || source is null) return null;
            return Frame(source, size);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException) { return null; }
        finally
        {
            if (source is IMFMediaSource m) m.Shutdown();
            if (source is not null) Marshal.ReleaseComObject(source);
            if (resolver is not null) Marshal.ReleaseComObject(resolver);
        }
    }

    /// <summary>The frame of a video read from a stream (a VOB inside a disc image, docs/plans/executed/27-PLAN-iso-and-dvd.md
    /// 3.4), `name` the name the source resolver goes by (its extension).</summary>
    public static Bitmap? Make(Stream video, string name, int size)
    {
        if (!Started()) return null;
        IntPtr stream = IntPtr.Zero;
        object? source = null, resolver = null;
        try
        {
            if (Dvd.Mf.MFCreateMFByteStreamOnStream(new Dvd.Mf.ComStream(video), out stream) < 0) return null;
            if (Marshal.GetObjectForIUnknown(stream) is IMFAttributes named)
            {
                var origin = OriginName;
                named.SetString(ref origin, "video" + MediaTypes.FormatOf(name));
            }
            if (MFCreateSourceResolver(out resolver) < 0 || resolver is not IMFSourceResolver r) return null;
            if (r.CreateObjectFromByteStream(stream, null, 0x1 | 0x10, IntPtr.Zero, out _, out source) < 0 || source is null) return null;
            return Frame(source, size);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException or IOException) { return null; }
        finally
        {
            if (source is IMFMediaSource m) m.Shutdown();
            if (source is not null) Marshal.ReleaseComObject(source);
            if (resolver is not null) Marshal.ReleaseComObject(resolver);
            if (stream != IntPtr.Zero) Marshal.Release(stream);
        }
    }

    // At most this many samples are read to reach the frame wanted, from where the seek lands [chosen, not measured].
    // A seek can land past it (an MPEG-TS source seeks by an estimate: seen 0.7 s past on a server's .MTS), so it is
    // set this much earlier, then twice that, up to Backs times [chosen, not measured].
    const int MostSamples = 600, Backs = 3;
    const long Back = 10_000_000;

    static Bitmap? Frame(object source, int size)
    {
        IMFSourceReader? reader = null;
        IMFSample? last = null;
        try
        {
            if (MFCreateAttributes(out var attributes, 1) < 0) return null;
            var processing = EnableVideoProcessing;
            attributes.SetUINT32(ref processing, 1);
            if (MFCreateSourceReaderFromMediaSource(source, attributes, out reader) < 0) return null;
            reader.SetStreamSelection(AllStreams, false);
            if (reader.SetStreamSelection(FirstVideo, true) < 0) return null;
            if (MFCreateMediaType(out var wanted) < 0) return null;
            var major = MajorType; var video = VideoType; var sub = SubType; var rgb = Rgb32;
            ((IMFAttributes)wanted).SetGUID(ref major, ref video);
            ((IMFAttributes)wanted).SetGUID(ref sub, ref rgb);
            if (reader.SetCurrentMediaType(FirstVideo, IntPtr.Zero, wanted) < 0) return null;
            if (reader.GetCurrentMediaType(FirstVideo, out var current) < 0) return null;
            var a = (IMFAttributes)current;
            var frameSize = FrameSize;
            if (a.GetUINT64(ref frameSize, out var wh) < 0) return null;
            int width = (int)(wh >> 32), height = (int)(wh & 0xFFFFFFFF);
            var strideKey = DefaultStride;
            var stride = a.GetUINT32(ref strideKey, out var s) >= 0 ? (int)s : width * 4;
            var target = At(Length(reader));
            var near = target / 5;   // any frame this close is good: 4 to 6 seconds in (the key frames decide)
            for (int round = 0; ; round++)
            {
                var from = round == 0 ? target : Math.Max(0, target - (Back << (round - 1)));
                if (from > 0 && !SeekTo(reader, from)) target = 0;
                var first = true;
                var past = false;
                for (var tries = 0; tries < MostSamples; tries++)
                {
                    if (reader.ReadSample(FirstVideo, 0, out _, out var flags, out var time, out var sample) < 0) break;
                    if (sample is null)
                    {
                        if ((flags & 0x2 /* end of stream */) != 0) break;
                        continue;
                    }
                    if (last is not null) Marshal.ReleaseComObject(last);
                    last = sample;
                    past = first && time > target + near;
                    first = false;
                    if (time >= target - near) break;
                }
                if (!past || from == 0 || round == Backs) break;
            }
            return last is null ? null : Picture(last, width, height, stride, size);
        }
        finally
        {
            if (last is not null) Marshal.ReleaseComObject(last);
            if (reader is not null) Marshal.ReleaseComObject(reader);
        }
    }

    /// <summary>Where the frame is taken, in 100 ns: 5 seconds in, or the middle of a shorter video (0: its length
    /// not known, the first frame); the first frame within a fifth of that either way is taken.</summary>
    internal static long At(long length) => length <= 0 ? 0 : Math.Min(length / 2, Into);
    const long Into = 50_000_000;   // 5 seconds

    // The video's length in 100 ns; 0 when not known.
    static long Length(IMFSourceReader reader)
    {
        var key = Duration;
        return reader.GetPresentationAttribute(MediaSource, ref key, out var value) >= 0 && value.Type == 21 /* VT_UI8 */ ? value.Value : 0;
    }

    static bool SeekTo(IMFSourceReader reader, long at)
    {
        var position = new PropVariant { Type = 20 /* VT_I8 */, Value = at };
        var none = Guid.Empty;
        return reader.SetCurrentPosition(ref none, ref position) >= 0;
    }

    static Bitmap? Picture(IMFSample sample, int width, int height, int stride, int size)
    {
        if (width <= 0 || height <= 0 || sample.ConvertToContiguousBuffer(out var buffer) < 0) return null;
        try
        {
            if (buffer.Lock(out var data, out _, out var length) < 0) return null;
            try
            {
                var row = Math.Abs(stride);
                if (row < width * 4 || length < row * height) return null;
                using var frame = new Bitmap(width, height, PixelFormat.Format32bppRgb);
                var bits = frame.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    var line = new byte[width * 4];
                    for (var y = 0; y < height; y++)
                    {
                        Marshal.Copy(data + (stride < 0 ? height - 1 - y : y) * row, line, 0, line.Length);
                        Marshal.Copy(line, 0, bits.Scan0 + y * bits.Stride, line.Length);
                    }
                }
                finally { frame.UnlockBits(bits); }
                var scale = Math.Min(1.0, (double)size / Math.Max(width, height));
                var small = new Bitmap(Math.Max(1, (int)Math.Round(width * scale)), Math.Max(1, (int)Math.Round(height * scale)), PixelFormat.Format24bppRgb);
                using var g = Graphics.FromImage(small);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(frame, 0, 0, small.Width, small.Height);
                return small;
            }
            finally { buffer.Unlock(); }
        }
        finally { Marshal.ReleaseComObject(buffer); }
    }

    static readonly Lazy<bool> started = new(() => MFStartup(0x20070, 0 /* full: a server's video is read over the network */) >= 0);
    static bool Started() => started.Value;

    const uint FirstVideo = 0xFFFFFFFC, AllStreams = 0xFFFFFFFE, MediaSource = 0xFFFFFFFF;
    static readonly Guid OriginName = new("fc358288-3cb6-460c-a424-b6681260375a");          // MF_BYTESTREAM_ORIGIN_NAME
    static readonly Guid EnableVideoProcessing = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"); // MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING
    static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");             // MF_MT_MAJOR_TYPE
    static readonly Guid SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");               // MF_MT_SUBTYPE
    static readonly Guid VideoType = new("73646976-0000-0010-8000-00aa00389b71");             // MFMediaType_Video
    static readonly Guid Rgb32 = new("00000016-0000-0010-8000-00aa00389b71");                 // MFVideoFormat_RGB32
    static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");             // MF_MT_FRAME_SIZE
    static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");         // MF_MT_DEFAULT_STRIDE
    static readonly Guid Duration = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");              // MF_PD_DURATION

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public long Value;
    }

    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll", CharSet = CharSet.Unicode)] static extern int MFCreateFile(int access, int open, int flags, string url, out IntPtr stream);
    [DllImport("mfplat.dll")] static extern int MFCreateSourceResolver([MarshalAs(UnmanagedType.IUnknown)] out object resolver);
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out IMFAttributes attributes, int size);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType([MarshalAs(UnmanagedType.IUnknown)] out object type);
    [DllImport("mfreadwrite.dll")]
    static extern int MFCreateSourceReaderFromMediaSource([MarshalAs(UnmanagedType.IUnknown)] object source, IMFAttributes attributes, out IMFSourceReader reader);

    // IMFAttributes in vtable order; only the ones used have their signature.
    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFAttributes
    {
        void GetItem(); void GetItemType(); void CompareItem(); void Compare();
        [PreserveSig] int GetUINT32(ref Guid key, out uint value);
        [PreserveSig] int GetUINT64(ref Guid key, out ulong value);
        void GetDouble(); void GetGUID(); void GetStringLength(); void GetString(); void GetAllocatedString(); void GetBlobSize();
        void GetBlob(); void GetAllocatedBlob(); void GetUnknown(); void SetItem(); void DeleteItem(); void DeleteAllItems();
        [PreserveSig] int SetUINT32(ref Guid key, uint value);
        void SetUINT64(); void SetDouble();
        [PreserveSig] int SetGUID(ref Guid key, ref Guid value);
        [PreserveSig] int SetString(ref Guid key, [MarshalAs(UnmanagedType.LPWStr)] string value);
    }

    [ComImport, Guid("fbe5a32d-a497-4b61-bb85-97b1a848a6e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceResolver
    {
        [PreserveSig] int CreateObjectFromURL([MarshalAs(UnmanagedType.LPWStr)] string url, uint flags, IntPtr props,
            out uint type, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        [PreserveSig] int CreateObjectFromByteStream(IntPtr stream, [MarshalAs(UnmanagedType.LPWStr)] string? url, uint flags, IntPtr props,
            out uint type, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }

    // IMFMediaEventGenerator's four, then IMFMediaSource's before Shutdown.
    [ComImport, Guid("279a808d-aec7-40c8-9c6b-a6b492c78a66"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaSource
    {
        void GetEvent(); void BeginGetEvent(); void EndGetEvent(); void QueueEvent();
        void GetCharacteristics(); void CreatePresentationDescriptor(); void Start(); void Stop(); void Pause();
        [PreserveSig] int Shutdown();
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSourceReader
    {
        void GetStreamSelection();
        [PreserveSig] int SetStreamSelection(uint stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
        void GetNativeMediaType();
        [PreserveSig] int GetCurrentMediaType(uint stream, [MarshalAs(UnmanagedType.IUnknown)] out object type);
        [PreserveSig] int SetCurrentMediaType(uint stream, IntPtr reserved, [MarshalAs(UnmanagedType.IUnknown)] object type);
        [PreserveSig] int SetCurrentPosition(ref Guid format, ref PropVariant position);
        [PreserveSig] int ReadSample(uint stream, uint control, out uint actual, out uint flags, out long timestamp, out IMFSample? sample);
        void Flush(); void GetServiceForStream();
        [PreserveSig] int GetPresentationAttribute(uint stream, ref Guid key, out PropVariant value);
    }

    // IMFAttributes' thirty, then IMFSample's before ConvertToContiguousBuffer.
    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFSample
    {
        void A01(); void A02(); void A03(); void A04(); void A05(); void A06(); void A07(); void A08(); void A09(); void A10();
        void A11(); void A12(); void A13(); void A14(); void A15(); void A16(); void A17(); void A18(); void A19(); void A20();
        void A21(); void A22(); void A23(); void A24(); void A25(); void A26(); void A27(); void A28(); void A29(); void A30();
        void GetSampleFlags(); void SetSampleFlags(); void GetSampleTime(); void SetSampleTime(); void GetSampleDuration();
        void SetSampleDuration(); void GetBufferCount(); void GetBufferByIndex();
        [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
    }

    [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMFMediaBuffer
    {
        [PreserveSig] int Lock(out IntPtr data, out int max, out int current);
        [PreserveSig] int Unlock();
    }
}
