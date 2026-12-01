// From Foldex tests/Foldex.Tests/ScrapTests.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Text.Json;
using System.Text.Json.Nodes;
using Imostra.Frame.Shell;

namespace Imostra.Tests;

// Search and scrap (docs/plans/executed/06-PLAN-search-and-scrap.md): the host's search and entries, and web/scraps.js and
// web/panes.js under Jint.
public class ScrapTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "imostra-scrap-" + Guid.NewGuid().ToString("N"));

    public ScrapTests()
    {
        foreach (var f in new[] { @"a\one.txt", @"a\two.md", @"b\three.txt", @"b\sub\bru.txt", @"b\sub\brunch.log", @"c\brown.txt" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, f))!);
            File.WriteAllText(Path.Combine(dir, f), "x");
        }
    }

    public void Dispose() => Directory.Delete(dir, true);

    [Fact]
    public async Task EntriesAreGivenForItemsThereAndLeftOutForItemsGone()
    {
        var entries = await StaWorker.Once("t", () => ShellListing.Entries([Path.Combine(dir, @"a\one.txt"), Path.Combine(dir, "b"), Path.Combine(dir, "gone.txt")]));
        Assert.Equal(["one.txt", "b"], entries.Select(e => e!["name"]!.GetValue<string>()));
        Assert.Equal(Path.Combine(dir, "a"), entries[0]!["path"]!.GetValue<string>());
        Assert.True(entries[1]!["folder"]!.GetValue<bool>());
    }

    // ---------- web/scraps.js, web/panes.js, web/docks.js ----------

    static readonly string Web = AppHost.FindProjectFolder(AppContext.BaseDirectory, Path.Combine("web", "frame"))!;

    static JsonElement Js(string expr)
    {
        var engine = new Jint.Engine();
        foreach (var f in new[] { "panes.js", "docks.js", "filters.js", "scraps.js" }) engine.Execute(File.ReadAllText(Path.Combine(Web, f)));
        return JsonDocument.Parse(engine.Evaluate($"JSON.stringify({expr})").ToString()).RootElement;
    }

    [Fact]
    public void ItemsAreAddedOnceInTheScrapsOrder()
    {
        var r = Js("""
            scrapMerge([{ id: 'C:\\b.txt' }], [{ id: 'C:\\A.txt' }, { id: 'c:\\B.TXT' }, { id: 'C:\\c.txt' }, { id: 'C:\\a.txt' }],
              (x, y) => x.id.toLowerCase() < y.id.toLowerCase() ? -1 : 1).map(x => x.id)
            """);
        Assert.Equal("""["C:\\A.txt","C:\\b.txt","C:\\c.txt"]""", r.GetRawText());
    }

    [Fact]
    public void EntriesFollowAMoveOfThemselvesOrOfAFolderAboveThem()
    {
        var r = Js("""scrapFollow(['C:\\x\\a.txt', 'C:\\x\\sub\\b.txt', 'C:\\y\\c.txt'], [['C:\\x\\a.txt', 'D:\\a.txt'], ['c:\\X\\sub', 'D:\\moved']])""");
        Assert.Equal("""["D:\\a.txt","D:\\moved\\b.txt","C:\\y\\c.txt"]""", r.GetRawText());
    }

    [Fact]
    public void NamesAreUniqueAndANewScrapTakesTheFirstFreeNumber()
    {
        var r = Js("[scrapName('bru', ['Bru', 'bru (2)']), scrapName('x', ['bru']), newScrapName(['Scrap 1', 'scrap 3'])]");
        Assert.Equal("""["bru (3)","x","Scrap 2"]""", r.GetRawText());
    }

    [Fact]
    public void ItemsOfOneFolderGetExplorersMenu()
    {
        var r = Js("""[oneFolder(['C:\\x\\a', 'c:\\X\\b']), oneFolder(['C:\\x\\a', 'C:\\y\\b']), oneFolder([]), folderOf('C:\\a.txt'), folderOf('C:\\x\\')]""");
        Assert.Equal("""[true,false,false,"C:\\","C:\\"]""", r.GetRawText());
    }

    [Fact]
    public void AfterARestartAScrapInThePanesGoesADockedOrPinnedOneStays()
    {
        var r = Js("""
            (() => {
              const l = new Layout(), d = new Docks();
              const tree = l.add({ kind: 'tree' }), mini = l.add({ kind: 'scrap' }), found = l.add({ kind: 'scrap' }), kept = l.add({ kind: 'scrap' });
              l.pane(kept).pinned = true;
              d.add(tree, { area: 'left' }); d.add(mini, { area: 'right' }); d.add(found, { area: 'center' }); d.add(kept, { area: 'center' });
              return scrapsAfterRestart([...l.panes.values()], id => d.areaOf(id));
            })()
            """);
        Assert.Equal("""{"remove":["p3"],"empty":["p2","p4"]}""", r.GetRawText());
    }

    [Fact]
    public void AScrapIsAParentButNeverAChildAndItsChildGoesItsOwnWay()
    {
        var r = Js("""
            (() => {
              const l = new Layout();
              const s = l.add({ kind: 'scrap' }), list = l.add({ kind: 'list' }), child = l.add({ source: s });
              const shown = l.focus(s, { id: 'C:\\x', folder: true });
              return [l.connect(s, list), l.pane(s).source, shown, l.ownWay(child), l.historyPane(child) === child,
                l.execute(child, { id: 'C:\\x\\y', folder: true }).reveal];
            })()
            """);
        Assert.Equal("""[false,null,[{"pane":"p3","location":"C:\\x"}],true,true,{"pane":"p3","item":"C:\\x\\y"}]""", r.GetRawText());
    }
}
