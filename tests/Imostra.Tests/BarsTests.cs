// From Foldex tests/Foldex.Tests/BarsTests.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Text.Json;

namespace Imostra.Tests;

// Imostra: the bars removed (docs/plans/executed/05-PLAN-frame-trim.md 3.2); what stays of web/bars.js (under Jint) is a path's
// parts for a pane's head.
public class BarsTests
{
    static readonly string Source = File.ReadAllText(Path.Combine(AppHost.FindProjectFolder(AppContext.BaseDirectory, Path.Combine("web", "frame"))!, "bars.js"));

    static JsonElement Run(string expr)
    {
        var engine = new Jint.Engine();
        engine.Execute(Source);
        return JsonDocument.Parse(engine.Evaluate($"JSON.stringify({expr})").ToString()).RootElement;
    }

    // A pane's head as a breadcrumb (docs/plans/executed/29-PLAN-head-breadcrumbs.md 3.1): the parts of a path, each with where it goes.
    [Fact]
    public void APathsPartsStartWithItsDriveOrShare()
    {
        var r = Run("""["C:\\", "C:\\Myfolder\\Myproject\\Thisproject", "\\\\srv\\share\\a", "\\\\srv"].map(p => pathSegments(p))""");
        Assert.Equal("""
            [[{"name":"C:","id":"C:\\"}],[{"name":"C:","id":"C:\\"},{"name":"Myfolder","id":"C:\\Myfolder"},{"name":"Myproject","id":"C:\\Myfolder\\Myproject"},{"name":"Thisproject","id":"C:\\Myfolder\\Myproject\\Thisproject"}],[{"name":"\\\\srv\\share","id":"\\\\srv\\share"},{"name":"a","id":"\\\\srv\\share\\a"}],[{"name":"\\\\srv","id":"\\\\srv"}]]
            """.Trim(), r.GetRawText());
    }

    // Parts of 30, 50, 40, 60 (200 in all), "..." 20: all fit in 200; in 170 the first goes ("..." and the rest are 170);
    // in 150 two; in 40 all but the last, which never goes.
    [Fact]
    public void TheStartOfAPathGivesWayFirst()
    {
        var r = Run("[200, 170, 150, 40].map(room => crumbsLeftOut([30, 50, 40, 60], room, 20))");
        Assert.Equal("[0,1,2,3]", r.GetRawText());
    }
}
