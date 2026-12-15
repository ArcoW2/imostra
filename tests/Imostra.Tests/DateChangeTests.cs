using System.Text.Json;

namespace Imostra.Tests;

// The Change date taken dialog's arithmetic (docs/plans/16-PLAN-change-date-taken.md 3.1, 3.2): web/datechangedialog.js
// with web/frame/renamer.js (shiftDate) under Jint. The settings turned into a shift's parts, the shift shown for To,
// the new date of each file, a time shift over midnight, a file without a date, the list sorted.
public class DateChangeTests
{
    static readonly string Web = AppHost.FindProjectFolder(AppContext.BaseDirectory, Path.Combine("web", "frame"))!;

    const string Setup = """
        const collator = { compare: (a, b) => a < b ? -1 : a > b ? 1 : 0 };
        const at = (y, mo, d, h, mi, s) => new Date(y, mo - 1, d, h, mi, s ?? 0).getTime();
        const show = ms => ms == null ? null : formatDate(ms, 'yyyy-MM-dd HH:mm:ss');
        const files = [{ id: 'C:\\p\\b.jpg', name: 'b.jpg', ms: at(2020, 2, 1, 23, 30) }, { id: 'C:\\p\\a.jpg', name: 'a.jpg', ms: at(2020, 2, 1, 8, 5) },
          { id: 'C:\\p\\c.mp4', name: 'c.mp4', ms: null }];
        const s = o => dateChangeMerged(o);
        const rows = o => dateChangeRows(files, s(o)).map(r => [r.name, show(r.to)]);
        """;

    static JsonElement Run(string expr)
    {
        var engine = new Jint.Engine();
        engine.Execute(File.ReadAllText(Path.Combine(Web, "renamer.js")));
        engine.Execute(File.ReadAllText(Path.Combine(Web, "..", "datechangedialog.js")));
        engine.Execute(Setup);
        return JsonDocument.Parse(engine.Evaluate($"JSON.stringify({expr})").ToString()).RootElement;
    }

    [Fact]
    public void TheSettingsBecomeAShiftsParts()
    {
        var r = Run("""
            [dateChangeParts(s({ kind: 'fixed', date: true, time: false, newDate: '2026-05-01' })),
             dateChangeParts(s({ kind: 'fixed', date: false, time: true, newTime: '09:30:15' })),
             dateChangeParts(s({ kind: 'fixed', date: true, time: true, newDate: '', newTime: '09:30' })),
             dateChangeParts(s({ kind: 'shift', how: 'by', date: true, time: false, by: { years: 1, days: -2, hours: 5 } })),
             dateChangeParts(s({ kind: 'shift', how: 'to', date: true, time: true, baseDate: '2020-02-01', baseTime: '08:05:00', toDate: '2020-02-02', toTime: '10:18:05' })),
             dateChangeParts(s({ kind: 'shift', date: false, time: false }))]
            """);
        Assert.Equal("""[{"parts":["date:2026-05-01"]},{"parts":["time:09.30.15"]},{"error":"Fill in the new date"},{"parts":["year:1","month:0","day:-2"]},{"parts":["second:94385"],"shift":94385},{"error":"Choose Date, Time or both"}]""", r.GetRawText());
    }

    [Fact]
    public void TheShiftReadsOut()
    {
        var r = Run("[dateChangeShiftText(94385), dateChangeShiftText(-3600), dateChangeShiftText(0), dateChangeShiftText(2 * 86400 + 61)]");
        Assert.Equal("""["+1 day 2 h 13 min 5 s","-1 h","no change","+2 days 1 min 1 s"]""", r.GetRawText());
    }

    [Fact]
    public void EachFileGetsItsNewDate()
    {
        var r = Run("""
            [rows({ kind: 'shift', how: 'by', date: false, time: true, by: { hours: 1 } }),
             rows({ kind: 'fixed', date: true, time: false, newDate: '2026-05-01' }),
             rows({ kind: 'fixed', date: true, time: true, newDate: '2026-05-01', newTime: '09:30' }),
             rows({ kind: 'shift', how: 'to', date: true, time: true, baseDate: '2020-02-01', baseTime: '08:05:00', toDate: '2026-05-01', toTime: '09:30:00' })]
            """);
        Assert.Equal("""[[["b.jpg","2020-02-02 00:30:00"],["a.jpg","2020-02-01 09:05:00"],["c.mp4",null]],"""
            + """[["b.jpg","2026-05-01 23:30:00"],["a.jpg","2026-05-01 08:05:00"],["c.mp4",null]],"""
            + """[["b.jpg","2026-05-01 09:30:00"],["a.jpg","2026-05-01 09:30:00"],["c.mp4","2026-05-01 09:30:00"]],"""
            + """[["b.jpg","2026-05-02 00:55:00"],["a.jpg","2026-05-01 09:30:00"],["c.mp4",null]]]""", r.GetRawText());
    }

    [Fact]
    public void TheListSortsByAnyColumnEitherWayAFileWithoutADateLast()
    {
        var r = Run("""
            (() => {
              const list = dateChangeRows(files, s({ kind: 'shift', how: 'by', date: false, time: true, by: { hours: 1 } }));
              const names = sort => dateChangeSorted(list, sort).map(x => x.name).join(',');
              return [names({ col: 'name', desc: false }), names({ col: 'name', desc: true }), names({ col: 'old', desc: false }),
                names({ col: 'old', desc: true }), names({ col: 'new', desc: true })];
            })()
            """);
        Assert.Equal("""["a.jpg,b.jpg,c.mp4","c.mp4,b.jpg,a.jpg","a.jpg,b.jpg,c.mp4","b.jpg,a.jpg,c.mp4","b.jpg,a.jpg,c.mp4"]""", r.GetRawText());
    }
}
