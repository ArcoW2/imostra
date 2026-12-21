using System.Collections.Concurrent;
using Microsoft.Win32.SafeHandles;

namespace Imostra.Media.Disc;

/// <summary>
/// Disc images (`.iso`) as containers (docs/plans/executed/27-PLAN-iso-and-dvd.md 3.1, 3.2): read by Imostra's own reader
/// (DiscImage), not by 7-Zip, so a file inside is a stretch of the image read in place. Foldex's archives
/// (Frame/Shell/Archives.cs, marked Imostra) list and extract an image through here; a video inside is read by
/// range (OpenRead). An image is read once while it is unchanged; a few are kept.
/// </summary>
static class DiscImages
{
    /// <summary>Whether files of this extension are disc images read here.</summary>
    public static bool Opens(string extension) => extension.Equals(".iso", StringComparison.OrdinalIgnoreCase);

    // The images read, by path, with the file's time when read: a few [chosen, not measured].
    const int Kept = 8;
    static readonly ConcurrentDictionary<string, (DateTime Stamp, DiscImage Image)> images = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The image at `path` read (its tree, not its files); null when it is no image Imostra reads. Off the
    /// window's thread: it reads the disk or a share.</summary>
    public static DiscImage? Of(string path)
    {
        DateTime stamp;
        try { stamp = File.GetLastWriteTimeUtc(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        if (images.TryGetValue(path, out var known) && known.Stamp == stamp) return known.Image;
        DiscImage? image;
        try
        {
            var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, FileOptions.Asynchronous);
            var length = RandomAccess.GetLength(handle);
            image = DiscImage.Open(Reader(handle), length).GetAwaiter().GetResult();
            if (image is null) { handle.Dispose(); return null; }
            // The handle stays open with the image: its files are read from it (OpenRead).
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
        if (images.Count >= Kept) images.Clear();
        images[path] = (stamp, image);
        return image;
    }

    // Reads of an open file by position.
    static Func<long, int, Task<byte[]>> Reader(SafeFileHandle handle) => async (at, count) =>
    {
        var b = new byte[count];
        var got = 0;
        while (got < count)
        {
            var n = await RandomAccess.ReadAsync(handle, b.AsMemory(got), at + got);
            if (n == 0) break;
            got += n;
        }
        return got == count ? b : b[..got];
    };

    /// <summary>Every item in the image, as Foldex's archive listing takes them (folders too).</summary>
    public static List<Frame.Shell.SevenZip.Item>? Items(string path) =>
        Of(path)?.All.Select(e => new Frame.Shell.SevenZip.Item(e.Path, e.Folder, (ulong)Math.Max(0, e.Size), e.Modified)).ToList();

    /// <summary>A file inside the image copied to `target`; false when it is not there or could not be read.</summary>
    public static bool Extract(string path, string inside, string target)
    {
        if (Of(path) is not { } image || image.Find(inside) is not { Folder: false } entry) return false;
        try
        {
            using var from = image.OpenRead(entry);
            using var to = File.Create(target);
            from.CopyTo(to, 1 << 20);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A file inside an image (`D:\x\a.iso\VIDEO_TS\VTS_01_1.VOB`) as a seekable stream read in place; null
    /// for a path that is no file inside an image.</summary>
    public static Stream? OpenRead(string item)
    {
        if (Split(item) is not var (image, inside) || Of(image) is not { } disc || disc.Find(inside) is not { Folder: false } entry) return null;
        return disc.OpenRead(entry);
    }

    /// <summary>The image and the path inside it of an item inside an image; null for others. Only the parts with an
    /// image's extension are looked at on disk.</summary>
    public static (string Image, string Inside)? Split(string item)
    {
        if (!Path.IsPathFullyQualified(item)) return null;
        var path = item.TrimEnd('\\');
        for (var end = path.LastIndexOf('\\'); end > 2; end = path.LastIndexOf('\\', end - 1))
        {
            var part = path[..end];
            if (Opens(Path.GetExtension(part)) && File.Exists(part)) return (part, path[(end + 1)..]);
        }
        return null;
    }
}
