using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using ImageMagick;

namespace Imostra.Media;

/// <summary>
/// Convert's work on one picture (docs/plans/19-PLAN-convert.md): read whole and upright (3.5), cut then sized (3.4),
/// written as the type and quality say (3.3), its information as chosen (3.6), to the destination the dialog worked out
/// (3.7). <see cref="Make"/> gives the new picture in memory (the conversion preview, 3.12); <see cref="Write"/> puts it
/// on disk: to a temporary name first, then moved to its name, an original it replaces to the Recycle Bin first. The
/// settings come from the dialog as JSON (<see cref="How.From"/>). Writing information goes through Windows' property
/// store: call <see cref="Write"/> on an STA thread.
/// </summary>
static class Converting
{
    // ---------- The settings ----------

    /// <summary>A cut: off each edge (in px or % of that side), or to a shape (w:h) centred, following the picture's
    /// orientation (3.4).</summary>
    public sealed record Cut(bool Shape, bool Percent, double Top, double Right, double Bottom, double Left, double ShapeW, double ShapeH);

    /// <summary>A size: Kind is percent, width, height, both, long, short or box (3.2 row 10).</summary>
    public sealed record Size(string Kind, double W, double H, double Percent, bool Stretch, bool NeverLarger);

    /// <summary>The place name in a description field (3.6): field title, subject or comment; mode replace, start or
    /// append.</summary>
    public sealed record Place(string Field, string Mode);

    /// <summary>Every setting of the dialog's How to convert, each null when its check is off (3.2).</summary>
    public sealed record How
    {
        public string? Type { get; init; }                 // null: each picture its own type (To Same)
        public int QualityValue { get; init; } = 90;       // shown whenever a lossy type can be written
        public bool QualityOn { get; init; }
        public string? Subsampling { get; init; }          // JPEG: "4:2:0", "4:2:2", "4:4:4"
        public bool? Progressive { get; init; }            // JPEG
        public int? PngCompression { get; init; }          // 0 to 9
        public bool? PngInterlaced { get; init; }
        public string? TiffCompression { get; init; }      // none, lzw, zip
        public string Raw { get; init; } = "developed";    // developed, preview, both
        public string RawPostfix { get; init; } = "_preview";
        public Cut? Cut { get; init; }
        public Size? Size { get; init; }
        public string Information { get; init; } = "all";  // all, noGps, none
        public string Where { get; init; } = "file";       // file, sidecar, both
        public Place? Place { get; init; }
        public bool DatesNow { get; init; }

        static double D(JsonNode? n, double d = 0) => n is JsonValue v
            ? v.TryGetValue<double>(out var x) ? x : v.TryGetValue<int>(out var i) ? i : v.TryGetValue<long>(out var l) ? l : d : d;
        static string? S(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) && s.Length > 0 ? s : null;
        static bool B(JsonNode? n) => n is JsonValue v && v.TryGetValue<bool>(out var b) && b;

        /// <summary>The dialog's settings: { type, quality: { on, value }, subsampling, progressive, pngCompression,
        /// pngInterlaced, tiffCompression, raw, rawPostfix, cut: { shape, percent, top, right, bottom, left, w, h },
        /// size: { kind, w, h, percent, stretch, neverLarger }, information, where, place: { field, mode }, datesNow },
        /// a setting that is off left out or null.</summary>
        public static How From(JsonObject o) => new()
        {
            Type = S(o["type"]),
            QualityOn = B(o["quality"]?["on"]),
            QualityValue = (int)Math.Clamp(D(o["quality"]?["value"], 90), 1, 100),
            Subsampling = S(o["subsampling"]),
            Progressive = o["progressive"] is JsonValue p ? B(p) : null,
            PngCompression = o["pngCompression"] is JsonValue c ? (int)Math.Clamp(D(c), 0, 9) : null,
            PngInterlaced = o["pngInterlaced"] is JsonValue i ? B(i) : null,
            TiffCompression = S(o["tiffCompression"]),
            Raw = S(o["raw"]) ?? "developed",
            RawPostfix = S(o["rawPostfix"]) ?? "_preview",
            Cut = o["cut"] is JsonObject k ? new Cut(B(k["shape"]), B(k["percent"]), D(k["top"]), D(k["right"]), D(k["bottom"]), D(k["left"]), D(k["w"]), D(k["h"])) : null,
            Size = o["size"] is JsonObject z ? new Size(S(z["kind"]) ?? "long", D(z["w"]), D(z["h"]), D(z["percent"], 100), B(z["stretch"]), B(z["neverLarger"])) : null,
            Information = S(o["information"]) ?? "all",
            Where = S(o["where"]) ?? "file",
            Place = o["place"] is JsonObject pl ? new Place(S(pl["field"]) ?? "comment", S(pl["mode"]) ?? "append") : null,
            DatesNow = B(o["datesNow"]),
        };
    }

