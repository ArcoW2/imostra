// From Foldex tests/Foldex.Tests/RenamerTests.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Text.Json;

namespace Imostra.Tests;

// Renaming many at once (docs/plans/executed/21-PLAN-multi-rename.md): web/renamer.js under Jint.
// Imostra: a rename as Find and Replace with (docs/plans/executed/15-PLAN-rename-dialog.md); Foldex's tests differ from here on.
public class RenamerTests
{
    static readonly string Source = File.ReadAllText(Path.Combine(AppHost.FindProjectFolder(AppContext.BaseDirectory, Path.Combine("web", "frame"))!, "renamer.js"));

    // Items with a date modified of 12 Nov 2026 14:30 and a date taken (by its column title) of 1 Feb 2020 08:05.
    const string Setup = """
        const modified = new Date(2026, 10, 12, 14, 30, 5).getTime(), taken = new Date(2020, 1, 1, 8, 5).getTime();
        const item = (name, extra = {}) => ({ id: 'C:\\Photos\\Holiday\\' + name, name, folder: false, parent: 'Holiday', grandparent: 'Photos',
          value: (col, fmt) => col === 'Date taken' ? (fmt ? formatDate(taken, fmt) : '1-2-2020 08:05') : col === 'Author' ? 'Arco'
            : col === 'modified' && fmt ? formatDate(modified, fmt) : '',
          date: col => col === 'Date taken' ? taken : col === 'Date modified' ? modified : null, ...extra });
        const base = { searchIn: 'name', find: '$B', regex: false, matchCase: false, every: false, template: '', step: 1,
          counter: { start: 1, digits: 1 }, syntax: 'dollar' };
        const one = (name, o, i = 0) => renameOne(item(name), i, { ...base, ...o });
        const old = (name, s, syntax = 'dollar') => renameOne(item(name), 0, { ...renameFromOld(s, syntax), syntax });
        """;

    static JsonElement Run(string expr)
    {
        var engine = new Jint.Engine();
        engine.Execute(Source);
        engine.Execute(Setup);
        return JsonDocument.Parse(engine.Evaluate($"JSON.stringify({expr})").ToString()).RootElement;
    }

    [Fact]
    public void XplorersTokens()
    {
        var r = Run("""
            [one('IMG_1.jpg', { template: '$P - $B' }), one('IMG_1.jpg', { template: 'pic $003' }, 4), one('IMG_1.jpg', { template: '$[1:3]-$[-1:1]' }),
             one('IMG_1.jpg', { template: '${Date taken:yyyyMMdd} $B' }), one('IMG_1.jpg', { template: '$B by ${Author} $$5' }),
             one('IMG_1.jpg', { searchIn: 'whole', template: '$N', find: '$N' }), one('IMG_1.jpg', { searchIn: 'whole', template: '$G_$E', find: '$N' })]
            """);
        Assert.Equal("""["Holiday - IMG_1.jpg","pic 007.jpg","IMG-1.jpg","20200201 IMG_1.jpg","IMG_1 by Arco $5.jpg","IMG_1.jpg","Photos_jpg"]""", r.GetRawText());
    }

    [Fact]
    public void TotalCommandersTokens()
    {
        var r = Run("""
            [one('IMG_1.jpg', { syntax: 'bracket', find: '[N]', template: '[P]_[N]_[C]', step: 5, counter: { start: 10, digits: 3 } }, 2),
             one('IMG_1.jpg', { syntax: 'bracket', find: '[N]', template: '[N2-4][[x]' }), one('IMG_1.jpg', { syntax: 'bracket', find: '[N]', template: '[Y]-[M]-[D] [h][m]' }),
             one('IMG_1.jpg', { syntax: 'bracket', find: '[N]', template: '[=Date taken:yyyy] [N-1,1]' }), one('IMG_1.jpg', { syntax: 'bracket', searchIn: 'ext', find: '[E]', template: '[E]:upper' })]
            """);
        Assert.Equal("""["Holiday_IMG_1_020.jpg","MG_[x].jpg","2026-11-12 1430.jpg","2020 1.jpg","IMG_1.JPG"]""", r.GetRawText());
    }

