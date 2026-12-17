using System.Drawing;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace Imostra.Media;

/// <summary>
/// A RAW's orientation (docs/plans/executed/13-PLAN-rotate.md 3.6): Windows' RAW handler only reads RAW files, so a turn goes to
/// a .xmp sidecar beside it (tiff:Orientation, the default) or, as the setting rawOrientation says, into the RAW's own
/// orientation value (EXIF tag 274 in its TIFF header: two bytes, in place, checked by Windows reading it back). A
/// sidecar's orientation counts before the RAW's own: Imostra's pictures of a RAW are turned by it (<see cref="Make"/>).
/// </summary>
static class RawOrientation
{
    static readonly XNamespace X = "adobe:ns:meta/", Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#", Tiff = "http://ns.adobe.com/tiff/1.0/";

    public static bool IsRaw(string path) => MediaTypes.RawTypes.Contains(Path.GetExtension(path));

    /// <summary>The sidecar of a RAW: the same name with .xmp, beside it.</summary>
    public static string SidecarOf(string path) => Path.ChangeExtension(path, ".xmp");

    /// <summary>The orientation the sidecar gives (1 to 8), or null (no sidecar, none in it).</summary>
    public static int? FromSidecar(string path)
    {
        var xmp = SidecarOf(path);
        if (!File.Exists(xmp)) return null;
        try
        {
            var doc = XDocument.Load(xmp);
            var value = doc.Descendants(Rdf + "Description").Select(d => (string?)d.Attribute(Tiff + "Orientation") ?? (string?)d.Element(Tiff + "Orientation")).FirstOrDefault(v => v is not null);
            return int.TryParse(value, out var o) && o is >= 1 and <= 8 ? o : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException) { return null; }
    }

    /// <summary>The orientation written to the sidecar: made when there is none, the rest of one kept. Null or why not.</summary>
    public static string? ToSidecar(string path, int orientation)
    {
        var xmp = SidecarOf(path);
        try
        {
            XDocument doc;
            if (File.Exists(xmp)) doc = XDocument.Load(xmp, LoadOptions.PreserveWhitespace);
            else doc = new XDocument(new XElement(X + "xmpmeta", new XAttribute(XNamespace.Xmlns + "x", X),
                new XElement(Rdf + "RDF", new XAttribute(XNamespace.Xmlns + "rdf", Rdf))));
            var rdf = doc.Descendants(Rdf + "RDF").FirstOrDefault();
            if (rdf is null)
            {
                rdf = new XElement(Rdf + "RDF", new XAttribute(XNamespace.Xmlns + "rdf", Rdf));
                (doc.Root ?? throw new System.Xml.XmlException("no root")).Add(rdf);
            }
            var d = rdf.Elements(Rdf + "Description").FirstOrDefault(e => e.Attribute(Tiff + "Orientation") is not null || e.Element(Tiff + "Orientation") is not null)
                ?? rdf.Elements(Rdf + "Description").FirstOrDefault();
            if (d is null)
            {
                d = new XElement(Rdf + "Description", new XAttribute(Rdf + "about", ""));
                rdf.Add(d);
            }
            if (d.GetNamespaceOfPrefix("tiff") is null && rdf.GetNamespaceOfPrefix("tiff") is null && doc.Root?.GetNamespaceOfPrefix("tiff") is null)
                d.Add(new XAttribute(XNamespace.Xmlns + "tiff", Tiff));
            d.Element(Tiff + "Orientation")?.Remove();
            d.SetAttributeValue(Tiff + "Orientation", orientation);
            doc.Save(xmp);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException) { return $"its sidecar {Path.GetFileName(xmp)}: {ex.Message}"; }
    }