    // ---------- Types ----------

    static readonly Dictionary<string, MagickFormat> MagickFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        ["JPEG"] = MagickFormat.Jpeg, ["PNG"] = MagickFormat.Png, ["TIFF"] = MagickFormat.Tiff, ["WebP"] = MagickFormat.WebP,
        ["AVIF"] = MagickFormat.Avif, ["JPEG XL"] = MagickFormat.Jxl, ["BMP"] = MagickFormat.Bmp, ["GIF"] = MagickFormat.Gif,
    };

    static readonly HashSet<string> Lossy = new(StringComparer.OrdinalIgnoreCase) { "JPEG", "WebP", "AVIF", "HEIC", "JPEG XL" };

    /// <summary>The type a picture is written as: the one chosen, or (To Same) its own; null for a RAW with To Same
    /// (Imostra writes no RAW: skipped, 3.2) or a type Convert does not write.</summary>
    public static string? TypeOf(string source, How how)
    {
        if (how.Type is { } chosen) return Codecs.WriteTypes.Any(t => t.Name == chosen) ? chosen : null;
        var ext = Path.GetExtension(source).ToLowerInvariant();
        if (ext is ".jpeg" or ".jpe" or ".jfif") ext = ".jpg";
        if (ext is ".tiff") ext = ".tif";
        if (ext is ".heif") ext = ".heic";
        return Codecs.WriteTypes.FirstOrDefault(t => t.Ext == ext).Name;
    }

    /// <summary>The extension a type writes.</summary>
    public static string ExtOf(string type) => Codecs.WriteTypes.First(t => t.Name == type).Ext;

    static bool IsJpeg(string path) => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jpe" or ".jfif";

    // ---------- Cut and size (3.4) ----------

    /// <summary>The part of a w x h picture (upright) the cut keeps, or null when it leaves nothing. A shape follows the
    /// picture's orientation: 16:9 on a portrait picture is 9:16.</summary>
    public static (int X, int Y, int W, int H)? CutRect(int w, int h, Cut? cut)
    {
        if (cut is null) return (0, 0, w, h);
        if (cut.Shape)
        {
            if (cut.ShapeW <= 0 || cut.ShapeH <= 0) return null;
            double sw = cut.ShapeW, sh = cut.ShapeH;
            if ((h > w && sw > sh) || (w > h && sh > sw)) (sw, sh) = (sh, sw);
            var r = sw / sh;
            int cw = w, ch = (int)Math.Round(w / r);
            if (ch > h) (cw, ch) = ((int)Math.Round(h * r), h);
            cw = Math.Clamp(cw, 1, w);
            ch = Math.Clamp(ch, 1, h);
            return ((w - cw) / 2, (h - ch) / 2, cw, ch);
        }
        int Px(double v, int side) => (int)Math.Round(cut.Percent ? side * v / 100 : v);
        int left = Px(cut.Left, w), right = Px(cut.Right, w), top = Px(cut.Top, h), bottom = Px(cut.Bottom, h);
        if (left < 0 || right < 0 || top < 0 || bottom < 0) return null;
        int kw = w - left - right, kh = h - top - bottom;
        return kw >= 1 && kh >= 1 ? (left, top, kw, kh) : null;
    }

    /// <summary>The size a w x h picture (after its cut) is made: whole pixels, rounded, at least 1; the proportions
    /// kept but with Width and height stretched; Never larger keeps a picture that is already smaller its size.</summary>
    public static (int W, int H) SizeOf(int w, int h, Size? size)
    {
        if (size is null) return (w, h);
        double fw, fh;
        double Fit(double bw, double bh) => Math.Min(bw / w, bh / h);
        switch (size.Kind)
        {
            case "percent": fw = w * size.Percent / 100; fh = h * size.Percent / 100; break;
            case "width": fw = size.W; fh = h * size.W / w; break;
            case "height": fh = size.H; fw = w * size.H / h; break;
            case "both" when size.Stretch: fw = size.W; fh = size.H; break;
            case "both" or "box": { var f = Fit(size.W, size.H); fw = w * f; fh = h * f; break; }
            case "long": { var f = size.W / Math.Max(w, h); fw = w * f; fh = h * f; break; }
            case "short": { var f = size.W / Math.Min(w, h); fw = w * f; fh = h * f; break; }
            default: return (w, h);
        }
        var (nw, nh) = (Math.Max(1, (int)Math.Round(fw)), Math.Max(1, (int)Math.Round(fh)));
        return size.NeverLarger && (nw > w || nh > h) ? (w, h) : (nw, nh);
    }

    // ---------- Making the picture ----------

    /// <summary>What a picture becomes: its new size, type, quality (null: lossless or a type without one), whether its
    /// quality is its own, whether it was done without any loss, the bytes, and the sidecar's content when the
    /// information goes to a sidecar.</summary>
    public sealed record Made(int Width, int Height, string Type, int? Quality, bool OwnQuality, bool Lossless, byte[] Data, byte[]? Sidecar);

    /// <summary>The picture `source` converted as `how` says, in memory (from its embedded preview when `preview`, a
    /// RAW's). Null and why when it cannot be: a RAW with To Same, a cut that leaves nothing, a file that cannot be
    /// read.</summary>
    public static (Made? Made, string? Why) Make(string source, How how, bool preview = false)
    {
        if (TypeOf(source, how) is not { } type)
            return (null, RawOrientation.IsRaw(source) ? "a RAW is not written as a RAW (choose a type)" : "this type is not written");
        try
        {
            if (Lossless(source, how, type) is { } kept) return (kept, null);
            using var image = ReadUpright(source, preview);
            var ownQuality = IsJpeg(source) && !preview && image.Quality is > 0 and <= 100 ? (int)image.Quality : (int?)null;
            if (CutRect((int)image.Width, (int)image.Height, how.Cut) is not { } r) return (null, "the cut leaves nothing of it");
            if (r != (0, 0, (int)image.Width, (int)image.Height))
            {
                image.Crop(new MagickGeometry(r.X, r.Y, (uint)r.W, (uint)r.H));
                image.ResetPage();
            }
            var (nw, nh) = SizeOf(r.W, r.H, how.Size);
            if ((nw, nh) != (r.W, r.H))
            {
                image.FilterType = FilterType.Lanczos;
                image.Resize(new MagickGeometry((uint)nw, (uint)nh) { IgnoreAspectRatio = true });
            }
            image.Orientation = ImageMagick.Orientation.TopLeft;
            var sidecar = Information(image, source, how, type);
            var (quality, own) = QualityFor(type, how, ownQuality);
            var data = Encode(image, type, how, quality);
            return (new Made(nw, nh, type, quality, own, false, data, sidecar), null);
        }
        catch (MagickException ex) { return (null, ex.Message.Split('\n')[0]); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or COMException) { return (null, ex.Message); }
    }

    /// <summary>The quality a lossy type is written at (3.3): checked, the value; unchecked, a JPEG its own (or the value
    /// when its own is not known), the others losslessly (null), a picture that is no JPEG written as JPEG at the
    /// value.</summary>
    public static (int? Quality, bool Own) QualityFor(string type, How how, int? ownJpegQuality)
    {
        if (!Lossy.Contains(type)) return (null, false);
        if (how.QualityOn) return (how.QualityValue, false);
        if (type == "JPEG") return ownJpegQuality is { } q ? (q, true) : (how.QualityValue, false);
        return (null, false);
    }

    // The whole picture upright: by its sidecar's orientation when it has one, else its own (3.5).
    static MagickImage ReadUpright(string source, bool preview)
    {
        MagickImage image;
        int own;
        if (preview && RawOrientation.IsRaw(source))
        {
            image = new MagickImage(Codecs.RawPreview(source) ?? throw new IOException("this RAW has no embedded preview"));
            own = Codecs.RawOwnOrientation(source);
            image.Orientation = (ImageMagick.Orientation)own;
            image.AutoOrient();
        }
        else
        {
            image = new MagickImage(source);
            own = RawOrientation.IsRaw(source) ? Codecs.RawOwnOrientation(source) : (int)image.Orientation is >= 1 and <= 8 and var o ? o : 1;
            image.AutoOrient();
        }
        if (RawOrientation.FromSidecar(source) is { } side && side != own)
        {
            var m = Turn.Upright(side) * Turn.Inverse(Turn.Upright(own));
            var tag = Enumerable.Range(1, 8).First(t => Turn.Upright(t) == m);
            image.Orientation = (ImageMagick.Orientation)tag;
            image.AutoOrient();
        }
        return image;
    }

    // A JPEG kept a JPEG without any loss (3.3, quality unchecked): nothing sized, no turn needed, its information all
    // in the file, and a cut whose top and left edges lie on whole blocks (libjpeg-turbo, perfect or nothing).
    static Made? Lossless(string source, How how, string type)
    {
        if (type != "JPEG" || !IsJpeg(source) || how.QualityOn || how.Information != "all" || how.Where != "file") return null;
        if (RawOrientation.FromSidecar(source) is { } side && side != 1) return null;
        var data = File.ReadAllBytes(source);
        using var ms = new MemoryStream(data, false);
        if (Turn.Frame(ms) is not { } f) return null;
        using (var info = new MagickImage())
        {
            info.Ping(data);
            if ((int)info.Orientation is > 1 and <= 8) return null;
        }
        if (CutRect(f.W, f.H, how.Cut) is not { } r) return null;
        if (SizeOf(r.W, r.H, how.Size) != (r.W, r.H)) return null;
        if (r == (0, 0, f.W, f.H)) return new Made(f.W, f.H, type, null, true, true, data, null);
        if (r.X % f.BlockW != 0 || r.Y % f.BlockH != 0) return null;
        var (cut, _) = LosslessJpeg.Region(data, r.X, r.Y, r.W, r.H);
        return cut is null ? null : new Made(r.W, r.H, type, null, true, true, cut, null);
    }

    // The information as chosen (3.6): all, all but GPS, or none; the colour profile always kept; to a sidecar
    // instead of (or as well as) the file. A RAW's sidecar values go into the new file's XMP. Returns the sidecar's
    // content when one is asked for.
    static byte[]? Information(MagickImage image, string source, How how, string type)
    {
        if (RawOrientation.IsRaw(source) && File.Exists(RawOrientation.SidecarOf(source)))
            image.SetProfile(new XmpProfile(WithoutOrientation(File.ReadAllBytes(RawOrientation.SidecarOf(source)))));
        if (how.Information == "noGps")
        {
            if (image.GetExifProfile() is { } exif)
            {
                foreach (var v in exif.Values.Where(v => v.Tag.ToString().StartsWith("GPS", StringComparison.Ordinal)).ToList()) exif.RemoveValue(v.Tag);
                image.SetProfile(exif);
            }
            if (image.GetXmpProfile() is { } xmp) image.SetProfile(new XmpProfile(WithoutGps(xmp.ToByteArray())));
        }
        if (image.GetExifProfile() is { } e && (e.GetValue(ExifTag.PixelXDimension) is not null || e.GetValue(ExifTag.PixelYDimension) is not null))
        {
            e.SetValue(ExifTag.PixelXDimension, new Number(image.Width));
            e.SetValue(ExifTag.PixelYDimension, new Number(image.Height));
            image.SetProfile(e);
        }
        // A sidecar holds the XMP with the EXIF's main values put in (the file may keep nothing). HEIC always gets one:
        // Windows' encoder writes the pixels only.
        byte[]? sidecar = null;
        if (how.Information != "none" && (how.Where is "sidecar" or "both" || type == "HEIC"))
            sidecar = WithExif(image.GetXmpProfile()?.ToByteArray() ?? EmptyXmp(), image.GetExifProfile());
        if (how.Information == "none" || how.Where == "sidecar")
            foreach (var name in image.ProfileNames.Where(n => n is not "icc" and not "icm").ToList()) image.RemoveProfile(name);
        return sidecar;
    }

    static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#", Tiff = "http://ns.adobe.com/tiff/1.0/",
        ExifNs = "http://ns.adobe.com/exif/1.0/";

    static byte[] EmptyXmp() => System.Text.Encoding.UTF8.GetBytes(
        "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\">"
        + "<rdf:Description rdf:about=\"\"/></rdf:RDF></x:xmpmeta>");

    // An XMP packet with some of its values taken out (attributes and elements).
    static byte[] Without(byte[] xmp, Func<XName, bool> drop)
    {
        try
        {
            var doc = XDocument.Parse(System.Text.Encoding.UTF8.GetString(xmp).TrimEnd('\0'));
            foreach (var d in doc.Descendants(Rdf + "Description"))
            {
                d.Attributes().Where(a => drop(a.Name)).Remove();
                d.Elements().Where(x => drop(x.Name)).Remove();
            }
            return System.Text.Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
        }
        catch (System.Xml.XmlException) { return xmp; }
    }

    static readonly XNamespace TiffNs = Tiff, XmpNs = "http://ns.adobe.com/xap/1.0/", Dc = "http://purl.org/dc/elements/1.1/";

    /// <summary>An XMP packet with the EXIF's main values added where it has none of its own (the standard exif: and tiff:
    /// names): date taken, camera, exposure, GPS position, author and copyright. For a sidecar, so a file whose own
    /// information cannot be kept (HEIC, or Where: sidecar) loses none of it.</summary>
    internal static byte[] WithExif(byte[] xmp, IExifProfile? exif)
    {
        if (exif is null) return xmp;
        XDocument doc;
        try { doc = XDocument.Parse(System.Text.Encoding.UTF8.GetString(xmp).TrimEnd('\0')); }
        catch (System.Xml.XmlException) { return xmp; }
        var rdf = doc.Descendants(Rdf + "RDF").FirstOrDefault();
        if (rdf is null) return xmp;
        var d = rdf.Elements(Rdf + "Description").FirstOrDefault();
        if (d is null) rdf.Add(d = new XElement(Rdf + "Description", new XAttribute(Rdf + "about", "")));
        bool Has(XName n) => rdf.Elements(Rdf + "Description").Any(e => e.Attribute(n) is not null || e.Element(n) is not null);
        void Declare(XNamespace ns, string prefix)
        {
            if (d.GetPrefixOfNamespace(ns) is null && d.Attribute(XNamespace.Xmlns + prefix) is null) d.Add(new XAttribute(XNamespace.Xmlns + prefix, ns));
        }
        void Put(XName n, string? value, string prefix)
        {
            if (string.IsNullOrWhiteSpace(value) || Has(n)) return;
            Declare(n.Namespace, prefix);
            d.SetAttributeValue(n, value.Trim());
        }
        void PutAlt(XName n, string? value, string prefix)
        {
            if (string.IsNullOrWhiteSpace(value) || Has(n)) return;
            Declare(n.Namespace, prefix);
            d.Add(new XElement(n, new XElement(Rdf + "Alt", new XElement(Rdf + "li", new XAttribute(XNamespace.Xml + "lang", "x-default"), value.Trim()))));
        }
        void PutSeq(XName n, string? value, string prefix)
        {
            if (string.IsNullOrWhiteSpace(value) || Has(n)) return;
            Declare(n.Namespace, prefix);
            d.Add(new XElement(n, new XElement(Rdf + "Seq", new XElement(Rdf + "li", value.Trim()))));
        }
        // EXIF's "2024:05:01 10:00:00" as XMP's "2024-05-01T10:00:00".
        static string? Date(string? t) => t is { Length: >= 19 } && DateTime.TryParseExact(t[..19], "yyyy:MM:dd HH:mm:ss",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var when) ? when.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture) : null;
        static string? R(Rational? r) => r is { } x && x.Denominator != 0 ? $"{x.Numerator}/{x.Denominator}" : null;
        static double? Deg(Rational[]? r) => r is { Length: 3 } ? r[0].ToDouble() + r[1].ToDouble() / 60 + r[2].ToDouble() / 3600 : null;

        Put(ExifNs + "DateTimeOriginal", Date(exif.GetValue(ExifTag.DateTimeOriginal)?.Value), "exif");
        Put(XmpNs + "CreateDate", Date(exif.GetValue(ExifTag.DateTimeDigitized)?.Value), "xmp");
        Put(TiffNs + "Make", exif.GetValue(ExifTag.Make)?.Value, "tiff");
        Put(TiffNs + "Model", exif.GetValue(ExifTag.Model)?.Value, "tiff");
        Put(ExifNs + "ExposureTime", R(exif.GetValue(ExifTag.ExposureTime)?.Value), "exif");
        Put(ExifNs + "FNumber", R(exif.GetValue(ExifTag.FNumber)?.Value), "exif");
        Put(ExifNs + "FocalLength", R(exif.GetValue(ExifTag.FocalLength)?.Value), "exif");
        if (exif.GetValue(ExifTag.ISOSpeedRatings)?.Value is { Length: > 0 } iso)
            PutSeq(ExifNs + "ISOSpeedRatings", iso[0].ToString(CultureInfo.InvariantCulture), "exif");
        if (Deg(exif.GetValue(ExifTag.GPSLatitude)?.Value) is { } lat && Deg(exif.GetValue(ExifTag.GPSLongitude)?.Value) is { } lon)
        {
            if (exif.GetValue(ExifTag.GPSLatitudeRef)?.Value is "S") lat = -lat;
            if (exif.GetValue(ExifTag.GPSLongitudeRef)?.Value is "W") lon = -lon;
            Put(ExifNs + "GPSLatitude", Sidecar.GpsText(lat, "N", "S"), "exif");
            Put(ExifNs + "GPSLongitude", Sidecar.GpsText(lon, "E", "W"), "exif");
        }
        PutSeq(Dc + "creator", exif.GetValue(ExifTag.Artist)?.Value, "dc");
        PutAlt(Dc + "rights", exif.GetValue(ExifTag.Copyright)?.Value, "dc");
        // Windows writes Title, Comments and Tags into EXIF's XP fields (UCS-2, ending in a zero).
        static string? Xp(byte[]? b) => b is { Length: > 1 } ? System.Text.Encoding.Unicode.GetString(b).TrimEnd('\0') : null;
        PutAlt(Dc + "title", Xp(exif.GetValue(ExifTag.XPTitle)?.Value) ?? exif.GetValue(ExifTag.ImageDescription)?.Value, "dc");
        PutAlt(Dc + "description", Xp(exif.GetValue(ExifTag.XPComment)?.Value), "dc");
        Put(Sidecar.Own + "Subject", Xp(exif.GetValue(ExifTag.XPSubject)?.Value), "imostra");
        if (Xp(exif.GetValue(ExifTag.XPKeywords)?.Value) is { } tags && !Has(Dc + "subject"))
        {
            var items = tags.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (items.Length > 0)
            {
                Declare(Dc, "dc");
                d.Add(new XElement(Dc + "subject", new XElement(Rdf + "Bag", items.Select(i => new XElement(Rdf + "li", i)))));
            }
        }
        return System.Text.Encoding.UTF8.GetBytes(doc.ToString(SaveOptions.DisableFormatting));
    }

    static byte[] WithoutOrientation(byte[] xmp) => Without(xmp, n => n == Tiff + "Orientation");
    static byte[] WithoutGps(byte[] xmp) => Without(xmp, n => n.Namespace == ExifNs && n.LocalName.StartsWith("GPS", StringComparison.Ordinal));

    // The picture written as the type, at the quality, with the type's own settings (3.3).
    static byte[] Encode(MagickImage image, string type, How how, int? quality)
    {
        if (type == "HEIC") return Heic.Encode(image, quality);
        var format = MagickFormats[type];
        switch (type)
        {
            case "JPEG":
                image.Quality = (uint)(quality ?? how.QualityValue);
                if (how.Subsampling is { } s) image.Settings.SetDefine(MagickFormat.Jpeg, "sampling-factor", s);
                if (how.Progressive is { } p) image.Settings.Interlace = p ? Interlace.Jpeg : Interlace.NoInterlace;
                if (image.Depth > 8) image.Depth = 8;
                break;
            case "PNG":
                if (how.PngCompression is { } c) image.Settings.SetDefine(MagickFormat.Png, "compression-level", c.ToString(CultureInfo.InvariantCulture));
                if (how.PngInterlaced is { } i) image.Settings.Interlace = i ? Interlace.Png : Interlace.NoInterlace;
                break;
            case "TIFF":
                image.Settings.Compression = how.TiffCompression switch { "lzw" => CompressionMethod.LZW, "zip" => CompressionMethod.Zip, "none" => CompressionMethod.NoCompression, _ => image.Settings.Compression };
                break;
            case "WebP":
                if (quality is { } wq) image.Quality = (uint)wq;
                else image.Settings.SetDefine(MagickFormat.WebP, "lossless", "true");
                break;
            case "AVIF":
                if (quality is { } aq) image.Quality = (uint)aq;
                else
                {
                    // As near lossless as AVIF gets here: quality 100, full colour detail; its YCbCr leaves a channel at
                    // most one level in 255 off (measured on 2026-12-04, Magick.NET 15.1.1).
                    image.Quality = 100;
                    image.Settings.SetDefine(MagickFormat.Heic, "chroma", "444");
                }
                break;
            case "JPEG XL":
                image.Quality = (uint)(quality ?? 100);   // 100: lossless
                break;
            case "GIF":
                image.Depth = 8;
                break;
        }
        return image.ToByteArray(format);
    }

    // ---------- Writing ----------

    /// <summary>One picture to write: its file, where it goes, and whether that replaces a file there (an original or
    /// another: the dialog asked).</summary>
    public sealed record Job(string Source, string Dest, bool Replace);

    /// <summary>What writing one picture did: the files written, and a note (the place name not found, ...) or the
    /// error.</summary>
    public sealed record Done(IReadOnlyList<string> Written, string? Note, string? Error);

    /// <summary>The picture written to its destination as `how` says: through a temporary name, an original it replaces
    /// sent to the Recycle Bin first; the sidecar, the place name and the dates after. A RAW with Both: its developed
    /// picture and its embedded preview (the name with the postfix). On an STA thread.</summary>
    public static Done Write(Job job, How how, Func<string, string?>? placeName = null)
    {
        var written = new List<string>();
        var notes = new List<string>();
        var parts = RawOrientation.IsRaw(job.Source) && how.Raw == "both"
            ? new[] { (Preview: false, Dest: job.Dest), (Preview: true, Dest: Postfixed(job.Dest, how.RawPostfix)) }
            : new[] { (Preview: RawOrientation.IsRaw(job.Source) && how.Raw == "preview", Dest: job.Dest) };
        foreach (var (preview, dest) in parts)
        {
            var (made, why) = Make(job.Source, how, preview);
            if (made is null) return new Done(written, null, why);
            if (WriteOne(job, dest, made, how, placeName, notes) is { } error) return new Done(written, null, error);
            written.Add(dest);
        }
        return new Done(written, notes.Count > 0 ? string.Join("; ", notes.Distinct()) : null, null);
    }

    /// <summary>`name.jpg` with a postfix before its extension: `name_preview.jpg`.</summary>
    public static string Postfixed(string path, string postfix) =>
        Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path) + postfix + Path.GetExtension(path));

    static string? WriteOne(Job job, string dest, Made made, How how, Func<string, string?>? placeName, List<string> notes)
    {
        var folder = Path.GetDirectoryName(dest) ?? throw new ArgumentException("no folder", nameof(job));
        DateTime created, modified;
        try
        {
            Directory.CreateDirectory(folder);
            (created, modified) = (File.GetCreationTimeUtc(job.Source), File.GetLastWriteTimeUtc(job.Source));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
        if (!job.Replace && File.Exists(dest)) return $"{Path.GetFileName(dest)} is there already";
        var temp = Path.Combine(folder, $"~imostra-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, made.Data);
            if (File.Exists(dest))
            {
                Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(dest, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                    Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
            }
            File.Move(temp, dest);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return ex.Message;
        }
        if (made.Sidecar is { } xmp)
            try { File.WriteAllBytes(RawOrientation.SidecarOf(dest), xmp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { notes.Add($"its sidecar: {ex.Message}"); }
        // A sidecar there already (the replaced original's): its orientation taken out, the new picture being upright.
        else if (File.Exists(RawOrientation.SidecarOf(dest)))
            try
            {
                var side = RawOrientation.SidecarOf(dest);
                File.WriteAllBytes(side, WithoutOrientation(File.ReadAllBytes(side)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { notes.Add($"its sidecar: {ex.Message}"); }
        if (how.Place is { } place && how.Information != "none")
            if (PlaceInto(job.Source, dest, how, place, placeName) is { } note) notes.Add(note);
        if (!how.DatesNow)
            try
            {
                File.SetCreationTimeUtc(dest, created);
                File.SetLastWriteTimeUtc(dest, modified);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { notes.Add($"its dates: {ex.Message}"); }
        return null;
    }

    // ---------- The place name (3.6) ----------

    static readonly Dictionary<string, string> Fields = new() { ["title"] = "System.Title", ["subject"] = "System.Subject", ["comment"] = "System.Comment" };

    /// <summary>A field's text with the place name put in as the mode says: replace, on a line before (start), or on a
    /// new line after (append); left as it is when it already starts or ends with the name.</summary>
    public static string WithPlace(string? text, string place, string mode)
    {
        text = text?.TrimEnd() ?? "";
        if (mode == "replace" || text.Length == 0) return place;
        if (mode == "start") return text.StartsWith(place, StringComparison.Ordinal) ? text : place + "\r\n" + text;
        return text.EndsWith(place, StringComparison.Ordinal) ? text : text + "\r\n" + place;
    }

    // The source's place name written into the field, in the file and/or its sidecar. A note when it could not be.
    static string? PlaceInto(string source, string dest, How how, Place place, Func<string, string?>? placeName)
    {
        if (placeName?.Invoke(source) is not { } name) return "no place name (no GPS position, or none found)";
        var field = Fields.GetValueOrDefault(place.Field, "System.Comment");
        string? error = null;
        if (how.Where is "file" or "both")
        {
            var now = FieldText(dest, field);
            error = InfoEdit.Write(dest, new JsonObject { [field] = WithPlace(now, name, place.Mode) }, keepDates: true);
        }
        if (error is null && how.Where is "sidecar" or "both")
        {
            if (!Sidecar.Names.Contains(field)) return $"a sidecar has no {place.Field} field";
            var now = Sidecar.Read(dest, anyFile: true).GetValueOrDefault(field)?.ToString();
            // In a sidecar the place also in fields of its own (town and country); the file gets the description only.
            var (city, country) = PlaceParts(name);
            error = Sidecar.Write(dest, [new(field, WithPlace(now, name, place.Mode)), new(Sidecar.City, city), new(Sidecar.Country, country)]);
        }
        return error is null ? null : $"the place name: {error}";
    }

    /// <summary>A place name's town and country: "Leiden, Netherlands" -> ("Leiden", "Netherlands"); the country after the
    /// last comma (Places.Name ends with it), a name without one a town only.</summary>
    public static (string City, string? Country) PlaceParts(string name)
    {
        var at = name.LastIndexOf(',');
        return at < 0 ? (name.Trim(), null) : (name[..at].Trim(), name[(at + 1)..].Trim());
    }

    /// <summary>A field's text as stored (InfoEdit.Read's value, its line breaks kept; Windows' shown text has them as
    /// spaces); null when it has none.</summary>
    public static string? FieldText(string path, string name) =>
        InfoEdit.Read(path)["groups"]?.AsArray().SelectMany(g => g?["fields"]?.AsArray() ?? [])
            .FirstOrDefault(f => f?["name"]?.GetValue<string>() == name)?["value"] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    /// <summary>A picture's GPS position: its sidecar's when it has one, else its own EXIF's; null when it has none.</summary>
    public static (double Lat, double Lon)? Position(string source)
    {
        if (File.Exists(RawOrientation.SidecarOf(source)))
        {
            var side = Sidecar.Read(source);
            if (side.GetValueOrDefault(InfoEdit.GpsLat) is JsonValue la && side.GetValueOrDefault(InfoEdit.GpsLon) is JsonValue lo
                && la.TryGetValue<double>(out var lat) && lo.TryGetValue<double>(out var lon)) return (lat, lon);
        }
        try
        {
            using var image = new MagickImage();
            image.Ping(source);
            if (image.GetExifProfile() is not { } exif) return null;
            static double? Deg(Rational[]? r) => r is { Length: 3 } ? r[0].ToDouble() + r[1].ToDouble() / 60 + r[2].ToDouble() / 3600 : null;
            if (Deg(exif.GetValue(ExifTag.GPSLatitude)?.Value) is not { } lat || Deg(exif.GetValue(ExifTag.GPSLongitude)?.Value) is not { } lon) return null;
            if (exif.GetValue(ExifTag.GPSLatitudeRef)?.Value is "S") lat = -lat;
            if (exif.GetValue(ExifTag.GPSLongitudeRef)?.Value is "W") lon = -lon;
            return (lat, lon);
        }
        catch (MagickException) { return null; }
    }
}
