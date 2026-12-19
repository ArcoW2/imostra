using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Imostra.Media.Dvd;

/// <summary>
/// The parts of Media Foundation a DVD's video is played through (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.4): the source
/// reader (unpacks the MPEG program stream, decodes MPEG-2 with Windows' decoder and the sound, deinterlaces), the
/// H.264 encoder, and a byte stream over a .NET stream (a VOB on disk, inside a disc image, or a title's VOBs one after
/// another). Interfaces declared in vtable order; only what is used has its signature.
/// </summary>
static class Mf
{
    public const uint FirstVideo = 0xFFFFFFFC, FirstAudio = 0xFFFFFFFD, AllStreams = 0xFFFFFFFE, MediaSource = 0xFFFFFFFF;
    public const int NeedMoreInput = unchecked((int)0xC00D6D72);   // MF_E_TRANSFORM_NEED_MORE_INPUT
    public const int StreamChange = unchecked((int)0xC00D6D61);    // MF_E_TRANSFORM_STREAM_CHANGE

    public static readonly Guid MajorType = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f");
    public static readonly Guid SubType = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5");
    public static readonly Guid Video = new("73646976-0000-0010-8000-00aa00389b71");
    public static readonly Guid Audio = new("73647561-0000-0010-8000-00aa00389b71");
    public static readonly Guid Nv12 = new("3231564e-0000-0010-8000-00aa00389b71");
    public static readonly Guid H264Format = new("34363248-0000-0010-8000-00aa00389b71");
    public static readonly Guid Pcm = new("00000001-0000-0010-8000-00aa00389b71");
    public static readonly Guid FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d");
    public static readonly Guid FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0");
    public static readonly Guid PixelAspect = new("c6376a1e-8d0a-4027-be45-6d9a0ad39bb6");
    public static readonly Guid InterlaceMode = new("e2724bb8-e676-4806-b4b2-a8d6efb44ccd");
    public static readonly Guid DefaultStride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    public static readonly Guid AvgBitrate = new("20332624-fb0d-4d9e-bd0d-cbf6786c102e");
    public static readonly Guid Mpeg2Profile = new("ad76a80b-2d5c-4e0b-b375-64e520137036");
    public static readonly Guid SequenceHeader = new("3c036de7-3ad0-4c9e-9216-ee6d6ac21cb3");
    public static readonly Guid AudioChannels = new("37e48bf5-645e-4c5b-89de-ada9e29b696a");
    public static readonly Guid AudioRate = new("5faeeae7-0290-4c31-9e8a-c534f68d9dba");
    public static readonly Guid AudioBits = new("f2deb57f-40fa-4764-aa33-ed4f2d1ff669");
    public static readonly Guid Duration = new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");
    public static readonly Guid OriginName = new("fc358288-3cb6-460c-a424-b6681260375a");
    public static readonly Guid AdvancedVideoProcessing = new("0f81da2c-b537-4672-a8b2-a681b17307a3");
    public static readonly Guid H264Encoder = new("6ca50344-051a-4ded-9779-a43305165e35");

    static readonly Lazy<bool> started = new(() => MFStartup(0x20070, 0) >= 0);
    public static bool Started => started.Value;

    [DllImport("mfplat.dll")] static extern int MFStartup(int version, int flags);
    [DllImport("mfplat.dll")] public static extern int MFCreateAttributes(out IMFAttributes attributes, int size);
    [DllImport("mfplat.dll")] public static extern int MFCreateMediaType([MarshalAs(UnmanagedType.IUnknown)] out object type);
    [DllImport("mfplat.dll")] public static extern int MFCreateSample(out IMFSample sample);
    [DllImport("mfplat.dll")] public static extern int MFCreateMemoryBuffer(int length, out IMFMediaBuffer buffer);
    [DllImport("mfplat.dll")] public static extern int MFCreateMFByteStreamOnStream(IStream stream, out IntPtr byteStream);
    [DllImport("mfreadwrite.dll")] public static extern int MFCreateSourceReaderFromByteStream(IntPtr byteStream, IMFAttributes attributes, out IMFSourceReader reader);

    public static IMFAttributes Attributes(object o) => (IMFAttributes)o;

    // Transforms found by what they take (a still menu's MPEG-2, docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7).
    public static readonly Guid VideoDecoderCategory = new("d6c02d4b-6833-45b4-971a-05a4b04bab91");
    public static readonly Guid Mpeg2Video = new("e06d8026-db46-11cf-b4d1-00805f6cbbea");
    [StructLayout(LayoutKind.Sequential)] public struct TypeInfo { public Guid Major, Sub; }
    [DllImport("mfplat.dll")] public static extern int MFTEnumEx(Guid category, uint flags, ref TypeInfo input, IntPtr output, out IntPtr activates, out uint count);

