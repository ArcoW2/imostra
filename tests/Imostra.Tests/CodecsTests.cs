using ImageMagick;
using Imostra.Media;

namespace Imostra.Tests;

/// <summary>The one place that picks a codec (docs/plans/19-PLAN-convert.md 3.11): Magick.NET reads every format Imostra
/// offers, so a type shows on a PC without Windows' codec for it. The RAW cases on the Minolta MRW of the test folder
/// (D:\prive\_TestImg); without it, nothing to check there.</summary>
public class CodecsTests
{
    const string Raw = @"D:\prive\_TestImg\withRaw\PICT3808.MRW";

    [Fact]
    public void MagickReadsTheFormatsOfferedAndEveryRawType()
    {
        foreach (var ext in new[] { ".jpg", ".png", ".tif", ".webp", ".heic", ".avif", ".jxl", ".bmp", ".gif", ".cr3", ".nef", ".dng", ".mrw" })
            Assert.Contains(ext, Codecs.ReadExtensions);
        // So a type shows even when Windows has no decoder for it.
        var kinds = MediaTypes.From(Codecs.ReadExtensions, []);
        Assert.Equal(MediaTypes.Kind.Image, kinds[".jxl"]);
        Assert.Equal(MediaTypes.Kind.Raw, kinds[".cr3"]);
    }

    [Fact]
    public void TheWriteTypesStartWithJpegAndHoldNoRaw()
    {
        var names = Codecs.WriteTypes.Select(t => t.Name).ToList();
        Assert.Equal("JPEG", names[0]);
        Assert.Contains("WebP", names);
        Assert.Contains("JPEG XL", names);
        Assert.DoesNotContain(Codecs.WriteTypes, t => MediaTypes.RawTypes.Contains(t.Ext));
    }

    [Fact]
    public void APictureIsTurnedUprightByItsOwnOrientationAndMadeSmall()
    {
        var dir = Directory.CreateTempSubdirectory("imostra-codecs-").FullName;
        try
        {
            // 300 x 100 stored, orientation 6 (turned right to stand): upright it is 100 wide, 300 high.
            var path = Path.Combine(dir, "turned.jpg");
            using (var image = new MagickImage(MagickColors.Red, 300, 100))
            {
                var exif = new ExifProfile();
                exif.SetValue(ExifTag.Orientation, (ushort)6);
                image.SetProfile(exif);
                image.Orientation = ImageMagick.Orientation.RightTop;   // written over the EXIF value on Write
                image.Write(path, MagickFormat.Jpeg);
            }
            using (var read = Codecs.Read(path)) Assert.Equal((100u, 300u), (read.Width, read.Height));
            var made = Codecs.Picture(path, 150);
            Assert.NotNull(made);
            using var bitmap = made!.Value.Bitmap;
            Assert.Equal(6, made.Value.Own);
            Assert.Equal((50, 150), (bitmap.Width, bitmap.Height));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void ARawIsShownFromItsPreviewOrDeveloped()
    {
        if (!File.Exists(Raw)) return;
        Assert.NotNull(Codecs.RawPreview(Raw));
        // Small: from the embedded preview; larger than it: developed.
        foreach (var size in new[] { 256, 3000 })
        {
            var made = Codecs.Picture(Raw, size);
            Assert.NotNull(made);
            using var bitmap = made!.Value.Bitmap;
            Assert.True(Math.Max(bitmap.Width, bitmap.Height) <= size, $"{bitmap.Width} x {bitmap.Height} for {size}");
            Assert.True(Math.Max(bitmap.Width, bitmap.Height) >= Math.Min(size, 1000), $"{bitmap.Width} x {bitmap.Height} for {size}");
        }
    }

    [Fact]
    public void WhatMagickCannotReadGivesNoPicture()
    {
        var dir = Directory.CreateTempSubdirectory("imostra-codecs-").FullName;
        try
        {
            var path = Path.Combine(dir, "broken.jpg");
            File.WriteAllText(path, "not a picture");
            Assert.Null(Codecs.Picture(path, 100));
            Assert.Null(Codecs.Picture(Path.Combine(dir, "x.txt"), 100));
        }
        finally { Directory.Delete(dir, true); }
    }
}
