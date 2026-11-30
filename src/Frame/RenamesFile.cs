// From Foldex src/RenamesFile.cs at d7e916d; plan numbers in it are Foldex's plans.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Imostra.Frame;

/// <summary>
/// renames.json (docs/plans/executed/21-PLAN-multi-rename.md 3.3): the Rename dialog's saved renames by name, for every project.
/// Written by Imostra, whole, through a temporary file; a file that cannot be read counts as empty.
/// </summary>
static class RenamesFile
{
    public const string Name = "renames.json";

    static readonly JsonDocumentOptions Options = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>{ predefined: { name: settings } }.</summary>
    public static JsonObject Load(string dataDir)
    {
        JsonObject? root = null;
        try { root = JsonNode.Parse(File.ReadAllText(Path.Combine(dataDir, Name)), documentOptions: Options) as JsonObject; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return Clean(root);
    }

    // Imostra: `size`, the Rename dialog's window's [w, h] in CSS px, and `last`, its settings when it last closed, kept
    // (docs/plans/executed/15-PLAN-rename-dialog.md 3.1, 3.11).
    static JsonObject Clean(JsonNode? root)
    {
        var clean = new JsonObject { ["predefined"] = root?["predefined"] is JsonObject p ? p.DeepClone() : new JsonObject() };
        if (root?["last"] is JsonObject last) clean["last"] = last.DeepClone();
        if (root?["size"] is JsonArray { Count: 2 } size && size.All(v => v is JsonValue n && n.TryGetValue<double>(out var d) && d > 0))
            clean["size"] = size.DeepClone();
        return clean;
    }

    public static JsonObject Save(string dataDir, JsonNode renames)
    {
        var clean = Clean(renames);
        var path = Path.Combine(dataDir, Name);
        Directory.CreateDirectory(dataDir);
        File.WriteAllText(path + ".tmp", "// The Rename dialog's saved renames (docs/plans/executed/21-PLAN-multi-rename.md). Written by Imostra.\n" +
            clean.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
        File.Move(path + ".tmp", path, true);
        return clean;
    }
}