    [ComImport, Guid("7fee9e9a-4a89-47a6-899c-b6a53a70fb67"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFActivate
    {
        void A01(); void A02(); void A03(); void A04(); void A05(); void A06(); void A07(); void A08(); void A09(); void A10();
        void A11(); void A12(); void A13(); void A14(); void A15(); void A16(); void A17(); void A18(); void A19(); void A20();
        void A21(); void A22(); void A23(); void A24(); void A25(); void A26(); void A27(); void A28(); void A29(); void A30();
        [PreserveSig] int ActivateObject([MarshalAs(UnmanagedType.LPStruct)] Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    public static object NewType(Guid major, Guid sub)
    {
        if (MFCreateMediaType(out var t) < 0) throw new COMException("MFCreateMediaType");
        var a = (IMFAttributes)t;
        a.SetGUID(MajorType, major);
        a.SetGUID(SubType, sub);
        return t;
    }

    public static ulong Pair(int high, int low) => ((ulong)(uint)high << 32) | (uint)low;

    [ComImport, Guid("2cd2d921-c447-44a7-a13c-4adabfc247e3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFAttributes
    {
        void GetItem(); void GetItemType(); void CompareItem(); void Compare();
        [PreserveSig] int GetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, out uint value);
        [PreserveSig] int GetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, out ulong value);
        void GetDouble();
        [PreserveSig] int GetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, out Guid value);
        void GetStringLength(); void GetString(); void GetAllocatedString();
        [PreserveSig] int GetBlobSize([MarshalAs(UnmanagedType.LPStruct)] Guid key, out int size);
        [PreserveSig] int GetBlob([MarshalAs(UnmanagedType.LPStruct)] Guid key, [Out] byte[] buffer, int size, out int got);
        void GetAllocatedBlob(); void GetUnknown(); void SetItem(); void DeleteItem(); void DeleteAllItems();
        [PreserveSig] int SetUINT32([MarshalAs(UnmanagedType.LPStruct)] Guid key, uint value);
        [PreserveSig] int SetUINT64([MarshalAs(UnmanagedType.LPStruct)] Guid key, ulong value);
        void SetDouble();
        [PreserveSig] int SetGUID([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPStruct)] Guid value);
        [PreserveSig] int SetString([MarshalAs(UnmanagedType.LPStruct)] Guid key, [MarshalAs(UnmanagedType.LPWStr)] string value);
    }

    [ComImport, Guid("70ae66f2-c809-4e4f-8915-bdcb406b7993"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSourceReader
    {
        void GetStreamSelection();
        [PreserveSig] int SetStreamSelection(uint stream, [MarshalAs(UnmanagedType.Bool)] bool selected);
        void GetNativeMediaType();
        [PreserveSig] int GetCurrentMediaType(uint stream, [MarshalAs(UnmanagedType.IUnknown)] out object type);
        [PreserveSig] int SetCurrentMediaType(uint stream, IntPtr reserved, [MarshalAs(UnmanagedType.IUnknown)] object type);
        [PreserveSig] int SetCurrentPosition([MarshalAs(UnmanagedType.LPStruct)] Guid format, ref PropVariant position);
        [PreserveSig] int ReadSample(uint stream, uint control, out uint actual, out uint flags, out long timestamp, out IMFSample? sample);
        void Flush(); void GetServiceForStream();
        [PreserveSig] int GetPresentationAttribute(uint stream, [MarshalAs(UnmanagedType.LPStruct)] Guid key, out PropVariant value);
    }

    // IMFAttributes' thirty, then IMFSample's.
    [ComImport, Guid("c40a00f2-b93a-4d80-ae8c-5a1c634f58e4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFSample
    {
        void A01(); void A02(); void A03(); void A04(); void A05(); void A06(); void A07(); void A08(); void A09(); void A10();
        void A11(); void A12(); void A13(); void A14(); void A15(); void A16(); void A17(); void A18(); void A19(); void A20();
        void A21(); void A22(); void A23(); void A24(); void A25(); void A26(); void A27(); void A28(); void A29(); void A30();
        void GetSampleFlags(); void SetSampleFlags();
        [PreserveSig] int GetSampleTime(out long time);
        [PreserveSig] int SetSampleTime(long time);
        [PreserveSig] int GetSampleDuration(out long duration);
        [PreserveSig] int SetSampleDuration(long duration);
        void GetBufferCount(); void GetBufferByIndex();
        [PreserveSig] int ConvertToContiguousBuffer(out IMFMediaBuffer buffer);
        [PreserveSig] int AddBuffer(IMFMediaBuffer buffer);
    }

    [ComImport, Guid("045fa593-8799-42b8-bc8d-8968c6453507"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFMediaBuffer
    {
        [PreserveSig] int Lock(out IntPtr data, out int max, out int current);
        [PreserveSig] int Unlock();
        [PreserveSig] int GetCurrentLength(out int length);
        [PreserveSig] int SetCurrentLength(int length);
    }

    [ComImport, Guid("bf94c121-5b05-4e6f-8000-ba598961414d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IMFTransform
    {
        void GetStreamLimits(); void GetStreamCount(); void GetStreamIDs(); void GetInputStreamInfo();
        [PreserveSig] int GetOutputStreamInfo(uint stream, out OutputStreamInfo info);
        void GetAttributes(); void GetInputStreamAttributes(); void GetOutputStreamAttributes(); void DeleteInputStream();
        void AddInputStreams(); void GetInputAvailableType();
        [PreserveSig] int GetOutputAvailableType(uint stream, uint index, [MarshalAs(UnmanagedType.IUnknown)] out object type);
        [PreserveSig] int SetInputType(uint stream, [MarshalAs(UnmanagedType.IUnknown)] object type, uint flags);
        [PreserveSig] int SetOutputType(uint stream, [MarshalAs(UnmanagedType.IUnknown)] object type, uint flags);
        void GetInputCurrentType();
        [PreserveSig] int GetOutputCurrentType(uint stream, [MarshalAs(UnmanagedType.IUnknown)] out object type);
        void GetInputStatus(); void GetOutputStatus(); void SetOutputBounds(); void ProcessEvent();
        [PreserveSig] int ProcessMessage(uint message, IntPtr param);
        [PreserveSig] int ProcessInput(uint stream, IMFSample sample, uint flags);
        [PreserveSig] int ProcessOutput(uint flags, uint count, [In, Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 1)] OutputDataBuffer[] buffers, out uint status);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct OutputStreamInfo { public uint Flags, Size, Alignment; }

    [StructLayout(LayoutKind.Sequential)]
    public struct OutputDataBuffer { public uint StreamId; public IntPtr Sample; public uint Status; public IntPtr Events; }

    [StructLayout(LayoutKind.Explicit, Size = 24)]
    public struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public long Value;
    }

    /// <summary>A .NET stream as COM's IStream, for MFCreateMFByteStreamOnStream: read and seek only.</summary>
    [ComVisible(true)]
    public sealed class ComStream(Stream inner) : IStream
    {
        public void Read(byte[] pv, int cb, IntPtr pcbRead)
        {
            var got = 0;
            while (got < cb)
            {
                var n = inner.Read(pv, got, cb - got);
                if (n == 0) break;
                got += n;
            }
            if (pcbRead != IntPtr.Zero) Marshal.WriteInt32(pcbRead, got);
        }
        public void Seek(long dlibMove, int dwOrigin, IntPtr plibNewPosition)
        {
            var at = inner.Seek(dlibMove, (SeekOrigin)dwOrigin);
            if (plibNewPosition != IntPtr.Zero) Marshal.WriteInt64(plibNewPosition, at);
        }
        public void Stat(out STATSTG pstatstg, int grfStatFlag) =>
            pstatstg = new STATSTG { type = 2 /* STGTY_STREAM */, cbSize = inner.Length, grfMode = 0 };
        public void Write(byte[] pv, int cb, IntPtr pcbWritten) => throw new COMException("read-only", unchecked((int)0x80030005));
        public void SetSize(long libNewSize) => throw new COMException("read-only", unchecked((int)0x80030005));
        public void CopyTo(IStream pstm, long cb, IntPtr pcbRead, IntPtr pcbWritten) => throw new NotSupportedException();
        public void Commit(int grfCommitFlags) { }
        public void Revert() { }
        public void LockRegion(long libOffset, long cb, int dwLockType) => throw new COMException("", unchecked((int)0x80030001));
        public void UnlockRegion(long libOffset, long cb, int dwLockType) => throw new COMException("", unchecked((int)0x80030001));
        public void Clone(out IStream ppstm) => throw new NotSupportedException();
    }
}
