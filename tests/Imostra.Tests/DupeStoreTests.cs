using System.Text.Json.Nodes;
using ImageMagick;
using Imostra.Media;

namespace Imostra.Tests;

// The duplicate engine's fingerprints kept in the media store (docs/plans/20-PLAN-duplicate-engine.md 3.3), and the
// level and shots per folder (3.10, 3.15). Library is static: in its collection.
[Collection("Library")]
public class DupeStoreTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "imostra-dupestore-" + Guid.NewGuid().ToString("N"));
    string Data => Path.Combine(dir, "data");
    string Pics => Path.Combine(dir, "pics");

    public DupeStoreTests()
    {
        Directory.CreateDirectory(Pics);
        Library.Close();
        Library.Configure(Data, new JsonObject { ["mediaStore"] = "central" });
    }

    public void Dispose()
    {
        Library.Close();
        DupeFolders.ForgetSession();
        try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    string Picture(string name, string colour = "red")
    {
        var path = Path.Combine(Pics, name);
        using var image = new MagickImage("gradient:" + colour + "-blue", 120, 80);
        image.Write(path);
        return path;
    }

    [Fact]
    public void AFingerprintIsKeptAndMadeAgainWhenTheFileChanges()
    {
        var path = Picture("a.png");
        var made = DupePrints.Of(path)!;
        Writer.Flush();
        var info = new FileInfo(path);
        var known = Library.Known(path, info.Length, Library.Stamp(path, info.LastWriteTimeUtc.Ticks));
        Assert.NotNull(known);
        var kept = DupePrints.Read(known.Value.Store.GetPrint(known.Value.Entry.Id)!)!;
        Assert.Equal(made.PHash, kept.PHash);

        // The pixel hash, once taken, kept with it.
        var px = DupePrints.Pixels(path, made, Lie.None);
        Writer.Flush();
        Assert.Equal(px, DupePrints.Read(known.Value.Store.GetPrint(known.Value.Entry.Id)!)!.Pixels);

        // Changed: made again.
        Picture("a.png", "green");
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
        Assert.NotEqual(made.Bytes, DupePrints.Of(path)!.Bytes);
    }

    [Fact]
    public void TheLevelPerFolderSessionAndDefault()
    {
        var top = Directory.CreateDirectory(Path.Combine(Pics, "top")).FullName;
        var sub = Directory.CreateDirectory(Path.Combine(top, "sub")).FullName;
        var own = Directory.CreateDirectory(Path.Combine(sub, "own")).FullName;
        DupeFolders.Configure(new JsonObject { ["dupeLevel"] = 70 });
        Assert.Equal(70, DupeFolders.Level(sub).Level);
        Assert.Equal("default", DupeFolders.Level(sub).From);

        DupeFolders.Keep(top, new DupeFolders.Setting(80, new DupeChecks(SameCamera: true)));
        DupeFolders.Keep(own, new DupeFolders.Setting(60, DupeChecks.None));
        Assert.Equal(80, DupeFolders.Level(sub).Level);                // inherited
        Assert.True(DupeFolders.Level(sub).Checks.SameCamera);
        Assert.Equal(60, DupeFolders.Level(own).Level);                // its own kept

        DupeFolders.ForSession(sub, new DupeFolders.Setting(50, DupeChecks.None));
        Assert.Equal((50.0, "session"), (DupeFolders.Level(sub).Level, DupeFolders.Level(sub).From));
        DupeFolders.ForgetSession();                                   // a restart
        Assert.Equal(80, DupeFolders.Level(sub).Level);

        // Kept in the store: there after the store is opened again.
        Library.Close();
        Library.Configure(Data, new JsonObject { ["mediaStore"] = "central", ["dupeLevel"] = 70 });
        Assert.Equal(80, DupeFolders.Level(sub).Level);
        DupeFolders.Keep(top, null);                                   // back to default
        Assert.Equal(70, DupeFolders.Level(sub).Level);
    }

    [Fact]
    public void AFoldersShotsInheritedAndTheDefault()
    {
        var top = Directory.CreateDirectory(Path.Combine(Pics, "trip")).FullName;
        var sub = Directory.CreateDirectory(Path.Combine(top, "day1")).FullName;
        DupeShots.Configure(new JsonObject { ["rawKeep"] = "raw" });
        Assert.Equal((DupeShots.Layout.Mixed, DupeShots.Keep.Raw), (DupeFolders.Shots(sub).Layout, DupeFolders.Shots(sub).Keep));
        DupeFolders.KeepShots(top, new DupeShots.Choice(DupeShots.Layout.Subfolder, DupeShots.Keep.Picture, ".RAW"));
        var inherited = DupeFolders.Shots(sub);
        Assert.Equal((DupeShots.Layout.Subfolder, DupeShots.Keep.Picture, ".RAW"), (inherited.Layout, inherited.Keep, inherited.Subfolder));
        DupeFolders.KeepShots(top, null);
        Assert.Equal(DupeShots.Keep.Raw, DupeFolders.Shots(sub).Keep);
        DupeShots.Configure(null);
    }
}
