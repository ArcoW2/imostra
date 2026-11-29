using Imostra.Media;

namespace Imostra.Tests;

/// <summary>Whether folders are there (docs/plans/executed/07-PLAN-preload.md 3.8): a folder and every folder above it, nothing
/// asked below one that is not there.</summary>
public class AvailabilityTests
{
    [Fact]
    public void AFolderComesWithEveryFolderAboveItsDriveOrShareFirst()
    {
        Assert.Equal([@"E:\", @"E:\a", @"E:\a\b"], Availability.Chain(@"E:\a\b\"));
        Assert.Equal([@"E:\"], Availability.Chain(@"E:\"));
        Assert.Equal([@"\\server\share", @"\\server\share\x"], Availability.Chain(@"\\server\share\x"));
        Assert.Empty(Availability.Chain(@"\\server"));
        Assert.Empty(Availability.Chain("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}"));
    }

    [Fact]
    public async Task AFolderGoneIsNotThereAndNeitherIsWhatWasInIt()
    {
        var top = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "imostra-available-" + Guid.NewGuid().ToString("N"))).FullName;
        var kept = Directory.CreateDirectory(Path.Combine(top, "kept")).FullName;
        var gone = Path.Combine(top, "gone");
        try
        {
            var deep = Path.Combine(gone, "deeper");
            var answer = await Availability.Check([kept, deep]);
            Assert.True(answer[top]!.GetValue<bool>());
            Assert.True(answer[kept]!.GetValue<bool>());
            Assert.False(answer[gone]!.GetValue<bool>());
            Assert.False(answer[deep]!.GetValue<bool>());
            Assert.True(answer[Path.GetPathRoot(top)!]!.GetValue<bool>());
        }
        finally { Directory.Delete(top, true); }
    }
}