    [Fact]
    public void ACounterIsItsTokenWithAStep()
    {
        // $101 step 10: 101, 111, 121; $001 step 1: 001, 002; $1 past 9.
        var r = Run("""
            [one('a.jpg', { template: 'T$101', step: 10 }, 0), one('a.jpg', { template: 'T$101', step: 10 }, 2), one('a.jpg', { template: '$001' }, 1),
             one('a.jpg', { template: '$1' }, 10)]
            """);
        Assert.Equal("""["T101.jpg","T121.jpg","002.jpg","11.jpg"]""", r.GetRawText());
    }

    [Fact]
    public void APartOfAnyToken()
    {
        var r = Run("""
            [one('abcdefg.hij', { template: '$B[2:3]' }), one('abcdefg.hij', { template: '$[2:3]' }), one('abcdefg.hij', { template: '$E[-1:1]' }),
             one('abcdefg.hij', { template: '$P[1:4]' }), one('abcdefg.hij', { template: '${Date taken:yyyyMMdd}[1:4]' }), one('abcdefg.hij', { template: '$B[x]' }),
             one('abcdefg.hij', { template: '$G[-2:9]' })]
            """);
        Assert.Equal("""["bcd.hij","bcd.hij","j.hij","Holi.hij","2020.hij","abcdefg[x].hij","os.hij"]""", r.GetRawText());
    }

    [Fact]
    public void FindAPlaceInTheName()
    {
        // Find a token of the name: that place, not that text (the extension jpg also in the name).
        var r = Run("""
            [one('abcdefg.hij', { find: '$B[3:3]', template: 'klm' }), one('abcdefg.hij', { find: '$B[-2:2]', template: 'XY' }),
             one('jpg photo.jpg', { searchIn: 'ext', find: '$E', template: 'JPEG' }), one('abcdefg.hij', { searchIn: 'ext', find: '$E[-1:1]', template: '$E[-1:1]:upper' }),
             one('abcdefg.hij', { find: '$B[1:0]', template: '$P ' }), one('a.jpg', { searchIn: 'ext', find: '$E', template: '' })]
            """);
        Assert.Equal("""["abklmfg.hij","abcdeXY.hij","jpg photo.JPEG","abcdefg.hiJ","Holiday abcdefg.hij","a"]""", r.GetRawText());
    }

    [Fact]
    public void SearchedOnlyInSearchIn()
    {
        // .JPG in the filename only, the extension kept; $b is $B; $E in the filename is the text jpg looked for there,
        // in the whole name (as $e) the extension's place; a regular expression in the extension only.
        var r = Run("""
            [one('korte vakantie [DSCN1671.JPG].JPG', { find: '.JPG', template: '' }),
             one('DSCN1671.JPG', { find: '$B', template: 'korte vakantie [$b]' }),
             one('jpg photo.jpg', { find: '$E', template: 'JPEG' }),
             one('jpg photo.jpg', { find: '$e', template: 'JPEG', searchIn: 'whole' }),
             one('a1.b1', { searchIn: 'ext', find: '\\d', regex: true, template: 'X' })]
            """);
        Assert.Equal("""["korte vakantie [DSCN1671].JPG","korte vakantie [DSCN1671].JPG","JPEG photo.jpg","jpg photo.JPEG","a1.bX"]""", r.GetRawText());
    }

    [Fact]
    public void FindTextOrARegularExpression()
    {
        var r = Run("""
            [one('a-b-c.txt', { find: '-', template: '_' }), one('a-b-c.txt', { find: '-', template: '_', every: true }),
             one('Report.txt', { find: 'report', template: 'Note' }), one('Report.txt', { find: 'report', template: 'Note', matchCase: true }),
             one('2026 photo 07.jpg', { searchIn: 'whole', find: '^(\\d+) (.*) (\\d+)\\.', regex: true, template: '\\3 \\2 \\1 $P.' }),
             one('trip 2024-05-01.jpg', { find: '(\\d{4})-(\\d{2})-(\\d{2})', regex: true, template: '\\1\\2\\3' }),
             one('x.txt', { find: 'nothing', template: 'y' }), one('x.txt', { find: '(', regex: true, template: 'y' })]
            """);
        Assert.Equal("""["a_b-c.txt","a_b_c.txt","Note.txt","Report.txt","07 photo 2026 Holiday.jpg","trip 20240501.jpg","x.txt","x.txt"]""", r.GetRawText());
    }

