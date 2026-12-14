using System.Globalization;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace Imostra.Media;

/// <summary>
/// A RAW's information in its .xmp sidecar (docs/plans/executed/14-PLAN-raw-sidecar.md): Windows' RAW handler only reads RAW
/// files, so a RAW's title, description, tags, authors, copyright, rating and GPS position are kept in `name.xmp`
/// beside it, as RAW editors keep them, the rest of the sidecar kept. Read back over the RAW's own values wherever
/// Imostra shows them (<see cref="Overlay"/>, the panel).
/// </summary>
static class Sidecar
{
    static readonly XNamespace X = "adobe:ns:meta/", Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#",
        Dc = "http://purl.org/dc/elements/1.1/", Xmp = "http://ns.adobe.com/xap/1.0/", Exif = "http://ns.adobe.com/exif/1.0/";

    /// <summary>Imostra's own XMP names, for a field XMP has no standard one for (Subject: dc:subject holds the tags;
    /// docs/plans/19-PLAN-convert.md 3.6).</summary>
    public static readonly XNamespace Own = "http://ns.imostra.app/1.0/";

    static readonly XNamespace Photoshop = "http://ns.adobe.com/photoshop/1.0/";

    /// <summary>The place's town and country, written by Convert beside the place name in a description (plan 19 3.6);
    /// no Windows property, so read back only by name.</summary>
    public const string City = "Imostra.City", Country = "Imostra.Country";

    /// <summary>Whether a RAW's changes go into the RAW itself (the setting rawChanges, "raw"; plan 13's rawOrientation
    /// read when it is not set); else into its sidecar.</summary>
    public static bool InRaw(JsonNode? values) => (values?["rawChanges"] ?? values?["rawOrientation"])?.GetValue<string>() == "raw";

    enum Form { Alt, Bag, Seq, Value }

    // Imostra's field (Windows' property, or the decimal GPS of InfoEdit) and where it goes in the sidecar.
    static readonly (string Name, XName Xmp, Form Form)[] Fields =
    [
        ("System.Title", Dc + "title", Form.Alt),
        ("System.Comment", Dc + "description", Form.Alt),
        ("System.Subject", Own + "Subject", Form.Value),
        (City, Photoshop + "City", Form.Value),
        (Country, Photoshop + "Country", Form.Value),
        ("System.Keywords", Dc + "subject", Form.Bag),
        ("System.Author", Dc + "creator", Form.Seq),
        ("System.Copyright", Dc + "rights", Form.Alt),
        ("System.Rating", Xmp + "Rating", Form.Value),
        (InfoEdit.GpsLat, Exif + "GPSLatitude", Form.Value),
        (InfoEdit.GpsLon, Exif + "GPSLongitude", Form.Value),
        // The date taken (docs/plans/16-PLAN-change-date-taken.md 3.4), as ms since 1970 like InfoEdit's dates.
        (Taken, Exif + "DateTimeOriginal", Form.Value),
    ];

    /// <summary>The date taken, kept as exif:DateTimeOriginal; written, the sidecar's xmp:CreateDate and
    /// photoshop:DateCreated follow when it has them (<see cref="TakenAlso"/>).</summary>
    public const string Taken = "System.Photo.DateTaken";
    static readonly XName[] TakenAlso = [Xmp + "CreateDate", Photoshop + "DateCreated"];

    /// <summary>An XMP date (2026-02-18T12:00:41, a fraction or a zone allowed; no zone: local time) as ms since 1970.</summary>
    internal static double? DateOf(string text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d) ? d.ToUnixTimeMilliseconds() : null;

