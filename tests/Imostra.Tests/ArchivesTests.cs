// From Foldex tests/Foldex.Tests/ArchivesTests.cs at 03600ea (plan 45, carried over by Imostra plan 27 3.2).
using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Imostra.Frame.Shell;

namespace Imostra.Tests;

// Archives.On is one switch for the whole process: these tests run alone, not beside others that list folders.
[CollectionDefinition("Archives", DisableParallelization = true)]
public class ArchivesCollection;

// Archives as folders (docs/plans/executed/45-PLAN-archives-as-folders.md): which files are archives, an archive shown as a
// folder, and the inside listed past the folder cache. Zip and tar are made here; both are shell types on Windows 11.
[Collection("Archives")]
public class ArchivesTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "foldex-archives-" + Guid.NewGuid().ToString("N"));
    string Zip => Path.Combine(dir, "a.zip");
    string Tar => Path.Combine(dir, "a.tar");

    public ArchivesTests()
    {
        var src = Path.Combine(dir, "src");
        Directory.CreateDirectory(Path.Combine(src, "docs", "sub"));
        File.WriteAllText(Path.Combine(src, "top.txt"), "hello");
        File.WriteAllText(Path.Combine(src, "docs", "inner.txt"), "inner");
        File.WriteAllText(Path.Combine(src, "docs", "sub", "deep.txt"), "deep");
        ZipFile.CreateFromDirectory(src, Zip);
        TarFile.CreateFromDirectory(src, Tar, includeBaseDirectory: false);
        File.Copy(Zip, Path.Combine(dir, "doc.docx"));   // a zip inside, not an archive type
        Directory.Delete(src, true);
        File.WriteAllText(Path.Combine(dir, "plain.txt"), "x");
    }

    public void Dispose()
    {
        Archives.On = false;
        try { Directory.Delete(dir, true); } catch (IOException) { }
    }

    static JsonObject Entry(ShellListing.Result r, string name) =>
        r.Entries.OfType<JsonObject>().Single(e => e["name"]!.GetValue<string>() == name);

    static List<string> Names(ShellListing.Result r) =>
        r.Entries.Select(e => e!["name"]!.GetValue<string>()).Order().ToList();

    [Fact]
    public void ZipTarAndCabAreShellTypesHereAndADocxIsNoArchive()
    {
        Assert.True(Archives.ShellOpens(".zip"));
        Assert.True(Archives.ShellOpens(".tar"));
        Assert.True(Archives.ShellOpens(".cab"));
        Assert.False(Archives.ShellOpens(".txt"));
        Assert.True(Archives.Opens(".zip"));
        Assert.False(Archives.Opens(".docx"));        // its handler is no shell folder, and it is no archive type
        Assert.False(Archives.Opens(".library-ms"));  // a shell folder, but no archive
    }

    [Fact]
    public async Task SettingOffAZipIsAFile()
    {
        Archives.On = false;
        using var cache = new FolderCache((_, _) => { });
        var r = await StaWorker.Once("t", () => cache.List(dir, null, default, false, false));
        Assert.False(Entry(r, "a.zip")["folder"]!.GetValue<bool>());
        Assert.Null(Entry(r, "a.zip")["archive"]);
        Assert.Null(Archives.ArchiveOf(Path.Combine(Zip, "docs")));
    }

    [Fact]
    public async Task SettingOnAnArchiveIsAFolderKeepingItsSizeAndADocxStaysAFile()
    {
        Archives.On = true;
        using var cache = new FolderCache((_, _) => { });
        foreach (var r in new[]
        {
            await StaWorker.Once("t", () => cache.List(dir, null, default, false, false)),
            await StaWorker.Once("t", () => cache.Cached(dir, false, false)!),   // the same from what the cache keeps
            await StaWorker.Once("t", () => ShellListing.List(dir)),             // uncached (a share)
        })
        {
            var zip = Entry(r, "a.zip");
            Assert.True(zip["folder"]!.GetValue<bool>());
            Assert.True(zip["archive"]!.GetValue<bool>());
            Assert.Equal(new FileInfo(Zip).Length, zip["size"]!.GetValue<long>());
            Assert.True(Entry(r, "a.tar")["folder"]!.GetValue<bool>());
            Assert.False(Entry(r, "doc.docx")["folder"]!.GetValue<bool>());
            Assert.False(Entry(r, "plain.txt")["folder"]!.GetValue<bool>());
        }
    }

    [Fact]
    public async Task ATreeOfFoldersShowsAnArchiveWithAnExpanderWithoutReadingIt()
    {
        Archives.On = true;
        using var cache = new FolderCache((_, _) => { });
        foreach (var r in new[]
        {
            await StaWorker.Once("t", () => cache.List(dir, null, default, true, true)),
            await StaWorker.Once("t", () => ShellListing.List(dir, null, default, true, true)),
        })
        {
            Assert.Equal(["a.tar", "a.zip"], Names(r));
            Assert.True(Entry(r, "a.zip")["subs"]!.GetValue<bool>());
        }
        var files = await StaWorker.Once("t", () => cache.List(dir, null, default, false, true));
        Assert.True(Entry(files, "a.zip")["files"]!.GetValue<bool>());
    }

    [Fact]
    public void ArchiveOfFindsTheArchiveALocationIsIn()
    {
        Archives.On = true;
        Assert.Equal(Zip, Archives.ArchiveOf(Zip));
        Assert.Equal(Zip, Archives.ArchiveOf(Path.Combine(Zip, "docs", "sub")));
        Assert.Equal(Zip, Archives.ArchiveOf(Path.Combine(Zip, "docs") + "\\"));
        Assert.Null(Archives.ArchiveOf(dir));
        Assert.Null(Archives.ArchiveOf(Path.Combine(dir, "doc.docx", "word")));
        Assert.Null(Archives.ArchiveOf(Path.Combine(dir, "gone.zip", "docs")));   // no such file
    }

    [Fact]
    public async Task TheInsideIsListedPastTheCache()
    {
        Archives.On = true;
        using var cache = new FolderCache((_, _) => { });
        Assert.False(cache.Caches(Zip));
        Assert.False(cache.Caches(Path.Combine(Zip, "docs")));
        Assert.True(cache.Caches(dir));

        foreach (var archive in new[] { Zip, Tar })
        {
            var top = await StaWorker.Once("t", () => cache.List(archive, null, default, false, false));
            Assert.Null(top.Error);
            Assert.Equal(["docs", "top.txt"], Names(top));
            Assert.Equal(5, Entry(top, "top.txt")["size"]!.GetValue<long>());   // its unpacked size (6.6)
            Assert.NotNull(Entry(top, "top.txt")["modified"]);
            Assert.True(Entry(top, "docs")["folder"]!.GetValue<bool>());
            Assert.Equal(Path.Combine(archive, "docs"), Entry(top, "docs")["id"]!.GetValue<string>(), ignoreCase: true);   // the drive letter as the shell has it

            var docs = await StaWorker.Once("t", () => cache.List(Path.Combine(archive, "docs"), null, default, false, false));
            Assert.Equal(["inner.txt", "sub"], Names(docs));
            var folders = await StaWorker.Once("t", () => cache.List(Path.Combine(archive, "docs"), null, default, true, true));
            Assert.Equal(["sub"], Names(folders));
        }
    }

    // 3.7: a file inside an archive is extracted to a temp folder of its own, read from there, and let go with the pane.
    [Fact]
    public async Task AFileInsideIsExtractedForItsPreviewAndLetGo()
    {
        Archives.On = true;
        var item = Path.Combine(Zip, "docs", "inner.txt");
        Assert.True(Archives.Inside(item));
        Assert.False(Archives.Inside(Zip));
        Assert.False(Archives.Inside(Path.Combine(dir, "plain.txt")));

        var copy = await StaWorker.Once("t", () => Archives.Extract(item, "pTest"));
        Assert.NotNull(copy);
        Assert.Equal("inner.txt", Path.GetFileName(copy));
        Assert.Equal("inner", File.ReadAllText(copy!));
        Assert.StartsWith(Path.GetTempPath(), copy);

        // Its unpacked size, which the size set for an automatic preview is held against (MainForm.SizeInArchive).
        var props = await StaWorker.Once("t", () => ShellProps.Values([item], ["System.Size"]));
        Assert.Equal(5, props[item]!["System.Size"]![1]!.GetValue<double>());

        Archives.Release("pTest");
        Assert.False(File.Exists(copy));
        Assert.Null(await StaWorker.Once("t", () => Archives.Extract(Path.Combine(Zip, "none.txt"), "pTest")));
        Archives.Release("pTest");
    }

    // 3.8: an item behind a password is not extracted silently, and nothing is asked (the preview then offers
    // Extract with password..., which lets the shell ask). The zip made with 7-Zip; without it, nothing to test.
    [Fact]
    public async Task AnItemBehindAPasswordIsNotExtractedSilently()
    {
        var sevenZip = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe");
        if (!File.Exists(sevenZip)) return;
        Archives.On = true;
        var plain = Path.Combine(dir, "plain.txt");
        var locked = Path.Combine(dir, "p.zip");
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(sevenZip, ["a", "-tzip", "-psecret", locked, plain])
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
        {
            await p.StandardOutput.ReadToEndAsync();
            await p.WaitForExitAsync();
        }
        Assert.Null(await StaWorker.Once("t", () => Archives.Extract(Path.Combine(locked, "plain.txt"), "pTest")));
        Archives.Release("pTest");
    }

    // 7-Zip's 7z.exe run with these arguments (for archives the tests need it to make); false without 7-Zip.
    static async Task<bool> SevenZipMakes(params string[] args)
    {
        var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe");
        if (!File.Exists(exe)) return false;
        using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args)
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        Assert.Equal(0, p.ExitCode);   // 7-Zip there: what it makes must be made
        return true;
    }

    // 3.9: a type the shell does not open (a wim) read by 7z.dll: a folder, listed with folders made up from the paths,
    // sizes and dates, read-only, an item extracted; a password archive says so, and lists once the password is given.
    [Fact]
    public async Task ATypeTheShellDoesNotOpenIsReadBy7Zip()
    {
        Archives.On = true;
        var src = Path.Combine(dir, "wsrc");
        Directory.CreateDirectory(Path.Combine(src, "docs", "sub"));
        File.WriteAllText(Path.Combine(src, "top.txt"), "hello");
        File.WriteAllText(Path.Combine(src, "docs", "sub", "deep.txt"), "deep");
        var wim = Path.Combine(dir, "a.wim");
        if (!await SevenZipMakes("a", "-twim", wim, Path.Combine(src, "*"))) return;
        Assert.False(Archives.ShellOpens(".wim"));
        Assert.True(Archives.Is(new FileInfo(wim)));

        using var cache = new FolderCache((_, _) => { });
        var top = await StaWorker.Once("t", () => cache.List(wim, null, default, false, true));
        Assert.Null(top.Error);
        Assert.Equal(["docs", "top.txt"], Names(top));
        Assert.True(Entry(top, "docs")["folder"]!.GetValue<bool>());
        Assert.True(Entry(top, "docs")["subs"]!.GetValue<bool>());
        Assert.Equal(5, Entry(top, "top.txt")["size"]!.GetValue<long>());
        Assert.NotNull(Entry(top, "top.txt")["modified"]);
        Assert.False(Entry(top, "top.txt")["canDelete"]!.GetValue<bool>());
        Assert.False(Archives.Writable(wim));
        var sub = await StaWorker.Once("t", () => cache.List(Path.Combine(wim, "docs", "sub"), null, default, false, false));
        Assert.Equal(["deep.txt"], Names(sub));
        Assert.Equal(5, Archives.SizeOf(Path.Combine(wim, "top.txt")));

        var copy = await StaWorker.Once("t", () => Archives.Extract(Path.Combine(wim, "docs", "sub", "deep.txt"), "pTest"));
        Assert.Equal("deep", File.ReadAllText(copy!));
        Archives.Release("pTest");

        // Copied out (Copy, drag): a folder with what it holds and a file, extracted first; a path on disk as it is.
        var plain = Path.Combine(dir, "plain.txt");
        var (paths, failed) = Archives.CopiesFor([Path.Combine(wim, "docs"), Path.Combine(wim, "top.txt"), plain]);
        Assert.Null(failed);
        Assert.Equal("docs", Path.GetFileName(paths![0]));
        Assert.Equal("deep", File.ReadAllText(Path.Combine(paths[0], "sub", "deep.txt")));
        Assert.Equal("hello", File.ReadAllText(paths[1]));
        Assert.Equal(plain, paths[2]);

        // A 7z with its names encrypted (-mhe): only the second reader reads it here when the shell does not open 7z;
        // read straight through SevenZip, as Archives does for a type the shell leaves.
        var locked = Path.Combine(dir, "p.7z");
        if (!await SevenZipMakes("a", "-t7z", "-psecret", "-mhe=on", locked, Path.Combine(src, "*"))) return;
        Assert.Null(SevenZip.Items(locked, null, out var wants));
        Assert.True(wants);
        Assert.Null(SevenZip.Items(locked, "wrong", out _));
        var items = SevenZip.Items(locked, "secret", out _)!;
        Assert.Contains(items, i => i.Path == @"docs\sub\deep.txt" && i.Size == 4);
        var target = Path.Combine(dir, "deep-out.txt");
        Assert.False(SevenZip.Extract(locked, @"docs\sub\deep.txt", target, null, out var needs));
        Assert.True(SevenZip.Extract(locked, @"docs\sub\deep.txt", target, "secret", out _));
        Assert.Equal("deep", File.ReadAllText(target));    }

    // 3.6: a zip takes changes as Windows' zip folder allows (its items deleted, not renamed); a tar none.
    [Fact]
    public async Task WhatTheShellAllowsInsideIsTold()
    {
        Archives.On = true;
        Assert.True(Archives.Writable(Path.Combine(Zip, "docs")));
        Assert.False(Archives.Writable(Path.Combine(Tar, "docs")));
        Assert.False(Archives.Writable(dir));

        using var cache = new FolderCache((_, _) => { });
        var zip = await StaWorker.Once("t", () => cache.List(Zip, null, default, false, false));
        Assert.True(Entry(zip, "top.txt")["canDelete"]!.GetValue<bool>());
        Assert.False(Entry(zip, "top.txt")["canRename"]!.GetValue<bool>());
        var tar = await StaWorker.Once("t", () => cache.List(Tar, null, default, false, false));
        Assert.False(Entry(tar, "top.txt")["canDelete"]!.GetValue<bool>());
        Assert.False(Entry(tar, "top.txt")["canRename"]!.GetValue<bool>());
    }
}