    [Fact]
    public void TheCaseAsATokenOption()
    {
        var r = Run("""
            [one('My Holiday.JPG', { searchIn: 'ext', find: '$E', template: '$E:lower' }), one('My Holiday.JPG', { template: '$B:lower' }),
             one('x.jpg', { template: '$P[1:4]:title' }), one('x.jpg', { template: '${Date taken:MM}:upper$B:upper' }), one('x.jpg', { template: '$B:uppercase' })]
            """);
        Assert.Equal("""["My Holiday.jpg","my holiday.JPG","Holi.jpg","02X.jpg","x:uppercase.jpg"]""", r.GetRawText());
    }

    [Fact]
    public void TheDateFoundAndADateShifted()
    {
        var r = Run("""
            [one('IMG_20261112_233005.jpg', { find: '$B', template: '${Date found:yyyyMMdd_HHmm;day:1;hour:1}' }),
             one('trip 2026-01-31.jpg', { find: '2026-01-31', template: '${Date found:yyyy-MM-dd;month:1}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmm;hour:-9}' }),
             one('no date.jpg', { template: '${Date found:yyyyMMdd}' }),
             one('trip 12-11-2026.jpg', { find: '$B', template: 'x ${Date found}' }),
             one('IMG_20261112.jpg', { syntax: 'bracket', find: '[N]', template: '[=Date found:yyyy;year:-1]' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmm;nonsense:1;hour:1}' })]
            """);
        Assert.Equal("""["20261114_0030.jpg","trip 2026-03-03.jpg","20200131_2305.jpg","no date.jpg","x 2026-11-12.jpg","2025.jpg","20200201_0905.jpg"]""", r.GetRawText());
    }

    [Fact]
    public void ADateMovedByABase()
    {
        // The date taken 2020-02-01 08:05. A camera at 1900 when it was 2026-05-01: its dates moved by what lies between,
        // as the clock reads (1900's local time had another offset from UTC; summer time between them).
        var r = Run("""
            [one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmm;base:2020-01-01=2026-05-01}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmm;base:2020-02-01 08.00=2026-05-01 09.30}' }),
             one('IMG_19000103_142000.jpg', { find: '$B', template: '${Date found:yyyyMMdd_HHmmss;base:1900-01-01=2026-05-01}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmm;base:2020-01-01=2026-05-01;hour:-1}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmm;base:nothing=2026-05-01}' })]
            """);
        Assert.Equal("""["20260601_0805.jpg","20260501_0935.jpg","20260503_142000.jpg","20260601_0705.jpg","20200201_0805.jpg"]""", r.GetRawText());
    }

    // Imostra: a fixed date or time (docs/plans/16-PLAN-change-date-taken.md 3.2), alone, both, with a shift after
    // them, and the ones not understood (a day the month lacks, 25.00) left out.
    [Fact]
    public void AFixedDateOrTime()
    {
        // The date taken 2020-02-01 08:05:00.
        var r = Run("""
            [one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmmss;date:2026-05-01}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmmss;time:09.30}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmmss;time:23:59:15}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmmss;date:2026-05-01;time:09.30.15}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmmss;date:2026-05-01;hour:-9}' }),
             one('a.jpg', { template: '${Date taken:yyyyMMdd_HHmmss;date:2026-02-30;time:25.00}' })]
            """);
        Assert.Equal("""["20260501_080500.jpg","20200201_093000.jpg","20200201_235915.jpg","20260501_093015.jpg","20260430_230500.jpg","20200201_080500.jpg"]""", r.GetRawText());
    }

