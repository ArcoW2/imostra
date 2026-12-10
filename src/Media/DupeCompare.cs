using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>A file's information as the engine uses it (docs/plans/20-PLAN-duplicate-engine.md 3.9, 3.14): the values
/// of <see cref="Names"/> as the media store keeps them (a RAW's sidecar over its own), name -> (shown, raw).</summary>
sealed class DupeInfo(IReadOnlyDictionary<string, (string? Shown, double? Raw)> values)
{
    public const string Taken = "System.Photo.DateTaken", Make = "System.Photo.CameraManufacturer", Model = "System.Photo.CameraModel",
        Lens = "System.Photo.LensModel", Lat = "System.GPS.LatitudeDecimal", Lon = "System.GPS.LongitudeDecimal",
        LatRef = "System.GPS.LatitudeRef", LonRef = "System.GPS.LongitudeRef", Keywords = "System.Keywords", Rating = "System.Rating",
        Title = "System.Title", Subject = "System.Subject", Comment = "System.Comment";

    /// <summary>Exposure: with the camera and the lens, from one copy (3.9).</summary>
    public static readonly string[] Exposure = ["System.Photo.ExposureTime", "System.Photo.FNumber", "System.Photo.ISOSpeed", "System.Photo.FocalLength"];

    public static readonly string[] Gps = [Lat, Lon, LatRef, LonRef];

    public static readonly string[] Names = [Taken, SubSec.Name, Make, Model, Lens, .. Exposure, .. Gps, Keywords, Rating, Title, Subject, Comment];

    public static readonly DupeInfo Empty = new(new Dictionary<string, (string?, double?)>());

    public IReadOnlyDictionary<string, (string? Shown, double? Raw)> Values => values;

    public (string? Shown, double? Raw) this[string name] => values.TryGetValue(name, out var v) ? v : (null, null);

    public bool Has(string name) => this[name] is var (s, r) && (r is not null || !string.IsNullOrEmpty(s));

    /// <summary>The date taken as the camera's clock showed it (local time), with its fraction of a second; null when none.</summary>
    public DateTime? TakenAt =>
        this[Taken].Raw is { } ms
            ? DateTimeOffset.FromUnixTimeMilliseconds((long)Math.Floor(ms / 1000) * 1000).ToLocalTime().DateTime.AddSeconds(this[SubSec.Name].Raw ?? 0)
            : null;

    /// <summary>Make and model, or null when it has neither.</summary>
    public string? Camera => Has(Make) || Has(Model) ? $"{this[Make].Shown}|{this[Model].Shown}" : null;

    /// <summary>From the media store's values of one file ({ name: [shown, raw, date?] }).</summary>
    public static DupeInfo From(JsonObject? props)
    {
        var map = new Dictionary<string, (string?, double?)>(StringComparer.Ordinal);
        if (props is not null)
            foreach (var (name, node) in props)
                if (node is JsonArray { Count: > 0 } a)
                    map[name] = (a[0]?.ToString(), a.Count > 1 && a[1] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null);
        return new DupeInfo(map);
    }
}

/// <summary>A file as the engine receives it: its path, size, fingerprint and information.</summary>
sealed record DupeFile(string Path, long Size, DupePrint Print, DupeInfo Info)
{
    // Equal only to itself: the engine keys its units and pairs by the file.
    public bool Equals(DupeFile? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public bool IsRaw => RawOrientation.IsRaw(Path);

    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";

    public string Stem => System.IO.Path.GetFileNameWithoutExtension(Path);

    /// <summary>The files of `paths`, their fingerprints and information read (through the media store, off the window's
    /// thread); a file not there is left out.</summary>
    public static async Task<List<DupeFile>> Load(IReadOnlyList<string> paths, string owner, CancellationToken cancel)
    {
        var prints = await DupePrints.Many(paths, owner, cancel).ConfigureAwait(false);
        var have = prints.Where(p => p.Value is not null).Select(p => p.Key).ToList();
        var props = await Frame.Shell.StaWorker.Once("dupes", () => Library.Props(have, DupeInfo.Names)).ConfigureAwait(false);
        cancel.ThrowIfCancellationRequested();
        var files = new List<DupeFile>();
        foreach (var path in have)
        {
            long size;
            try { size = new FileInfo(path).Length; }
            catch (IOException) { continue; }
            files.Add(new DupeFile(path, size, prints[path]!, DupeInfo.From(props[path] as JsonObject)));
        }
        return files;
    }
}

/// <summary>What `Compare` gives (3.4): the level, the pair's similarity in percent (3.14), and the measures behind it.</summary>
sealed record DupePair(DupeLevel Level, double Percent, bool BytesEqual, bool PixelsEqual, Lie Lie, int PDistance, int DDistance,
    double AspectDifference, double ColourDistance, string? ShotBy)
{
    /// <summary>The measures as a window shows them as the reason for a mark or a group.</summary>
    public string Reason => Level switch
    {
        DupeLevel.SameBytes => "identical files",
        DupeLevel.SameShot => $"one shot ({ShotBy})",
        _ when !float.IsFinite((float)AspectDifference) => Level.Title(),
        _ => string.Format(CultureInfo.InvariantCulture, "{0} {1:0}%: {2}, hashes {3} and {4} of 64, colour {5:0.0}, shape {6:0.000}",
            Level.Title(), Percent, Lie, PDistance, DDistance, ColourDistance, AspectDifference),
    };
}

/// <summary>
/// The similarity level (3.14): one scale for a pair, 100% completely equal down to 0% barely alike, and its conversion
/// into the range of each measure. Same bytes sits at 100, Same pixels at 99, Same picture from <see cref="PictureEdge"/>
/// up to 98, Similar below it. The distances are part of the engine's version, set from the test set's report (3.13).
/// </summary>
static class DupeScale
{
    public const double Bytes = 100, Pixels = 99, Top = 98;

