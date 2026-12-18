using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Imostra.Frame;

namespace Imostra.Media;

/// <summary>
/// A media server's items (docs/plans/executed/22-PLAN-media-server.md 3.1, 3.2): the shell lists them as items with a
/// `dlna-playsingle://uuid:...&amp;iid=...` address no browser loads. The server itself (UPnP ContentDirectory Browse)
/// says where it serves each item over HTTP. The server's description address comes from SSDP, or from the setting
/// mediaServers for a server SSDP does not find. All of it on the listing's thread, never the window's.
/// </summary>
static class MediaServers
{
    /// <summary>A media server item as the page gets it: what it is and where the server serves it.</summary>
    /// `Date` and `Resolution` as the server gives them (its date to the second, "w x h"), the stand-in for a picture's own
    /// details until they are read; `Key` the item's lasting name in the media store (KeyOf), set by Describe.
    public sealed record Item(string Kind, string Ext, string Mime, string? Url, long? Size, string? Album, string? Artist, int? Track,
        string? Title = null, string? Date = null, string? Resolution = null, string? Key = null);

    /// <summary>A server item's lasting name in the media store (3.3): its device and object id, which stay while the
    /// listing's ids do not; never a path on disk.</summary>
    public static string KeyOf(string device, string objectId) => $"{KeyPrefix}{device}/{objectId}";
    public const string KeyPrefix = "dlna:";
    public static bool IsKey(string path) => path.StartsWith(KeyPrefix, StringComparison.OrdinalIgnoreCase);

    // At most this many requests to one server machine at a time (setting mediaServerRequests, 1 to 8) [chosen, not
    // measured]: listings, thumbnails, details and fetched copies wait their turn; what plays is not held back.
    const int RequestsDefault = 2;
    static readonly Lazy<int> maxRequests = new(() =>
    {
        try
        {
            return SettingsFile.Load(AppHost.DataDir)["values"]?["mediaServerRequests"] is JsonValue v && v.TryGetValue<double>(out var n)
                ? Math.Clamp((int)n, 1, 8) : RequestsDefault;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException) { return RequestsDefault; }
    });
    static readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new(StringComparer.OrdinalIgnoreCase);
    static SemaphoreSlim GateOf(string url) =>
        gates.GetOrAdd(Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : url, _ => new SemaphoreSlim(maxRequests.Value));

    // A request to a server, in its turn.
    static T Gated<T>(string url, CancellationToken cancel, Func<T> work)
    {
        var gate = GateOf(url);
        gate.Wait(cancel);
        try { return work(); }
        finally { gate.Release(); }
    }

