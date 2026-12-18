using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Imostra.Media;

namespace Imostra.Tests;

// The media store (docs/plans/01-PLAN-foundation.md 3.7 - 3.9, 3.11). One class: Library is static, so these run one
// after another.
[Collection("Library")]
public class MediaStoreTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "imostra-media-" + Guid.NewGuid().ToString("N"));
    string Data => Path.Combine(dir, "data");
    string Pics => Path.Combine(dir, "pics");

    public MediaStoreTests()
    {
        Directory.CreateDirectory(Pics);
        Configure("central");
    }

    void Configure(string mode, double goneDays = 14, double storeMB = 1024)
    {
        Library.Close();
        Library.Configure(Data, new JsonObject { ["mediaStore"] = mode, ["mediaGoneDays"] = goneDays, ["mediaStoreMB"] = storeMB });
    }

    public void Dispose()
    {
        Library.Close();
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(dir, true);
    }

    string Picture(string name, int width = 640, int height = 480, string? folder = null)
    {
        var path = Path.Combine(folder ?? Pics, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var b = new Bitmap(width, height);
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(Color.SteelBlue);
            g.FillEllipse(Brushes.Orange, width / 4, height / 4, width / 2, height / 2);
            g.DrawString(name, SystemFonts.DefaultFont, Brushes.White, 4, 4);
        }
        b.Save(path, ImageFormat.Jpeg);
        return path;
    }

    static Task<MediaStore.Thumb?> Thumb(string path, int px = 192) => Frame.Shell.StaWorker.Once("t", () => Library.Thumb(path, px));

    static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    [Fact]
    public async Task AFileIsReadOnceAndFoundAgainWithoutReadingIt()
    {
        var path = Picture("a.jpg");
        var reads = Library.Reads;
        var first = await Thumb(path);
        Assert.NotNull(first?.Data);
        Assert.Equal(reads + 1, Library.Reads);
        Assert.True(Writer.Flush());
        Library.LowMemory();   // not from memory: from the store
        var again = await Thumb(path);
        Assert.Equal(first!.Data, again?.Data);
        Assert.Equal(reads + 1, Library.Reads);
        Assert.True(File.Exists(Library.CentralFile(Data)));
    }

    [Fact]
    public async Task AChangedFileIsReadAgain()
    {
        var path = Picture("b.jpg");
        await Thumb(path);
        Writer.Flush();
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        var reads = Library.Reads;
        await Thumb(path);
        Assert.Equal(reads + 1, Library.Reads);
    }

    [Fact]
    public async Task ARenameReportedByTheWatcherMovesTheEntry()
    {
        var path = Picture("c.jpg");
        await Thumb(path);
        Writer.Flush();
        var to = Path.Combine(Pics, "c2.jpg");
        File.Move(path, to);
        Library.Renamed(path, to);
        Writer.Flush();
        var reads = Library.Reads;
        Library.LowMemory();
        await Thumb(to);
        Assert.Equal(reads, Library.Reads);
        Assert.Null(Library.Central.Find(path));
    }

    [Fact]
    public async Task AFileMovedOutOfSightIsFoundByItsFingerprint()
    {
        var path = Picture("d.jpg");
        await Thumb(path);
        Writer.Flush();
        var other = Path.Combine(dir, "elsewhere");
        Directory.CreateDirectory(other);
        var to = Path.Combine(other, "renamed.jpg");
        File.Move(path, to);   // not told
        Library.LowMemory();
        var reads = Library.Reads;
        Assert.NotNull((await Thumb(to))?.Data);
        Assert.Equal(reads, Library.Reads);
        Writer.Flush();
        Assert.NotNull(Library.Central.Find(to));
        Assert.Null(Library.Central.Find(path));
    }

    [Fact]
    public async Task GoneEntriesAreDroppedAfterTheGraceTime()
    {
        var path = Picture("e.jpg");
        await Thumb(path);
        Writer.Flush();
        Library.Deleted(path);
        Writer.Flush();
        Assert.NotNull(Library.Central.Find(path)?.Gone);
        Library.Central.Batch(s => Assert.Equal(0, s.DropGone(TimeSpan.FromDays(1))));   // within the grace time: kept
        Library.Central.Batch(s => Assert.Equal(1, s.DropGone(TimeSpan.FromMilliseconds(-1))));
        Assert.Null(Library.Central.Find(path));
    }

    [Fact]
    public async Task TheCentralStoreIsTrimmedToItsSizeLongestUnusedFirst()
    {
        var paths = Enumerable.Range(0, 12).Select(i => Picture($"t{i}.jpg", 1200, 900)).ToList();
        foreach (var p in paths) await Thumb(p, 384);
        Writer.Flush();
        var before = Library.Central.Size();
        await Task.Delay(20);
        Library.Central.Batch(s => s.Touch(s.Find(paths[0])!.Id));   // the first used last
        Library.Central.Trim(before / 2);
        Assert.True(Library.Central.Size() <= before / 2);
        Assert.NotNull(Library.Central.Find(paths[0]));
        Assert.Null(Library.Central.Find(paths[1]));
    }

    [Fact]
    public async Task InEachFolderTheStoreIsNextToTheImages()
    {
        Configure("folder");
        var path = Picture("f.jpg");
        await Thumb(path);
        Writer.Flush();
        var own = Path.Combine(Pics, MediaStore.FolderFile);
        Assert.True(File.Exists(own));
        Assert.True(File.GetAttributes(own).HasFlag(FileAttributes.Hidden));
        using (var s = MediaStore.OpenFolder(Pics, false, false)!) Assert.Equal("f.jpg", s.Find(path)!.Path);   // its name only
        Assert.False(File.Exists(Path.Combine(Pics, MediaStore.FolderFile + "-wal")));   // never WAL
    }

    [Fact]
    public async Task AFolderStoreThatCannotBeWrittenFallsBackToTheCentralOne()
    {
        Configure("folder");
        var path = Picture("g.jpg");
        await Thumb(path);
        Writer.Flush();
        Configure("folder");
        var own = Path.Combine(Pics, MediaStore.FolderFile);
        File.SetAttributes(own, File.GetAttributes(own) | FileAttributes.ReadOnly);
        var before = Hash(own);
        var second = Picture("g2.jpg");
        var reads = Library.Reads;
        await Thumb(path);   // read from the folder's store, read-only
        Assert.Equal(reads, Library.Reads);
        await Thumb(second);
        Writer.Flush();
        Assert.Equal(before, Hash(own));
        Assert.NotNull(Library.Central.Find(second));
        Assert.Equal(1, Library.FellBack);
    }

    [Fact]
    public async Task ALeftoverFolderStoreIsReadWithCentralSetAndCopiedNotTouched()
    {
        Configure("folder");
        var path = Picture("h.jpg");
        await Thumb(path);
        Writer.Flush();
        Configure("central");
        var own = Path.Combine(Pics, MediaStore.FolderFile);
        var (hash, date) = (Hash(own), File.GetLastWriteTimeUtc(own));
        var reads = Library.Reads;
        Assert.NotNull((await Thumb(path))?.Data);
        Assert.Equal(reads, Library.Reads);
        Writer.Flush();
        Library.Close();
        Assert.Equal(hash, Hash(own));
        Assert.Equal(date, File.GetLastWriteTimeUtc(own));
        Configure("central");
        Assert.NotNull(Library.Central.Find(path));   // all data goes to the central store
    }

    [Fact]
    public async Task AStaleEntryInALeftoverStoreIsPassedOver()
    {
        Configure("folder");
        var path = Picture("i.jpg");
        await Thumb(path);
        Writer.Flush();
        Configure("central");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        var reads = Library.Reads;
        await Thumb(path);
        Assert.Equal(reads + 1, Library.Reads);
    }

    [Fact]
    public async Task PropertyValuesAreKeptAValueMissingToo()
    {
        var path = Picture("j.jpg");
        string[] names = ["System.Image.HorizontalSize", "System.Photo.CameraModel"];
        var reads = Library.Reads;
        var first = await Frame.Shell.StaWorker.Once("p", () => Library.Props([path], names));
        Assert.Equal(reads + 1, Library.Reads);
        Writer.Flush();
        Library.LowMemory();
        var again = await Frame.Shell.StaWorker.Once("p", () => Library.Props([path], names));
        Assert.Equal(reads + 1, Library.Reads);
        Assert.Equal(first.ToJsonString(), again.ToJsonString());
        Assert.Equal("640", first[path]!["System.Image.HorizontalSize"]![1]!.ToString());
    }

    [Fact]
    public async Task ValuesLearnedElsewhereAreNotReadAgainOnlyWhatIsMissing()
    {
        // A title the file does not have, learned (as the information panel's read gives it): Props answers it from
        // what is kept, and reads from the file only the name not learned.
        var path = Picture("learn.jpg");
        Library.Learn(path, new Dictionary<string, (string?, double?, bool)> { ["System.Title"] = ("Learned", null, false) });
        Writer.Flush();
        Library.LowMemory();
        string[] names = ["System.Title", "System.Image.HorizontalSize"];
        var got = await Frame.Shell.StaWorker.Once("p", () => Library.Props([path], names));
        Assert.Equal("Learned", got[path]!["System.Title"]![0]!.ToString());
        Assert.Equal("640", got[path]!["System.Image.HorizontalSize"]![1]!.ToString());
        // Both kept now: asked again, nothing is read.
        var reads = Library.Reads;
        var again = await Frame.Shell.StaWorker.Once("p", () => Library.Props([path], names));
        Assert.Equal(reads, Library.Reads);
        Assert.Equal(got.ToJsonString(), again.ToJsonString());
    }

    [Fact]
    public async Task TheInformationPanelsReadIsKept()
    {
        var path = Picture("panel.jpg");
        await InfoEdit.ReadMany([path], sidecars: false);
        Writer.Flush();
        Library.LowMemory();
        var reads = Library.Reads;
        var got = await Frame.Shell.StaWorker.Once("p", () => Library.Props([path], ["System.Image.HorizontalSize"]));
        Assert.Equal(reads, Library.Reads);
        Assert.Equal("640", got[path]!["System.Image.HorizontalSize"]![1]!.ToString());
    }

    [Fact]
    public void TheMemoryCacheLetsGoOfTheLeastRecentlyUsedFirst()
    {
        var lru = new Lru<string, byte[]>(b => b.Length) { Budget = 300 };
        lru.Put("a", new byte[100]);
        lru.Put("b", new byte[100]);
        lru.Put("c", new byte[100]);
        Assert.NotNull(lru.Get("a"));   // a used: b is now the oldest
        lru.Put("d", new byte[100]);
        Assert.Null(lru.Get("b"));
        Assert.NotNull(lru.Get("a"));
        Assert.Equal(300, lru.Bytes);
    }
}