    /// <summary>Where Same picture starts on the scale.</summary>
    public const double PictureEdge = 90;

    /// <summary>The largest DCT and gradient hash distances (of 64 bits) for Same picture, and where pictures are barely
    /// alike (half the bits: two pictures not related).</summary>
    public const int PictureP = 8, PictureD = 10, Unrelated = 32;

    /// <summary>The largest colour distance (mean of the cells' distances in red, green and blue, 0 to 441) for Same picture.</summary>
    public const double PictureColour = 3;

    /// <summary>The aspect margin for Same picture: the largest difference of the logarithms of the two shapes.</summary>
    public const double PictureAspect = 0.02;

    /// <summary>A JPEG developed from a RAW later is Same shot when its hashes are within these of the RAW's (3.1).</summary>
    public const int ShotP = 16, ShotD = 18;

    /// <summary>The lowest level offered (3.14): below it the index would return too many candidates.</summary>
    public const double Lowest = 35;

    /// <summary>The level used when the settings give none.</summary>
    public const double Default = 85;

    /// <summary>A pair's percentage from its measures (not Same bytes or pixels): each hash distance scaled so its Same
    /// picture limit lands on the edge, the lower of the two; a colour or shape beyond its limit keeps it just under
    /// the edge (an edit, a crop: Similar at most).</summary>
    public static double Percent(int p, int d, double aspect, double colour)
    {
        var percent = Math.Min(Of(p, PictureP), Of(d, PictureD));
        if (colour > PictureColour || aspect > PictureAspect) percent = Math.Min(percent, PictureEdge - 1);
        return Math.Round(percent, 1);
    }

    static double Of(int distance, int limit) => distance <= limit
        ? Top - (Top - PictureEdge) * distance / limit
        : Math.Max(0, PictureEdge * (1 - (double)(distance - limit) / (Unrelated - limit)));

    /// <summary>The range a level converts into: the largest hash distances, colour distance and aspect difference a
    /// pair may have to be at least that level (infinite: no limit). Above 98 no measured pair reaches it.</summary>
    public static (int P, int D, double Colour, double Aspect) Range(double level)
    {
        if (level > Top) return (-1, -1, -1, -1);
        int Max(int limit) => level >= PictureEdge
            ? (int)Math.Floor((Top - level) / (Top - PictureEdge) * limit + 1e-9)
            : (int)Math.Floor(limit + (Unrelated - limit) * (1 - level / PictureEdge) + 1e-9);
        var loose = level <= PictureEdge - 1;
        return (Max(PictureP), Max(PictureD), loose ? double.PositiveInfinity : PictureColour, loose ? double.PositiveInfinity : PictureAspect);
    }
}

/// <summary>The narrowing checks (3.14), each off unless set; each only ever takes pairs out.</summary>
sealed record DupeChecks(bool SimilarName = false, double? CloseSeconds = null, bool SameCamera = false)
{
    public static readonly DupeChecks None = new();

