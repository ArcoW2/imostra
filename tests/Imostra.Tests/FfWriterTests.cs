using FFmpeg.AutoGen;
using Imostra.Media;
using Imostra.Media.Ff;
using Xunit;
using static FFmpeg.AutoGen.ffmpeg;

namespace Imostra.Tests;

/// <summary>Sound and video converted (docs/plans/executed/30-PLAN-convert-sound-video.md 3.7): FfTests' clips written to the common
/// types and read back.</summary>
public sealed unsafe partial class FfTests
{
    [Fact]
    public void TheTypesAreReadFromTheBuildTheCommonFirst()
    {
        var f = FileWriter.Available;
        var names = f.Containers.Select(c => c.Name).ToList();
        foreach (var n in new[] { "mp4", "matroska", "webm", "mp3", "flac", "wav", "ogg" }) Assert.Contains(n, names);
        Assert.Equal("mp4", names[0]);
        var mp4 = f.Containers.First(c => c.Name == "mp4");
        Assert.Contains("libopenh264", mp4.Video);
        Assert.Contains("aac", mp4.Audio);
        Assert.Equal(".mp4", mp4.Exts[0]);
        var webm = f.Containers.First(c => c.Name == "webm");
        Assert.DoesNotContain("libopenh264", webm.Video);
        Assert.Contains("libvpx-vp9", webm.Video);
        Assert.DoesNotContain(f.Coders, c => c.Name.EndsWith("_mf", StringComparison.Ordinal));
        Assert.True(f.Coders.First(c => c.Name == "libsvtav1").Crf);
        // A cover is no video; two muxers of one name both offered.
        Assert.Empty(f.Containers.First(c => c.Name == "flac").Video);
        Assert.Empty(f.Containers.First(c => c.Name == "mp3").Video);
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Equal(".mka", f.Containers.First(c => c.Name == "matroska.mka").Exts[0]);
    }

    public static TheoryData<string, string?, string?, string, AVCodecID, AVCodecID> Targets => new()
    {
        { "mp4", "libopenh264", "aac", ".mp4", AVCodecID.AV_CODEC_ID_H264, AVCodecID.AV_CODEC_ID_AAC },
        { "matroska", "libvpx-vp9", "libopus", ".mkv", AVCodecID.AV_CODEC_ID_VP9, AVCodecID.AV_CODEC_ID_OPUS },
        { "webm", "libsvtav1", "libvorbis", ".webm", AVCodecID.AV_CODEC_ID_AV1, AVCodecID.AV_CODEC_ID_VORBIS },
        { "mp3", null, "libmp3lame", ".mp3", AVCodecID.AV_CODEC_ID_NONE, AVCodecID.AV_CODEC_ID_MP3 },
        { "flac", null, "flac", ".flac", AVCodecID.AV_CODEC_ID_NONE, AVCodecID.AV_CODEC_ID_FLAC },
        { "wav", null, "pcm_s16le", ".wav", AVCodecID.AV_CODEC_ID_NONE, AVCodecID.AV_CODEC_ID_PCM_S16LE },
        { "ipod", null, "aac", ".m4a", AVCodecID.AV_CODEC_ID_NONE, AVCodecID.AV_CODEC_ID_AAC },
        { "matroska.mka", null, "libopus", ".mka", AVCodecID.AV_CODEC_ID_NONE, AVCodecID.AV_CODEC_ID_OPUS },
    };

    [Theory, MemberData(nameof(Targets))]
    public void AClipIsWrittenAsAskedAndReadsBack(string container, string? video, string? sound, string ext, AVCodecID v, AVCodecID a)
    {
        var source = Clip("clip.mpg", "vob", AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_MP2, 720, 576);
        var dest = Path.Combine(folder, "out" + ext);

        var done = MediaConverting.Write(new Converting.Job(source, dest, false), new MediaConverting.How(new FileWriter.Settings
        {
            Container = container, VideoOn = video is not null, VideoCoder = video, SoundOn = true, SoundCoder = sound,
        }, false), null, default);

        Assert.Null(done.Error);
        var (codecs, seconds, size) = Read(dest);
        Assert.Equal(video is null ? [a] : new[] { v, a }, codecs);
        Assert.InRange(seconds, Seconds - 0.5, Seconds + 0.5);
        if (video is not null) Assert.Equal((720, 576), size);
        Assert.Equal(File.GetLastWriteTimeUtc(source), File.GetLastWriteTimeUtc(dest));
        Assert.Empty(Directory.GetFiles(folder, "~imostra-*"));
    }

