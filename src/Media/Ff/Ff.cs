using System.Runtime.InteropServices;
using FFmpeg.AutoGen;
using static FFmpeg.AutoGen.ffmpeg;

namespace Imostra.Media.Ff;

/// <summary>
/// ffmpeg's libraries (docs/plans/executed/28-PLAN-ffmpeg.md 3.1): loaded once from next to the exe (tools\fetch-ffmpeg.ps1 puts
/// them in src\lib\ffmpeg, the build copies them), through FFmpeg.AutoGen. When they are missing or do not load,
/// Started is false and what needs them says it cannot play.
/// </summary>
static unsafe class Ff
{
    static readonly Lazy<bool> started = new(() =>
    {
        try
        {
            ffmpeg.RootPath = AppContext.BaseDirectory;
            DynamicallyLoadedBindings.Initialize();
            av_log_set_level(AV_LOG_QUIET);
            return avformat_version() > 0 && avcodec_version() > 0 && avfilter_version() > 0 && swresample_version() > 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or NotSupportedException
            or InvalidOperationException)
        {
            return false;
        }
    });

    /// <summary>Whether the libraries are loaded.</summary>
    public static bool Started => started.Value;

    public static void Check(int result, string what)
    {
        if (result < 0) throw new InvalidDataException($"{what}: {Error(result)}");
    }

    public static string Error(int result)
    {
        var buffer = stackalloc byte[256];
        av_strerror(result, buffer, 256);
        return Marshal.PtrToStringAnsi((IntPtr)buffer) ?? result.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public static AVRational Rational(int num, int den) => new() { num = num, den = den };
}

/// <summary>
/// A container opened by libavformat: from a .NET stream (a file, a stretch of a disc image, a DVD's run of VOBs)
/// through an own AVIO context, so nothing is copied out; or from an address libavformat opens itself.
/// </summary>
sealed unsafe class Input : IDisposable
{
    const int BufferSize = 64 * 1024;   // chosen, not measured

    readonly Stream? stream;
    readonly avio_alloc_context_read_packet? read;   // kept, so the collector leaves them while ffmpeg calls them
    readonly avio_alloc_context_seek? seek;
    AVIOContext* io;
    AVFormatContext* format;

    public AVFormatContext* Format => format;

    Input(Stream? stream)
    {
        this.stream = stream;
        if (stream is null) return;
        read = Read;
        seek = Seek;
    }

    /// <summary>Opens `stream` (it is disposed with the input); `name` (as `video.vob`) helps the probe.</summary>
    public static Input Of(Stream stream, string? name = null)
    {
        var input = new Input(stream);
        try
        {
            var buffer = (byte*)av_malloc(BufferSize);
            input.io = avio_alloc_context(buffer, BufferSize, 0, null, input.read, null, input.seek);
            if (input.io is null) throw new InvalidDataException("no AVIO context");
            var format = avformat_alloc_context();
            format->pb = input.io;
            format->flags |= AVFMT_FLAG_CUSTOM_IO;
            input.Open(format, name ?? "");
            return input;
        }
        catch
        {
            input.Dispose();
            throw;
        }
    }

    /// <summary>Opens an address (a media server's `http://`) by libavformat itself.</summary>
    public static Input Of(string url)
    {
        var input = new Input(null);
        try
        {
            input.Open(null, url);
            return input;
        }
        catch
        {
            input.Dispose();
            throw;
        }
    }

    void Open(AVFormatContext* allocated, string url)
    {
        var f = allocated;
        var r = avformat_open_input(&f, url, null, null);
        if (r < 0) { format = null; Ff.Check(r, "open"); }   // avformat_open_input frees what it was given on failure
        format = f;
        Ff.Check(avformat_find_stream_info(format, null), "stream info");
    }

    int Read(void* opaque, byte* buffer, int size)
    {
        try
        {
            var n = stream!.Read(new Span<byte>(buffer, size));
            return n == 0 ? AVERROR_EOF : n;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or UnauthorizedAccessException) { return AVERROR(5 /* EIO */); }
    }

    long Seek(void* opaque, long offset, int whence)
    {
        try
        {
            if ((whence & AVSEEK_SIZE) != 0) return stream!.Length;
            return stream!.Seek(offset, (whence & 3) switch { 1 => SeekOrigin.Current, 2 => SeekOrigin.End, _ => SeekOrigin.Begin });
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or NotSupportedException or ArgumentException) { return AVERROR(5); }
    }

    /// <summary>The stream of `type` libavformat thinks best, or -1.</summary>
    public int Best(AVMediaType type) => av_find_best_stream(format, type, -1, -1, null, 0);

    public void Dispose()
    {
        if (format is not null)
        {
            var f = format;
            avformat_close_input(&f);
            format = null;
        }
        if (io is not null)
        {
            av_freep(&io->buffer);
            var i = io;
            avio_context_free(&i);
            io = null;
        }
        stream?.Dispose();
    }
}