    /// <summary>Ms since 1970 as an XMP date in local time, to the second.</summary>
    internal static string DateText(double ms) =>
        DateTimeOffset.FromUnixTimeMilliseconds((long)ms).ToLocalTime().ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>The names of the fields a sidecar keeps.</summary>
    public static readonly IReadOnlySet<string> Names = Fields.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);

    public static bool Has(string path) => RawOrientation.IsRaw(path) && File.Exists(RawOrientation.SidecarOf(path));

    /// <summary>The fields the RAW's sidecar has, as InfoEdit's values (text, a list of text, Rating 0 to 99, the decimal
    /// latitude or longitude); none when there is no sidecar or it cannot be read. `anyFile`: the sidecar of a file that is
    /// no RAW too (one Convert wrote beside a new picture, docs/plans/19-PLAN-convert.md 3.6).</summary>
    public static Dictionary<string, JsonNode?> Read(string path, bool anyFile = false)
    {
        var values = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        if (!(anyFile ? File.Exists(RawOrientation.SidecarOf(path)) : Has(path))) return values;
        XDocument doc;
        try { doc = XDocument.Load(RawOrientation.SidecarOf(path)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException) { return values; }
        foreach (var d in doc.Descendants(Rdf + "Description"))
            foreach (var (name, xmp, form) in Fields)
            {
                if (values.ContainsKey(name)) continue;
                var text = (string?)d.Attribute(xmp);
                var element = d.Element(xmp);
                JsonNode? value = null;
                if (form is Form.Bag or Form.Seq)
                {
                    var items = element?.Descendants(Rdf + "li").Select(li => li.Value).Where(v => v.Length > 0).ToList();
                    if (items is { Count: > 0 }) value = new JsonArray([.. items.Select(v => (JsonNode)v)]);
                }
                else
                {
                    text ??= form == Form.Alt ? Alt(element) : element?.Value;
                    if (string.IsNullOrEmpty(text)) continue;
                    value = name switch
                    {
                        "System.Rating" => int.TryParse(text, out var stars) ? RatingOf(stars) : null,
                        InfoEdit.GpsLat or InfoEdit.GpsLon => GpsOf(text),
                        Taken => DateOf(text),
                        _ => text,
                    };
                }
                if (value is not null) values[name] = value;
            }
        return values;
    }

    // The x-default of a language alternative, else its first.
    static string? Alt(XElement? element)
    {
        var lis = element?.Descendants(Rdf + "li").ToList();
        if (lis is null || lis.Count == 0) return element?.Value is { Length: > 0 } v ? v : null;
        return (lis.FirstOrDefault(li => (string?)li.Attribute(XNamespace.Xml + "lang") == "x-default") ?? lis[0]).Value;
    }

    /// <summary>The changes written to the RAW's sidecar (made when there is none, the rest of one kept; a field emptied
    /// taken out). Null, or why not.</summary>
    public static string? Write(string path, IEnumerable<KeyValuePair<string, JsonNode?>> changes)
    {
        var xmpPath = RawOrientation.SidecarOf(path);
        try
        {
            var doc = File.Exists(xmpPath) ? XDocument.Load(xmpPath, LoadOptions.PreserveWhitespace)
                : new XDocument(new XElement(X + "xmpmeta", new XAttribute(XNamespace.Xmlns + "x", X),
                    new XElement(Rdf + "RDF", new XAttribute(XNamespace.Xmlns + "rdf", Rdf))));
            var rdf = doc.Descendants(Rdf + "RDF").FirstOrDefault() ?? throw new System.Xml.XmlException("no rdf:RDF in it");
            var d = rdf.Elements(Rdf + "Description").FirstOrDefault();
            if (d is null) rdf.Add(d = new XElement(Rdf + "Description", new XAttribute(Rdf + "about", "")));
            foreach (var (name, value) in changes)
            {
                var (_, xmp, form) = Fields.FirstOrDefault(f => f.Name == name);
                if (xmp is null) return $"{name} is not kept in a sidecar";
                Declare(d, xmp.Namespace);
                // Its old place gone wherever it was (an attribute, an element, in any description).
                foreach (var e in rdf.Elements(Rdf + "Description"))
                {
                    e.Attribute(xmp)?.Remove();
                    e.Element(xmp)?.Remove();
                }
                if (value is null || value is JsonValue s0 && s0.TryGetValue<string>(out var empty) && empty.Length == 0
                    || value is JsonArray { Count: 0 }) continue;
                switch (form)
                {
                    case Form.Alt:
                        d.Add(new XElement(xmp, new XElement(Rdf + "Alt", new XElement(Rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), value.ToString()))));
                        break;
                    case Form.Bag or Form.Seq:
                        var items = value is JsonArray a ? a.Select(n => n?.ToString() ?? "") : value.ToString().Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                        d.Add(new XElement(xmp, new XElement(Rdf + (form == Form.Bag ? "Bag" : "Seq"), items.Select(i => new XElement(Rdf + "li", i)))));
                        break;
                    default:
                        var text = name switch
                        {
                            "System.Rating" => StarsOf(Num(value)).ToString(CultureInfo.InvariantCulture),
                            InfoEdit.GpsLat => GpsText(Num(value), "N", "S"),
                            InfoEdit.GpsLon => GpsText(Num(value), "E", "W"),
                            Taken => DateText(Num(value)),
                            _ => value.ToString(),
                        };
                        d.SetAttributeValue(xmp, text);
                        // The date taken's other names in the sidecar, where it has them, kept in step.
                        if (name == Taken)
                            foreach (var also in TakenAlso)
                                foreach (var e in rdf.Elements(Rdf + "Description"))
                                {
                                    if (e.Attribute(also) is { } attr) attr.Value = text;
                                    if (e.Element(also) is { } el) el.Value = text;
                                }
                        break;
                }
            }
            doc.Save(xmpPath);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException or InvalidOperationException or FormatException)
        {
            return $"its sidecar {Path.GetFileName(xmpPath)}: {ex.Message}";
        }
    }

    // A number however JSON holds it (75 or 75.0).
    static double Num(JsonNode n) => double.Parse(n.ToJsonString(), CultureInfo.InvariantCulture);

    static void Declare(XElement d, XNamespace ns)
    {
        if (d.GetPrefixOfNamespace(ns) is not null) return;
        var prefix = ns == Dc ? "dc" : ns == Xmp ? "xmp" : ns == Exif ? "exif" : ns == Own ? "imostra" : ns == Photoshop ? "photoshop" : "ns";
        d.Add(new XAttribute(XNamespace.Xmlns + prefix, ns));
    }

    // Windows' rating (1, 25, 50, 75, 99) and XMP's stars (1 to 5).
    internal static int RatingOf(int stars) => stars switch { <= 0 => 0, 1 => 1, 2 => 25, 3 => 50, 4 => 75, _ => 99 };
    internal static int StarsOf(double rating) => rating >= 88 ? 5 : rating >= 63 ? 4 : rating >= 38 ? 3 : rating >= 13 ? 2 : rating >= 1 ? 1 : 0;

    /// <summary>"52,5.442N" (degrees, minutes with decimals, N/S or E/W) as XMP writes a GPS coordinate.</summary>
    internal static string GpsText(double value, string plus, string minus)
    {
        var a = Math.Abs(value);
        var deg = Math.Floor(a);
        var min = Math.Round((a - deg) * 60, 6);
        if (min >= 60) { min = 0; deg++; }
        return string.Create(CultureInfo.InvariantCulture, $"{deg:0},{min:0.######}{(value < 0 ? minus : plus)}");
    }

    /// <summary>A coordinate of XMP ("52,5.442N" or "52,5,26.52N") as a signed decimal; null when it is none.</summary>
    internal static double? GpsOf(string text)
    {
        text = text.Trim();
        if (text.Length < 2) return null;
        var hemi = char.ToUpperInvariant(text[^1]);
        if (hemi is not ('N' or 'S' or 'E' or 'W')) return null;
        var parts = text[..^1].Split(',');
        double Part(int i) => i < parts.Length && double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        var value = Part(0) + Part(1) / 60 + Part(2) / 3600;
        return hemi is 'S' or 'W' ? -value : value;
    }

    /// <summary>The values of `names` of each RAW with a sidecar, as the media store gives them ({ id: { name: [shown,
    /// raw] } }), taken from its sidecar where it has them (plan 14 3.4).</summary>
    public static void Overlay(JsonObject result, IReadOnlyList<string> ids, IReadOnlyList<string> names)
    {
        foreach (var id in ids)
        {
            if (!Has(id) || result[id] is not JsonObject values) continue;
            var side = Read(id);
            if (side.Count == 0) continue;
            foreach (var name in names)
                switch (name)
                {
                    case "System.Rating" when side.TryGetValue(name, out var r):
                        var stars = StarsOf(Num(r!));
                        values[name] = new JsonArray($"{stars} star{(stars == 1 ? "" : "s")}", Num(r!));
                        break;
                    case "System.Keywords" or "System.Author" when side.TryGetValue(name, out var list):
                        values[name] = new JsonArray(string.Join("; ", list!.AsArray().Select(n => n?.ToString())), null);
                        break;
                    case "System.GPS.LatitudeDecimal" or "System.GPS.LongitudeDecimal":
                        var lat = name == "System.GPS.LatitudeDecimal";
                        if (side.TryGetValue(lat ? InfoEdit.GpsLat : InfoEdit.GpsLon, out var g) && g is not null)
                        {
                            var v = Num(g);
                            values[name] = new JsonArray(Math.Abs(v).ToString("0.######", CultureInfo.CurrentCulture), Math.Abs(v));
                            values[lat ? "System.GPS.LatitudeRef" : "System.GPS.LongitudeRef"] = new JsonArray(lat ? (v < 0 ? "S" : "N") : (v < 0 ? "W" : "E"), null);
                        }
                        break;
                    case Taken when side.TryGetValue(name, out var ms) && ms is not null:
                        var local = DateTimeOffset.FromUnixTimeMilliseconds((long)Num(ms)).ToLocalTime().DateTime;
                        values[name] = new JsonArray(local.ToString("g", CultureInfo.CurrentCulture), Num(ms));
                        break;
                    default:
                        if (Names.Contains(name) && side.TryGetValue(name, out var t)) values[name] = new JsonArray(t?.ToString(), null);
                        break;
                }
        }
    }
}
