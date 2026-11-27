using System.Collections.Concurrent;

namespace Imostra.Media;

/// <summary>
/// Every write to a media store, gathered and done by one thread of its own in batches: one transaction per store
/// for what came in within a short time, so a store in a folder (rollback journal mode) pays its commit once per batch,
/// not once per file (docs/plans/01-PLAN-foundation.md 3.13). A store that is locked (another PC writing it) is tried
/// again later; nothing waits for it.
/// </summary>
static class Writer
{
    /// <summary>How long the writer gathers before it writes, and how much at most in one batch.</summary>
    public static int GatherMs { get; set; } = 250;
    public static int MaxBatch { get; set; } = 500;

    static readonly BlockingCollection<(MediaStore Store, Action<MediaStore> Work, bool Last)> queue = [];
    static readonly Thread thread = Start();   // started with the first write
    static int pending;

    static Thread Start()
    {
        var t = new Thread(Run) { IsBackground = true, Name = "media writer", Priority = ThreadPriority.BelowNormal };
        t.Start();
        return t;
    }

    /// <summary>Work for a store, done in the next batch. Nothing for a read-only store.</summary>
    public static void Do(MediaStore store, Action<MediaStore> work)
    {
        if (store.ReadOnly) return;
        Interlocked.Increment(ref pending);
        queue.Add((store, work, false));
    }

    /// <summary>Work for a store done in a transaction of its own, after the batch it comes in (trimming, compacting:
    /// what deletes much should not hold the others' writes).</summary>
    public static void After(MediaStore store, Action<MediaStore> work)
    {
        if (store.ReadOnly) return;
        Interlocked.Increment(ref pending);
        queue.Add((store, work, true));
    }

    /// <summary>Waits until everything queued so far is written (the tests; closing).</summary>
    public static bool Flush(int timeoutMs = 10000)
    {
        var until = Environment.TickCount64 + timeoutMs;
        while (Volatile.Read(ref pending) > 0)
        {
            if (Environment.TickCount64 > until) return false;
            Thread.Sleep(10);
        }
        return true;
    }

    static void Run()
    {
        var retry = new List<(MediaStore, Action<MediaStore>, bool)>();
        while (true)
        {
            var batch = new List<(MediaStore Store, Action<MediaStore> Work, bool Last)>(retry);
            retry.Clear();
            if (batch.Count == 0) batch.Add(queue.Take());
            var until = Environment.TickCount64 + GatherMs;
            while (batch.Count < MaxBatch)
            {
                var wait = (int)Math.Max(0, until - Environment.TickCount64);
                if (!queue.TryTake(out var next, wait)) break;
                batch.Add(next);
            }
            foreach (var group in batch.GroupBy(b => b.Store))
            {
                var now = group.Where(g => !g.Last).ToList();
                var later = group.Where(g => g.Last).ToList();
                if (!Write(group.Key, now, retry)) continue;
                foreach (var one in later) Write(group.Key, [one], retry);
            }
            if (retry.Count > 0) Thread.Sleep(1000);   // a store locked: again in a while
        }
    }

    // One transaction for `work`; false (all of it kept for later) when the store is busy.
    static bool Write(MediaStore store, List<(MediaStore Store, Action<MediaStore> Work, bool Last)> work, List<(MediaStore, Action<MediaStore>, bool)> retry)
    {
        if (work.Count == 0) return true;
        try
        {
            store.Batch(s => { foreach (var w in work) w.Work(s); });
            Interlocked.Add(ref pending, -work.Count);
            return true;
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode is 5 or 6)   // SQLITE_BUSY, SQLITE_LOCKED
        {
            retry.AddRange(work.Select(w => (w.Store, w.Work, w.Last)));
            return false;
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or ObjectDisposedException or InvalidOperationException)
        {
            // A store that cannot be written (damaged, gone, closed): what was for it is dropped; it is read anew.
            Interlocked.Add(ref pending, -work.Count);
            Log?.Invoke($"Media store {store.File}: {ex.Message}");
            return true;
        }
    }

    /// <summary>Where a write that failed is told (AppHost: the log).</summary>
    public static Action<string>? Log { get; set; }
}
