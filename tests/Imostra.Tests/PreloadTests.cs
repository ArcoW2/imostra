using System.Text.Json.Nodes;
using Imostra.Media;

namespace Imostra.Tests;

// Pictures read ahead (docs/plans/executed/07-PLAN-preload.md 3.2, 3.3, 3.7): the order in which room is made, and the order
// in which a folder is read.
public class PreloadCacheTests
{
    const string Active = @"C:\pics\active", Other = @"C:\pics\other", Old = @"C:\pics\old", Older = @"C:\pics\older";

    // The active pane's folder rank 0, another pane's 1; Old and Older shown by no pane.
    static readonly Dictionary<string, int> Ranks = new(StringComparer.OrdinalIgnoreCase) { [Active] = 0, [Other] = 1 };

    static PreloadCache.Pic Pic(string folder, string name, int size = 10) =>
        new() { Path = Path.Combine(folder, name), Data = new byte[size], Type = "image/jpeg" };

    static PreloadCache Filled(long budget, params PreloadCache.Pic[] pics)
    {
        var c = new PreloadCache { Budget = budget };
        foreach (var p in pics) Assert.True(c.Put(p, Ranks));
        return c;
    }

    [Fact]
    public void FoldersNoPaneShowsGoFirstTheOneUsedLongestAgoFirst()
    {
        var c = Filled(40, Pic(Older, "a"), Pic(Old, "a"), Pic(Other, "a"), Pic(Active, "a"));
        c.Use(Old);   // Old used after Older
        Assert.True(c.Put(Pic(Active, "b"), Ranks));
        Assert.False(c.Has(Path.Combine(Older, "a")));
        Assert.True(c.Has(Path.Combine(Old, "a")));
        Assert.True(c.Put(Pic(Active, "c"), Ranks));
        Assert.False(c.Has(Path.Combine(Old, "a")));
        Assert.True(c.Has(Path.Combine(Other, "a")));
    }

    [Fact]
    public void AnotherPanesFolderGoesSeenFirstThenUnseen()
    {
        var c = Filled(30, Pic(Other, "unseen"), Pic(Other, "seen"), Pic(Active, "a"));
        c.Seen(Path.Combine(Other, "seen"));
        Assert.True(c.Put(Pic(Active, "b"), Ranks));
        Assert.False(c.Has(Path.Combine(Other, "seen")));
        Assert.True(c.Has(Path.Combine(Other, "unseen")));
        Assert.True(c.Put(Pic(Active, "c"), Ranks));
        Assert.False(c.Has(Path.Combine(Other, "unseen")));
    }

    [Fact]
    public void TheActiveFolderLosesOnlyItsSeenPicturesSeenLongestAgoFirst()
    {
        var c = Filled(30, Pic(Active, "1"), Pic(Active, "2"), Pic(Active, "3"));
        c.Seen(Path.Combine(Active, "2"));
        c.Seen(Path.Combine(Active, "1"));
        Assert.True(c.Put(Pic(Active, "4"), Ranks));
        Assert.False(c.Has(Path.Combine(Active, "2")));
        Assert.True(c.Put(Pic(Active, "5"), Ranks));
        Assert.False(c.Has(Path.Combine(Active, "1")));
        // Only unseen pictures left: no room, nothing pushed out.
        Assert.False(c.CanFit(10, Active, Ranks));
        Assert.False(c.Put(Pic(Active, "6"), Ranks));
        Assert.Equal(3, c.Count);
    }

    [Fact]
    public void ALowerFolderNeverPushesOutAHigherOne()
    {
        var c = Filled(20, Pic(Active, "a"), Pic(Active, "b"));
        c.Seen(Path.Combine(Active, "a"));
        Assert.False(c.Put(Pic(Other, "x"), Ranks));
        Assert.False(c.Put(Pic(Old, "x"), Ranks));
        Assert.Equal(2, c.Count);
    }

    [Fact]
    public void APictureLargerThanTheBudgetIsNotKept()
    {
        var c = new PreloadCache { Budget = 5 };
        Assert.False(c.Put(Pic(Active, "big"), Ranks));
        Assert.Equal(0, c.Used);
    }

    [Fact]
    public void LowMemoryKeepsTheActiveFoldersUnseenPictures()
    {
        var c = Filled(100, Pic(Active, "unseen"), Pic(Active, "seen"), Pic(Other, "a"), Pic(Old, "a"));
        c.Seen(Path.Combine(Active, "seen"));
        c.LetGo(Active);
        Assert.Equal(1, c.Count);
        Assert.True(c.Has(Path.Combine(Active, "unseen")));
        Assert.Equal(10, c.Used);
    }

    [Fact]
    public void AFolderIsReadFromItsFocusOutward()
    {
        string[] ids = ["a", "b", "c", "d", "e"];
        Assert.Equal(["c", "d", "b", "e", "a"], Preload.Outward(ids, "C").ToArray());
        Assert.Equal(["a", "b", "c", "d", "e"], Preload.Outward(ids, null).ToArray());
        Assert.Equal(["e", "d", "c", "b", "a"], Preload.Outward(ids, "e").ToArray());
        Assert.Empty(Preload.Outward([], "x"));
    }
}

// The panes' state and serving (static: one after another with the media store's tests).
[Collection("Library")]
public class PreloadTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "imostra-preload-" + Guid.NewGuid().ToString("N"));

    public PreloadTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        Preload.Panes(null, []);
        Preload.Cache.Clear();
        Directory.Delete(dir, true);
    }

    [Fact]
    public void TheActivePanesFolderRanksFirstAndATreeActiveKeepsTheOrder()
    {
        Preload.Configure(new JsonObject { ["preloadMB"] = 0.0 });   // no reading in this test
        Preload.Pane("p2", @"C:\a", [], null);
        Preload.Pane("p5", @"C:\b", [], null);
        Preload.Panes("p5", ["p2", "p5"]);
        Assert.Equal(0, Preload.Ranks()[@"C:\b"]);
        Assert.Equal(1, Preload.Ranks()[@"C:\a"]);
        Preload.Panes("p1", ["p2", "p5"]);   // the folders pane active: the last list pane stays first
        Assert.Equal(0, Preload.Ranks()[@"C:\b"]);
        Preload.Panes("p2", ["p2"]);         // p5 closed
        Assert.Equal([@"C:\a"], Preload.Ranks().Keys);
    }

    [Fact]
    public void AFileChangedSinceItWasReadIsNotServed()
    {
        Preload.Configure(new JsonObject { ["preloadMB"] = 0.0 });
        Preload.Cache.Budget = 1024;
        var path = Path.Combine(dir, "a.jpg");
        File.WriteAllBytes(path, [1, 2, 3]);
        var info = new FileInfo(path);
        Assert.True(Preload.Cache.Put(new PreloadCache.Pic { Path = path, Data = [1, 2, 3], Type = "image/jpeg", Length = info.Length,
            Changed = info.LastWriteTimeUtc.Ticks }, new Dictionary<string, int>()));
        Assert.NotNull(Preload.TryGet(path, 0));
        Assert.Null(Preload.TryGet(path, 1920));   // made at another side: not this one
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        Assert.Null(Preload.TryGet(path, 0));
        Assert.False(Preload.Cache.Has(path));
    }
}
