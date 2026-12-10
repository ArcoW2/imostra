// The duplicate engine's test set (docs/plans/20-PLAN-duplicate-engine.md 3.12, 3.13).
//
//   dupe-set make <originals> <set>     copies made from each picture in <originals> into <set>\<its name>\
//   dupe-set report <set> <truth.tsv>   every row of the truth table compared, the distances per expected level
//
// The set lives outside the repo (pictures are large); the truth table is in the repo
// (tests\Imostra.Tests\dupeset\truth.tsv), written by hand. `make` is run again to rebuild the copies.
using System.Globalization;
using ImageMagick;
using Imostra.Media;
using Imostra.Tests;

// A media store of its own, made anew each run: never the user's, and nothing kept from an earlier set.
var data = Path.Combine(Path.GetTempPath(), "imostra-dupe-set-" + Environment.ProcessId);
Library.Configure(data, null);
AppDomain.CurrentDomain.ProcessExit += (_, _) => { Library.Close(); try { Directory.Delete(data, true); } catch (IOException) { } };

if (args.Length == 3 && args[0] == "make") return Make(args[1], args[2]);
if (args.Length == 3 && args[0] == "report") return Report(args[1], args[2]);
if (args.Length >= 2 && args[0] == "print")
{
    var names = args.Skip(1).Select(Path.GetFullPath).ToList();
    var values = Imostra.Frame.Shell.StaWorker.Once("print", () => Library.Props(names, DupeInfo.Names)).GetAwaiter().GetResult();
    foreach (var p in names) Console.WriteLine($"{p}: {DupePrints.Make(p)}\n  {values[p]?.ToJsonString()}");
    return 0;
}
Console.Error.WriteLine("dupe-set make <originals> <set> | dupe-set report <set> <truth.tsv>");
return 2;

static int Make(string originals, string set)
{
    var pictures = Directory.EnumerateFiles(originals)
        .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg").Order(StringComparer.OrdinalIgnoreCase).ToList();
    if (pictures.Count < 2) { Console.Error.WriteLine("at least two JPEGs needed (the series takes its neighbours from the others)"); return 1; }
    for (var i = 0; i < pictures.Count; i++)
    {
        var src = pictures[i];
        var to = Path.Combine(set, Path.GetFileNameWithoutExtension(src));
        if (Directory.Exists(to)) Directory.Delete(to, true);
        Directory.CreateDirectory(to);
        string P(string name) => Path.Combine(to, name);
        File.Copy(src, P("original.jpg"));
        File.Copy(src, P("original - Copy.jpg"));
        using var o = new MagickImage(src);
        var ownQuality = o.Quality is > 0 and <= 100 ? o.Quality : 92;
        void Jpeg(MagickImage image, string name, uint quality) { image.Quality = quality; image.Write(P(name), MagickFormat.Jpeg); }
        MagickImage Upright() { var u = (MagickImage)o.Clone(); u.AutoOrient(); return u; }

        foreach (var q in new uint[] { 95, 75, 50 }) using (var c = (MagickImage)o.Clone()) Jpeg(c, $"q{q}.jpg", q);
        using (var c = Upright()) { c.Resize(new Percentage(50)); Jpeg(c, "half.jpg", 90); }
        using (var c = Upright()) { c.Resize(new Percentage(25)); Jpeg(c, "quarter.jpg", 90); }
        using (var c = Upright()) { c.Resize(new Percentage(200)); Jpeg(c, "up2x.jpg", 90); }
        using (var c = Upright()) { c.Write(P("lossless.png")); c.Write(P("lossless.tif")); }
        using (var c = Upright()) { c.Quality = 90; c.Write(P("webp.webp"), MagickFormat.WebP); }
        using (var c = (MagickImage)o.Clone()) { c.AutoOrient(); c.Strip(); Jpeg(c, "stripped.jpg", ownQuality); }
        using (var c = (MagickImage)o.Clone())
        {
            var exif = c.GetExifProfile() ?? new ExifProfile();
            exif.SetValue(ExifTag.DateTimeOriginal, "2011:11:11 11:11:11");
            c.SetProfile(exif);
            Jpeg(c, "changed.jpg", ownQuality);
        }
        using (var c = Upright())
        {
            // Turned by the flag only: the pixels as they are, the flag saying a quarter turn.
            var exif = c.GetExifProfile() ?? new ExifProfile();
            exif.SetValue(ExifTag.Orientation, (ushort)6);
            c.SetProfile(exif);
            c.Orientation = ImageMagick.Orientation.RightTop;
            Jpeg(c, "flag6.jpg", 90);
        }
        foreach (var (name, deg, mirror) in new[] { ("rot90", 90, false), ("rot180", 180, false), ("rot270", 270, false), ("mirror", 0, true) })
            using (var c = Upright())
            {
                if (mirror) c.Flop();
                if (deg != 0) c.Rotate(deg);
                c.Orientation = ImageMagick.Orientation.TopLeft;
                c.GetExifProfile()?.RemoveValue(ExifTag.Orientation);
                c.Write(P(name + ".png"));
            }
        using (var c = Upright()) { c.Depth = 16; c.Write(P("deep16.png"), MagickFormat.Png48); }
        using (var c = Upright()) { c.Grayscale(); Jpeg(c, "grey.jpg", 90); }
        using (var c = Upright())
        {
            c.Crop(new MagickGeometry(new Percentage(90), new Percentage(90)) { X = (int)(c.Width / 20), Y = (int)(c.Height / 20) });
            c.ResetPage();
            Jpeg(c, "crop.jpg", 90);
        }
        using (var c = Upright()) { c.Modulate(new Percentage(100), new Percentage(140), new Percentage(130)); Jpeg(c, "colour.jpg", 90); }
        using (var c = Upright())
        {
            c.Resize(new MagickGeometry(1600, 1600) { Greater = true });
            c.Strip();
            Jpeg(c, "WhatsApp Image 2024-05-01 at 12.00.00.jpeg", 70);
        }
        using (var c = (MagickImage)o.Clone())
        {
            var exif = c.GetExifProfile() ?? new ExifProfile();
            exif.SetValue(ExifTag.DateTimeOriginal, "2000:01:03 10:00:00");
            c.SetProfile(exif);
            Jpeg(c, "reset.jpg", ownQuality);
        }
        // A series around one copy: its neighbours are copies of the originals before and after it.
        File.Copy(pictures[(i + pictures.Count - 1) % pictures.Count], P("Holiday 001.jpg"));
        File.Copy(src, P("Holiday 002.jpg"));
        File.Copy(pictures[(i + 1) % pictures.Count], P("Holiday 003.jpg"));
        Console.WriteLine($"{to}: {Directory.GetFiles(to).Length} files");
    }
    return 0;
}

