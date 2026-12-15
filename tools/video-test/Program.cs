// Measures three ways to give a WebView2 <video> a large file:
// A = WebResourceRequested with a file stream per range (as Imostra's OwnPreview now)
// B = SetVirtualHostNameToFolderMapping (the browser process reads the file)
// C = a loopback HTTP server (HttpListener) streaming ranges
// Args: mode path logfile
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Program
{
    static StreamWriter log = null!;
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static long peakHost, peakBrowser, bytesServed;
    static int requests;

    static void Log(string s) { lock (log) { log.WriteLine($"{clock.ElapsedMilliseconds,7} {s}"); log.Flush(); } }

    [STAThread]
    static void Main(string[] args)
    {
        var (mode, path, logPath) = (args[0], args[1], args[2]);
        log = new StreamWriter(logPath, false);
        Log($"mode {mode} file {path} size {new FileInfo(path).Length}");
        ApplicationConfiguration.Initialize();
        var form = new Form { Width = 900, Height = 600, Text = "vtest " + mode };
        var web = new WebView2 { Dock = DockStyle.Fill };
        form.Controls.Add(web);
        form.Load += async (_, _) =>
        {
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Path.GetDirectoryName(logPath)!, "wv2data-" + mode));
            await web.EnsureCoreWebView2Async(env);
            var core = web.CoreWebView2;
            string src;
            if (mode == "B")
            {
                core.SetVirtualHostNameToFolderMapping("vids.test", Path.GetDirectoryName(path)!, CoreWebView2HostResourceAccessKind.Allow);
                src = "https://vids.test/" + Uri.EscapeDataString(Path.GetFileName(path));
            }
            else if (mode == "C")
            {
                var port = Serve(path);
                src = $"http://localhost:{port}/v.mp4";
            }
            else src = "https://app.test/video.mp4";

            core.AddWebResourceRequestedFilter("https://app.test/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += async (_, e) =>
            {
                var uri = new Uri(e.Request.Uri);
                if (uri.AbsolutePath == "/index.html")
                {
                    var html = Page.Replace("SRC", src);
                    e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes(html)), 200, "OK", "Content-Type: text/html");
                    return;
                }
                if (uri.AbsolutePath != "/video.mp4") { e.Response = core.Environment.CreateWebResourceResponse(null, 404, "Not Found", ""); return; }
                var range = e.Request.Headers.Contains("Range") ? e.Request.Headers.GetHeader("Range") : null;
                Interlocked.Increment(ref requests);
                Log($"A request range={range}");
                var d = e.GetDeferral();
                var r = await Task.Run(() => Open(path, range));
                Interlocked.Add(ref bytesServed, r.Length);
                e.Response = core.Environment.CreateWebResourceResponse(r.Stream, r.Status, r.Status == 206 ? "Partial Content" : "OK",
                    $"Content-Type: video/mp4\r\nAccept-Ranges: bytes\r\nContent-Length: {r.Length}" + (r.Status == 206 ? $"\r\nContent-Range: bytes {r.From}-{r.From + r.Length - 1}/{r.Total}" : ""));
                d.Complete();
            };
            core.WebMessageReceived += (_, e) =>
            {
                var m = e.TryGetWebMessageAsString();
                Log("page " + m);
                if (m.StartsWith("done") || m.StartsWith("error")) Finish(form);
            };
            var sampler = new System.Windows.Forms.Timer { Interval = 250 };
            sampler.Tick += (_, _) =>
            {
                using var me = Process.GetCurrentProcess();
                peakHost = Math.Max(peakHost, me.PrivateMemorySize64);
                long b = 0;
                foreach (var p in core.Environment.GetProcessInfos())
                    try { using var pr = Process.GetProcessById(p.ProcessId); b += pr.PrivateMemorySize64; } catch { }
                peakBrowser = Math.Max(peakBrowser, b);
            };
            sampler.Start();
            var stop = new System.Windows.Forms.Timer { Interval = 90000 };
            stop.Tick += (_, _) => { Log("timeout"); Finish(form); };
            stop.Start();
            core.Navigate("https://app.test/index.html");
        };
        Application.Run(form);
    }

    static void Finish(Form form)
    {
        Log($"summary peakHostMB {peakHost / 1048576} peakWebViewMB {peakBrowser / 1048576} requests {requests} servedMB {bytesServed / 1048576}");
        form.Close();
    }

    static (Stream Stream, int Status, long From, long Length, long Total) Open(string path, string? range)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024);
        var total = file.Length;
        if (range is null || !range.StartsWith("bytes=")) return (file, 200, 0, total, total);
        var ends = range[6..].Split(',')[0].Split('-');
        long from, to;
        if (ends[0] == "") { from = Math.Max(0, total - long.Parse(ends[1])); to = total - 1; }
        else { from = long.Parse(ends[0]); to = ends.Length > 1 && ends[1] != "" ? Math.Min(long.Parse(ends[1]), total - 1) : total - 1; }
        file.Position = from;
        return (new Part(file, to - from + 1), 206, from, to - from + 1, total);
    }

    sealed class Part(Stream inner, long length) : Stream
    {
        long left = length;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => length - left; set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (left <= 0) return 0;
            var n = inner.Read(buffer, offset, (int)Math.Min(count, left));
            left -= n;
            return n;
        }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }

    // C: loopback server; every request on its own task, the range copied as the socket takes it.
    static int Serve(string path)
    {
        var port = 40000 + Random.Shared.Next(20000);
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var ctx = await listener.GetContextAsync();
                _ = Task.Run(async () =>
                {
                    var range = ctx.Request.Headers["Range"];
                    Interlocked.Increment(ref requests);
                    Log($"C request range={range}");
                    long sent = 0;
                    try
                    {
                        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, true);
                        var total = file.Length; long from = 0, to = total - 1;
                        var res = ctx.Response;
                        res.ContentType = "video/mp4";
                        res.AddHeader("Accept-Ranges", "bytes");
                        res.AddHeader("Access-Control-Allow-Origin", "*");
                        if (range is not null && range.StartsWith("bytes="))
                        {
                            var ends = range[6..].Split(',')[0].Split('-');
                            if (ends[0] == "") { from = Math.Max(0, total - long.Parse(ends[1])); }
                            else { from = long.Parse(ends[0]); if (ends.Length > 1 && ends[1] != "") to = Math.Min(long.Parse(ends[1]), total - 1); }
                            res.StatusCode = 206;
                            res.AddHeader("Content-Range", $"bytes {from}-{to}/{total}");
                        }
                        res.ContentLength64 = to - from + 1;
                        file.Position = from;
                        var buf = new byte[256 * 1024];
                        var left = to - from + 1;
                        while (left > 0)
                        {
                            var n = await file.ReadAsync(buf.AsMemory(0, (int)Math.Min(buf.Length, left)));
                            if (n == 0) break;
                            await res.OutputStream.WriteAsync(buf.AsMemory(0, n));
                            left -= n; sent += n;
                        }
                        res.Close();
                    }
                    catch (Exception ex) { Log($"C request ended: {ex.GetType().Name} after {sent / 1048576} MB"); }
                    Interlocked.Add(ref bytesServed, sent);
                });
            }
        });
        return port;
    }

    const string Page = """
<!doctype html><meta charset=utf-8><body style="margin:0;background:#000">
<video id=v muted autoplay style="width:100%;height:100%"></video>
<script>
const v = document.getElementById('v'), t0 = performance.now();
const say = s => chrome.webview.postMessage(s);
const at = () => Math.round(performance.now() - t0);
let step = 0, seekAt = 0;
v.addEventListener('loadedmetadata', () => say(`loadedmetadata ${at()}ms dur ${v.duration.toFixed(1)}s ${v.videoWidth}x${v.videoHeight}`));
v.addEventListener('error', () => say(`error ${at()}ms code ${v.error && v.error.code} ${v.error && v.error.message}`));
v.addEventListener('seeked', () => say(`seeked ${Math.round(performance.now() - seekAt)}ms after seek, at ${v.currentTime.toFixed(1)}s`));
v.addEventListener('playing', () => {
  say(`playing ${at()}ms ct ${v.currentTime.toFixed(1)}s`);
  if (step === 0) { step = 1; script(); }
});
const cv = document.createElement('canvas'); cv.width = 64; cv.height = 36;
const light = () => { const g = cv.getContext('2d', { willReadFrequently: true }); g.drawImage(v, 0, 0, 64, 36);
  const d = g.getImageData(0, 0, 64, 36).data; let s = 0; for (let i = 0; i < d.length; i += 4) s += d[i] + d[i + 1] + d[i + 2]; return Math.round(s / (d.length / 4) / 3); };
const wait = ms => new Promise(r => setTimeout(r, ms));
const q = () => v.getVideoPlaybackQuality();
// One seek, timed to 'seeked' and to the first new frame shown after it.
const seek = to => new Promise(r => { const s = performance.now(), from = v.currentTime;
  v.addEventListener('seeked', () => { const sk = Math.round(performance.now() - s);
    v.requestVideoFrameCallback(() => { say(`seek ${from.toFixed(1)}->${to.toFixed(1)}s seeked ${sk}ms frame ${Math.round(performance.now() - s)}ms`); r(); }); }, { once: true });
  v.currentTime = to; });
// Frames shown and dropped over a stretch of playing.
const stretch = async (name, ms) => { const a = q(); await wait(ms); const b = q();
  say(`${name}: ${b.totalVideoFrames - a.totalVideoFrames} frames ${b.droppedVideoFrames - a.droppedVideoFrames} dropped in ${ms}ms, light ${light()}`); };
async function script() {
  await wait(3000);
  await stretch('plain', 4000);
  for (let i = 0; i < 3; i++) { await seek(v.currentTime + 10); await wait(1500); }
  for (let i = 0; i < 3; i++) { await seek(Math.max(0, v.currentTime - 10)); await wait(1500); }
  await seek(v.duration * 0.5); await wait(1500);
  await seek(v.duration * 0.9); await wait(1500);
  v.style.filter = 'brightness(1.4) saturate(1.5) hue-rotate(30deg)'; v.style.transform = 'rotate(90deg)';
  await stretch('css filter+rotate', 4000);
  v.style.transform = 'rotate(270deg) scaleX(-1)';
  await stretch('css filter+rotate+mirror', 4000);
  v.style.filter = ''; v.style.transform = '';
  const g = cv.getContext('2d', { willReadFrequently: true }); g.filter = 'brightness(1.4)';
  let ok = 'ok'; try { g.drawImage(v, 0, 0, 64, 36); g.getImageData(0, 0, 1, 1); } catch (e) { ok = e.name; } g.filter = 'none';
  say(`canvas filter read: ${ok}`);
  say(`done ${at()}ms ct ${v.currentTime.toFixed(1)}s`);
}
if ('SRC'.startsWith('http://localhost')) v.crossOrigin = 'anonymous';
v.src = 'SRC';
</script>
""";
}
