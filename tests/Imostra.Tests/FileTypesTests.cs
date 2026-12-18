using Microsoft.Win32;
using Imostra.Media;

namespace Imostra.Tests;

// The file types list and Imostra from Explorer (docs/plans/executed/23-PLAN-open-from-explorer.md 3.13).
public class FileTypesTests
{
    [Fact]
    public void TheAddFieldTakesExtensionsHoweverTyped()
    {
        var (added, refused) = FileTypes.Parse("*.music;*.bmov;.flac2;mp5; MP5 ;;mp*;a b;*.tar.gz;.");
        Assert.Equal([".music", ".bmov", ".flac2", ".mp5"], added);
        Assert.Equal(["mp*", "a b", "*.tar.gz", "."], refused);
    }

    [Fact]
    public void TheListIsKeptAndReadBack()
    {
        var dir = Directory.CreateTempSubdirectory("imostra-ft").FullName;
        try
        {
            var data = new FileTypes.Data();
            data.Own[".bmov"] = new FileTypes.Own("auto", "video", ".mp4");
            data.Own[".music"] = new FileTypes.Own("audio");
            data.Hidden.Add(".tif");
            FileTypes.Save(dir, data);
            var back = FileTypes.Load(dir);
            Assert.Equal(new FileTypes.Own("auto", "video", ".mp4"), back.Own[".bmov"]);
            Assert.Equal(new FileTypes.Own("audio"), back.Own[".music"]);
            Assert.Equal([".tif"], back.Hidden);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void OwnExtensionsAddKindsAndHiddenOnesStayKnown()
    {
        var codecs = new Dictionary<string, MediaTypes.Kind> { [".jpg"] = MediaTypes.Kind.Image, [".tif"] = MediaTypes.Kind.Image };
        var list = new FileTypes.Data();
        list.Own[".bmov"] = new FileTypes.Own("auto", "video", ".mp4");
        list.Own[".new"] = new FileTypes.Own("auto");          // not found yet: no kind
        list.Own[".odd"] = new FileTypes.Own("auto", "none");  // nothing can show it
        list.Own[".snd"] = new FileTypes.Own("audio");
        list.Hidden.Add(".tif");
        var kinds = MediaTypes.Overlay(codecs, list);
        Assert.Equal(MediaTypes.Kind.Video, kinds[".bmov"]);
        Assert.Equal(MediaTypes.Kind.Audio, kinds[".snd"]);
        Assert.False(kinds.ContainsKey(".new"));
        Assert.False(kinds.ContainsKey(".odd"));
        Assert.Equal(MediaTypes.Kind.Image, kinds[".tif"]);   // Show off never changes the kind (grouping goes by it)
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, "Image", ".jpg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A }, "Image", ".png")]
    [InlineData(new byte[] { 0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m' }, "Video", ".mp4")]
    [InlineData(new byte[] { 0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h', (byte)'e', (byte)'i', (byte)'c' }, "Image", ".heic")]
    [InlineData(new byte[] { (byte)'f', (byte)'L', (byte)'a', (byte)'C', 0 }, "Audio", ".flac")]
    [InlineData(new byte[] { 0x1A, 0x45, 0xDF, 0xA3, 0 }, "Video", ".mkv")]
    public void AKindIsFoundFromTheFirstBytes(byte[] head, string kind, string like)
    {
        Assert.Equal((Enum.Parse<MediaTypes.Kind>(kind), like), FileTypes.Sniff(head));
    }

    [Fact]
    public void ATransportStreamIsFoundAsMts()
    {
        var head = new byte[400];
        head[0] = head[188] = 0x47;
        Assert.Equal((MediaTypes.Kind.Video, ".mts"), FileTypes.Sniff(head));
        Assert.Null(FileTypes.Sniff("plain text, nothing more"u8.ToArray()));
    }

    [Fact]
    public void AFileRenamedIsFoundByItsContent()
    {
        var path = Path.Combine(Path.GetTempPath(), $"imostra-{Guid.NewGuid():N}.bmov");
        try
        {
            File.WriteAllBytes(path, [0, 0, 0, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0, 0, 0, 0]);
            Assert.Equal((MediaTypes.Kind.Video, ".mp4"), FileTypes.Find(path));
            File.WriteAllText(path, "not a picture");
            Assert.Equal((MediaTypes.Kind.None, (string?)null), FileTypes.Find(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void APhotoshopFileIsAPictureMagickReads()
    {
        Assert.Contains(".psd", Codecs.ReadExtensions);
        var path = Path.Combine(Path.GetTempPath(), $"imostra-{Guid.NewGuid():N}.psd");
        try
        {
            using (var image = new ImageMagick.MagickImage(ImageMagick.MagickColors.Red, 300, 200)) image.Write(path, ImageMagick.MagickFormat.Psd);
            var made = Codecs.Picture(path, 96);
            Assert.NotNull(made);
            using var bitmap = made.Value.Bitmap;
            Assert.Equal((96, 64), (bitmap.Width, bitmap.Height));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void AnSvgIsDrawnAtTheSizeAsked()
    {
        Assert.Contains(".svg", Codecs.ReadExtensions);
        var path = Path.Combine(Path.GetTempPath(), $"imostra-{Guid.NewGuid():N}.svg");
        try
        {
            File.WriteAllText(path, "<svg xmlns='http://www.w3.org/2000/svg' width='40' height='20'><rect width='40' height='20' fill='red'/></svg>");
            var made = Codecs.Picture(path, 192);
            Assert.NotNull(made);
            using var bitmap = made.Value.Bitmap;
            Assert.Equal(192, bitmap.Width);
            Assert.InRange(bitmap.Height, 95, 97);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ShowAndOpenArgumentsAreTakenOut()
    {
        var (show, open, others) = Program.ParseExplorer(["--show", @"C:\a.jpg", "-n"]);
        Assert.Equal(@"C:\a.jpg", show);
        Assert.Null(open);
        Assert.Equal(["-n"], others);
        (show, open, others) = Program.ParseExplorer(["--open", @"D:\Photos"]);
        Assert.Null(show);
        Assert.Equal(@"D:\Photos", open);
        Assert.Empty(others);
    }

    // The steps of full screen from Explorer (3.9): grouped as a media pane groups them, whatever Show says of a
    // companion; a group with no extension shown left out, the file opened always in.
    [Fact]
    public void TheStepsFollowTheGroupsNotTheList()
    {
        MediaTypes.Kind Kind(string p) => Path.GetExtension(p).ToLowerInvariant() switch
        {
            ".jpg" or ".png" or ".tif" => MediaTypes.Kind.Image, ".cr2" => MediaTypes.Kind.Raw, ".mp4" => MediaTypes.Kind.Video, _ => MediaTypes.Kind.None,
        };
        var files = new[] { @"F\IMG_1.jpg", @"F\IMG_1.cr2", @"F\IMG_1.xmp", @"F\IMG_2.cr2", @"F\IMG_10.jpg", @"F\IMG_3.tif", @"F\IMG_3.jpg", @"F\IMG_4.tif" }
            .Select(p => (p, 0L));
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".cr2", ".tif" };
        // The shipped default grouping set (docs/plans/executed/26-PLAN-grouping-sets.md 3.8, 3.9): a RAW with its JPEG.
        var standard = Groupings.SetOf(Groupings.Load(Path.Combine(Path.GetTempPath(), "imostra-none"), Path.Combine(AppHost.DefaultsDir, Groupings.Name)), null);
        var steps = ExplorerShow.Steps(files, @"F\IMG_10.jpg", standard, Kind, hidden).Select(s => s.Path).ToList();
        // IMG_1: the RAW behind its JPEG; IMG_2: a RAW alone, hidden; IMG_3: the TIFF beside its JPEG stays; IMG_4 alone: hidden.
        Assert.Equal([@"F\IMG_1.jpg", @"F\IMG_3.jpg", @"F\IMG_3.tif", @"F\IMG_10.jpg"], steps);
        // The file opened is a step even when its extension is hidden.
        Assert.Contains(@"F\IMG_4.tif", ExplorerShow.Steps(files, @"F\IMG_4.tif", standard, Kind, hidden).Select(s => s.Path));
        // A RAW behind its JPEG: in the JPEG's stack (plan 25 3.1); opened, it stays there, not a step of its own.
        var all = ExplorerShow.Steps(files, @"F\IMG_1.cr2", standard, Kind, hidden);
        Assert.Equal([@"F\IMG_1.cr2"], all.Single(s => s.Path == @"F\IMG_1.jpg").Stack.Select(x => x.Path));
        Assert.DoesNotContain(@"F\IMG_1.cr2", all.Select(s => s.Path));
        Assert.Empty(all.Single(s => s.Path == @"F\IMG_10.jpg").Stack);
        // No set: the RAW a step of its own, no stack.
        Assert.Contains(@"F\IMG_1.cr2", ExplorerShow.Steps(files, @"F\IMG_1.jpg", null, Kind, new HashSet<string>()).Select(s => s.Path));
        // A JPG and a PNG of one name: one step, the JPG on top.
        var two = ExplorerShow.Steps(new[] { (@"F\W.png", 0L), (@"F\W.jpg", 0L) }, @"F\W.png", standard, Kind, new HashSet<string>());
        Assert.Equal([@"F\W.jpg"], two.Select(s => s.Path));
        Assert.Equal([@"F\W.png"], two[0].Stack.Select(x => x.Path));
    }
}

// Under IMOSTRA_REGISTRY_ROOT, one test at a time (the variable is the process's).
[Collection("Registry")]
public class AssociationsTests
{
    static void Under(Action<string> test)
    {
        var root = $@"Software\ImostraTests\{Guid.NewGuid():N}";
        Environment.SetEnvironmentVariable("IMOSTRA_REGISTRY_ROOT", root + @"\Classes");
        try { test(root); }
        finally
        {
            Environment.SetEnvironmentVariable("IMOSTRA_REGISTRY_ROOT", null);
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    static object? Value(string key, string? name = null)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name);
    }

    [Fact]
    public void ApplyWritesEachExtensionWithItsKindAndTakesOffTheRest()
    {
        Under(root =>
        {
            var classes = root + @"\Classes";
            // Another app's default and a choice of yours for .jpg; another app's default for .png.
            using (var png = Registry.CurrentUser.CreateSubKey($@"{classes}\.png")) png.SetValue(null, "pngfile");
            using (var choice = Registry.CurrentUser.CreateSubKey($@"{root}\FileExts\.jpg\UserChoice")) choice.SetValue("ProgId", "Other");
            using (var keep = Registry.CurrentUser.CreateSubKey($@"{root}\FileExts\.png\UserChoice")) keep.SetValue("ProgId", "Other");
            Associations.Apply(@"C:\I\Imostra.exe", new Dictionary<string, string> { [".jpg"] = "image", [".mts"] = "video", [".bmov"] = "auto" });
            Assert.Equal("Imostra.Picture", Value($@"{classes}\.jpg"));
            Assert.Equal("Imostra.Video", Value($@"{classes}\.mts"));
            Assert.Equal("Imostra.Media", Value($@"{classes}\.bmov"));
            Assert.Equal("\"C:\\I\\Imostra.exe\" --show \"%1\"", Value($@"{classes}\Imostra.Video\shell\open\command"));
            Assert.Equal("", Value($@"{classes}\.jpg\OpenWithProgids", "Imostra.Picture"));
            Assert.Equal("", Value($@"{classes}\Applications\Imostra.exe\SupportedTypes", ".mts"));
            Assert.Equal("Imostra.Video", Value($@"{root}\Imostra\Capabilities\FileAssociations", ".mts"));
            Assert.Equal(@"Software\Imostra\Capabilities", Value($@"{root}\RegisteredApplications", "Imostra"));
            Assert.Null(Registry.CurrentUser.OpenSubKey($@"{root}\FileExts\.jpg\UserChoice"));
            Assert.NotNull(Registry.CurrentUser.OpenSubKey($@"{root}\FileExts\.png\UserChoice"));
            Assert.Equal("pngfile", Value($@"{classes}\.png"));
            Assert.Equal([".bmov", ".jpg", ".mts"], Associations.Registered().Order());

            // .mts and the own .bmov taken off: only Imostra's entries go; its unused file types too.
            Associations.Apply(@"C:\I\Imostra.exe", new Dictionary<string, string> { [".jpg"] = "image" });
            Assert.Null(Value($@"{classes}\.mts"));
            Assert.Null(Value($@"{classes}\.bmov"));
            Assert.Null(Registry.CurrentUser.OpenSubKey($@"{classes}\Imostra.Video"));
            Assert.Equal([".jpg"], Associations.Registered());

            // None: Imostra leaves Default apps.
            Associations.Apply(@"C:\I\Imostra.exe", new Dictionary<string, string>());
            Assert.Null(Value($@"{root}\RegisteredApplications", "Imostra"));
            Assert.Null(Value($@"{classes}\.jpg"));
            Assert.Empty(Associations.Registered());
        });
    }

    [Fact]
    public void TheFolderEntryIsWrittenRemovedAndFollowsTheExe()
    {
        Under(root =>
        {
            var classes = root + @"\Classes";
            Associations.FolderEntry(@"C:\Old\Imostra.exe", true);
            Assert.True(Associations.HasFolderEntry());
            Assert.Equal("\"C:\\Old\\Imostra.exe\" --open \"%1\"", Value($@"{classes}\Drive\shell\Imostra.Open\command"));
            Associations.Follow(@"C:\New\Imostra.exe");
            Assert.Equal("\"C:\\New\\Imostra.exe\" --open \"%1\"", Value($@"{classes}\Directory\shell\Imostra.Open\command"));
            Associations.FolderEntry(@"C:\New\Imostra.exe", false);
            Assert.False(Associations.HasFolderEntry());
        });
    }
}