static int Report(string set, string truthFile)
{
    var truth = Truth.Read(truthFile, set);
    var paths = truth.Pairs.SelectMany(r => new[] { r.A, r.B }).Concat(truth.Groups.SelectMany(g => g.Files)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    var props = Imostra.Frame.Shell.StaWorker.Once("report", () => Library.Props(paths, DupeInfo.Names)).GetAwaiter().GetResult();
    var files = paths.Where(File.Exists).ToDictionary(p => p, p => new DupeFile(p, new FileInfo(p).Length, DupePrints.Make(p),
        DupeInfo.From(props[p] as System.Text.Json.Nodes.JsonObject)), StringComparer.OrdinalIgnoreCase);
    var measured = new List<(DupeLevel Expected, DupePair Pair)>();
    var wrong = new List<string>();
    foreach (var row in truth.Pairs)
    {
        if (!files.TryGetValue(row.A, out var a) || !files.TryGetValue(row.B, out var b)) { wrong.Add($"missing: {row.Line}"); continue; }
        var pair = DupeCompare.Compare(a, b);
        measured.Add((row.Level, pair));
        if (pair.Level != row.Level || row.Lie is { } lie && pair.Lie != lie)
            wrong.Add($"{Rel(set, row.A)} ~ {Rel(set, row.B)}: {pair.Level} {pair.Lie}, expected {row.Level} {row.Lie}  ({pair.Reason})");
    }
    // Unrelated: each original against the others.
    var originals = files.Keys.Where(p => Path.GetFileName(p).Equals("original.jpg", StringComparison.OrdinalIgnoreCase)).ToList();
    foreach (var a in originals) foreach (var b in originals) if (string.Compare(a, b, StringComparison.OrdinalIgnoreCase) < 0)
        measured.Add((DupeLevel.None, DupeCompare.Compare(files[a], files[b])));

    Console.WriteLine("Distances per expected level (min - max): DCT hash, gradient hash, colour, shape, percent");
    foreach (var g in measured.GroupBy(m => m.Expected).OrderBy(g => g.Key))
    {
        string R(Func<DupePair, double> f, string fmt) => string.Format(CultureInfo.InvariantCulture, "{0:" + fmt + "} - {1:" + fmt + "}", g.Min(m => f(m.Pair)), g.Max(m => f(m.Pair)));
        Console.WriteLine($"  {g.Key.Title(),-13} {g.Count(),4} pairs   p {R(p => p.PDistance, "0"),-8} d {R(p => p.DDistance, "0"),-8} colour {R(p => p.ColourDistance, "0.0"),-12} shape {R(p => p.AspectDifference, "0.000"),-14} {R(p => p.Percent, "0.0")}%");
    }
    Console.WriteLine();
    Console.WriteLine("Per copy (p, d, colour, shape, percent):");
    foreach (var name in measured.Where(m => m.Expected != DupeLevel.None).Select(m => m).GroupBy(m => m.Expected))
        foreach (var m in name.OrderBy(m => m.Pair.Percent).Take(6))
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-13} {1,3} {2,3} {3,6:0.0} {4,6:0.000} {5,5:0.0}%", name.Key.Title(), m.Pair.PDistance, m.Pair.DDistance, m.Pair.ColourDistance, m.Pair.AspectDifference, m.Pair.Percent));
    Console.WriteLine();
    Console.WriteLine($"Upscale ratio (an upscaled copy at or under DupeBest.UpscaleLimit {DupeBest.UpscaleLimit}, a real larger one above):");
    foreach (var o in originals)
    {
        var folder = Path.GetDirectoryName(o)!;
        string F(string n) => Path.Combine(folder, n);
        if (!File.Exists(F("up2x.jpg")) || !File.Exists(F("half.jpg"))) continue;
        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "  {0,-50} up2x of original {1:0.00}   original of half {2:0.00}   deep16 of half {3:0.00}   half of quarter {4:0.00}",
            Path.GetFileName(folder), DupeBest.UpscaleRatio(F("up2x.jpg"), o), DupeBest.UpscaleRatio(o, F("half.jpg")),
            DupeBest.UpscaleRatio(F("deep16.png"), F("half.jpg")), DupeBest.UpscaleRatio(F("half.jpg"), F("quarter.jpg"))));
    }
    foreach (var group in truth.Groups)
    {
        var have = group.Files.Where(files.ContainsKey).Select(p => files[p]).ToList();
        var made = DupeGroups.Group(have, group.Level);
        var mine = made.FirstOrDefault(g => g.Files.Contains(group.Content, StringComparer.OrdinalIgnoreCase));
        if (mine is null || mine.Files.Count != group.Files.Count) { wrong.Add($"group {group.Line}: {(mine is null ? "none" : string.Join(", ", mine.Files.Select(f => Rel(set, f))))}"); continue; }
        // The names told among every file of the group's folders (a series needs its neighbours).
        var received = have.Select(f => f.Folder).Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(Directory.EnumerateFiles);
        var best = DupeBest.Of(mine.Files.Select(p => files[p]).ToList(), mine.Duplicates, mine.Shots, _ => DupeShots.Keep.Both, new DupeNames(received));
        if (!best.Content.Contains(group.Content, StringComparer.OrdinalIgnoreCase) || best.Name != group.Name)
            wrong.Add($"group {group.Line}: content {string.Join(", ", best.Content.Select(c => Rel(set, c)))}, name {best.Name} ({string.Join("; ", best.Reasons)})");
        // The date taken must be the one of the file named (another copy may have the same).
        if (group.TakenFrom is { } from && files.TryGetValue(from, out var dated)
            && (best.Info.GetValueOrDefault(DupeInfo.Taken) is not { } t || files[t.From].Info.TakenAt != dated.Info.TakenAt))
            wrong.Add($"group {group.Line}: date taken from {(best.Info.GetValueOrDefault(DupeInfo.Taken)?.From ?? "none")}");
    }
    Console.WriteLine();
    Console.WriteLine(wrong.Count == 0 ? "Every row as the truth table says." : $"Rows that gave something else:\n  {string.Join("\n  ", wrong)}");
    return wrong.Count == 0 ? 0 : 1;
}

static string Rel(string set, string path) => Path.GetRelativePath(set, path);
