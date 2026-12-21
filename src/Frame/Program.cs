// From Foldex src/Program.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;

namespace Imostra.Frame;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Imostra: removed elevation and the elevated helper (docs/plans/executed/05-PLAN-frame-trim.md 3.2).
        // Imostra: removed preview plugins (docs/plans/executed/05-PLAN-frame-trim.md 3.2): the plugin helper.
        ApplicationConfiguration.Initialize();
        // Imostra: a file from Explorer in full screen (--show), a folder from Explorer's menu (--open)
        // (docs/plans/executed/23-PLAN-open-from-explorer.md 3.7).
        var (show, open, plain) = ParseExplorer(args);
        show = show is null ? null : FullName(show);
        open = open is null ? null : FullName(open);
        var (newWindow, rest) = ParseArgs(plain);
        var shift = newWindow || (Control.ModifierKeys & Keys.Shift) != 0;
        var paths = rest.Select(FullName).ToArray();

        // One instance per user and exe (Imostra: removed profiles, docs/plans/executed/05-PLAN-frame-trim.md 3.2): a debug build and the published one do not meet.
        var name = PipeName(Environment.ProcessPath ?? Application.ExecutablePath, WindowsIdentity.GetCurrent().User?.Value);

        using var mutex = new Mutex(true, @"Local\" + name, out var owner);
        if (!owner)
        {
            if (Send(name, Launch(paths, shift, show, open))) return;
            // The running instance is closing: wait for it, then take over.
            try { owner = mutex.WaitOne(TimeSpan.FromSeconds(5)); }
            catch (AbandonedMutexException) { owner = true; }
        }

        var app = new AppHost();
        Shell.Archives.CleanUp(atStart: true);   // extractions left by a Foldex that ended without cleaning up (plan 45 3.7)
        app.Launch(paths, shift, show, open);
#if !DEBUG
        // Imostra: the commands registered for Explorer follow the exe (a new publish moved it; plan 23 3.4).
        var exe = Environment.ProcessPath ?? Application.ExecutablePath;
        _ = Task.Run(() => { try { Imostra.Media.Associations.Follow(exe); } catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException) { } });
#endif
        if (owner) app.Listen(name);
        Application.Run(app);
        Shell.Archives.CleanUp(atStart: false);
        if (owner) mutex.ReleaseMutex();
    }

    static JsonObject Launch(string[] paths, bool shift, string? show, string? open) => new()
    {
        ["paths"] = new JsonArray(paths.Select(p => (JsonNode?)p).ToArray()),
        ["shift"] = shift,
        ["show"] = show,   // Imostra: docs/plans/executed/23-PLAN-open-from-explorer.md 3.7
        ["open"] = open,
    };

    // Imostra: "--show <file>" and "--open <folder>" (docs/plans/executed/23-PLAN-open-from-explorer.md 3.7), each with the
    // argument after it; the other arguments as they are. A flag without an argument after it is left out.
    internal static (string? Show, string? Open, string[] Others) ParseExplorer(string[] args)
    {
        string? show = null, open = null;
        var rest = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] is "--show" or "--open")
            {
                if (i + 1 < args.Length) { if (args[i] == "--show") show = args[i + 1]; else open = args[i + 1]; }
                i++;
                continue;
            }
            rest.Add(args[i]);
        }
        return (show, open, rest.ToArray());
    }
    /// <summary>The name of the instance's mutex and pipe: per user and exe.</summary>
    internal static string PipeName(string exe, string? user)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(exe.ToLowerInvariant())))[..16];
        return $"Imostra-{user}-{hash}";
    }
    // "-n" or "--new-window": a new window, as with Shift held. Everything else is a folder (or file) to show.
    internal static (bool NewWindow, string[] Paths) ParseArgs(string[] args)
    {
        static bool IsNewWindow(string a) => a is "-n" or "--new-window";
        return (args.Any(IsNewWindow), args.Where(a => !IsNewWindow(a)).ToArray());
    }

    /// <summary>A path against this process's current folder; a shell name ("::{guid}", "shell:RecycleBinFolder") as it is.</summary>
    internal static string FullName(string arg) =>
        arg.StartsWith("::", StringComparison.Ordinal) || arg.StartsWith("shell:", StringComparison.OrdinalIgnoreCase) ? arg : Path.GetFullPath(arg);

    // Hands a message (the paths of a launch) to the running instance; false when it does not answer.
    internal static bool Send(string name, JsonObject msg)
    {
        try
        {
            // Imostra: Asynchronous, so the talk given up on (below) is cancelled when the pipe closes, not waited for.
            using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            client.Connect(3000);
            AllowSetForegroundWindow(-1);   // ASFW_ANY: let the running instance bring its window to the front
            using var reader = new StreamReader(client);
            // Imostra: not waited for without end: an instance whose window's thread hangs connects but never reads or
            // answers (its listener runs there; the pipe has no buffer, so even the write waits), and this start would
            // hang with it. No answer in time: as not running (the mutex wait, then a window of its own).
            var talk = Task.Run(async () =>
            {
                await client.WriteAsync(Encoding.UTF8.GetBytes(msg.ToJsonString() + "\n"));
                return await reader.ReadLineAsync();
            });
            return talk.Wait(TimeSpan.FromSeconds(5)) && talk.Result == "ok";
        }
        catch (Exception ex) when (ex is TimeoutException or IOException) { return false; }
        catch (AggregateException ex) when (ex.InnerException is IOException or ObjectDisposedException) { return false; }
    }
    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int processId);
}