    /// <summary>The orientation written into the RAW's own TIFF header (tag 274, in place), checked by Windows reading it
    /// back and put back when it does not read so. Null or why not.</summary>
    public static string? ToRaw(string path, int orientation, Func<int> readBack)
    {
        long at;
        bool little;
        try { (at, little) = OrientationOffset(path) ?? (-1, false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException) { return ex.Message; }
        if (at < 0) return "its orientation has no place in the file Imostra can find";
        byte[] old = new byte[2];
        try
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
            {
                f.Position = at;
                f.ReadExactly(old);
                f.Position = at;
                f.Write(little ? [(byte)orientation, 0] : [0, (byte)orientation]);
            }
            if (readBack() == orientation) return null;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read))
            {
                f.Position = at;
                f.Write(old);
            }
            return "Windows did not read the new orientation back; the file is put back as it was";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return ex.Message; }
    }

    // Where the value of IFD0's Orientation (274, SHORT, count 1) is: a TIFF-based RAW from its start, an MRW in its TTW
    // block; null when there is none.
    internal static (long At, bool Little)? OrientationOffset(string path)
    {
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var r = new BinaryReader(f);
        long tiff = 0;
        var head = r.ReadBytes(4);
        if (head is [0, (byte)'M', (byte)'R', (byte)'M'])
        {
            // Minolta MRW: "\0MRM" + its header's length (big-endian), then blocks of a name and a length; TTW holds a TIFF.
            var end = 8 + BigEndian(r.ReadBytes(4));
            tiff = -1;
            while (f.Position + 8 <= end)
            {
                var name = r.ReadBytes(4);
                var length = BigEndian(r.ReadBytes(4));
                if (name is [0, (byte)'T', (byte)'T', (byte)'W']) { tiff = f.Position; break; }
                f.Seek(length, SeekOrigin.Current);
            }
            if (tiff < 0) return null;
        }
        f.Position = tiff;
        var order = r.ReadBytes(2);
        var little = order is [(byte)'I', (byte)'I'];
        if (!little && order is not [(byte)'M', (byte)'M']) return null;
        int U16() { var b = r.ReadBytes(2); return little ? b[0] | b[1] << 8 : b[0] << 8 | b[1]; }
        long U32() { var b = r.ReadBytes(4); return little ? (uint)(b[0] | b[1] << 8 | b[2] << 16 | b[3] << 24) : (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]); }
        if (U16() != 42) return null;
        f.Position = tiff + U32();
        var count = U16();
        for (var i = 0; i < count; i++)
        {
            var entry = f.Position;
            int tag = U16(), type = U16();
            var n = U32();
            if (tag == 274 && type == 3 && n == 1) return (entry + 8, little);
            f.Position = entry + 12;
        }
        return null;
    }

    static long BigEndian(byte[] b) => (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);

    /// <summary>Windows' picture of a file at `size`, turned by its sidecar's orientation (Windows turns it by the file's
    /// own only): a RAW's, and any picture's whose orientation was put in a sidecar (docs/plans/executed/13-PLAN-rotate.md 3.11).
    /// Where Windows has no codec for it, Magick.NET's picture (docs/plans/19-PLAN-convert.md 3.11).</summary>
    public static Bitmap? Make(string path, int size)
    {
        var bitmap = Frame.Shell.Thumbnails.Make(path, size);
        int? turned = null;   // the own orientation Magick.NET turned it by; Windows' is read below
        if (bitmap is null && Codecs.Picture(path, size) is { } made) (bitmap, turned) = made;
        // A video Windows has no thumbnail for (an own extension's): a frame of it (docs/plans/executed/23-PLAN-open-from-explorer.md 3.3).
        if (bitmap is null && MediaTypes.Of(path) == MediaTypes.Kind.Video) return VideoFrame.Make(path, size);
        if (bitmap is null || FromSidecar(path) is not { } side) return bitmap;
        var own = turned ?? OwnOrientation(path);
        var m = Turn.Upright(side) * Turn.Inverse(Turn.Upright(own));
        if (m == Turn.M.I) return bitmap;
        var o = Turn.WicOptions(m);
        bitmap.RotateFlip(o == 16 ? RotateFlipType.Rotate180FlipX : (RotateFlipType)((o & 3) + ((o & 8) != 0 ? 4 : 0)));
        return bitmap;
    }

    /// <summary>The preview's picture of a file Windows has no preview for (a RAW): <see cref="Make"/> as a data URL, with
    /// its size, so the preview turns with the sidecar as the thumbnails do. Null: Windows has no picture of it.</summary>
    public static (string Url, int Width, int Height)? Picture(string path, int size)
    {
        using var bitmap = Make(path, size);
        if (bitmap is null) return null;
        var (data, ext) = Frame.Shell.Thumbnails.Encode(bitmap);
        return ($"data:image/{(ext == ".png" ? "png" : "jpeg")};base64,{Convert.ToBase64String(data)}", bitmap.Width, bitmap.Height);
    }

    /// <summary>A picture the browser would show from its file, but which its sidecar turns: shown as Windows' picture of
    /// it, turned (<see cref="Make"/>), instead.</summary>
    public static bool TurnedBySidecar(string path) => !IsRaw(path) && FromSidecar(path) is { } o && o != OwnOrientation(path);

    /// <summary>The file's own orientation as Windows reads it (1 when none).</summary>
    public static int OwnOrientation(string path)
    {
        var values = Frame.Shell.ShellProps.Values([path], ["System.Photo.Orientation"])[path] as JsonObject;
        return values?["System.Photo.Orientation"] is JsonArray a && a.Count > 1 && a[1] is JsonValue v && v.TryGetValue<double>(out var o) && o is >= 1 and <= 8 ? (int)o : 1;
    }
}
