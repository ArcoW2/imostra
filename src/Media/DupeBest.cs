using ImageMagick;

namespace Imostra.Media;

/// <summary>
/// The best of a group (docs/plans/20-PLAN-duplicate-engine.md 3.6 to 3.9): the file or files that give its content (the
/// quality score), the file whose name it takes (the name score), and for duplicates the information merged from every
/// copy, each field with the copy it came from. A description only: nothing is written by asking for it.
/// </summary>
static class DupeBest
{
    /// <summary>A merged field: its value (shown, raw) and the file it came from.</summary>
    public sealed record Field(string? Shown, double? Raw, string From);

    /// <summary>The answer: the content's files, the file the name came from (null: typed), the name with the content's
    /// extension, the information per field, and the reasons per rule a window shows.</summary>
    public sealed record Answer(IReadOnlyList<string> Content, string? NameFrom, string Name, IReadOnlyDictionary<string, Field> Info,
        IReadOnlyList<string> Reasons);

    /// <summary>A caller's own choice (plan 03's drag and Main picture, plan 18's Use this content, Use this name): the
    /// file to give the content, the file to give the name, or a typed name. Null: the scores choose.</summary>
    public sealed record Override(string? Content = null, string? Name = null, string? Typed = null);

    // ---------- Content: the quality score (3.7) ----------