    [Fact]
    public void ARenameOfTheOldFormGivesTheSameNames()
    {
        var r = Run("""
            [old('IMG_1.jpg', { mode: 'pattern', target: 'name', template: 'pic $01', caseTo: 'upper' }),
             old('abcdefg.hij', { mode: 'part', target: 'name', from: 3, length: 3, template: 'klm' }),
             old('abcdefg.hij', { mode: 'part', target: 'name', from: 2, length: 2, fromEnd: true, template: 'XY' }),
             old('abcdefg.hij', { mode: 'part', target: 'ext', from: 1, length: 1, template: 'J' }),
             old('a-b-c.txt', { mode: 'replaceAll', target: 'name', match: '-', template: '_' }),
             old('2026 photo 07.jpg', { mode: 'replace', target: 'name', match: '(\\d+) (\\w+) (\\d+)', regex: true, template: '$3 $2 $1' }),
             old('IMG_20260112_143005.jpg', { mode: 'date', dateFrom: 'found', dateFormat: 'yyyy-MM-dd HH.mm' }),
             old('trip 2026-11-12.jpg', { mode: 'date', dateFrom: 'found', shiftDays: 1, dateFormat: 'yyyy-MM-dd' }),
             old('trip 2026-11-12.jpg', { mode: 'date', dateFrom: 'taken', dateFormat: 'yyyy-MM-dd' }),
             old('no date.jpg', { mode: 'date', dateFrom: 'found' }),
             old('my holiday photo.JPG', { mode: 'case', target: 'name', caseTo: 'title' }),
             old('my holiday photo.JPG', { mode: 'case', target: 'whole', caseTo: 'upper' }),
             old('IMG_1.jpg', { mode: 'pattern', target: 'name', template: '[N]_[C]', counter: { start: 5, step: 2, digits: 2 } }, 'bracket')]
            """);
        Assert.Equal("""["PIC 01.jpg","abklmfg.hij","abcdeXY.hij","abcdefg.Jij","a_b_c.txt","07 photo 2026.jpg","IMG_2026-01-12 14.30.jpg","trip 2026-11-13.jpg","trip 2020-02-01.jpg","no date.jpg","My Holiday Photo.JPG","MY HOLIDAY PHOTO.JPG","IMG_1_05.jpg"]""", r.GetRawText());
    }

    [Fact]
    public void ThePreviewMarksWhatCannotBe()
    {
        var r = Run("""
            renamePreview([item('a.txt'), item('b.txt'), item('c.txt'), item('d.txt')],
              { ...base, searchFor: 'specific', find: 'a', template: 'b' }, new Map([['c:\\photos\\holiday', new Set(['a.txt', 'b.txt', 'c.txt', 'd.txt', 'x.txt'])]]))
              .map(r => [r.name, r.to, r.changed, r.problem])
            """);
        // a.txt to b.txt while b.txt stays b.txt: two the same.
        Assert.Equal("""[["a.txt","b.txt",true,"the same name as another"],["b.txt","b.txt",false,null],["c.txt","c.txt",false,null],["d.txt","d.txt",false,null]]""", r.GetRawText());
        var dup = Run("renamePreview([item('a.txt'), item('b.txt')], { ...base, template: 'same' }).map(r => r.problem)");
        Assert.Equal("""["the same name as another","the same name as another"]""", dup.GetRawText());
        var bad = Run("renamePreview([item('a.txt'), item('b.txt')], { ...base, template: '$B?' }).map(r => r.problem)");
        Assert.Equal("""["holds \\ / : * ? \" < > |","holds \\ / : * ? \" < > |"]""", bad.GetRawText());
    }

    [Fact]
    public void ANameRenamedAwayIsFree()
    {
        // x1 to x2 while x2 goes to x3: x2's name is free (the host goes through a name in between where needed).
        var r = Run("""
            renamePreview([item('x1.txt'), item('x2.txt')], { ...base, template: 'x$2' }, new Map([['c:\\photos\\holiday', new Set(['x1.txt', 'x2.txt'])]]))
              .map(r => [r.to, r.problem])
            """);
        Assert.Equal("""[["x2.txt",null],["x3.txt",null]]""", r.GetRawText());
    }

    // Imostra: a stack's files renamed together (docs/plans/executed/12-PLAN-accompanying-images.md 3.10): the counter's number given
    // per item, one per shot, so a JPEG and its RAW keep one name.
    [Fact]
    public void TheCounterPerShotWhenGiven()
    {
        var r = Run("""
            renamePreview([item('a.jpg'), item('a.mrw'), item('a.xmp'), item('b.jpg')], { ...base, template: 'Trip $001' }, new Map(), [0, 0, 0, 1])
              .map(r => r.to)
            """);
        Assert.Equal("""["Trip 001.jpg","Trip 001.mrw","Trip 001.xmp","Trip 002.jpg"]""", r.GetRawText());
    }
}
