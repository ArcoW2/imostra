using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;

namespace Imostra.Media;

/// <summary>
/// The memory Imostra takes from Windows, for the bottom bar (docs/plans/executed/07-PLAN-preload.md 3.6): the private bytes of
/// the host process and of its WebView2 processes (the browser, its renderers, GPU, utilities), with the preload
/// cache's share. Measured with the host's tick, off the window's thread but for asking WebView2 its processes.
/// </summary>
static class AppMemory
{
    static bool busy;

    /// <summary>Measures (in the background) and hands the event to `tell` on the window's thread.</summary>
    public static async void Tick(Func<Task<CoreWebView2Environment>> environment, Action<JsonObject> tell)
    {
        if (busy) return;
        busy = true;
        try
        {
            IReadOnlyList<int> ids = [];
            try { ids = (await environment()).GetProcessInfos().Select(p => p.ProcessId).ToList(); }
            catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            var (host, web) = await Task.Run(() =>
            {
                long Of(Process p) { try { return p.PrivateMemorySize64; } catch (InvalidOperationException) { return 0; } }
                using var self = Process.GetCurrentProcess();
                long sum = 0;
                foreach (var id in ids)
                {
                    try { using var p = Process.GetProcessById(id); sum += Of(p); }
                    catch (ArgumentException) { }   // ended meanwhile
                }
                return (Of(self), sum);
            });
            tell(new JsonObject { ["event"] = "appMemory", ["host"] = host, ["web"] = web, ["preload"] = Preload.Cache.Used });
        }
        finally { busy = false; }
    }
}