    /// <summary>The files best first by the quality score, within the group: resolution (an upscaled copy not winning on
    /// it), format and compression, bit depth and colour profile, information, file size; at equal scores the better
    /// name. `upscaled` tells whether the larger of two is the smaller made bigger (<see cref="Upscaled"/> when null).</summary>
    public static List<DupeFile> Ranked(IReadOnlyList<DupeFile> files, DupeNames names, Func<DupeFile, DupeFile, bool>? upscaled = null)
    {
        upscaled ??= (large, small) => Upscaled(large.Path, small.Path);
        // The resolution each competes with: an upscaled one counts as the one it was made from.
        var res = files.ToDictionary(f => f.Path, f => (long)f.Print.Width * f.Print.Height, StringComparer.OrdinalIgnoreCase);
        var checkedUp = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            var order = files.Order(Comparer(res, names)).ToList();
            var top = order[0];
            if (!checkedUp.Add(top.Path) || top.IsRaw) return order;
            var smaller = order.Where(f => res[f.Path] < res[top.Path] && f.Print.Decoded).OrderByDescending(f => res[f.Path]).FirstOrDefault();
            if (smaller is null || !upscaled(top, smaller)) return order;
            res[top.Path] = res[smaller.Path];
        }
    }

    static IComparer<DupeFile> Comparer(Dictionary<string, long> res, DupeNames names) => Comparer<DupeFile>.Create((a, b) =>
    {
        int c;
        if ((c = res[b.Path].CompareTo(res[a.Path])) != 0) return c;
        if ((c = b.Print.Lossless.CompareTo(a.Print.Lossless)) != 0) return c;
        if (!a.Print.Lossless && !b.Print.Lossless)
        {
            if (a.Print.Quality > 0 && b.Print.Quality > 0) { if ((c = b.Print.Quality.CompareTo(a.Print.Quality)) != 0) return c; }
            else if ((c = Bpp(b).CompareTo(Bpp(a))) != 0) return c;
        }
        if ((c = b.Print.Depth.CompareTo(a.Print.Depth)) != 0) return c;
        if ((c = b.Print.Profile.CompareTo(a.Print.Profile)) != 0) return c;
        if ((c = InfoCount(b).CompareTo(InfoCount(a))) != 0) return c;
        if ((c = b.Size.CompareTo(a.Size)) != 0) return c;
        if ((c = names.Compare(b.Path, a.Path)) != 0) return c;
        return string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
    });

    static double Bpp(DupeFile f) => f.Print.Width * (double)f.Print.Height is > 0 and var px ? f.Size * 8 / px : 0;

    /// <summary>How much of the camera's information a copy has: an original date taken, a camera, GPS.</summary>
    static int InfoCount(DupeFile f) =>
        (DateRule.IsReal(f.Info.TakenAt) ? 1 : 0) + (f.Info.Camera is not null ? 1 : 0) + (f.Info.Has(DupeInfo.Lat) ? 1 : 0);

    /// <summary>The reason a window shows for the content's choice, against the next best.</summary>
    static string Why(DupeFile best, DupeFile? next)
    {
        if (next is null) return "the only picture";
        if ((long)best.Print.Width * best.Print.Height != (long)next.Print.Width * next.Print.Height)
            return $"the most pixels ({best.Print.Width} x {best.Print.Height})";
        if (best.Print.Lossless != next.Print.Lossless) return "lossless";
        if (best.Print.Quality != next.Print.Quality && best.Print.Quality > 0) return $"the highest JPEG quality ({best.Print.Quality})";
        if (best.Print.Depth != next.Print.Depth) return $"{best.Print.Depth} bits per channel";
        if (best.Print.Profile != next.Print.Profile) return "a colour profile";
        if (InfoCount(best) != InfoCount(next)) return "the camera's information";
        if (best.Size != next.Size) return "the largest file";
        return "the best name";
    }

    /// <summary>The largest share of the smaller picture's own detail a larger one may hold beyond the smaller size and
    /// still be found upscaled (<see cref="UpscaleRatio"/>). Part of the engine's version.</summary>
    public const double UpscaleLimit = 0.46;

    /// <summary>Whether the picture at `large` is the one at `small` made bigger (<see cref="UpscaleRatio"/> at most
    /// <see cref="UpscaleLimit"/>). Decodes both: only asked for the first of a group by resolution.</summary>
    public static bool Upscaled(string large, string small) => UpscaleRatio(large, small) <= UpscaleLimit;

    /// <summary>The detail the larger picture has beyond the smaller one's size (what it loses when made that size and
    /// bigger again), as a share of the detail the smaller one has beyond half its own size. A picture made bigger has
    /// almost nothing beyond the size it came from; a real larger picture about as much as the smaller one has. Null
    /// when it cannot be told.</summary>
    public static double? UpscaleRatio(string large, string small)
    {
        try
        {
            // The same step down for both: the large one to the small one's size, the small one by that ratio again.
            var (sw, sh) = Size(small);
            var (lw, lh) = Size(large);
            if (lw > lh != sw > sh) (sw, sh) = (sh, sw);
            if (sw >= lw || sh >= lh) return null;
            double rw = (double)sw / lw, rh = (double)sh / lh;
            if (Residual(large, sw, sh) is not { } beyond || Residual(small, (int)Math.Round(sw * rw), (int)Math.Round(sh * rh)) is not { } own || own <= 0)
                return null;
            return beyond / own;
        }
        catch (Exception ex) when (ex is MagickException or IOException or UnauthorizedAccessException) { return null; }
    }

    static (int W, int H) Size(string path)
    {
        using var image = Codecs.Read(path);
        return ((int)image.Width, (int)image.Height);
    }

    /// <summary>What the picture at `path` loses when made `sw` x `sh` (its sides in either order, as it lies) and
    /// bigger again: the mean difference of the grey values (0 to 255); null when that is not smaller or it cannot be read.</summary>
    public static double? Residual(string path, int sw, int sh)
    {
        try
        {
            using var image = Codecs.Read(path);
            image.ColorSpace = ColorSpace.Gray;
            var (w, h) = (image.Width, image.Height);
            if (w > h != sw > sh) (sw, sh) = (sh, sw);
            if (sw >= w || sh >= h || sw < 1 || sh < 1) return null;
            using var round = (MagickImage)image.Clone();
            round.Resize(new MagickGeometry((uint)sw, (uint)sh) { IgnoreAspectRatio = true });
            round.Resize(new MagickGeometry(w, h) { IgnoreAspectRatio = true });
            image.Depth = 8;
            round.Depth = 8;
            var a = image.ToByteArray(MagickFormat.Gray);
            var b = round.ToByteArray(MagickFormat.Gray);
            double sum = 0;
            for (var i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
            return sum / a.Length;
        }
        catch (Exception ex) when (ex is MagickException or IOException or UnauthorizedAccessException) { return null; }
    }

    // ---------- Information merged (3.9) ----------

    /// <summary>The date taken's rule: which dates are real.</summary>
    public static class DateRule
    {
        static readonly DateTime Reset = new(2000, 1, 1), ResetEnd = new(2000, 1, 8), Oldest = new(1980, 1, 1);

        /// <summary>Real: not in the week from 2000-01-01 (a camera's clock after a reset), not before 1980.</summary>
        public static bool IsReal(DateTime? d) => d is { } t && t >= Oldest && !(t >= Reset && t < ResetEnd);

        /// <summary>The copy whose date taken the best gets: the oldest real one; when none is real, the oldest; none
        /// when no copy has a date taken. `order` breaks ties (the best copy first).</summary>
        public static DupeFile? Pick(IReadOnlyList<DupeFile> order)
        {
            var dated = order.Where(f => f.Info.TakenAt is not null).ToList();
            var real = dated.Where(f => IsReal(f.Info.TakenAt)).ToList();
            return (real.Count > 0 ? real : dated).OrderBy(f => f.Info.TakenAt).FirstOrDefault();   // OrderBy is stable
        }
    }

    /// <summary>The information of a group of duplicates merged (3.9), per field with the file it came from. `order` is
    /// the files best first (<see cref="Ranked"/>), `content` the file that gives the pixels.</summary>
    public static Dictionary<string, Field> Merge(IReadOnlyList<DupeFile> order, DupeFile content)
    {
        var info = new Dictionary<string, Field>(StringComparer.Ordinal);
        void Take(DupeFile from, params string[] fields)
        {
            foreach (var name in fields)
                if (from.Info.Has(name)) info[name] = new Field(from.Info[name].Shown, from.Info[name].Raw, from.Path);
        }
        var dated = DateRule.Pick(order);
        if (dated is not null)
        {
            Take(dated, DupeInfo.Taken, SubSec.Name);
            if (dated.Print.Offset is { } offset) info["Imostra.OffsetTaken"] = new Field(offset, null, dated.Path);
        }
        Take(dated is { Info.Camera: not null } ? dated : content, [DupeInfo.Make, DupeInfo.Model, DupeInfo.Lens, .. DupeInfo.Exposure]);
        var gps = content.Info.Has(DupeInfo.Lat) ? content : dated is not null && dated.Info.Has(DupeInfo.Lat) ? dated : order.FirstOrDefault(f => f.Info.Has(DupeInfo.Lat));
        if (gps is not null) Take(gps, DupeInfo.Gps);
        var keywords = order.SelectMany(f => (f.Info[DupeInfo.Keywords].Shown ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (keywords.Count > 0)
            info[DupeInfo.Keywords] = new Field(string.Join("; ", keywords), null, string.Join("; ", order.Where(f => f.Info.Has(DupeInfo.Keywords)).Select(f => f.Path)));
        if (order.Where(f => f.Info[DupeInfo.Rating].Raw is not null).OrderByDescending(f => f.Info[DupeInfo.Rating].Raw).FirstOrDefault() is { } rated)
            Take(rated, DupeInfo.Rating);
        foreach (var text in new[] { DupeInfo.Title, DupeInfo.Subject, DupeInfo.Comment })
            if ((content.Info.Has(text) ? content : order.FirstOrDefault(f => f.Info.Has(text))) is { } from) Take(from, text);
        return info;
    }

    /// <summary>A relative's own information: the best file's, each field from it.</summary>
    static Dictionary<string, Field> Own(DupeFile best)
    {
        var info = new Dictionary<string, Field>(StringComparer.Ordinal);
        foreach (var (name, (shown, raw)) in best.Info.Values)
            if (shown is not null || raw is not null) info[name] = new Field(shown, raw, best.Path);
        if (best.Print.Offset is { } offset) info["Imostra.OffsetTaken"] = new Field(offset, null, best.Path);
        return info;
    }

    // ---------- The best (3.6) ----------

    /// <summary>The best of a group: of duplicates (information merged) or of relatives (the best file's own). `shots`
    /// the group's shots (a RAW with its pictures), `keepOf` what remains of a shot in a folder (3.10), `names` the
    /// scorer of the files received, `choice` a caller's own.</summary>
    public static Answer Of(IReadOnlyList<DupeFile> files, bool duplicates, IReadOnlyList<IReadOnlyList<string>> shots, Func<string, DupeShots.Keep> keepOf,
        DupeNames names, Override? choice = null, Func<DupeFile, DupeFile, bool>? upscaled = null)
    {
        var order = Ranked(files, names, upscaled);
        var reasons = new List<string>();
        var content = choice?.Content is { } c && order.FirstOrDefault(f => string.Equals(f.Path, c, StringComparison.OrdinalIgnoreCase)) is { } chosen
            ? chosen : null;
        reasons.Add(content is not null ? "content: chosen" : $"content: {Why(order[0], order.Skip(1).FirstOrDefault())}");
        content ??= order[0];
        // A shot: the files of it the folder wants.
        IReadOnlyList<string> contentFiles = [content.Path];
        if (shots.FirstOrDefault(s => s.Contains(content.Path, StringComparer.OrdinalIgnoreCase)) is { Count: > 1 } shot)
        {
            var keep = keepOf(content.Folder);
            var picked = shot.Where(p => keep == DupeShots.Keep.Both || RawOrientation.IsRaw(p) == (keep == DupeShots.Keep.Raw)).ToList();
            if (picked.Count > 0) contentFiles = picked;
            reasons.Add($"a shot: {keep.ToString().ToLowerInvariant()} kept");
        }
        // The name: chosen, typed, or the best name (ties: the content's own).
        string? nameFrom;
        string stem;
        if (choice?.Typed is { Length: > 0 } typed) { nameFrom = null; stem = typed; reasons.Add("name: typed"); }
        else
        {
            var named = choice?.Name is { } n && files.FirstOrDefault(f => string.Equals(f.Path, n, StringComparison.OrdinalIgnoreCase)) is { } nf ? nf
                : files.OrderByDescending(f => f, Comparer<DupeFile>.Create((a, b) => names.Compare(a.Path, b.Path)))
                    .ThenBy(f => f == content ? 0 : 1).ThenBy(f => order.IndexOf(f)).First();
            nameFrom = named.Path;
            stem = named.Stem;
            reasons.Add(choice?.Name is not null ? "name: chosen" : $"name: {names.Score(named.Path).Reason}");
        }
        var name = stem + Path.GetExtension(contentFiles.FirstOrDefault(p => string.Equals(p, content.Path, StringComparison.OrdinalIgnoreCase)) ?? content.Path);
        var info = duplicates ? Merge(order, content) : Own(content);
        return new Answer(contentFiles, nameFrom, name, info, reasons);
    }
}