    [Fact]
    public void APartIsWrittenSmallerAndWithoutSound()
    {
        var source = Clip("clip.avi", "avi", AVCodecID.AV_CODEC_ID_DVVIDEO, AVCodecID.AV_CODEC_ID_PCM_S16LE, 720, 576, aspect: (16, 15));
        var dest = Path.Combine(folder, "part.mp4");

        var done = MediaConverting.Write(new Converting.Job(source, dest, false), new MediaConverting.How(new FileWriter.Settings
        {
            Container = "mp4", VideoOn = true, VideoCoder = "libopenh264", SoundOn = false, LongSide = 384, From = 3, To = 7,
        }, false), null, default);

        Assert.Null(done.Error);
        var (codecs, seconds, size) = Read(dest);
        Assert.Equal([AVCodecID.AV_CODEC_ID_H264], codecs);
        Assert.True(seconds >= 4 - 1.0 / Rate && seconds <= 4 + 1.0 / Rate, $"{seconds}: {Frames(dest)}");
        Assert.Equal((384, 288), size);   // 768 x 576 shown
    }

    [Fact]
    public void StreamsThatFitAreCopiedAsTheyAre()
    {
        var source = Clip("clip.mpg", "vob", AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_MP2, 720, 576);
        var dest = Path.Combine(folder, "copy.mkv");

        var done = MediaConverting.Write(new Converting.Job(source, dest, false), new MediaConverting.How(new FileWriter.Settings
        {
            Container = "matroska", VideoOn = true, VideoCoder = "copy", SoundOn = true, SoundCoder = "copy",
        }, false), null, default);

        Assert.Null(done.Error);
        var (codecs, seconds, _) = Read(dest);
        Assert.Equal([AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_MP2], codecs);
        Assert.InRange(seconds, Seconds - 0.5, Seconds + 0.5);
    }

    [Theory, InlineData(1), InlineData(3)]
    public void ASoundTrackIsTakenByItsNumberAndTheMainOneWhenThereIsNoSuch(int track)
    {
        var source = Clip("clip.mpg", "vob", AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_MP2, 720, 576);
        var dest = Path.Combine(folder, $"track{track}.mp3");

        var done = MediaConverting.Write(new Converting.Job(source, dest, false), new MediaConverting.How(new FileWriter.Settings
        {
            Container = "mp3", VideoOn = false, SoundOn = true, SoundCoder = "libmp3lame", Track = track,
        }, false), null, default);

        Assert.Null(done.Error);
        Assert.Equal([AVCodecID.AV_CODEC_ID_MP3], Read(dest).Codecs);
    }

    [Fact]
    public void StoppedLeavesNoFile()
    {
        var source = Clip("clip.mpg", "vob", AVCodecID.AV_CODEC_ID_MPEG2VIDEO, AVCodecID.AV_CODEC_ID_MP2, 720, 576);
        var dest = Path.Combine(folder, "stopped.mp4");
        using var stop = new CancellationTokenSource();

        var done = MediaConverting.Write(new Converting.Job(source, dest, false), new MediaConverting.How(new FileWriter.Settings
        {
            Container = "mp4", VideoOn = true, VideoCoder = "libopenh264", SoundOn = true, SoundCoder = "aac",
        }, false), p => { if (p > 0.3) stop.Cancel(); }, stop.Token);

        Assert.StartsWith("stopped", done.Error);
        Assert.False(File.Exists(dest));
        Assert.Empty(Directory.GetFiles(folder, "~imostra-*"));
    }

    static string Frames(string path)
    {
        using var input = Input.Of(File.OpenRead(path), Path.GetFileName(path));
        var f = input.Format;
        var p = av_packet_alloc();
        var pts = new List<long>();
        while (av_read_frame(f, p) >= 0) { pts.Add(p->pts); av_packet_unref(p); }
        av_packet_free(&p);
        var tb = f->streams[0]->time_base;
        return $"{pts.Count} frames, tb {tb.num}/{tb.den}, first {string.Join(",", pts.Take(3))}, last {string.Join(",", pts.TakeLast(3))}, start {f->start_time}, stream duration {f->streams[0]->duration}";
    }

    // A written file's streams' codecs (picture first), its length in seconds and its picture's size.
    static (AVCodecID[] Codecs, double Seconds, (int, int) Size) Read(string path)
    {
        using var input = Input.Of(File.OpenRead(path), Path.GetFileName(path));
        var f = input.Format;
        var codecs = new List<AVCodecID>();
        (int, int) size = default;
        for (var i = 0; i < (int)f->nb_streams; i++)
        {
            var p = f->streams[i]->codecpar;
            codecs.Add(p->codec_id);
            if (p->codec_type == AVMediaType.AVMEDIA_TYPE_VIDEO) size = (p->width, p->height);
        }
        return ([.. codecs.OrderBy(c => avcodec_get_type(c) == AVMediaType.AVMEDIA_TYPE_VIDEO ? 0 : 1)], f->duration / (double)AV_TIME_BASE, size);
    }
}
