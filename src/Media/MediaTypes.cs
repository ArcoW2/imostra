namespace Imostra.Media;

/// <summary>
/// The file types Imostra shows (docs/plans/01-PLAN-foundation.md 3.5): an image type with a Windows Imaging Component
/// decoder, a video type ffmpeg reads (docs/plans/executed/28-PLAN-ffmpeg.md 3.5), GIF, a RAW type with a codec installed. Built
/// once from the codecs present, so an image type without a codec is not shown. Over them the file types list
/// (docs/plans/executed/23-PLAN-open-from-explorer.md 3.3, FileTypes): your own extensions with their kind (an Automatic one once
/// its kind is found), the known kinds every grouping goes by; and the extensions you set Show off for, which only the
/// panes' filter and full screen's list from Explorer use (<see cref="Hidden"/>).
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

    // Kinds by extension from the codecs, built on first use; with the file types list over them (Reload).
    static readonly Lazy<Dictionary<string, Kind>> codecKinds = new(Build);
    static (Dictionary<string, Kind> Kinds, FileTypes.Data List)? current;
    static readonly Lock gate = new();

    static (Dictionary<string, Kind> Kinds, FileTypes.Data List) Current
    {
        get
        {
            if (current is { } c) return c;
            var codecs = codecKinds.Value;   // outside the lock: the first build asks WIC and the registry
            lock (gate)
            {
                if (current is { } again) return again;
                var list = Load();
                return (current = (Overlay(codecs, list), list)).Value;
            }
        }
    }

    static FileTypes.Data Load() => FileTypes.Load(Frame.AppHost.DataDir);

    /// <summary>The file types list read again (Apply, a kind found): every kind built anew over the codecs'.</summary>
    public static void Reload()
    {
        var list = Load();
        lock (gate) current = (Overlay(codecKinds.Value, list), list);
    }

    /// <summary>The kinds from the codecs, as found on this PC (not the file types list).</summary>
    public static IReadOnlyDictionary<string, Kind> Codec => codecKinds.Value;

    public static IReadOnlyDictionary<string, Kind> All => Current.Kinds;

    /// <summary>The file types list as kept now.</summary>
    public static FileTypes.Data List => Current.List;

    /// <summary>The extensions with Show off.</summary>
    public static IReadOnlySet<string> Hidden => Current.List.Hidden;

    public static Kind Of(string path) => Current.Kinds.GetValueOrDefault(Path.GetExtension(path), Kind.None);

    /// <summary>The extension a file is read as: its own, or for an own extension the known one its files were found to
    /// be (an MP4 renamed .bmov: .mp4), for everything that goes by the format (the browser's types, the stream server).</summary>
    public static string FormatOf(string path)
    {
        var ext = Path.GetExtension(path);
        return Current.List.Own.TryGetValue(ext, out var own) && own.Like is { } like ? like : ext;
    }

    /// <summary>The kinds of the codecs with your own extensions over them: a kind given, or the kind Automatic found
    /// (none found, or not yet: not a kind).</summary>
    internal static Dictionary<string, Kind> Overlay(IReadOnlyDictionary<string, Kind> codecs, FileTypes.Data list)
    {
        var map = new Dictionary<string, Kind>(codecs, StringComparer.OrdinalIgnoreCase);
        foreach (var (ext, own) in list.Own)
            if (Named(own.Kind == "auto" ? own.Found : own.Kind) is { } kind) map[ext] = kind;
        return map;
    }

    /// <summary>A kind by its name in the list and the page (image, raw, video, audio); null for any other.</summary>
    public static Kind? Named(string? name) => name switch
    {
        "image" => Kind.Image, "raw" => Kind.Raw, "video" => Kind.Video, "audio" => Kind.Audio, _ => null,
    };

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
        map.TryAdd(".vob", Kind.Video);   // a DVD's video (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.4)
        // Music (docs/plans/executed/22-PLAN-media-server.md 3.5): the sounds the page plays (OwnPreview's).
        foreach (var ext in Frame.Shell.OwnPreview.SoundTypes) map.TryAdd(ext, Kind.Audio);
        return map;
    }

    // Sound-only types, never shown as video (an own extension may still name one).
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

    // The video containers ffmpeg's build reads (docs/plans/executed/28-PLAN-ffmpeg.md 3.5), shipped with Imostra, so the same on
    // every PC. Fixed here, not taken from ffmpeg's demuxers: those name no extension for MPEG program and transport
    // streams and ASF (found by their content), and give `.mod` to tracker music; the file is always opened by content.
    internal static readonly string[] VideoContainers =
    [
        ".mp4", ".m4v", ".mp4v", ".mov", ".qt", ".3gp", ".3gpp", ".3g2", ".3gp2", ".f4v",
        ".mkv", ".mk3d", ".webm",
        ".avi", ".dv", ".dif",
        ".asf", ".wmv", ".wm", ".dvr-ms", ".wtv",
        ".mpg", ".mpeg", ".mpe", ".m2v", ".mp2v", ".vob", ".mod", ".tod",
        ".ts", ".m2t", ".m2ts", ".mts",
        ".flv", ".ogv", ".mxf", ".rm", ".rmvb",
    ];

    static IEnumerable<string> VideoExtensions() => VideoContainers;

    /// <summary>The page's list: { ".jpg": "image", ".mp4": "video", ".nef": "raw", ... }; an own extension whose kind
    /// is not found yet "auto", one nothing can show "other" (listed as a plain file).</summary>
    public static System.Text.Json.Nodes.JsonObject ToJson()
    {
        var o = new System.Text.Json.Nodes.JsonObject();
        var (kinds, list) = Current;
        foreach (var (ext, kind) in kinds.OrderBy(k => k.Key)) o[ext] = kind.ToString().ToLowerInvariant();
        foreach (var (ext, own) in list.Own)
            if (!kinds.ContainsKey(ext)) o[ext] = own.Kind == "auto" && own.Found is null ? "auto" : "other";
        return o;
    }

    /// <summary>The extensions with Show off, for the page.</summary>
    public static System.Text.Json.Nodes.JsonArray HiddenJson() => new([.. Hidden.Select(h => (System.Text.Json.Nodes.JsonNode)h)]);
}
