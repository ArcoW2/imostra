using Imostra.Media;

namespace Imostra.Tests;

/// <summary>Reading by priority (docs/plans/executed/06-PLAN-reading-priorities.md 3.6): the order across panes, work dropped, a
/// slow source not holding up a fast one, a pool finding its size and the size remembered.</summary>
public class ReadingTests
{
    static string Temp() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imostra-reading-" + Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public async Task TheWorkGoesByRankAcrossPanes()
    {
        var pool = new Pool(@"\\order\share", new Reading.Memory(null), 1);
        var hold = new ManualResetEventSlim();
        var order = new List<string>();
        var first = pool.Add("x", Reading.Kind.InView, () => hold.Wait(5000));
        Reading.Active("active");
        try
        {
            var asked = new (string Owner, Reading.Kind Kind, string Name)[]
            {
                ("other", Reading.Kind.OutOfView, "other out of view"), ("preload", Reading.Kind.ReadAhead, "read ahead"),
                ("other", Reading.Kind.InView, "other in view"), ("tree", Reading.Kind.Tree, "tree"),
                ("active", Reading.Kind.OutOfView, "active out of view"), ("tree", Reading.Kind.TreePath, "tree path"),
                ("preview", Reading.Kind.Preview, "preview"), ("active", Reading.Kind.InView, "active in view"),
                ("full screen", Reading.Kind.FullScreen, "full screen"),
            };
            var tasks = asked.Select(a => pool.Add(a.Owner, a.Kind, () => { lock (order) order.Add(a.Name); return 0; })).ToList();
            hold.Set();
            await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(["full screen", "active in view", "preview", "other in view", "tree path", "tree", "active out of view", "other out of view", "read ahead"], order);
        }
        finally { Reading.Active(null); }
        await first;
    }

    [Fact]
    public async Task APaneAskingAnewDropsWhatWasWaitingNotWhatRuns()
    {
        var pool = new Pool(@"\\drop\share", new Reading.Memory(null), 1);
        var hold = new ManualResetEventSlim();
        var running = pool.Add("pane", Reading.Kind.InView, () => { hold.Wait(5000); return "done"; });
        var waiting = Enumerable.Range(0, 3).Select(k => pool.Add("pane", Reading.Kind.OutOfView, () => k)).ToList();
        var other = pool.Add("other", Reading.Kind.OutOfView, () => -1);
        await Task.Delay(100);
        pool.Drop("pane");
        hold.Set();
        Assert.Equal("done", await running.WaitAsync(TimeSpan.FromSeconds(10)));
        foreach (var w in waiting) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => w);
        Assert.Equal(-1, await other.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task ASourceThatDoesNotAnswerHoldsUpOnlyItsOwnWork()
    {
        var down = new ManualResetEventSlim();
        try
        {
            var stuck = Reading.Run(@"\\down-" + Guid.NewGuid().ToString("N") + @"\share\a.jpg", "pane", Reading.Kind.InView, () => down.Wait(30000));
            var behind = Reading.Run(@"\\down-x\share\b.jpg", "pane", Reading.Kind.InView, () => 1);
            var fast = Enumerable.Range(0, 20).Select(k => Reading.Run(@"\\fast-" + Guid.NewGuid().ToString("N") + @"\share\" + k + ".jpg", "pane", Reading.Kind.InView, () => k)).ToList();
            Assert.Equal(Enumerable.Range(0, 20), await Task.WhenAll(fast).WaitAsync(TimeSpan.FromSeconds(10)));
            Assert.False(stuck.IsCompleted);
            Assert.Equal(1, await behind.WaitAsync(TimeSpan.FromSeconds(10)));   // another server: not held up either
        }
        finally { down.Set(); }
    }

    // A drive that serves `channels` reads at once, each taking 20 ms: the work done rises with the workers up to it.
    sealed class Drive(int channels)
    {
        public SemaphoreSlim Channels = new(channels);
        public int Read()
        {
            var c = Channels;
            c.Wait();
            try { Thread.Sleep(20); return 0; }
            finally { c.Release(); }
        }
    }

    static async Task<int> SettlesAt(Pool pool, Drive drive, int expected, CancellationToken stop)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < until && !stop.IsCancellationRequested)
        {
            if (pool.Settled == expected) return expected;
            await Task.Delay(50);
        }
        return pool.Settled;
    }

    [Fact]
    public async Task APoolFindsItsSizeUpAndDownAndTheSourceRemembersIt()
    {
        var dir = Temp();
        try
        {
            var file = Path.Combine(dir, "reading.json");
            var root = @"\\adapt\share";
            var pool = new Pool(root, new Reading.Memory(file)) { SampleMs = 200 };
            var drive = new Drive(4);
            using var stop = new CancellationTokenSource();
            // Always more work than workers.
            var feeder = Task.Run(async () =>
            {
                var open = new List<Task<int>>();
                while (!stop.IsCancellationRequested)
                {
                    open.RemoveAll(t => t.IsCompleted);
                    while (open.Count < 64) open.Add(pool.Add("pane", Reading.Kind.InView, drive.Read));
                    await Task.Delay(5);
                }
            });
            Assert.Equal(4, await SettlesAt(pool, drive, 4, stop.Token));
            drive.Channels = new SemaphoreSlim(2);   // the drive got slower: fewer do as well
            Assert.Equal(2, await SettlesAt(pool, drive, 2, stop.Token));
            stop.Cancel();
            await feeder;
            Assert.Equal(2, new Reading.Memory(file).Start(root));
            Assert.Equal(1, new Reading.Memory(file).Start(@"\\other\share"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AStallSaysWhatTheWindowsThreadWasDoing()
    {
        StallWatch.Note("the page's request 'list'");
        var line = StallWatch.Line(new DateTime(2026, 11, 28, 12, 0, 0), Environment.TickCount64 + 5, 300);
        Assert.Contains("did not answer for 300 ms", line);
        Assert.Contains("it was doing the page's request 'list'", line);
    }

    [Fact]
    public void ASourceIsItsShareOrItsDrive()
    {
        Assert.Equal(@"\\opslag\arco", Reading.SourceOf(@"\\Opslag\Arco\Foto\a.jpg"));
        Assert.Equal(@"C:\", Reading.SourceOf(@"c:\pictures\a.jpg"));
        Assert.Equal("other", Reading.SourceOf("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"));
    }
}
