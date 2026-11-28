using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// A place name for a picture's GPS coordinates (docs/plans/08-PLAN-fullscreen-zoom-info.md 3.6). Offline first: a
/// name found once is kept in the central media store by its coordinates rounded (<see cref="Decimals"/>), so pictures
/// taken nearby share it, and a kept name is used without asking anything. Online only when the setting allows it:
/// OpenStreetMap's Nominatim, as its usage rules ask (one request a second at most, the app named, the answers kept).
/// Nothing else of Imostra goes online. Off the window's thread.
/// </summary>
static class Places
{
    /// <summary>Decimals the coordinates are rounded to: 2 is about a kilometre [chosen, not measured].</summary>
    public const int Decimals = 2;

    static readonly ConcurrentDictionary<string, string> kept = new();
    static readonly SemaphoreSlim one = new(1, 1);
    static long lastAsked;
    static readonly Lazy<HttpClient> http = new(() =>
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        // The app named, nothing of the user (Nominatim's usage rules).
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Imostra", "1.0"));
        c.DefaultRequestHeaders.AcceptLanguage.Add(new StringWithQualityHeaderValue(CultureInfo.CurrentUICulture.Name is { Length: > 0 } l ? l : "en"));
        return c;
    });

    /// <summary>The key of rounded coordinates.</summary>
    public static string Key(double lat, double lon) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(lat, Decimals):F2},{Math.Round(lon, Decimals):F2}");

    /// <summary>Signed decimal degrees from Windows' property values (their N/S, E/W); null without both.</summary>
    public static (double Lat, double Lon)? Position(JsonObject props)
    {
        static double? Raw(JsonObject p, string n) => p[n] is JsonArray a && a.Count > 1 && a[1] is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;
        static string? Shown(JsonObject p, string n) => p[n] is JsonArray a && a.Count > 0 && a[0] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        if (Raw(props, "System.GPS.LatitudeDecimal") is not { } lat || Raw(props, "System.GPS.LongitudeDecimal") is not { } lon) return null;
        if (Shown(props, "System.GPS.LatitudeRef") is { } ns && ns.StartsWith('S')) lat = -Math.Abs(lat);
        if (Shown(props, "System.GPS.LongitudeRef") is { } ew && ew.StartsWith('W')) lon = -Math.Abs(lon);
        return (lat, lon);
    }

    /// <summary>The name kept for these coordinates, or (with `online`) asked and kept; null when none.</summary>
    public static async Task<string?> Find(double lat, double lon, bool online)
    {
        var key = Key(lat, lon);
        if (kept.TryGetValue(key, out var known)) return known;
        var stored = await Task.Run(() =>
        {
            try { return Library.Central.GetPlace(key); }
            catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or ObjectDisposedException) { return null; }
        });
        if (stored is not null) return kept[key] = stored;
        if (!online) return null;
        await one.WaitAsync();
        try
        {
            if (kept.TryGetValue(key, out known)) return known;
            var wait = 1000 - (Environment.TickCount64 - Interlocked.Read(ref lastAsked));
            if (wait > 0) await Task.Delay((int)wait);
            Interlocked.Exchange(ref lastAsked, Environment.TickCount64);
            var name = await Ask(lat, lon);
            if (name is null) return null;
            kept[key] = name;
            Writer.Do(Library.Central, s => s.PutPlace(key, name));
            return name;
        }
        finally { one.Release(); }
    }

    static async Task<string?> Ask(double lat, double lon)
    {
        var url = string.Create(CultureInfo.InvariantCulture,
            $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&zoom=10&addressdetails=1&lat={lat:F5}&lon={lon:F5}");
        try
        {
            var text = await http.Value.GetStringAsync(url);
            return Name(JsonNode.Parse(text) as JsonObject);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException) { return null; }
    }

    /// <summary>"Town, Country" from Nominatim's answer; its display name when it has no town.</summary>
    internal static string? Name(JsonObject? answer)
    {
        if (answer?["address"] is not JsonObject a) return answer?["display_name"]?.GetValue<string>();
        string? Part(params string[] names) => names.Select(n => a[n]?.GetValue<string>()).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
        var town = Part("city", "town", "village", "municipality", "hamlet", "county", "state");
        var country = Part("country");
        var name = string.Join(", ", new[] { town, country }.Where(s => s is not null));
        return name.Length > 0 ? name : answer["display_name"]?.GetValue<string>();
    }
}