    // The SSDP answer awaited this long [chosen, not measured]; a device not found is asked again after NotFoundMs.
    const int SsdpMs = 2500, NotFoundMs = 60_000;
    // Browse in pages of this many [chosen, not measured].
    const int Page = 500;

    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(15) };
    // The ContentDirectory control address by device uuid (lower case), null while not found (with when it was asked).
    static readonly ConcurrentDictionary<string, (string? Control, DateTime Asked)> devices = new();
    // An item by its listing id (ShellListing's id: a token for a URL-like parsing name).
    static readonly ConcurrentDictionary<string, Item> items = new();

    /// <summary>The item a listing id stands for; null when it is no media server item seen in a listing.</summary>
    public static Item? Of(string id) => items.GetValueOrDefault(id);

    /// <summary>The address a page loads an item at: the server's, passed on by the stream server (an https page may not
    /// load http from another machine); null when there is none.</summary>
    public static string? Link(Item item) => item.Url is { } url ? StreamServer.Relay(url, item.Mime) : null;

    // The names of a media server's folders by location, for the path (Trail); kept for the session.
    static readonly ConcurrentDictionary<string, string> folderNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A media server folder's path by name (3.4): the server's folder and each folder down to this one, as
    /// { id, name } from the server on; null for a location that is no media server's. Asks the shell for names it does
    /// not know yet (which may ask the server): off the window's thread.</summary>
    public static JsonArray? Trail(string location)
    {
        if (ContainerOf(location) is null) return null;
        var parts = location.Split('\\');
        var trail = new JsonArray();
        for (var k = 2; k <= parts.Length; k++)   // from the device on (parts[0] is This PC)
        {
            var id = string.Join('\\', parts[..k]);
            // A name the shell did not give (NameOf gives the id back) is not kept: asked again next time.
            if (!folderNames.TryGetValue(id, out var name))
            {
                name = Imostra.Frame.Shell.ShellListing.NameOf(id);
                if (name != id) folderNames[id] = name;
            }
            trail.Add(new JsonObject { ["id"] = id, ["name"] = name });
        }
        return trail;
    }

    // Items fetched to disk (LocalCopy): the file by listing id, for the session.
    static readonly ConcurrentDictionary<string, string> localCopies = new();

    /// <summary>A server's item as a file on disk, for what reads only files (Convert; 3.4): fetched once into Imostra's
    /// folder in the temporary folder and kept for the session. Null when it is no server item seen in a listing, or the
    /// server does not give it. Reads over the network: off the window's thread.</summary>
    public static async Task<string?> LocalCopy(string id, CancellationToken cancel = default)
    {
        if (localCopies.TryGetValue(id, out var kept) && File.Exists(kept)) return kept;
        if (Of(id) is not { Url: { } url } item) return null;
        var dir = Path.Combine(Path.GetTempPath(), "Imostra", "server");
        var path = Path.Combine(dir, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..16] + item.Ext);
        var gate = GateOf(url);
        try
        {
            Directory.CreateDirectory(dir);
            await gate.WaitAsync(cancel);
            try
            {
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancel);
                response.EnsureSuccessStatusCode();
                await using (var file = File.Create(path + ".part")) await response.Content.CopyToAsync(file, cancel);
            }
            finally { gate.Release(); }
            File.Move(path + ".part", path, true);
            return localCopies[id] = path;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Whether a shell parsing name is a media server's single item.</summary>
    public static bool IsItem(string parsing) => parsing.StartsWith("dlna-playsingle://", StringComparison.OrdinalIgnoreCase);

    /// <summary>The device uuid and object id of a `dlna-playsingle://uuid:X?...&amp;iid=Y` or
    /// `dlna-playcontainer://uuid:X?...&amp;cid=Y` address; null when it is neither.</summary>
    internal static (string Device, string Object)? Parse(string address)
    {
        var start = address.IndexOf("://", StringComparison.Ordinal);
        var q = address.IndexOf('?');
        if (start < 0 || q < start) return null;
        var device = address[(start + 3)..q];
        foreach (var part in address[(q + 1)..].Split('&'))
            if (part.StartsWith("iid=", StringComparison.OrdinalIgnoreCase) || part.StartsWith("cid=", StringComparison.OrdinalIgnoreCase))
                return (device.ToLowerInvariant(), Uri.UnescapeDataString(part[4..]));
        return null;
    }

    /// <summary>The children of a container as the server lists them: by object id, each item's address and kind.
    /// Empty when the server is not found or does not answer.</summary>
    public static Dictionary<string, Item> Children(string device, string container, CancellationToken cancel)
    {
        var found = new Dictionary<string, Item>(StringComparer.Ordinal);
        if (Control(device) is not { } control) return found;
        try
        {
            for (var start = 0; !cancel.IsCancellationRequested; start += Page)
            {
                var page = start;
                var (got, total) = Gated(control, cancel, () => Browse(control, container, "BrowseDirectChildren", page, cancel));
                foreach (var (id, item) in got) found[id] = item with { Key = KeyOf(device, id) };
                if (got.Count == 0 || start + Page >= total) break;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Xml.XmlException or InvalidOperationException) { }
        return found;
    }

    // Items of a listing the server did not describe (it was not found or did not answer): their device and object id
    // by listing id, until Redescribe gets them.
    static readonly ConcurrentDictionary<string, (string Device, string Object)> undescribed = new();

    /// <summary>The listing's items the server did not describe, asked again (3.4): the server looked for anew when it was
    /// not found. Each described one's fields as Describe gives them, by listing id; null for no media server folder.
    /// Reads over the network: off the window's thread.</summary>
    public static JsonObject? Redescribe(string location, IReadOnlyList<string> ids, CancellationToken cancel)
    {
        if (ContainerOf(location) is not { } c) return null;
        var result = new JsonObject();
        var wanted = ids.Where(undescribed.ContainsKey).ToList();
        if (wanted.Count == 0) return result;
        if (devices.TryGetValue(c.Device, out var known) && known.Control is null) devices.TryRemove(c.Device, out _);
        var served = Children(c.Device, c.Object, cancel);
        foreach (var id in wanted)
        {
            if (!undescribed.TryGetValue(id, out var at) || at.Device != c.Device || !served.TryGetValue(at.Object, out var item)) continue;
            var entry = new JsonObject();
            Fill(entry, item);
            items[id] = item;
            undescribed.TryRemove(id, out _);
            result[id] = entry;
        }
        return result;
    }

    // An entry given what its item is.
    static void Fill(JsonObject entry, Item item)
    {
        entry["mediaKind"] = item.Kind;
        entry["ext"] = item.Ext;
        entry["mime"] = item.Mime;
        if (item.Size is { } size) entry["size"] = size;
        if (item.Album is not null) entry["album"] = item.Album;
        if (item.Artist is not null) entry["artist"] = item.Artist;
        if (item.Track is not null) entry["track"] = item.Track;
    }

    /// <summary>A listing's entry of a media server item given what it is (`mediaKind`, `ext`, `mime`, `size` and the
    /// music details) and kept by its id, so the preview and full screen find its address. The server is asked once per
    /// listing (`served`), at its first item. Nothing for an item that is no media server's.</summary>
    internal static void Describe(string location, Imostra.Frame.Shell.IShellItem shellItem, JsonObject entry,
        ref Dictionary<string, Item>? served, CancellationToken cancel)
    {
        string parsing;
        try { parsing = Imostra.Frame.Shell.Native.DisplayName(shellItem, Imostra.Frame.Shell.Sigdn.DesktopAbsoluteParsing); }
        catch (System.Runtime.InteropServices.COMException) { return; }
        if (!IsItem(parsing) || Parse(parsing) is not { } at) return;
        entry["server"] = true;
        served ??= ContainerOf(location) is { } c && c.Device == at.Device ? Children(c.Device, c.Object, cancel) : [];
        var id = entry["id"]!.GetValue<string>();
        if (!served.TryGetValue(at.Object, out var item))
        {
            undescribed[id] = at;   // asked again after the listing (Redescribe)
            return;
        }
        Fill(entry, item);
        items[id] = item;
        undescribed.TryRemove(id, out _);
    }

    /// <summary>What one fetch of a server's picture gives (3.3): its thumbnail at each of Thumbnails.Sizes and its own
    /// details (date taken with its fraction, camera, size) as the media store keeps property values.</summary>
    internal sealed record Read(Dictionary<int, MediaStore.Thumb> Thumbs, Dictionary<string, (string? Shown, double? Raw, bool Date)> Props);

    // A fetch that failed is tried this many times in all [chosen, not measured].
    const int Tries = 2;

    /// <summary>A server's picture fetched once, in its turn (Gated), and made into its thumbnails and details; a video's
    /// thumbnails made from its frame (VideoFrame), its details what the server says; null for what is neither, or what
    /// the server did not give after Tries. Reads over the network: off the window's thread.</summary>
    internal static Read? Details(Item item)
    {
        if (item.Kind == "video") return VideoDetails(item);
        if (item.Kind != "image" || item.Url is null) return null;
        for (var attempt = 1; attempt <= Tries; attempt++)
        {
            try
            {
                var bytes = Gated(item.Url, CancellationToken.None, () => http.GetByteArrayAsync(item.Url).GetAwaiter().GetResult());
                return Reading.Decode(() => Made(bytes));   // the fetch in the server's turn, the decode in a core's
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            catch (Exception ex) when (ex is ArgumentException or OutOfMemoryException or System.Runtime.InteropServices.ExternalException) { return null; }
        }
        return null;
    }

    // A server's video (3.3): the server gives no thumbnail, so its frame 5 seconds in (a shorter one: its middle) is
    // read from its address in the server's turn, Media Foundation asking only the ranges it needs.
    static Read? VideoDetails(Item item)
    {
        if (item.Url is null || !Uri.TryCreate(item.Url, UriKind.Absolute, out var url)) return null;
        for (var attempt = 1; attempt <= Tries; attempt++)
        {
            using var frame = Gated(item.Url, CancellationToken.None, () => VideoFrame.Make(url, Frame.Shell.Thumbnails.Sizes.Max()));
            if (frame is null) continue;
            var thumbs = new Dictionary<int, MediaStore.Thumb>();
            foreach (var px in Frame.Shell.Thumbnails.Sizes) thumbs[px] = Small(frame, px);
            return new Read(thumbs, ServerDetails(item));
        }
        return null;
    }

    // The thumbnails and details of a picture's bytes.
    static Read Made(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        using var source = System.Drawing.Image.FromStream(stream, false, false);
        var props = Exif(source);
        var thumbs = new Dictionary<int, MediaStore.Thumb>();
        Upright(source);
        foreach (var px in Frame.Shell.Thumbnails.Sizes) thumbs[px] = Small(source, px);
        return new Read(thumbs, props);
    }

    // EXIF tags read for the details.
    const int MakeTag = 0x010F, ModelTag = 0x0110, TakenTag = 0x9003, SubSecTag = 0x9291;

    /// <summary>A picture's own details as Bursts reads them (Bursts.Taken, Make, Model, Width, Height; SubSec.Name),
    /// each name present (no value: none), so they are not asked for again. Its date taken as Windows gives it: the
    /// camera's local time, as ms since 1970.</summary>
    internal static Dictionary<string, (string? Shown, double? Raw, bool Date)> Exif(System.Drawing.Image source)
    {
        string? Ascii(int tag) => source.PropertyIdList.Contains(tag) && source.GetPropertyItem(tag)?.Value is { } v
            ? Encoding.ASCII.GetString(v).TrimEnd('\0', ' ') is { Length: > 0 } s ? s : null : null;
        var props = new Dictionary<string, (string?, double?, bool)>(StringComparer.Ordinal)
        {
            [Bursts.Make] = (Ascii(MakeTag), null, false),
            [Bursts.Model] = (Ascii(ModelTag), null, false),
            [Bursts.Width] = (source.Width.ToString(CultureInfo.InvariantCulture), source.Width, false),
            [Bursts.Height] = (source.Height.ToString(CultureInfo.InvariantCulture), source.Height, false),
            [Bursts.Taken] = (null, null, false),
            [SubSec.Name] = (null, null, false),
        };
        if (Ascii(TakenTag) is { } taken && DateTime.TryParseExact(taken, "yyyy:MM:dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var at))
            props[Bursts.Taken] = (at.ToString("g", CultureInfo.CurrentCulture), new DateTimeOffset(at).ToUnixTimeMilliseconds(), true);
        if (Ascii(SubSecTag) is { } sub && sub.All(char.IsAsciiDigit)
            && double.TryParse("0." + sub, NumberStyles.Float, CultureInfo.InvariantCulture, out var fraction))
            props[SubSec.Name] = (fraction.ToString(CultureInfo.InvariantCulture), fraction, false);
        return props;
    }

    /// <summary>The details the server itself gives, for while the picture's own are not read: its date (to the
    /// second, no fraction) and size; no camera, so all its pictures count as of one camera.</summary>
    internal static Dictionary<string, (string? Shown, double? Raw, bool Date)> ServerDetails(Item item)
    {
        var props = new Dictionary<string, (string?, double?, bool)>(StringComparer.Ordinal);
        if (item.Date is { } d && DateTime.TryParse(d, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var at))
            props[Bursts.Taken] = (at.ToString("g", CultureInfo.CurrentCulture), new DateTimeOffset(at).ToUnixTimeMilliseconds(), true);
        if (item.Resolution?.Split('x') is [var w, var h] && int.TryParse(w, out var width) && int.TryParse(h, out var height))
        {
            props[Bursts.Width] = (width.ToString(CultureInfo.InvariantCulture), width, false);
            props[Bursts.Height] = (height.ToString(CultureInfo.InvariantCulture), height, false);
        }
        return props;
    }

    // A picture turned upright by its EXIF orientation.
    static void Upright(System.Drawing.Image source)
    {
        const int OrientationTag = 0x0112;
        if (source.PropertyIdList.Contains(OrientationTag) && source.GetPropertyItem(OrientationTag)?.Value is { Length: > 0 } o)
            source.RotateFlip(o[0] switch
            {
                2 => System.Drawing.RotateFlipType.RotateNoneFlipX, 3 => System.Drawing.RotateFlipType.Rotate180FlipNone,
                4 => System.Drawing.RotateFlipType.Rotate180FlipX, 5 => System.Drawing.RotateFlipType.Rotate90FlipX,
                6 => System.Drawing.RotateFlipType.Rotate90FlipNone, 7 => System.Drawing.RotateFlipType.Rotate270FlipX,
                8 => System.Drawing.RotateFlipType.Rotate270FlipNone, _ => System.Drawing.RotateFlipType.RotateNoneFlipNone,
            });
    }

    // A picture made small: `px` its longer side.
    static MediaStore.Thumb Small(System.Drawing.Image source, int px)
    {
        var scale = Math.Min(1.0, (double)px / Math.Max(source.Width, source.Height));
        var (w, h) = (Math.Max(1, (int)Math.Round(source.Width * scale)), Math.Max(1, (int)Math.Round(source.Height * scale)));
        using var bitmap = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = System.Drawing.Graphics.FromImage(bitmap))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(source, 0, 0, w, h);
        }
        var (data, ext) = Frame.Shell.Thumbnails.Encode(bitmap);
        return new MediaStore.Thumb(ext == ".png" ? "image/png" : "image/jpeg", w, h, data);
    }

    /// <summary>The device uuid and container id of a media server folder's shell path
    /// (`::{This PC}\uuid:X\32\32$11976`: uuid:X and 32$11976; the device itself: container 0); null for others.</summary>
    internal static (string Device, string Object)? ContainerOf(string location)
    {
        var parts = location.Split('\\');
        var at = Array.FindIndex(parts, p => p.StartsWith("uuid:", StringComparison.OrdinalIgnoreCase));
        if (at < 0) return null;
        return (parts[at].ToLowerInvariant(), at == parts.Length - 1 ? "0" : parts[^1]);
    }

    /// <summary>The kind the page uses ("image", "video", "audio") of a MIME type or extension; null for others.</summary>
    internal static string? KindOf(string? mime, string? ext)
    {
        if (mime?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true) return "image";
        if (mime?.StartsWith("video/", StringComparison.OrdinalIgnoreCase) == true) return "video";
        if (mime?.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) == true) return "audio";
        if (string.IsNullOrEmpty(ext)) return null;
        var k = Imostra.Frame.Shell.OwnPreview.KindOf("x" + ext);
        return k is "image" or "video" or "audio" ? k : null;
    }

    // One Browse request: the items of the answer (containers left out) and the total the server has.
    static (List<(string Id, Item Item)> Items, int Total) Browse(string control, string id, string flag, int start, CancellationToken cancel)
    {
        var body = $"""
            <?xml version="1.0" encoding="utf-8"?>
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/"><s:Body>
            <u:Browse xmlns:u="urn:schemas-upnp-org:service:ContentDirectory:1"><ObjectID>{System.Security.SecurityElement.Escape(id)}</ObjectID>
            <BrowseFlag>{flag}</BrowseFlag><Filter>*</Filter><StartingIndex>{start}</StartingIndex><RequestedCount>{Page}</RequestedCount>
            <SortCriteria></SortCriteria></u:Browse></s:Body></s:Envelope>
            """;
        using var request = new HttpRequestMessage(HttpMethod.Post, control) { Content = new StringContent(body, Encoding.UTF8, "text/xml") };
        request.Headers.Add("SOAPACTION", "\"urn:schemas-upnp-org:service:ContentDirectory:1#Browse\"");
        using var response = http.Send(request, cancel);
        using var reader = new StreamReader(response.Content.ReadAsStream(cancel));
        return ParseBrowse(reader.ReadToEnd());
    }

    /// <summary>A Browse answer read: each item's object id with its address, MIME type, kind and music details; the
    /// server's total of children.</summary>
    internal static (List<(string Id, Item Item)> Items, int Total) ParseBrowse(string soap)
    {
        var envelope = XDocument.Parse(soap);
        var result = envelope.Descendants().FirstOrDefault(e => e.Name.LocalName == "Result")?.Value;
        var total = int.TryParse(envelope.Descendants().FirstOrDefault(e => e.Name.LocalName == "TotalMatches")?.Value,
            NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) ? t : 0;
        var list = new List<(string, Item)>();
        if (string.IsNullOrEmpty(result)) return (list, total);
        foreach (var e in XDocument.Parse(result).Root!.Elements().Where(e => e.Name.LocalName == "item"))
        {
            var id = (string?)e.Attribute("id");
            // The first resource served over HTTP: the item itself (a server may add smaller ones after it).
            var res = e.Elements().FirstOrDefault(r => r.Name.LocalName == "res"
                && ((string?)r.Attribute("protocolInfo"))?.StartsWith("http-get:", StringComparison.OrdinalIgnoreCase) == true);
            if (id is null || res is null) continue;
            var mime = ((string?)res.Attribute("protocolInfo"))!.Split(':') is { Length: > 2 } p ? p[2] : "";
            var url = res.Value.Trim();
            var ext = Path.GetExtension(Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.AbsolutePath : url).ToLowerInvariant();
            string? Text(string name) => e.Elements().FirstOrDefault(x => x.Name.LocalName == name)?.Value;
            var kind = KindOf(mime, ext);
            if (kind is null) continue;
            var size = long.TryParse((string?)res.Attribute("size"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var b) ? b : (long?)null;
            list.Add((id, new Item(kind, ext, mime, url, size, Text("album"), Text("artist") ?? Text("creator"),
                int.TryParse(Text("originalTrackNumber"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null, Text("title"),
                Text("date"), (string?)res.Attribute("resolution"))));
        }
        return (list, total);
    }

    // The ContentDirectory control address of a device: SSDP first, then the servers the setting mediaServers names.
    static string? Control(string device)
    {
        if (devices.TryGetValue(device, out var known) && (known.Control is not null || DateTime.UtcNow - known.Asked < TimeSpan.FromMilliseconds(NotFoundMs)))
            return known.Control;
        string? control = null;
        foreach (var location in Ssdp(device).Concat(Named()))
            if (Description(location) is { } d && d.Device.Equals(device, StringComparison.OrdinalIgnoreCase))
            {
                control = d.Control;
                break;
            }
        devices[device] = (control, DateTime.UtcNow);
        return control;
    }

    /// <summary>The description addresses the setting mediaServers names.</summary>
    static IEnumerable<string> Named()
    {
        try
        {
            return SettingsFile.Load(AppHost.DataDir)["values"]?["mediaServers"] is JsonValue v && v.TryGetValue<string>(out var text)
                ? text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException) { return []; }
    }

    // The description addresses answering an SSDP search for one device.
    static List<string> Ssdp(string device)
    {
        var found = new List<string>();
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.ReceiveTimeout = SsdpMs;
            var ask = Encoding.ASCII.GetBytes("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\n"
                + $"ST: {device}\r\n\r\n");
            udp.Send(ask, ask.Length, new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900));
            var until = DateTime.UtcNow.AddMilliseconds(SsdpMs);
            while (DateTime.UtcNow < until)
            {
                var from = new IPEndPoint(IPAddress.Any, 0);
                var answer = Encoding.ASCII.GetString(udp.Receive(ref from));
                foreach (var line in answer.Split("\r\n"))
                    if (line.StartsWith("LOCATION:", StringComparison.OrdinalIgnoreCase)) found.Add(line[9..].Trim());
                if (found.Count > 0) break;
            }
        }
        catch (SocketException) { }
        return found;
    }

    // A device description read: the device's uuid (its UDN) and its ContentDirectory control address.
    static (string Device, string Control)? Description(string location)
    {
        try
        {
            var xml = Gated(location, CancellationToken.None, () => http.GetStringAsync(location).GetAwaiter().GetResult());
            return ParseDescription(xml, location);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Xml.XmlException or UriFormatException or InvalidOperationException)
        { return null; }
    }

    internal static (string Device, string Control)? ParseDescription(string xml, string location)
    {
        var doc = XDocument.Parse(xml);
        var udn = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "UDN")?.Value.Trim();
        var service = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "service"
            && e.Elements().Any(x => x.Name.LocalName == "serviceType" && x.Value.Contains(":ContentDirectory:", StringComparison.Ordinal)));
        var control = service?.Elements().FirstOrDefault(x => x.Name.LocalName == "controlURL")?.Value.Trim();
        if (udn is null || control is null) return null;
        var baseUrl = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "URLBase")?.Value.Trim();
        return (udn.ToLowerInvariant(), new Uri(new Uri(string.IsNullOrEmpty(baseUrl) ? location : baseUrl), control).ToString());
    }
}
