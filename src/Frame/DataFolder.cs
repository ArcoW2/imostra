// From Foldex src/DataFolder.cs at d7e916d; plan numbers in it are Foldex's plans.
namespace Imostra.Frame;

/// <summary>
/// The data folder (%LOCALAPPDATA%\Imostra, or IMOSTRA_DATA): your settings at the top (settings.json), what Imostra
/// remembers by itself in State\ (state.json, EBWebView\).
/// </summary>
static class DataFolder
{
    public const string StateName = "State";

    /// <summary>The data folder: IMOSTRA_DATA when set (a test copy, away from the real state), else
    /// %LOCALAPPDATA%\Imostra.</summary>
    public static string Resolve(string? variable, string localAppData) =>
        variable is { Length: > 0 } dir ? dir : Path.Combine(localAppData, "Imostra");

    /// <summary>The folder of the profiles other than Default, under the top folder (docs/plans/executed/41-PLAN-profiles.md 3.1).</summary>
    public const string ProfilesName = "Profiles";

    /// <summary>A profile's data folder: Default's is the top folder, as Imostra had before profiles; any other's is
    /// Profiles\&lt;number&gt;\ under it.</summary>
    public static string ProfileDir(string top, int profile) =>
        profile == ProfileStore.Default ? top : Path.Combine(top, ProfilesName, profile.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The list of profiles: in the top folder's State\, whichever profile reads it.</summary>
    public static string ProfilesPath(string top) => StatePath(top, ProfileStore.FileName);

    public static string StateDir(string dataDir) => Path.Combine(dataDir, StateName);

    public static string StatePath(string dataDir, string name) => Path.Combine(StateDir(dataDir), name);
}
