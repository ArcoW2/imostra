using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Imostra.Frame;
using Imostra.Frame.Shell;

namespace Imostra.Media;

/// <summary>
/// Reading by priority (docs/plans/executed/06-PLAN-reading-priorities.md): every read of a file or a folder that waits on a
/// drive goes through here, ranked across all windows (<see cref="Kind"/>), and is done by a pool of workers per
/// source (a drive, a share) that takes the most urgent work there is for it. A slow source holds up only its own
/// work. Each pool finds its own size while it works (<see cref="Pool"/>), starting from the size remembered for its
/// source. Decoding needs the processor rather than the drive: at most one per core at once (<see cref="Decode"/>).
/// </summary>
static class Reading
{
    /// <summary>What a read is for; the rank follows from it and from whether its pane is the active one.</summary>
    public enum Kind { FullScreen, InView, Preview, TreePath, Tree, OutOfView, ReadAhead }

    // ---------- The active pane ----------

    static volatile string? active;

    /// <summary>The owner of the active pane ("window:pane", MediaOps from the page's preloadPanes): its work goes first.</summary>
    public static void Active(string? owner) => active = owner;

    /// <summary>The rank of work (lower first): full screen and its neighbours; in view in the active pane; the preview's
    /// item; in view in other panes; the tree's path to the active folder; the tree's other folders; out of view, the
    /// active pane's first; reading ahead.</summary>
    internal static int Rank(Kind kind, string owner) => kind switch
    {
        Kind.FullScreen => 0,
        Kind.InView => owner == active ? 1 : 3,
        Kind.Preview => 2,
        Kind.TreePath => 4,
        Kind.Tree => 5,
        Kind.OutOfView => owner == active ? 6 : 7,
        _ => 8,
    };

    // ---------- The pools ----------

    static readonly Dictionary<string, Pool> pools = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A read of `path` for `owner`, done when a worker of its source gets to it. Dropped (<see cref="Drop"/>)
    /// before it starts: the task is cancelled.</summary>
    public static Task<T> Run<T>(string path, string owner, Kind kind, Func<T> job) => PoolOf(path).Add(owner, kind, job);

    /// <summary>The work of `owner` not started yet dropped, in every pool (a pane asking anew, or gone).</summary>
    public static void Drop(string owner)
    {
        List<Pool> all;
        lock (pools) all = [.. pools.Values];
        foreach (var p in all) p.Drop(owner);
    }

    static Pool PoolOf(string path)
    {
        var root = SourceOf(path);
        lock (pools)
        {
            if (!pools.TryGetValue(root, out var pool)) pools[root] = pool = new Pool(root, memory);
            return pool;
        }
    }