// The types Imostra shows (plan 01 3.5), from the codecs present.
public class MediaTypesTests
{
    [Fact]
    public void TheCommonTypesAreThere()
    {
        Assert.Equal(MediaTypes.Kind.Image, MediaTypes.Of("a.jpg"));
        Assert.Equal(MediaTypes.Kind.Image, MediaTypes.Of("a.PNG"));
        Assert.Equal(MediaTypes.Kind.Image, MediaTypes.Of("a.gif"));
        Assert.Equal(MediaTypes.Kind.Video, MediaTypes.Of("a.mp4"));
        Assert.Equal(MediaTypes.Kind.None, MediaTypes.Of("a.txt"));
        Assert.Equal(MediaTypes.Kind.Audio, MediaTypes.Of("a.mp3"));   // music (docs/plans/executed/22-PLAN-media-server.md 3.5)
    }

    [Fact]
    public void ARawWithoutACodecIsNotShown()
    {
        var map = MediaTypes.From([".jpg", "png"], [".mp4", ".mp3"]);
        Assert.Equal(MediaTypes.Kind.Image, map[".png"]);
        Assert.False(map.ContainsKey(".nef"));
        Assert.Equal(MediaTypes.Kind.Audio, map[".mp3"]);   // music, not a video (plan 22 3.5)
        Assert.Equal(MediaTypes.Kind.Raw, MediaTypes.From([".nef"], [])[".nef"]);
        Assert.True(map.ContainsKey(".gif"));
    }
}

// Thumbnails and files by URL (plan 01 3.10).
public class MediaServerTests
{
    [Fact]
    public void AThumbnailUrlNamesItsFileAndSize()
    {
        var path = @"D:\Photos\Summer 2025\a&b #1.jpg";
        var uri = new Uri(MediaServer.ThumbUrl(path, 192));
        var (kind, query) = MediaServer.Parse(uri);
        Assert.Equal("thumb", kind);
        Assert.Equal(path, query["p"]);
        Assert.Equal("192", query["s"]);
    }
}
