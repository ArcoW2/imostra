namespace Imostra.Media;

/// <summary>
/// Watches the window's thread (docs/plans/01-PLAN-foundation.md 3.13): a thread of its own asks it to answer every
/// tick; a moment it did not answer within <see cref="LimitMs"/> is written to State\stalls.log with how long it took.
/// A stall is a defect: nothing may wait on the disk there. The line says what the thread was doing
/// (docs/plans/executed/06-PLAN-reading-priorities.md 3.5): the page's request or the timer it began last (<see cref="Note"/>).
/// </summary>
sealed class StallWatch : IDisposable
{
    /// <summary>How long the window's thread may take to answer before it counts as a stall.</summary>
    public const int LimitMs = 250;

    readonly Control ui;
    readonly string log;
    readonly Thread thread;
    volatile bool stop;

    public StallWatch(Control ui, string stateDir)
    {
        this.ui = ui;
        log = Path.Combine(stateDir, "stalls.log");
        thread = new Thread(Run) { IsBackground = true, Name = "stall watch", Priority = ThreadPriority.BelowNormal };
        thread.Start();
    }

    static volatile string? doing;
    static long doingAt;

    /// <summary>What the window's thread begins now (MainForm.OnMessage: the request's op; AppHost: its timer).</summary>
    public static void Note(string what)
    {
        Volatile.Write(ref doingAt, Environment.TickCount64);
        doing = what;
    }

    /// <summary>The line for a stall that began at `asked` (TickCount64) and took `took` ms.</summary>
    internal static string Line(DateTime now, long asked, long took)
    {
        var what = doing;
        var at = Volatile.Read(ref doingAt);
        var cause = what is null ? "" : at <= asked
            ? $"; it was doing {what}, begun {asked - at} ms before"
            : $"; it was doing {what} when it answered (begun {at - asked} ms after the stall began)";
        return $"{now:yyyy-MM-dd HH:mm:ss.fff}  the window's thread did not answer for {took} ms{cause}";
    }

    /// <summary>The stalls noted since the start (the tests; the settings).</summary>
    public int Stalls { get; private set; }

    void Run()
    {
        while (!stop)
        {
            Thread.Sleep(100);
            if (!ui.IsHandleCreated || ui.IsDisposed) continue;
            var answered = new ManualResetEventSlim();
            var asked = Environment.TickCount64;
            try { ui.BeginInvoke(answered.Set); }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { continue; }
            if (answered.Wait(LimitMs)) continue;
            answered.Wait(30000);
            var took = Environment.TickCount64 - asked;
            Stalls++;
            try { File.AppendAllText(log, Line(DateTime.Now, asked, took) + Environment.NewLine); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    public void Dispose() => stop = true;
}
