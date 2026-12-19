using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using static Imostra.Media.Dvd.Mf;

namespace Imostra.Media.Dvd;

/// <summary>
/// A still menu's picture (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.7). A still cell has video and subpictures but no sound,
/// and Media Foundation's MPEG source opens no stream without sound (seen on the 1995 and 1996 discs: not the cell,
/// not the menu's whole VOB, not its video alone). So its MPEG-2 video is taken out of the program stream here and
/// decoded by Windows' MPEG-2 decoder as a transform, the first picture kept, as JPEG, shown by the page as a picture.
/// </summary>
static class Still
{
    /// <summary>The first picture of the MPEG-2 video in `vob` (a program stream), as JPEG; null when there is none or
    /// no decoder.</summary>
    public static byte[]? Frame(Stream vob, int maxBytes = 4 << 20) => Started ? FrameOf(Video(vob, maxBytes)) : null;

    /// <summary>The first picture of an MPEG-2 video elementary stream (a Blu-ray still menu's, taken out of its
    /// transport stream), as JPEG; null when there is none or no decoder.</summary>
    public static byte[]? FrameOf(byte[] es)
    {
        if (!Started) return null;
        if (Size(es) is not var (w, h)) return null;
        var mft = Decoder();
        if (mft is null) return null;
        try
        {
            var input = NewType(Mf.Video, Mpeg2Video);
            Attributes(input).SetUINT64(FrameSize, Pair(w, h));
            if (mft.SetInputType(0, input, 0) < 0) return null;
            if (!Nv12Out(mft)) return null;
            mft.ProcessMessage(0x10000000, IntPtr.Zero);   // begin streaming
            mft.ProcessMessage(0x10000003, IntPtr.Zero);   // start of stream
            const int Chunk = 64 * 1024;
            for (var at = 0; at < es.Length; at += Chunk)
            {
                var n = Math.Min(Chunk, es.Length - at);
                MFCreateMemoryBuffer(n, out var buffer);
                buffer.Lock(out var p, out _, out _);
                Marshal.Copy(es, at, p, n);
                buffer.Unlock();
                buffer.SetCurrentLength(n);
                MFCreateSample(out var sample);
                sample.AddBuffer(buffer);
                if (at == 0) sample.SetSampleTime(0);
                var hr = mft.ProcessInput(0, sample, 0);
                Marshal.ReleaseComObject(buffer);
                Marshal.ReleaseComObject(sample);
                if (Take(mft, w, h) is { } got) return got;
                if (hr < 0 && hr != unchecked((int)0xC00D36B5)) return null;
            }
            mft.ProcessMessage(0x00000001, IntPtr.Zero);   // drain
            return Take(mft, w, h);
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ArgumentException) { return null; }
        finally { Marshal.ReleaseComObject(mft); }
    }

    // The video packets' payloads (stream 0xE0) one after another.
    static byte[] Video(Stream vob, int max)
    {
        var es = new MemoryStream();
        var b = new byte[2048];
        vob.Position = 0;
        while (es.Length < max && vob.ReadAtLeast(b, 2048, false) == 2048)
        {
            if (b[0] != 0 || b[1] != 0 || b[2] != 1 || b[3] != 0xba) continue;
            var at = 14 + (b[13] & 7);
            while (at + 9 <= 2048 && b[at] == 0 && b[at + 1] == 0 && b[at + 2] == 1)
            {
                var length = b[at + 4] << 8 | b[at + 5];
                if (b[at + 3] == 0xe0)
                {
                    var data = at + 9 + b[at + 8];
                    var end = Math.Min(2048, at + 6 + length);
                    if (data < end) es.Write(b, data, end - data);
                }
                at += 6 + length;
            }
        }
        return es.ToArray();
    }

    // The picture's size from the first sequence header (00 00 01 B3).
    static (int W, int H)? Size(byte[] es)
    {
        for (var i = 0; i + 7 < es.Length; i++)
            if (es[i] == 0 && es[i + 1] == 0 && es[i + 2] == 1 && es[i + 3] == 0xb3)
                return (es[i + 4] << 4 | es[i + 5] >> 4, (es[i + 5] & 15) << 8 | es[i + 6]);
        return null;
    }

