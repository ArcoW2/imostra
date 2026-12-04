using System.Runtime.InteropServices;
using ImageMagick;
using static Imostra.Media.Wic;

namespace Imostra.Media;

/// <summary>
/// HEIC written through Windows' HEIF encoder (docs/plans/19-PLAN-convert.md 3.3): Magick.NET reads HEIC but bundles no
/// HEVC encoder, so Convert offers HEIC only where WIC can make one (<see cref="Codecs.WriteTypes"/>). The picture goes
/// to WIC as a lossless PNG in a temporary file, and comes back as HEIC bytes; its quality through the encoder's
/// ImageQuality option (0 to 1; 1 when no quality is asked).
/// </summary>
static class Heic
{
    static readonly Guid Container = new("e1e62521-6787-405b-a339-500715b5763f");   // GUID_ContainerFormatHeif
    const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
    const int CacheOnLoad = 1, NoCache = 2;

    public static byte[] Encode(MagickImage image, int? quality)
    {
        var dir = Path.GetTempPath();
        var png = Path.Combine(dir, $"imostra-heic-{Guid.NewGuid():N}.png");
        var heic = Path.ChangeExtension(png, ".heic");
        try
        {
            image.Write(png, MagickFormat.Png);
            if (Write(png, heic, (quality ?? 100) / 100f) is { } error) throw new IOException($"HEIC: {error}");
            return File.ReadAllBytes(heic);
        }
        finally
        {
            foreach (var f in new[] { png, heic })
                try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    static string? Write(string from, string to, float quality)
    {
        IWICImagingFactory? factory = null;
        IWICBitmapDecoder? decoder = null;
        IWICBitmapFrameDecode? frame = null;
        IWICStream? stream = null;
        IWICBitmapEncoder? encoder = null;
        IWICBitmapFrameEncode? frameOut = null;
        IPropertyBag2? bag = null;
        var bagOut = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            factory = (IWICImagingFactory)new WICImagingFactory();
            Check(factory.CreateDecoderFromFilename(from, IntPtr.Zero, GenericRead, CacheOnLoad, out decoder));
            Check(decoder.GetFrame(0, out frame));
            Check(factory.CreateStream(out stream));
            Check(stream.InitializeFromFilename(to, GenericWrite));
            var container = Container;
            Check(factory.CreateEncoder(ref container, IntPtr.Zero, out encoder));
            Check(encoder.Initialize(stream, NoCache));
            Marshal.WriteIntPtr(bagOut, IntPtr.Zero);
            Check(encoder.CreateNewFrame(out frameOut, bagOut));
            var bagPtr = Marshal.ReadIntPtr(bagOut);
            if (bagPtr != IntPtr.Zero)
            {
                bag = (IPropertyBag2)Marshal.GetObjectForIUnknown(bagPtr);
                // One PROPBAG2 (its name at offset 16 on x64) and one VARIANT (VT_R4), by hand, as Turn writes its option.
                var prop = Marshal.AllocHGlobal(40);
                var variant = Marshal.AllocHGlobal(24);
                var name = Marshal.StringToCoTaskMemUni("ImageQuality");
                try
                {
                    for (var k = 0; k < 40; k++) Marshal.WriteByte(prop, k, 0);
                    for (var k = 0; k < 24; k++) Marshal.WriteByte(variant, k, 0);
                    Marshal.WriteIntPtr(prop, 16, name);
                    Marshal.WriteInt16(variant, 0, 4);   // VT_R4
                    Marshal.WriteInt32(variant, 8, BitConverter.SingleToInt32Bits(Math.Clamp(quality, 0f, 1f)));
                    Check(bag.Write(1, prop, variant));
                }
                finally
                {
                    Marshal.FreeHGlobal(prop);
                    Marshal.FreeHGlobal(variant);
                    Marshal.FreeCoTaskMem(name);
                }
            }
            Check(frameOut.Initialize(bagPtr));
            if (bagPtr != IntPtr.Zero) Marshal.Release(bagPtr);
            Check(frameOut.WriteSource(frame, IntPtr.Zero));
            Check(frameOut.Commit());
            Check(encoder.Commit());
            return null;
        }
        catch (COMException ex) { return ex.Message; }
        finally
        {
            Marshal.FreeHGlobal(bagOut);
            foreach (var o in new object?[] { bag, frameOut, encoder, stream, frame, decoder, factory })
                if (o is not null) Marshal.ReleaseComObject(o);
        }
    }

    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
}