    public bool Pass(DupeFile a, DupeFile b)
    {
        if (SimilarName && !string.Equals(DupeNames.Stem(a.Stem), DupeNames.Stem(b.Stem), StringComparison.OrdinalIgnoreCase)) return false;
        if (CloseSeconds is { } s && (a.Info.TakenAt is not { } ta || b.Info.TakenAt is not { } tb || Math.Abs((ta - tb).TotalSeconds) > s + 1e-6)) return false;
        if (SameCamera && (a.Info.Camera is not { } ca || b.Info.Camera is not { } cb || !string.Equals(ca, cb, StringComparison.OrdinalIgnoreCase))) return false;
        return true;
    }
}

static class DupeCompare
{
    /// <summary>The level of two pictures and the measures behind it (3.4), in order, stopping at the first that holds:
    /// same size and byte hash; a shot (3.1); in the closest turn, matching size and pixel hash; Same picture or Similar
    /// by the pair's percentage. Both ways: the pair is put in one order before it is measured, so Compare(a, b) and
    /// Compare(b, a) give the same, the turn the other way round. `layout`: where the RAWs of the pictures' folders are
    /// (3.10); `pixels` the hash of a file's pixels in a turn (<see cref="DupePrints.Pixels"/> when null).</summary>
    public static DupePair Compare(DupeFile a, DupeFile b, DupeShots.Choice? layout = null, Func<DupeFile, Lie, UInt128?>? pixels = null)
    {
        var order = string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
        if (order > 0 || order == 0 && string.CompareOrdinal(a.Path, b.Path) > 0)
        {
            var r = Ordered(b, a, layout, pixels);
            return r with { Lie = r.Lie.Inverse };
        }
        return Ordered(a, b, layout, pixels);
    }

    // `b` turned by the result's Lie matches `a`.
    static DupePair Ordered(DupeFile a, DupeFile b, DupeShots.Choice? layout, Func<DupeFile, Lie, UInt128?>? pixels)
    {
        if (a.Size == b.Size && a.Print.Bytes == b.Print.Bytes)
            return new DupePair(DupeLevel.SameBytes, DupeScale.Bytes, true, true, Lie.None, 0, 0, 0, 0, null);
        if (!a.Print.Decoded || !b.Print.Decoded)
            return new DupePair(DupeLevel.None, 0, false, false, Lie.None, 64, 64, double.PositiveInfinity, double.PositiveInfinity, null);
        var (lie, p, d) = Closest(a.Print, b.Print);
        var aspect = AspectDifference(a.Print, b.Print, lie);
        var colour = ColourDistance(a.Print, b.Print, lie);
        var percent = DupeScale.Percent(p, d, aspect, colour);
        if (DupeShots.ShotBy(a, b, layout, p, d) is { } by)
            return new DupePair(DupeLevel.SameShot, percent, false, false, lie, p, d, aspect, colour, by);
        var (bw, bh) = lie.Swaps ? (b.Print.Height, b.Print.Width) : (b.Print.Width, b.Print.Height);
        if (a.Print.Width == bw && a.Print.Height == bh && a.Print.Depth == b.Print.Depth)
        {
            pixels ??= (f, l) => DupePrints.Pixels(f.Path, f.Print, l);
            if (pixels(a, Lie.None) is { } pa && pixels(b, lie) is { } pb && pa == pb)
                return new DupePair(DupeLevel.SamePixels, DupeScale.Pixels, false, true, lie, p, d, aspect, colour, null);
        }
        var level = percent >= DupeScale.PictureEdge ? DupeLevel.SamePicture : percent >= DupeScale.Lowest ? DupeLevel.Similar : DupeLevel.None;
        return new DupePair(level, percent, false, false, lie, p, d, aspect, colour, null);
    }

    /// <summary>The turn of `b` closest to `a` (the fewest bits apart over both hashes, the first of equals) and its distances.</summary>
    internal static (Lie Lie, int P, int D) Closest(DupePrint a, DupePrint b)
    {
        var best = (Lie: Lie.None, P: 64, D: 64);
        foreach (var lie in Lie.All)
        {
            var p = BitOperations.PopCount(a.PHash[0] ^ b.PHash[lie.Index]);
            var d = BitOperations.PopCount(a.DHash[0] ^ b.DHash[lie.Index]);
            if (p + d < best.P + best.D) best = (lie, p, d);
        }
        return best;
    }

    /// <summary>The difference of the two shapes, `b`'s taken after the turn: |ln(a's) - ln(b's)|.</summary>
    internal static double AspectDifference(DupePrint a, DupePrint b, Lie lie)
    {
        var bAspect = lie.Swaps ? 1 / b.Aspect : b.Aspect;
        return a.Aspect <= 0 || bAspect <= 0 ? double.PositiveInfinity : Math.Abs(Math.Log(a.Aspect / bAspect));
    }

    /// <summary>The mean over the colour grid's cells of their distance in red, green and blue, `b`'s grid turned.</summary>
    internal static double ColourDistance(DupePrint a, DupePrint b, Lie lie)
    {
        var bg = lie.Apply(b.Colour, DupePrints.Cells, 3);
        double sum = 0;
        for (var i = 0; i < a.Colour.Length; i += 3)
        {
            double dr = a.Colour[i] - bg[i], dg = a.Colour[i + 1] - bg[i + 1], db = a.Colour[i + 2] - bg[i + 2];
            sum += Math.Sqrt(dr * dr + dg * dg + db * db);
        }
        return sum / (a.Colour.Length / 3);
    }
}
