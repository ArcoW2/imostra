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

    // Imostra: removed profiles (docs/plans/executed/05-PLAN-frame-trim.md 3.2): ProfileDir, ProfilesPath.


    public static string StateDir(string dataDir) => Path.Combine(dataDir, StateName);

    public static string StatePath(string dataDir, string name) => Path.Combine(StateDir(dataDir), name);
}
