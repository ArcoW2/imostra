using Microsoft.Win32;

namespace Imostra.Media;

/// <summary>
/// The file types Imostra shows (docs/plans/01-PLAN-foundation.md 3.5): an image type with a Windows Imaging Component
/// decoder, a video type Media Foundation plays, GIF, a RAW type with a codec installed. Built once from the codecs
/// present (the registry), so a type without a codec is not shown.
/// </summary>
static class MediaTypes
{
    public enum Kind { None, Image, Video, Raw, Audio }

    /// <summary>Camera RAW types (as Foldex's RAW mark, web/frame/thumbs.js RawExtensions): shown only with a codec.</summary>
    public static readonly HashSet<string> RawTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cr2", ".cr3", ".crw", ".nef", ".nrw", ".arw", ".srf", ".sr2", ".orf", ".rw2", ".raf", ".dng", ".pef", ".srw",
        ".x3f", ".rwl", ".3fr", ".erf", ".kdc", ".mrw", ".raw",
    };

    // Kinds by extension, built on first use.
    static readonly Lazy<Dictionary<string, Kind>> kinds = new(Build);

    public static IReadOnlyDictionary<string, Kind> All => kinds.Value;

    public static Kind Of(string path) => kinds.Value.GetValueOrDefault(Path.GetExtension(path), Kind.None);

    public static bool IsMedia(string path) => Of(path) != Kind.None;

    /// <summary>For tests: what a set of decoder extensions and video extensions give.</summary>
    internal static Dictionary<string, Kind> From(IEnumerable<string> decoders, IEnumerable<string> videos)
    {
        var map = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase);
        foreach (var ext in decoders.Select(Normal).Where(e => e.Length > 1))
            map[ext] = RawTypes.Contains(ext) ? Kind.Raw : Kind.Image;
        map[".gif"] = Kind.Image;   // GIF always (the browser shows it, animated)
        foreach (var ext in videos.Select(Normal).Where(e => e.Length > 1))
            if (!map.ContainsKey(ext) && !NotVideo.Contains(ext)) map[ext] = Kind.Video;
        // Music (docs/plans/22-PLAN-media-server.md 3.5): the sounds the page plays (OwnPreview's).
        foreach (var ext in Frame.Shell.OwnPreview.SoundTypes) map.TryAdd(ext, Kind.Audio);
        return map;
    }

    // Media Foundation also plays sound only: not shown.
    static readonly HashSet<string> NotVideo = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".wma", ".aac", ".m4a", ".flac", ".ac3", ".ec3", ".adts", ".amr", ".3ga", ".opus", ".mka", ".sami", ".smi",
    };

    static string Normal(string ext)
    {
        ext = ext.Trim().ToLowerInvariant();
        return ext.StartsWith('.') ? ext : "." + ext;
    }

    // Windows' decoders and Magick.NET's (docs/plans/19-PLAN-convert.md 3.11): a type shows on every PC.
    static Dictionary<string, Kind> Build() => From(DecoderExtensions().Concat(Codecs.ReadExtensions), VideoExtensions());

    // WIC's decoders, as WIC itself lists them (its built-in ones are not in the registry, and some come as packages:
    // HEIF, WebP): IWICImagingFactory.CreateComponentEnumerator(WICDecoder), each one's GetFileExtensions.
    static IEnumerable<string> DecoderExtensions()
    {
        var list = new List<string>();
        try
        {
            var factory = (IWICImagingFactory)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("CACAF262-9370-4615-A13B-9F5539DA4C0A"))!)!;
            try
            {
                if (factory.CreateComponentEnumerator(1 /* WICDecoder */, 0, out var items) < 0) return list;
                try
                {
                    while (items.Next(1, out var one, out var fetched) == 0 && fetched == 1 && one != IntPtr.Zero)
                    {
                        var unknown = System.Runtime.InteropServices.Marshal.GetObjectForIUnknown(one);
                        System.Runtime.InteropServices.Marshal.Release(one);
                        if (unknown is IWICBitmapCodecInfo info)
                        {
                            const int chars = 1024;
                            var text = System.Runtime.InteropServices.Marshal.AllocHGlobal(chars * 2);
                            try
                            {
                                if (info.GetFileExtensions(chars, text, out var length) >= 0 && length > 1
                                    && System.Runtime.InteropServices.Marshal.PtrToStringUni(text) is { } exts)
                                    list.AddRange(exts.Split(',', StringSplitOptions.RemoveEmptyEntries));
                            }
                            finally { System.Runtime.InteropServices.Marshal.FreeHGlobal(text); }
                        }
                        System.Runtime.InteropServices.Marshal.ReleaseComObject(unknown);
                    }
                }
                finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(items); }
            }
            finally { System.Runtime.InteropServices.Marshal.ReleaseComObject(factory); }
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidCastException) { }
        return list;
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70"),
     System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICImagingFactory
    {
        // The methods before CreateComponentEnumerator, in their order; never called.
        void CreateDecoderFromFilename(); void CreateDecoderFromStream(); void CreateDecoderFromFileHandle();
        void CreateComponentInfo(); void CreateDecoder(); void CreateEncoder(); void CreatePalette();
        void CreateFormatConverter(); void CreateBitmapScaler(); void CreateBitmapClipper(); void CreateBitmapFlipRotator();
        void CreateStream(); void CreateColorContext(); void CreateColorTransformer(); void CreateBitmap();
        void CreateBitmapFromSource(); void CreateBitmapFromSourceRect(); void CreateBitmapFromMemory();
        void CreateBitmapFromHBITMAP(); void CreateBitmapFromHICON();
        [System.Runtime.InteropServices.PreserveSig] int CreateComponentEnumerator(uint types, uint options, out IEnumUnknown items);
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("00000100-0000-0000-C000-000000000046"),
     System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumUnknown
    {
        [System.Runtime.InteropServices.PreserveSig]
        int Next(uint count, out IntPtr item, out uint fetched);   // one at a time (count 1)
    }

    [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("E87A44C4-B76E-4c47-8B09-298EB12A2714"),
     System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    interface IWICBitmapCodecInfo
    {
        // IWICComponentInfo's methods, then IWICBitmapCodecInfo's before GetFileExtensions; never called.
        void GetComponentType(); void GetCLSID(); void GetSigningStatus(); void GetAuthor(); void GetVendorGUID();
        void GetVersion(); void GetSpecVersion(); void GetFriendlyName();
        void GetContainerFormat(); void GetPixelFormats(); void GetColorManagementVersion(); void GetDeviceManufacturer();
        void GetDeviceModels(); void GetMimeTypes();
        [System.Runtime.InteropServices.PreserveSig]
        int GetFileExtensions(uint size, IntPtr text, out uint actual);   // text: `size` UTF-16 characters
    }

    // Media Foundation's byte stream handlers: HKLM\SOFTWARE\Microsoft\Windows Media Foundation\ByteStreamHandlers, one
    // key per extension (and per MIME type, left out).
    static IEnumerable<string> VideoExtensions()
    {
        var list = new List<string>();
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            try
            {
                using var handlers = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows Media Foundation\ByteStreamHandlers");
                if (handlers is not null) list.AddRange(handlers.GetSubKeyNames().Where(n => n.StartsWith('.')));
            }
            catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return list;
    }

    /// <summary>The page's list: { ".jpg": "image", ".mp4": "video", ".nef": "raw", ... }.</summary>
    public static System.Text.Json.Nodes.JsonObject ToJson()
    {
        var o = new System.Text.Json.Nodes.JsonObject();
        foreach (var (ext, kind) in kinds.Value.OrderBy(k => k.Key)) o[ext] = kind.ToString().ToLowerInvariant();
        return o;
    }
}