    // Windows' MPEG-2 video decoder (synchronous, local, best first).
    static IMFTransform? Decoder()
    {
        var input = new TypeInfo { Major = Mf.Video, Sub = Mpeg2Video };
        if (MFTEnumEx(VideoDecoderCategory, 0x1 | 0x10 | 0x40, ref input, IntPtr.Zero, out var list, out var count) < 0 || count == 0) return null;
        IMFTransform? found = null;
        for (var i = 0; i < count; i++)
        {
            var p = Marshal.ReadIntPtr(list, i * IntPtr.Size);
            var activate = (IMFActivate)Marshal.GetObjectForIUnknown(p);
            if (found is null && activate.ActivateObject(typeof(IMFTransform).GUID, out var o) >= 0) found = o as IMFTransform;
            Marshal.ReleaseComObject(activate);
            Marshal.Release(p);
        }
        Marshal.FreeCoTaskMem(list);
        return found;
    }

    // The decoder's NV12 output chosen.
    static bool Nv12Out(IMFTransform mft)
    {
        for (uint i = 0; mft.GetOutputAvailableType(0, i, out var type) >= 0; i++)
        {
            var nv12 = Attributes(type).GetGUID(SubType, out var sub) >= 0 && sub == Nv12;
            var ok = nv12 && mft.SetOutputType(0, type, 0) >= 0;
            Marshal.ReleaseComObject(type);
            if (ok) return true;
        }
        return false;
    }

    // A decoded picture, if one is there: NV12 made RGB, as JPEG.
    static byte[]? Take(IMFTransform mft, int w, int h)
    {
        for (var tries = 0; tries < 4; tries++)
        {
            mft.GetOutputStreamInfo(0, out var info);
            var buffers = new OutputDataBuffer[1];
            IMFSample? own = null;
            if ((info.Flags & 0x100) == 0)
            {
                MFCreateSample(out own);
                MFCreateMemoryBuffer((int)Math.Max(info.Size, (uint)(w * h * 3 / 2)), out var buffer);
                own.AddBuffer(buffer);
                Marshal.ReleaseComObject(buffer);
                buffers[0].Sample = Marshal.GetComInterfaceForObject(own, typeof(IMFSample));
            }
            var hr = mft.ProcessOutput(0, 1, buffers, out _);
            IMFSample? got = null;
            if (buffers[0].Sample != IntPtr.Zero)
            {
                got = (IMFSample)Marshal.GetObjectForIUnknown(buffers[0].Sample);
                Marshal.Release(buffers[0].Sample);
            }
            if (buffers[0].Events != IntPtr.Zero) Marshal.Release(buffers[0].Events);
            try
            {
                if (hr == StreamChange) { if (!Nv12Out(mft)) return null; continue; }
                if (hr < 0 || got is null) return null;
                var stride = w;
                if (mft.GetOutputCurrentType(0, out var type) >= 0)
                {
                    if (Attributes(type).GetUINT32(DefaultStride, out var s) >= 0 && (int)s >= w) stride = (int)s;
                    Marshal.ReleaseComObject(type);
                }
                if (got.ConvertToContiguousBuffer(out var data) < 0) return null;
                try
                {
                    data.Lock(out var p, out _, out var length);
                    var bytes = new byte[length];
                    Marshal.Copy(p, bytes, 0, length);
                    data.Unlock();
                    var rows = length * 2 / 3 / stride;   // the decoder's rows (a height padded to 16 or 32)
                    return Jpeg(bytes, w, h, stride, Math.Max(h, rows));
                }
                finally { Marshal.ReleaseComObject(data); }
            }
            finally
            {
                if (got is not null && !ReferenceEquals(got, own)) Marshal.ReleaseComObject(got);
                if (own is not null) Marshal.ReleaseComObject(own);
            }
        }
        return null;
    }

    static byte[] Jpeg(byte[] nv12, int w, int h, int stride, int rows)
    {
        var pixels = new int[w * h];
        var uv = stride * rows;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                double Y = nv12[y * stride + x], U = nv12[uv + y / 2 * stride + (x & ~1)] - 128.0, V = nv12[uv + y / 2 * stride + (x & ~1) + 1] - 128.0;
                Y = (Y - 16) * 1.164;
                static int C(double v) => (int)Math.Clamp(Math.Round(v), 0, 255);
                pixels[y * w + x] = unchecked((int)0xff000000) | C(Y + 1.596 * V) << 16 | C(Y - 0.392 * U - 0.813 * V) << 8 | C(Y + 2.017 * U);
            }
        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var d = bitmap.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(pixels, 0, d.Scan0, pixels.Length);
        bitmap.UnlockBits(d);
        using var jpeg = new MemoryStream();
        bitmap.Save(jpeg, ImageFormat.Jpeg);
        return jpeg.ToArray();
    }
}