    /// <summary>A path's source, telling nothing to the disk: a share's \\server\share, a drive's root (C:\).</summary>
    internal static string SourceOf(string path)
    {
        if (path.StartsWith(@"\\?\")) path = path[4..];
        if (path.StartsWith(@"\\"))
        {
            var parts = path[2..].Split('\\');
            return parts.Length >= 2 ? $@"\\{parts[0]}\{parts[1]}".ToLowerInvariant() : $@"\\{parts[0]}".ToLowerInvariant();
        }
        return path.Length >= 2 && path[1] == ':' && char.IsAsciiLetter(path[0]) ? char.ToUpperInvariant(path[0]) + @":\" : "other";
    }

    // ---------- Decoding ----------

    static readonly SemaphoreSlim decoding = new(Environment.ProcessorCount);

    /// <summary>A decode (Windows' thumbnail handler, a picture made at the screen's size): at most one per core at once.</summary>
    public static T Decode<T>(Func<T> job)
    {
        decoding.Wait();
        try { return job(); }
        finally { decoding.Release(); }
    }

    // ---------- Remembered per source ----------

    static Memory memory = new(null);

    /// <summary>Where the sizes found are kept (Library.Configure: State\reading.json in the data folder).</summary>
    public static void Configure(string dataDir)
    {
        var file = Path.Combine(DataFolder.StateDir(dataDir), "reading.json");
        if (memory.File == file) return;
        memory = new Memory(file);
        lock (pools) pools.Clear();
    }

    /// <summary>For Settings > Media: per source its workers, what it does now, and the size remembered for it.</summary>
    public static JsonArray Status()
    {
        List<Pool> all;
        lock (pools) all = [.. pools.Values];
        return new JsonArray(all.OrderBy(p => p.Root, StringComparer.OrdinalIgnoreCase).Select(p => (JsonNode)p.Status()).ToArray());
    }

    /// <summary>The size each source did best with, kept with when it was found; a source not seen for
    /// <see cref="Forgotten"/> starts again from one worker.</summary>
    internal sealed class Memory(string? file)
    {
        public static readonly TimeSpan Forgotten = TimeSpan.FromDays(30);

        public string? File { get; } = file;
        Dictionary<string, (int Workers, DateTime At)>? sizes;

        Dictionary<string, (int Workers, DateTime At)> Sizes()
        {
            if (sizes is not null) return sizes;
            sizes = new(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File is not null && System.IO.File.Exists(File) && JsonNode.Parse(System.IO.File.ReadAllText(File)) is JsonObject o)
                    foreach (var (key, v) in o)
                        if (v?["workers"]?.GetValue<int>() is int w && v["at"]?.GetValue<DateTime>() is DateTime at) sizes[key] = (w, at);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException) { }
            return sizes;
        }

        /// <summary>The size to start from for a source: what was found last, unless that is long ago; else 1.</summary>
        public int Start(string key)
        {
            lock (this)
                return Sizes().TryGetValue(key, out var s) && DateTime.UtcNow - s.At < Forgotten ? s.Workers : 1;
        }

        public void Keep(string key, int workers)
        {
            JsonObject o;
            lock (this)
            {
                var all = Sizes();
                if (all.TryGetValue(key, out var was) && was.Workers == workers && DateTime.UtcNow - was.At < TimeSpan.FromHours(1)) return;
                all[key] = (workers, DateTime.UtcNow);
                o = new JsonObject(all.Select(p => KeyValuePair.Create(p.Key, (JsonNode?)new JsonObject { ["workers"] = p.Value.Workers, ["at"] = p.Value.At })));
            }
            if (File is null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File)!);
                System.IO.File.WriteAllText(File, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool GetVolumeInformation(string root, IntPtr name, int nameSize, out uint serial, out uint maxLength, out uint flags, IntPtr fs, int fsSize);

    /// <summary>The key a source is remembered by: a share by its \\server\share, a drive by its volume serial number
    /// (a stick is known again on another letter). On a worker: it asks the drive.</summary>
    internal static string MemoryKey(string root)
    {
        if (root.StartsWith(@"\\") || root == "other") return root;
        if (NetworkGuard.IsNetwork(root)) return "drive " + root;
        return GetVolumeInformation(root, IntPtr.Zero, 0, out var serial, out _, out _, IntPtr.Zero, 0) ? $"volume {serial:X8}" : "drive " + root;
    }
}

/// <summary>
/// The workers of one source (docs/plans/executed/06-PLAN-reading-priorities.md 3.2): STA threads, as Windows' thumbnail handlers
/// and shell listings need, each taking the most urgent work waiting. The size adapts while there is more work than
/// workers: one more worker is tried, and kept when the work done per second rose by a tenth or more; one fewer is
/// tried after a while, and kept when the work done stays within a tenth (fewer do as well). The size settled on is
/// remembered for the source.
/// </summary>
sealed class Pool
{
    /// <summary>The most workers a source gets.</summary>
    public const int MaxWorkers = 16;

    /// <summary>How long one measurement takes at least, and the work done in it at least (per worker).</summary>
    internal int SampleMs { get; init; } = 1000;
    internal int SampleJobsPerWorker { get; init; } = 2;

    /// <summary>Measurements a size is kept before one fewer is tried again.</summary>
    internal const int Hold = 5;

    public string Root { get; }
    readonly Reading.Memory memory;
    string? key;   // the memory key, found by the first worker (it asks the drive)
    readonly object gate = new();

    abstract class Job(string owner, Reading.Kind kind, long seq)
    {
        public readonly string Owner = owner;
        public readonly Reading.Kind Kind = kind;
        public readonly long Seq = seq;
        public abstract void Run();
        public abstract void Cancel();
    }

    sealed class Job<T>(string owner, Reading.Kind kind, long seq, Func<T> work) : Job(owner, kind, seq)
    {
        public readonly TaskCompletionSource<T> Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override void Run()
        {
            try { Done.TrySetResult(work()); }
            catch (Exception ex) { Done.TrySetException(ex); }
        }
        public override void Cancel() => Done.TrySetCanceled();
    }

    // Waiting per owner and kind, each in the order asked: the head with the best rank (then the oldest) goes next.
    readonly Dictionary<(string Owner, Reading.Kind Kind), Queue<Job>> waiting = [];
    long seq;
    int waitingCount, threads, running;

    public Pool(string root, Reading.Memory memory, int? size = null)
    {
        Root = root;
        this.memory = memory;
        if (size is { } s) { Size = s; Fixed = true; key = root; }
    }

    /// <summary>The workers this source has now.</summary>
    public int Size { get; private set; } = 1;

    /// <summary>A size set from outside (the tests, the measuring tool): it does not adapt.</summary>
    public bool Fixed { get; }

    public Task<T> Add<T>(string owner, Reading.Kind kind, Func<T> work)
    {
        lock (gate)
        {
            var j = new Job<T>(owner, kind, ++seq, work);
            if (!waiting.TryGetValue((owner, kind), out var q)) waiting[(owner, kind)] = q = new Queue<Job>();
            q.Enqueue(j);
            waitingCount++;
            if (threads < Size && threads <= running) Start();
            else Monitor.Pulse(gate);
            return j.Done.Task;
        }
    }

    public void Drop(string owner)
    {
        List<Job> dropped = [];
        lock (gate)
            foreach (var k in waiting.Keys.Where(k => k.Owner == owner).ToList())
            {
                dropped.AddRange(waiting[k]);
                waitingCount -= waiting[k].Count;
                waiting.Remove(k);
            }
        foreach (var j in dropped) j.Cancel();
    }

    void Start()
    {
        threads++;
        var t = new Thread(Work) { IsBackground = true, Name = "reading " + Root };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    Job? Take()
    {
        (string, Reading.Kind)? best = null;
        int bestRank = int.MaxValue;
        long bestSeq = long.MaxValue;
        foreach (var (k, q) in waiting)
        {
            var head = q.Peek();
            var rank = Reading.Rank(head.Kind, head.Owner);
            if (rank < bestRank || (rank == bestRank && head.Seq < bestSeq)) (best, bestRank, bestSeq) = (k, rank, head.Seq);
        }
        if (best is not { } b) return null;
        var queue = waiting[b];
        var job = queue.Dequeue();
        if (queue.Count == 0) waiting.Remove(b);
        waitingCount--;
        return job;
    }

    void Work()
    {
        if (key is null)
        {
            var k = Reading.MemoryKey(Root);
            lock (gate)
                if (key is null)
                {
                    key = k;
                    Size = Math.Clamp(memory.Start(k), 1, MaxWorkers);
                    while (threads < Size && threads <= running + waitingCount) Start();
                }
        }
        while (true)
        {
            Job? job;
            lock (gate)
            {
                while (true)
                {
                    if (threads > Size) { threads--; return; }   // the pool got smaller
                    job = Take();
                    if (job is not null) break;
                    if (!Monitor.Wait(gate, 10000) && waitingCount == 0) { threads--; return; }   // idle: the thread goes
                }
                running++;
                if (threads < Size && waitingCount > 0) Start();
            }
            job.Run();
            lock (gate)
            {
                running--;
                Done();
            }
        }
    }

    // ---------- Adapting (under the gate) ----------

    readonly Stopwatch clock = Stopwatch.StartNew();
    long sampleFrom = -1;
    int sampleDone;
    double? baseRate;      // the work done per second at the size settled on
    int baseSize = -1;     // that size
    int held;              // measurements since it was settled on
    int probe;             // +1 or -1 while one size more or fewer is measured; 0 settled
    double rate;           // the last measurement, for the status

    /// <summary>The size settled on (the tests, the measuring tool); -1 before the first measurement.</summary>
    public int Settled { get { lock (gate) return baseSize; } }

    /// <summary>Work done per second at the last measurement (the status, the tests).</summary>
    public double Rate { get { lock (gate) return rate; } }

    void Done()
    {
        // Measured only while the workers have more to do than they can: otherwise the work done says nothing of the size.
        if (waitingCount == 0) { sampleFrom = -1; return; }
        var now = clock.ElapsedMilliseconds;
        if (sampleFrom < 0) { sampleFrom = now; sampleDone = 0; return; }
        sampleDone++;
        var took = now - sampleFrom;
        if (took < SampleMs || sampleDone < SampleJobsPerWorker * Size) return;
        rate = sampleDone * 1000.0 / took;
        sampleFrom = now;
        sampleDone = 0;
        if (!Fixed) Adapt(rate);
    }

    void Adapt(double r)
    {
        if (baseRate is not { } b)
        {
            (baseRate, baseSize, held) = (r, Size, 0);
            Probe(+1);
            return;
        }
        switch (probe)
        {
            case 0:
                baseRate = (b + r) / 2;   // the settled size measured again: follows a source that changed
                if (++held < Hold) return;
                held = 0;
                Probe(next);
                return;
            case > 0 when r > b * 1.1:   // one more did more: kept, and one more tried
                Settle(r);
                Probe(+1);
                return;
            case < 0 when r >= b * 0.9:   // one fewer did as well: kept, and one fewer tried
                Settle(r);
                Probe(-1);
                return;
            default:   // no better: back to the size settled on, the other way tried after a while
                next = -probe;
                probe = 0;
                Size = baseSize;
                return;
        }
    }

    int next = -1;   // the way the next probe goes once a size is held

    void Probe(int way)
    {
        if (way > 0 && Size >= MaxWorkers || way < 0 && Size <= 1) way = -way;
        if (way > 0 && Size >= MaxWorkers || way < 0 && Size <= 1) { probe = 0; return; }   // one size only
        probe = way;
        Size += way;
        while (threads < Size && waitingCount > 0) Start();
    }

    void Settle(double r)
    {
        (baseSize, baseRate, held, probe) = (Size, r, 0, 0);
        if (key is not null) memory.Keep(key, Size);
    }

    public JsonObject Status()
    {
        lock (gate)
            return new JsonObject
            {
                ["source"] = Root, ["workers"] = Size, ["running"] = running, ["waiting"] = waitingCount,
                ["perSecond"] = Math.Round(rate, 1), ["remembered"] = key is null ? null : memory.Start(key),
            };
    }
}
