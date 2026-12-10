using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// Where the duplicate engine's inputs are set per folder (docs/plans/20-PLAN-duplicate-engine.md 3.10, 3.15): the
/// similarity level with its narrowing checks, and a folder's shots. Each kept in the central media store for a folder
/// and inherited by its subfolders until one has its own; the level also for the session only (until Imostra closes);
/// else the settings' default. Reads and writes the store: off the window's thread.
/// </summary>
static class DupeFolders
{
    /// <summary>A level (0 to 100) with its narrowing checks.</summary>
    public sealed record Setting(double Level, DupeChecks Checks)
    {
        public JsonObject ToJson() => new()
        {
            ["level"] = Level, ["similarName"] = Checks.SimilarName, ["closeSeconds"] = Checks.CloseSeconds, ["sameCamera"] = Checks.SameCamera,
        };

        public static Setting? From(JsonNode? o) => o is JsonObject j && Number(j["level"]) is { } level
            ? new Setting(Math.Clamp(level, 0, 100), new DupeChecks(j["similarName"]?.GetValue<bool>() == true,
                Number(j["closeSeconds"]) is > 0 and var sec ? sec : null, j["sameCamera"]?.GetValue<bool>() == true))
            : null;
    }

    /// <summary>The settings' default (Settings > Duplicates).</summary>
    public static Setting Default { get; private set; } = new(DupeScale.Default, DupeChecks.None);

    public static void Configure(JsonNode? values)
    {
        var level = Number(values?["dupeLevel"]) is { } l ? Math.Clamp(l, 0, 100) : DupeScale.Default;
        var seconds = Number(values?["dupeCloseSeconds"]) is > 0 and var sec ? sec : (double?)null;
        Default = new Setting(level, new DupeChecks(values?["dupeSimilarName"]?.GetValue<bool>() == true, seconds,
            values?["dupeSameCamera"]?.GetValue<bool>() == true));
        DupeShots.Configure(values);
    }

    // ---------- The level ----------

    static readonly ConcurrentDictionary<string, Setting> session = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A folder's level and checks, and where they come from: "session", "folder" (its own or a parent's: then
    /// `Folder` names it) or "default".</summary>
    public static (double Level, DupeChecks Checks, string From, string? Folder) Level(string folder)
    {
        foreach (var f in Up(folder))
        {
            if (session.TryGetValue(f, out var s)) return (s.Level, s.Checks, "session", f);
            if (Setting.From(Kept(f, "level")) is { } k) return (k.Level, k.Checks, "folder", f);
        }
        return (Default.Level, Default.Checks, "default", null);
    }

    /// <summary>A level for the session, for the folder and its subfolders; null: the session's dropped.</summary>
    public static void ForSession(string folder, Setting? setting)
    {
        if (setting is null) session.TryRemove(Norm(folder), out _);
        else session[Norm(folder)] = setting;
    }

    /// <summary>Every session level forgotten (Imostra closing; the tests).</summary>
    public static void ForgetSession() => session.Clear();

    /// <summary>Kept for the folder (and its subfolders), the session's for it dropped; null: the folder's own dropped
    /// (back to its parent's or the default).</summary>
    public static void Keep(string folder, Setting? setting)
    {
        session.TryRemove(Norm(folder), out _);
        Library.Central.PutFolder(Norm(folder), "level", setting?.ToJson().ToJsonString());
    }

    // ---------- The shots ----------

    /// <summary>A folder's shots: its own or a parent's choice, else the default (DupeShots.Default, looking at the disk).</summary>
    public static DupeShots.Choice Shots(string folder)
    {
        foreach (var f in Up(folder))
            if (DupeShots.Choice.From(Kept(f, "shots")) is { } c) return c;
        return DupeShots.Default(folder);
    }

    /// <summary>Kept for the folder and its subfolders; null: dropped.</summary>
    public static void KeepShots(string folder, DupeShots.Choice? choice) =>
        Library.Central.PutFolder(Norm(folder), "shots", choice?.ToJson().ToJsonString());

    // ---------- ----------

    /// <summary>A number from a setting, whatever it was made from (parsed JSON, or an int or double put in).</summary>
    static double? Number(JsonNode? n) =>
        n is JsonValue && double.TryParse(n.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    static string Norm(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    static IEnumerable<string> Up(string folder)
    {
        for (var f = Norm(folder); !string.IsNullOrEmpty(f); f = Path.GetDirectoryName(f) ?? "")
            yield return Path.TrimEndingDirectorySeparator(f);
    }

    static JsonNode? Kept(string folder, string what) =>
        Library.Central.GetFolder(folder, what) is { } text ? JsonNode.Parse(text) : null;

    /// <summary>A level as the ribbon shows it ("Similarity 85%").</summary>
    public static string Title(double level) => string.Format(CultureInfo.InvariantCulture, "Similarity {0:0}%", level);
}
