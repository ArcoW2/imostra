using System.Text.Json;
using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// The file types list (docs/plans/executed/23-PLAN-open-from-explorer.md 3.1 - 3.3): what you changed of the extensions Imostra
/// shows, kept in the data folder's filetypes.json. Your own extensions, each with its kind ("auto": Imostra finds it
/// from a file's content, 3.2), and the known extensions you set Show off for. Opening from Explorer is Windows' to keep
/// (the registry, <see cref="Associations"/>), not this file's.
/// </summary>
static class FileTypes
{
    public const string FileName = "filetypes.json";

    /// <summary>An extension of your own: its kind (auto, image, raw, video, audio), and what Automatic found: the kind
    /// (none: nothing can show it) and the known extension its files are read as (`.mp4` for an MP4 renamed).</summary>
    public sealed record Own(string Kind, string? Found = null, string? Like = null);

    public sealed class Data
    {
        public SortedDictionary<string, Own> Own { get; } = new(StringComparer.OrdinalIgnoreCase);
        public SortedSet<string> Hidden { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public static readonly string[] Kinds = ["auto", "image", "raw", "video", "audio"];

    static readonly Lock gate = new();

    /// <summary>The list as kept; nothing (no file, a file that cannot be read) is an empty list.</summary>
    public static Data Load(string dataDir)
    {
        var data = new Data();
        try
        {
            if (JsonNode.Parse(File.ReadAllText(Path.Combine(dataDir, FileName))) is not JsonObject root) return data;
            if (root["own"] is JsonObject own)
                foreach (var (ext, value) in own)
                {
                    if (Normal(ext) is not { } e || value is not JsonObject o) continue;
                    var kind = o["kind"]?.GetValue<string>() is { } k && Kinds.Contains(k) ? k : "auto";
                    data.Own[e] = new Own(kind, o["found"]?.GetValue<string>(), o["like"]?.GetValue<string>() is { } like ? Normal(like) : null);
                }
            if (root["hidden"] is JsonArray hidden)
                foreach (var h in hidden) if (h?.GetValue<string>() is { } t && Normal(t) is { } e) data.Hidden.Add(e);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException) { }
        return data;
    }

    public static void Save(string dataDir, Data data)
    {
        var own = new JsonObject();
        foreach (var (ext, o) in data.Own)
        {
            var entry = new JsonObject { ["kind"] = o.Kind };
            if (o.Found is not null) entry["found"] = o.Found;
            if (o.Like is not null) entry["like"] = o.Like;
            own[ext] = entry;
        }
        var root = new JsonObject { ["own"] = own, ["hidden"] = new JsonArray([.. data.Hidden.Select(h => (JsonNode)h)]) };
        lock (gate)
        {
            Directory.CreateDirectory(dataDir);
            var path = Path.Combine(dataDir, FileName);
            File.WriteAllText(path + ".tmp", root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            File.Move(path + ".tmp", path, overwrite: true);
        }
    }

    /// <summary>One extension as you may type it (`*.music`, `.music`, `music`, ` MUSIC `): `.music`; null when it
    /// cannot be an extension (a character a file name cannot have, a space, an inner `*` or `.`, nothing after the
    /// dot).</summary>
    public static string? Normal(string text)
    {
        var t = text.Trim();
        if (t.StartsWith('*')) t = t[1..];
        if (t.StartsWith('.')) t = t[1..];
        if (t.Length == 0 || t.Any(c => c is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|' or '.' || char.IsWhiteSpace(c) || char.IsControl(c)))
            return null;
        return "." + t.ToLowerInvariant();
    }

    /// <summary>The add field (3.1): entries separated by `;`; the extensions in it (each once, in their order) and the
    /// entries refused. Empty entries are skipped.</summary>
    public static (List<string> Added, List<string> Refused) Parse(string field)
    {
        var added = new List<string>();
        var refused = new List<string>();
        foreach (var entry in field.Split(';'))
        {
            if (entry.Trim().Length == 0) continue;
            if (Normal(entry) is { } ext) { if (!added.Contains(ext)) added.Add(ext); }
            else refused.Add(entry.Trim());
        }
        return (added, refused);
    }

    // ---------- Kind found (3.2) ----------

    /// <summary>What a file is, from its first bytes: its kind and the known extension it is read as (a JPEG: `.jpg`);
    /// a picture no signature names but Windows can decode: an image with no such extension; nothing: (None, null).</summary>
    public static (MediaTypes.Kind Kind, string? Like) Find(string path)
    {
        byte[] head;
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            head = new byte[400];
            var n = file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            Array.Resize(ref head, n);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (MediaTypes.Kind.None, null);
        }
        if (Sniff(head) is { } found) return found;
        // A picture no signature above names: Windows' decoders look at the content themselves.
        return Wic.CanDecode(path) ? (MediaTypes.Kind.Image, null) : (MediaTypes.Kind.None, null);
    }

    /// <summary>The kind and known extension the first bytes of a file say; null when none of the signatures fits.</summary>
    internal static (MediaTypes.Kind Kind, string Like)? Sniff(byte[] b)
    {
        bool At(int at, string ascii)
        {
            if (b.Length < at + ascii.Length) return false;
            for (var i = 0; i < ascii.Length; i++) if (b[at + i] != ascii[i]) return false;
            return true;
        }
        bool Bytes(int at, params byte[] want) => b.Length >= at + want.Length && b.AsSpan(at, want.Length).SequenceEqual(want);
        if (Bytes(0, 0xFF, 0xD8, 0xFF)) return (MediaTypes.Kind.Image, ".jpg");
        if (Bytes(0, 0x89, 0x50, 0x4E, 0x47)) return (MediaTypes.Kind.Image, ".png");
        if (At(0, "GIF8")) return (MediaTypes.Kind.Image, ".gif");
        if (At(0, "BM") && b.Length >= 14) return (MediaTypes.Kind.Image, ".bmp");
        if (At(0, "RIFF") && At(8, "WEBP")) return (MediaTypes.Kind.Image, ".webp");
        if (At(0, "RIFF") && At(8, "AVI ")) return (MediaTypes.Kind.Video, ".avi");
        if (At(0, "RIFF") && At(8, "WAVE")) return (MediaTypes.Kind.Audio, ".wav");
        if (Bytes(0, 0x49, 0x49, 0x2A, 0x00) || Bytes(0, 0x4D, 0x4D, 0x00, 0x2A)) return (MediaTypes.Kind.Image, ".tif");
        if (At(4, "ftyp") && b.Length >= 12)
        {
            var brand = System.Text.Encoding.ASCII.GetString(b, 8, 4);
            return brand switch
            {
                "heic" or "heix" or "heim" or "heis" or "mif1" or "msf1" => (MediaTypes.Kind.Image, ".heic"),
                "avif" or "avis" => (MediaTypes.Kind.Image, ".avif"),
                "crx " => (MediaTypes.Kind.Raw, ".cr3"),
                "qt  " => (MediaTypes.Kind.Video, ".mov"),
                "M4A " or "M4B " => (MediaTypes.Kind.Audio, ".m4a"),
                _ => (MediaTypes.Kind.Video, ".mp4"),
            };
        }
        if (Bytes(0, 0x1A, 0x45, 0xDF, 0xA3))
            return (MediaTypes.Kind.Video, b.AsSpan().IndexOf("webm"u8) >= 0 ? ".webm" : ".mkv");
        // An MPEG transport stream: a sync byte every 188 bytes (.mts), or every 192 after a 4-byte stamp (.m2ts).
        if (b.Length > 188 && b[0] == 0x47 && b[188] == 0x47) return (MediaTypes.Kind.Video, ".mts");
        if (b.Length > 196 && b[4] == 0x47 && b[196] == 0x47) return (MediaTypes.Kind.Video, ".m2ts");
        if (Bytes(0, 0x00, 0x00, 0x01, 0xBA)) return (MediaTypes.Kind.Video, ".mpg");
        if (Bytes(0, 0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11)) return (MediaTypes.Kind.Video, ".wmv");
        if (At(0, "fLaC")) return (MediaTypes.Kind.Audio, ".flac");
        if (At(0, "OggS")) return (MediaTypes.Kind.Audio, ".ogg");
        if (At(0, "ID3") || (b.Length >= 2 && b[0] == 0xFF && (b[1] & 0xE6) == 0xE2)) return (MediaTypes.Kind.Audio, ".mp3");
        return null;
    }
}
