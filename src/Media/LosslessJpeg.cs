using System.Runtime.InteropServices;

namespace Imostra.Media;

/// <summary>
/// libjpeg-turbo's lossless transform (its TurboJPEG library, turbojpeg.dll next to the exe, from src\lib\libjpeg-turbo;
/// docs/plans/13-PLAN-rotate.md 3.4, 3.5): a JPEG's compressed blocks moved, never encoded again; its markers (EXIF, XMP,
/// ICC profile, comments) copied. Used where Windows has no lossless way: a turn that would move a JPEG's partial edge
/// blocks, those blocks dropped (as jpegtran -trim).
/// </summary>
static class LosslessJpeg
{
    /// <summary>The version of src\lib\libjpeg-turbo\turbojpeg.dll (its ProductVersion; a test keeps them the same).</summary>
    public const string Version = "3.2.1";

    const string Lib = "turbojpeg.dll";
    const int InitTransform = 2;                            // TJINIT_TRANSFORM
    const int OptPerfect = 1, OptTrim = 2, OptCrop = 4;     // TJXOPT_PERFECT, TJXOPT_TRIM, TJXOPT_CROP

    // tjtransform: its region (x, y, w, h), op, options, data and custom filter.
    [StructLayout(LayoutKind.Sequential)]
    struct TjTransform { public int X, Y, W, H, Op, Options; public IntPtr Data, CustomFilter; }

    [DllImport(Lib)] static extern IntPtr tj3Init(int initType);
    [DllImport(Lib)] static extern void tj3Destroy(IntPtr handle);
    [DllImport(Lib)] static extern IntPtr tj3GetErrorStr(IntPtr handle);
    [DllImport(Lib)] static extern void tj3Free(IntPtr buffer);
    [DllImport(Lib)]
    static extern int tj3Transform(IntPtr handle, byte[] jpeg, nuint size, int n, [In, Out] IntPtr[] dstBufs,
        [In, Out] nuint[] dstSizes, TjTransform[] transforms);

    /// <summary>TurboJPEG's operation (TJXOP_*) for a turn or flip.</summary>
    internal static int Op(Turn.M m) => m switch
    {
        _ when m == Turn.M.I => 0,                      // none
        _ when m == Turn.M.FlipH => 1,
        _ when m == Turn.M.FlipV => 2,
        _ when m == new Turn.M(0, 1, 1, 0) => 3,        // transpose
        _ when m == new Turn.M(0, -1, -1, 0) => 4,      // transverse
        _ when m == Turn.M.R90 => 5,
        _ when m == Turn.M.R90.Pow(2) => 6,
        _ when m == Turn.M.R90.Pow(3) => 7,
        _ => throw new ArgumentException("not a turn or flip"),
    };

    /// <summary>The JPEG turned by `m`: the partial edge blocks the turn would move dropped (trim), or, without trim, only
    /// a perfect turn. The new JPEG, or why not.</summary>
    public static (byte[]? Jpeg, string? Error) Turned(byte[] jpeg, Turn.M m, bool trim) =>
        Transform(jpeg, new TjTransform { Op = Op(m), Options = trim ? OptTrim : OptPerfect });

    /// <summary>The JPEG cut to w x h from its top left, without loss (the cut on whole blocks).</summary>
    public static (byte[]? Jpeg, string? Error) Cropped(byte[] jpeg, int w, int h) =>
        Transform(jpeg, new TjTransform { W = w, H = h, Options = OptCrop });

    /// <summary>The JPEG cut to w x h from (x, y), without loss: x and y on whole blocks (Convert's cut,
    /// docs/plans/19-PLAN-convert.md 3.3), checked by the library (perfect, or nothing).</summary>
    public static (byte[]? Jpeg, string? Error) Region(byte[] jpeg, int x, int y, int w, int h) =>
        Transform(jpeg, new TjTransform { X = x, Y = y, W = w, H = h, Options = OptCrop | OptPerfect });

    static (byte[]? Jpeg, string? Error) Transform(byte[] jpeg, TjTransform t)
    {
        IntPtr handle;
        try { handle = tj3Init(InitTransform); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        { return (null, $"the lossless JPEG library (turbojpeg.dll) could not be loaded: {ex.Message}"); }
        if (handle == IntPtr.Zero) return (null, "the lossless JPEG library could not start");
        var bufs = new IntPtr[1];
        var sizes = new nuint[1];
        try
        {
            // A warning counts as a failure too: lossless or nothing.
            if (tj3Transform(handle, jpeg, (nuint)jpeg.Length, 1, bufs, sizes, [t]) != 0)
                return (null, Marshal.PtrToStringAnsi(tj3GetErrorStr(handle)) ?? "the lossless JPEG library failed");
            var result = new byte[checked((int)sizes[0])];
            Marshal.Copy(bufs[0], result, 0, result.Length);
            return (result, null);
        }
        finally
        {
            if (bufs[0] != IntPtr.Zero) tj3Free(bufs[0]);
            tj3Destroy(handle);
        }
    }

    /// <summary>The orientation tag (IFD0's 274 in the EXIF block) set to normal (1), in place; a JPEG without one is left
    /// as it is.</summary>
    internal static void SetNormal(byte[] j)
    {
        var p = 2;
        while (p + 4 <= j.Length && j[p] == 0xFF)
        {
            var marker = j[p + 1];
            if (marker is 0xDA or 0xD9) return;   // the picture's data begins: no EXIF block before it
            var length = j[p + 2] << 8 | j[p + 3];
            var end = Math.Min(j.Length, p + 2 + length);
            if (marker == 0xE1 && p + 18 <= end && j.AsSpan(p + 4, 6).SequenceEqual("Exif\0\0"u8))
            {
                var t = p + 10;
                var little = j[t] == 'I';
                int U16(int at) => little ? j[at] | j[at + 1] << 8 : j[at] << 8 | j[at + 1];
                long U32(int at) => little ? (uint)(j[at] | j[at + 1] << 8 | j[at + 2] << 16 | j[at + 3] << 24)
                    : (uint)(j[at] << 24 | j[at + 1] << 16 | j[at + 2] << 8 | j[at + 3]);
                var ifd = t + U32(t + 4);
                if (ifd + 2 > end) return;
                var count = U16((int)ifd);
                for (var i = 0; i < count; i++)
                {
                    var e = (int)ifd + 2 + 12 * i;
                    if (e + 12 > end) return;
                    if (U16(e) == 274 && U16(e + 2) == 3)
                    {
                        (j[e + 8], j[e + 9]) = little ? ((byte)1, (byte)0) : ((byte)0, (byte)1);
                        return;
                    }
                }
                return;
            }
            p += 2 + length;
        }
    }
}
