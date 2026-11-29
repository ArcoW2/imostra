// Reading and decoding pictures with 1, 2, 4, 8 and 16 workers (docs/plans/executed/06-PLAN-reading-priorities.md 3.3), then with
// a pool that finds its own size, all with Imostra's own code (its Pool, Windows' thumbnail handlers as the media
// store calls them).
//
//   measure-reading <root> [--skip <text>]... [--ext .jpg] [--min 30] [--repeat 2] [--size 192] [--adapt 3] [--read] [--workers 1,2,4,8,16]
//
// --read: each file read whole, as full screen, the preview and reading ahead do, instead of its thumbnail made (a
// thumbnail Windows has in its own cache, for a folder Explorer showed, does not read the file).
//
// Every run takes a folder under <root> not read before in this run of the tool (at least --min files of --ext), so
// neither Windows' file cache nor the share's holds it yet; Windows' own thumbnail cache may, for a folder Explorer
// showed. Per run: files per second, MB of files per second, the time to the first 30 thumbnails, the processor's use.
using System.Diagnostics;
using Imostra.Frame.Shell;
using Imostra.Media;

var argv = args.ToList();
string? Opt(string name, string? fallback) { var k = argv.IndexOf(name); if (k < 0 || k + 1 >= argv.Count) return fallback; var v = argv[k + 1]; argv.RemoveRange(k, 2); return v; }
var skips = new List<string>();
for (string? s; (s = Opt("--skip", null)) is not null;) skips.Add(s);
var ext = Opt("--ext", ".jpg")!;
var min = int.Parse(Opt("--min", "30")!);
var repeat = int.Parse(Opt("--repeat", "2")!);
var size = int.Parse(Opt("--size", "192")!);
var adaptFolders = int.Parse(Opt("--adapt", "3")!);
var whole = argv.Remove("--read");
var counts = Opt("--workers", "1,2,4,8,16")!.Split(',').Select(int.Parse).ToArray();
if (argv.Count != 1) { Console.Error.WriteLine("measure-reading <root> [--skip <text>]... [--ext .jpg] [--min 30] [--repeat 2] [--size 192] [--adapt 3]"); return 2; }
var root = argv[0];

var exts = ext.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(e => e.StartsWith('.') ? e : "." + e).ToHashSet(StringComparer.OrdinalIgnoreCase);
IEnumerable<string[]> Folders()
{
    var stack = new Stack<string>([root]);
    while (stack.Count > 0)
    {
        var dir = stack.Pop();
        string[] files, subs;
        try
        {
            files = Directory.GetFiles(dir).Where(f => exts.Contains(Path.GetExtension(f))).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            subs = Directory.GetDirectories(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
        if (files.Length >= min && !skips.Any(s => dir.Contains(s, StringComparison.OrdinalIgnoreCase))) yield return files;
        foreach (var sub in subs.OrderDescending(StringComparer.OrdinalIgnoreCase)) stack.Push(sub);
    }
}
using var next = Folders().GetEnumerator();
string[]? Fresh() => next.MoveNext() ? next.Current : null;

// One file as the media store makes its thumbnail: Windows' handler reads and decodes it, at most one per core.
long One(string path, int size)
{
    if (whole) return File.ReadAllBytes(path).LongLength;
    var length = new FileInfo(path).Length;
    Reading.Decode(() =>
    {
        using var bitmap = Thumbnails.Make(path, size);
        return bitmap is null ? 0 : Thumbnails.Encode(bitmap).Data.Length;
    });
    return length;
}

var me = Process.GetCurrentProcess();
Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm}  {Environment.MachineName}, {Environment.ProcessorCount} logical processors; {root}, {string.Join(",", exts)}, {(whole ? "read whole" : $"thumbnails of {size} px")}");
Console.WriteLine("workers  files  MB      s      files/s  MB/s   first 30 (ms)  processor  folder");
foreach (var workers in counts)
    for (var k = 0; k < repeat; k++)
    {
        if (Fresh() is not { } files) { Console.WriteLine("(no more folders)"); return 1; }
        var pool = new Pool("measure", new Reading.Memory(null), workers);
        me.Refresh();
        var cpu = me.TotalProcessorTime;
        var clock = Stopwatch.StartNew();
        long firstThirty = 0;
        var done = 0;
        var tasks = files.Select(f => pool.Add("m", Reading.Kind.InView, () =>
        {
            var b = One(f, size);
            if (Interlocked.Increment(ref done) == Math.Min(30, files.Length)) firstThirty = clock.ElapsedMilliseconds;
            return b;
        })).ToList();
        long bytes = 0;
        foreach (var t in tasks) { try { bytes += await t; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
        var s = clock.Elapsed.TotalSeconds;
        me.Refresh();
        var use = (me.TotalProcessorTime - cpu).TotalSeconds / s / Environment.ProcessorCount;
        Console.WriteLine($"{workers,7}  {files.Length,5}  {bytes / 1048576.0,6:F1}  {s,5:F1}  {files.Length / s,7:F1}  {bytes / 1048576.0 / s,5:F1}  {firstThirty,13}  {use,8:P0}  {Path.GetDirectoryName(files[0])}");
    }

// A pool finding its own size, over fresh folders one after the other.
if (adaptFolders > 0)
{
    var pool = new Pool(root, new Reading.Memory(null));
    var clock = Stopwatch.StartNew();
    var log = new List<string>();
    var last = -2;
    using var watch = new System.Threading.Timer(_ =>
    {
        var now = (pool.Size, pool.Settled);
        if (now.Settled != last) { log.Add($"{clock.Elapsed.TotalSeconds,6:F1} s  settled {now.Settled}, {pool.Rate:F1} files/s"); last = now.Settled; }
    }, null, 0, 200);
    var count = 0;
    for (var k = 0; k < adaptFolders && Fresh() is { } files; k++)
    {
        count += files.Length;
        foreach (var t in files.Select(f => pool.Add("m", Reading.Kind.InView, () => One(f, size))).ToList())
            try { await t; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    Console.WriteLine($"Adapting, {count} files in {clock.Elapsed.TotalSeconds:F1} s: settled on {pool.Settled} worker(s)");
    foreach (var line in log) Console.WriteLine("  " + line);
}
return 0;
