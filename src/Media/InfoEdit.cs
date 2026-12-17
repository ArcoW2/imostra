using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Imostra.Media;

/// <summary>
/// The information panel's reading and writing (docs/plans/executed/11-PLAN-fullscreen-info-panel.md 3.2, 3.5, 3.7): every
/// property Explorer's Details tab shows for a file (its type's System.PropList.FullDetails, in its groups, also the
/// empty ones, so they can be filled in), then the others the file has; per property its kind, its value as Explorer
/// shows it and as it is edited, and whether Windows can write it. Writing goes through the file's property store
/// (Windows' handlers), all changes in one commit, the file's dates kept when asked. Run on an STA thread.
/// </summary>
static class InfoEdit
{
    /// <summary>Pseudo properties for GPS (3.5): the decimal latitude and longitude, written as Windows wants them.</summary>
    public const string GpsLat = "gps:lat", GpsLon = "gps:lon";

    /// <summary>{ groups: [{ title, fields: [{ name, title, kind, shown, value, writable }] }] }; kind text, list, number,
    /// date, bool or rating; value as edited (a list an array of strings, a date ms since 1970).</summary>
    public static JsonObject Read(string path, bool learn = false)
    {
        var groups = new JsonArray();
        var iid = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, GpsDefault, ref iid, out var store) < 0)
            return new JsonObject { ["groups"] = groups, ["error"] = "Windows cannot read the information of this file." };
        try
        {
            var caps = store as IPropertyStoreCapabilities;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // The values read, as a pane's columns keep them: for the information panel (`learn`) kept in the media
            // store too (Library.Learn), so Convert,
            // Rename and the columns do not read the file again for them.
            var learned = new Dictionary<string, (string? Shown, double? Raw, bool Date)>(StringComparer.Ordinal);
            JsonArray? fields = null;
            void Group(string title)
            {
                fields = [];
                groups.Add(new JsonObject { ["title"] = title, ["fields"] = fields });
            }
            // Explorer's Details: its groups and properties in its order.
            foreach (var name in FullDetails(store))
            {
                if (!seen.Add(name)) continue;
                if (name.StartsWith("System.PropGroup.", StringComparison.OrdinalIgnoreCase))
                {
                    Group(Title(name) ?? name["System.PropGroup.".Length..]);
                    continue;
                }
                if (Field(store, caps, name, learned: learned) is { } f) { if (fields is null) Group(""); fields!.Add(f); }
            }
            // The rest the file has, under Other.
            var others = new List<JsonObject>();
            store.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                if (store.GetAt(i, out var key) < 0 || NameOf(key) is not { } name || !seen.Add(name)) continue;
                if (Field(store, caps, name, onlyWithValue: true, learned) is { } f) others.Add(f);
            }
            if (others.Count > 0)
            {
                Group("Other");
                foreach (var f in others.OrderBy(f => f["title"]!.GetValue<string>(), StringComparer.CurrentCultureIgnoreCase)) fields!.Add(f);
            }
            // The decimal GPS position: shown when there is one, and always where it can be written (JPEG, TIFF:
            // through WIC, GpsWrite), so one can be added.
            var lat = Decimal(store, "System.GPS.LatitudeDecimal");
            var lon = Decimal(store, "System.GPS.LongitudeDecimal");
            var gpsWritable = GpsWritable(path);
            if (lat is not null && lon is not null || gpsWritable)
            {
                var gps = groups.OfType<JsonObject>().FirstOrDefault(g => g["title"]!.GetValue<string>() == "GPS");
                if (gps is null) { Group("GPS"); gps = (JsonObject)groups[^1]!; }
                var list = (JsonArray)gps["fields"]!;
                var reason = gpsWritable ? null : GpsReason;
                list.Insert(0, new JsonObject { ["name"] = GpsLat, ["title"] = "Latitude (decimal)", ["kind"] = "number", ["shown"] = lat?.ToString("0.######"), ["value"] = lat, ["writable"] = gpsWritable, ["reason"] = reason });
                list.Insert(1, new JsonObject { ["name"] = GpsLon, ["title"] = "Longitude (decimal)", ["kind"] = "number", ["shown"] = lon?.ToString("0.######"), ["value"] = lon, ["writable"] = gpsWritable, ["reason"] = reason });
            }
            if (learn) Library.Learn(path, learned);
        }
        finally { Marshal.ReleaseComObject(store); }
        // Groups left empty (a group header with nothing Windows knows under it) out.
        foreach (var g in groups.OfType<JsonObject>().Where(g => ((JsonArray)g["fields"]!).Count == 0).ToList()) groups.Remove(g);
        return new JsonObject { ["groups"] = groups };
    }

    /// <summary>The changes ({ name: value as Read gives it }) written in one commit; the file's created and modified
    /// dates set back after when `keepDates`. Null, or Windows' message.</summary>
    public static string? Write(string path, JsonObject changes, bool keepDates)
    {
        DateTime created = default, modified = default;
        if (keepDates)
            try { (created, modified) = (File.GetCreationTimeUtc(path), File.GetLastWriteTimeUtc(path)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { keepDates = false; }
        // GPS: Windows' property system does not write it; WIC does, after the rest (GpsWrite).
        var gpsChanged = changes.ContainsKey(GpsLat) || changes.ContainsKey(GpsLon);
        double? gpsLat = null, gpsLon = null;
        var iid = typeof(IPropertyStore).GUID;
        if (gpsChanged && SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, GpsDefault, ref iid, out var reading) >= 0)
            try
            {
                gpsLat = changes.ContainsKey(GpsLat) ? changes[GpsLat]?.GetValue<double>() : Decimal(reading, "System.GPS.LatitudeDecimal");
                gpsLon = changes.ContainsKey(GpsLon) ? changes[GpsLon]?.GetValue<double>() : Decimal(reading, "System.GPS.LongitudeDecimal");
            }
            finally { Marshal.ReleaseComObject(reading); }
        var others = changes.Where(c => c.Key is not (GpsLat or GpsLon)).ToList();
        if (others.Count > 0 && Commit(path, others) is { } failed) return failed;
        if (gpsChanged)
        {
            if (gpsLat is null != gpsLon is null) return "GPS: give both the latitude and the longitude, or neither.";
            if (GpsWrite.Set(path, gpsLat, gpsLon) is { } gpsError) return gpsError;
        }
        if (keepDates)
            try
            {
                File.SetCreationTimeUtc(path, created);
                File.SetLastWriteTimeUtc(path, modified);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"Saved, but the dates could not be kept: {ex.Message}"; }
        return null;
    }

    // The changes but GPS set through the property store, all in one commit.
    static string? Commit(string path, List<KeyValuePair<string, JsonNode?>> changes)
    {
        var iid = typeof(IPropertyStore).GUID;
        var hr = SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, GpsReadWrite, ref iid, out var store);
        if (hr < 0) return Message(hr);
        try
        {
            foreach (var (name, value) in changes)
            {
                if (PSGetPropertyKeyFromName(name, out var key) < 0) return $"Windows does not know {name}.";
                var vt = TypeOf(key);
                var pv = ToPropVariant(value, vt);
                try
                {
                    hr = store.SetValue(ref key, ref pv);
                    if (hr < 0) return $"{Title(name) ?? name}: {Message(hr)}";
                }
                finally { PropVariantClear(ref pv); }
            }
            hr = store.Commit();
            if (hr < 0) return Message(hr);
        }
        finally { Marshal.ReleaseComObject(store); }
        return null;
    }

    // ---------- Several files (3.6) ----------

    /// <summary>The files' information read on an STA thread of its own and merged (<see cref="Merge"/>).</summary>
    public static Task<JsonObject> ReadMany(IReadOnlyList<string> ids, bool sidecars = true) =>
        Frame.Shell.StaWorker.Once("info", () => Merge(ids.Select(id => sidecars && RawOrientation.IsRaw(id) ? WithSidecar(Read(id, true), id) : Read(id, true)).ToList()));

    // A RAW whose changes go to its sidecar (plan 14 3.3): the fields a sidecar keeps editable, their values the
    // sidecar's where it has them; one the RAW's Details do not list added to Description (GPS: to GPS).
    static JsonObject WithSidecar(JsonObject read, string path)
    {
        var side = Sidecar.Read(path);
        var groups = read["groups"] as JsonArray ?? [];
        JsonArray GroupOf(string title)
        {
            var g = groups.OfType<JsonObject>().FirstOrDefault(x => x["title"]?.GetValue<string>() == title);
            if (g is null) groups.Insert(title == "GPS" ? groups.Count : 0, g = new JsonObject { ["title"] = title, ["fields"] = new JsonArray() });
            return (JsonArray)g["fields"]!;
        }
        foreach (var name in Sidecar.Names)
        {
            var f = groups.OfType<JsonObject>().SelectMany(g => g["fields"]!.AsArray().OfType<JsonObject>()).FirstOrDefault(x => x["name"]?.GetValue<string>() == name);
            if (f is null)
            {
                var gps = name is GpsLat or GpsLon;
                f = new JsonObject
                {
                    ["name"] = name, ["title"] = gps ? (name == GpsLat ? "Latitude (decimal)" : "Longitude (decimal)") : Title(name) ?? name,
                    ["kind"] = name switch { "System.Rating" => "rating", "System.Keywords" or "System.Author" => "list", GpsLat or GpsLon => "number",
                        Sidecar.Taken => "date", _ => "text" },
                };
                GroupOf(gps ? "GPS" : "Description").Add(f);
            }
            f["writable"] = true;
            f["reason"] = null;
            f["sidecar"] = true;
            if (side.TryGetValue(name, out var v))
            {
                f["value"] = v?.DeepClone();
                f["shown"] = v is JsonArray a ? string.Join("; ", a.Select(n => n?.ToString()))
                    : name == Sidecar.Taken && v is not null ? DateTimeOffset.FromUnixTimeMilliseconds((long)v.GetValue<double>()).ToLocalTime().DateTime.ToString("g", System.Globalization.CultureInfo.CurrentCulture)
                    : v?.ToString();
            }
        }
        read["groups"] = groups;
        return read;
    }

    /// <summary>Several files' information as one: the groups and fields in the order they come; a field with the same
    /// value in all keeps it, else its value is null and it is `mixed`; writable when it is in any (Save says which
    /// files refused). `count`: how many files.</summary>
    internal static JsonObject Merge(IReadOnlyList<JsonObject> reads)
    {
        if (reads.Count == 1)
        {
            var one = (JsonObject)reads[0].DeepClone();
            one["count"] = 1;
            one["dateOrder"] = DateOrder();
            return one;
        }
        var groups = new List<(string Title, List<string> Names)>();
        var fields = new Dictionary<string, (JsonObject Field, List<string?> Values, List<string?> Shown, bool Writable)>();
        foreach (var read in reads)
            foreach (var g in read["groups"]!.AsArray().OfType<JsonObject>())
            {
                var title = g["title"]!.GetValue<string>();
                var group = groups.FirstOrDefault(x => x.Title == title);
                if (group.Names is null) groups.Add(group = (title, []));
                foreach (var f in g["fields"]!.AsArray().OfType<JsonObject>())
                {
                    var name = f["name"]!.GetValue<string>();
                    if (!fields.TryGetValue(name, out var have))
                    {
                        have = ((JsonObject)f.DeepClone(), [], [], false);
                        group.Names.Add(name);
                    }
                    have.Values.Add(f["value"]?.ToJsonString());
                    have.Shown.Add(f["shown"]?.GetValue<string>());
                    fields[name] = have with { Writable = have.Writable || f["writable"]?.GetValue<bool>() == true };
                }
            }
        var result = new JsonArray();
        foreach (var (title, names) in groups)
        {
            var list = new JsonArray();
            foreach (var name in names)
            {
                var (field, values, shown, writable) = fields[name];
                // A file without the field counts as empty: it differs from one that has a value.
                while (values.Count < reads.Count) { values.Add(null); shown.Add(null); }
                var same = values.Distinct().Count() == 1;
                field["value"] = same && values[0] is { } v ? JsonNode.Parse(v) : null;
                field["shown"] = same ? shown[0] : null;
                field["mixed"] = !same;
                field["writable"] = writable;
                if (writable) field["reason"] = null;
                list.Add(field);
            }
            result.Add(new JsonObject { ["title"] = title, ["fields"] = list });
        }
        return new JsonObject { ["groups"] = result, ["count"] = reads.Count, ["dateOrder"] = DateOrder() };
    }

    /// <summary>The order of day, month and year in Windows' short date (the regional settings): "DMY", "MDY" or
    /// "YMD"; the panel reads a typed 01/02/2012 by it (infopanel.js readDate).</summary>
    internal static string DateOrder()
    {
        var pattern = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern;
        var order = string.Concat("dMy".Select(c => (c, at: pattern.IndexOf(c))).Where(x => x.at >= 0).OrderBy(x => x.at)
            .Select(x => char.ToUpperInvariant(x.c)));
        return order is "DMY" or "MDY" or "YMD" ? order : "DMY";
    }

    /// <summary>The changes written to every file (an STA thread of its own): { errors: [{ id, error }] }. A file written
    /// is read again by the media store (its dates may be the same as before).</summary>
    public static Task<JsonObject> SaveMany(IReadOnlyList<string> ids, JsonObject changes, bool keepDates, bool sidecars = true) =>
        Frame.Shell.StaWorker.Once("info save", () =>
        {
            var errors = new JsonArray();
            foreach (var id in ids)
            {
                // A RAW: its changes to its sidecar (plan 14), the RAW not written.
                var error = sidecars && RawOrientation.IsRaw(id)
                    ? (changes.FirstOrDefault(c => !Sidecar.Names.Contains(c.Key)) is { Key: { } other }
                        ? $"{Title(other) ?? other} is not kept in a sidecar; the RAW itself cannot be written"
                        : Sidecar.Write(id, changes.Select(c => new KeyValuePair<string, JsonNode?>(c.Key, c.Value?.DeepClone()))))
                    : Write(id, changes, keepDates);
                if (error is not null) errors.Add(new JsonObject { ["id"] = id, ["error"] = error });
                else Library.InfoWritten(id);
            }
            return new JsonObject { ["errors"] = errors };
        });

    // ---------- Reading ----------

    static IEnumerable<string> FullDetails(IPropertyStore store)
    {
        if (PSGetPropertyKeyFromName("System.PropList.FullDetails", out var key) < 0 || store.GetValue(ref key, out var value) < 0) yield break;
        string? list;
        try { list = value.vt == VtLpwstr ? Marshal.PtrToStringUni(value.p) : null; }
        finally { PropVariantClear(ref value); }
        foreach (var part in (list ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            yield return part.StartsWith("prop:", StringComparison.OrdinalIgnoreCase) ? part[5..].TrimStart('*', '~') : part.TrimStart('*', '~');
    }

    static JsonObject? Field(IPropertyStore store, IPropertyStoreCapabilities? caps, string name, bool onlyWithValue = false,
        Dictionary<string, (string? Shown, double? Raw, bool Date)>? learned = null)
    {
        if (PSGetPropertyKeyFromName(name, out var key) < 0) return null;
        var title = Title(name);
        if (string.IsNullOrWhiteSpace(title)) return null;
        var vt = TypeOf(key);
        var kind = name == "System.Rating" ? "rating" : KindOf(vt);
        string? shown = null;
        JsonNode? raw = null;
        if (store.GetValue(ref key, out var value) >= 0)
            try
            {
                if (value.vt != 0)
                {
                    if (PSFormatForDisplayAlloc(ref key, ref value, 0, out var text) >= 0) shown = DirectionMarks.Replace(text, "").Trim();
                    raw = RawOf(ref value);
                    // As ShellProps.Values gives it: a date as ms since 1970 (marked), a bool 1 or 0, a number; else none.
                    if (learned is not null)
                        learned[name] = (shown, value.vt == VtFiletime ? DateTimeOffset.FromFileTime(value.l).ToUnixTimeMilliseconds()
                            : value.vt == VtBool ? ((short)value.l != 0 ? 1 : 0)
                            : NumberTypes.Contains(value.vt) && PropVariantToDouble(ref value, out var d) >= 0 ? d : null, value.vt == VtFiletime);
                }
                else learned?.TryAdd(name, (null, null, false));
            }
            finally { PropVariantClear(ref value); }
        if (onlyWithValue && string.IsNullOrEmpty(shown)) return null;
        var gps = name.StartsWith("System.GPS.", StringComparison.OrdinalIgnoreCase);
        // A value Windows names (Metering mode: Pattern): edited as a list of its names (3.5).
        var choices = kind is "number" or "text" ? Choices(key) : null;
        if (choices is not null) kind = "choice";
        // A number Windows shows with a unit and no list of names (1/80 sec.): its raw number means nothing to a reader.
        var named = kind == "number" && !string.IsNullOrEmpty(shown) && !double.TryParse(shown, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.CurrentCulture, out _);
        var writable = kind != "other" && !gps && !named && Writable(caps, name);
        return new JsonObject
        {
            ["name"] = name, ["title"] = title, ["kind"] = kind == "other" ? "text" : kind, ["shown"] = shown, ["value"] = raw, ["writable"] = writable,
            ["choices"] = choices,
            ["reason"] = writable ? null : gps ? GpsReason : named ? "Shown by Windows with a unit: Imostra does not edit it"
                : kind == "other" ? "Imostra cannot edit a value of this kind" : "Windows cannot write this for this file type",
        };
    }

    static bool Writable(IPropertyStoreCapabilities? caps, string name)
    {
        if (PSGetPropertyKeyFromName(name, out var key) < 0) return false;
        if (caps is not null) return caps.IsPropertyWritable(ref key) == 0;   // S_OK writable, S_FALSE not
        var iid = typeof(IPropertyDescription).GUID;
        if (PSGetPropertyDescription(ref key, ref iid, out var d) < 0) return false;
        try { return d.GetTypeFlags(PdtfIsInnate, out var flags) >= 0 && (flags & PdtfIsInnate) == 0; }
        finally { Marshal.ReleaseComObject(d); }
    }

    static string KindOf(ushort vt) => vt switch
    {
        VtLpwstr or VtBstr => "text",
        VtVector | VtLpwstr => "list",
        VtFiletime => "date",
        VtBool => "bool",
        2 or 3 or 4 or 5 or 16 or 17 or 18 or 19 or 20 or 21 or 22 or 23 => "number",
        _ => "other",
    };

    static JsonNode? RawOf(ref PropVariant v)
    {
        switch (v.vt)
        {
            case VtLpwstr: return Marshal.PtrToStringUni(v.p);
            case VtBstr: return Marshal.PtrToStringBSTR(v.p);
            case VtFiletime: return DateTimeOffset.FromFileTime(v.l).ToUnixTimeMilliseconds();
            case VtBool: return (short)v.l != 0;
            case VtVector | VtLpwstr:
            {
                var list = new JsonArray();
                var n = (int)(uint)v.l;   // the count, then the pointer to the strings
                for (var i = 0; i < n; i++) list.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(v.elems + i * IntPtr.Size)));
                return list;
            }
        }
        return PropVariantToDouble(ref v, out var d) >= 0 ? d : null;
    }

    static double? Decimal(IPropertyStore store, string name)
    {
        if (PSGetPropertyKeyFromName(name, out var key) < 0 || store.GetValue(ref key, out var v) < 0) return null;
        try { return v.vt != 0 && PropVariantToDouble(ref v, out var d) >= 0 ? d : null; }
        finally { PropVariantClear(ref v); }
    }

    // The values a property names (its description's list: Metering mode's Pattern, Spot, ...): [{ value, text }]; null
    // when it has none, or not only single values (ranges).
    static JsonArray? Choices(PropertyKey key)
    {
        var iid = typeof(IPropertyDescription).GUID;
        if (PSGetPropertyDescription(ref key, ref iid, out var d) < 0) return null;
        try
        {
            var listIid = typeof(IPropertyEnumTypeList).GUID;
            if (d.GetEnumTypeList(ref listIid, out var list) < 0 || list is null) return null;
            try
            {
                if (list.GetCount(out var count) < 0 || count == 0) return null;
                var choices = new JsonArray();
                var typeIid = typeof(IPropertyEnumType).GUID;
                for (uint i = 0; i < count; i++)
                {
                    if (list.GetAt(i, ref typeIid, out var e) < 0) continue;
                    try
                    {
                        if (e.GetEnumType(out var type) < 0 || type != PetDiscreteValue) return null;   // a range: no list
                        if (e.GetValue(out var v) < 0) continue;
                        try
                        {
                            JsonNode? value = v.vt == VtLpwstr ? Marshal.PtrToStringUni(v.p) : PropVariantToDouble(ref v, out var n) >= 0 ? n : null;
                            if (value is null || e.GetDisplayText(out var text) < 0 || string.IsNullOrWhiteSpace(text)) continue;
                            choices.Add(new JsonObject { ["value"] = value, ["text"] = text });
                        }
                        finally { PropVariantClear(ref v); }
                    }
                    finally { Marshal.ReleaseComObject(e); }
                }
                return choices.Count > 0 ? choices : null;
            }
            finally { Marshal.ReleaseComObject(list); }
        }
        finally { Marshal.ReleaseComObject(d); }
    }

    const int PetDiscreteValue = 0;

    static string? Title(string name)
    {
        if (PSGetPropertyKeyFromName(name, out var key) < 0) return null;
        var iid = typeof(IPropertyDescription).GUID;
        if (PSGetPropertyDescription(ref key, ref iid, out var d) < 0) return null;
        try { return d.GetDisplayName(out var title) >= 0 ? title : null; }
        finally { Marshal.ReleaseComObject(d); }
    }

    static string? NameOf(PropertyKey key)
    {
        var iid = typeof(IPropertyDescription).GUID;
        if (PSGetPropertyDescription(ref key, ref iid, out var d) < 0) return null;
        try { return d.GetCanonicalName(out var name) >= 0 ? name : null; }
        finally { Marshal.ReleaseComObject(d); }
    }

    static ushort TypeOf(PropertyKey key)
    {
        var iid = typeof(IPropertyDescription).GUID;
        if (PSGetPropertyDescription(ref key, ref iid, out var d) < 0) return 0;
        try { return d.GetPropertyType(out var vt) >= 0 ? vt : (ushort)0; }
        finally { Marshal.ReleaseComObject(d); }
    }

    // ---------- Writing ----------

    // A value as the page edits it, as the PROPVARIANT of the property's type; null or "" empties it.
    static PropVariant ToPropVariant(JsonNode? value, ushort vt)
    {
        var pv = default(PropVariant);
        if (value is null || value is JsonValue s0 && s0.TryGetValue<string>(out var e) && e.Length == 0) return pv;   // VT_EMPTY
        PropVariant src;
        switch (vt)
        {
            case VtVector | VtLpwstr:
            {
                var items = value is JsonArray a ? a.Select(n => n?.GetValue<string>() ?? "").ToArray()
                    : value.GetValue<string>().Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                Check(InitPropVariantFromStringVector(items, (uint)items.Length, out pv));
                return pv;
            }
            case VtFiletime:
                return new PropVariant { vt = VtFiletime, l = DateTimeOffset.FromUnixTimeMilliseconds((long)value.GetValue<double>()).ToFileTime() };
            case VtBool:
                return new PropVariant { vt = VtBool, l = value.GetValue<bool>() ? -1 : 0 };
            case VtLpwstr:
                return new PropVariant { vt = VtLpwstr, p = Marshal.StringToCoTaskMemUni(value.ToString()) };
            default:
                // A number (or other type): from a double or text, changed to the property's type by Windows.
                src = value is JsonValue jv && jv.TryGetValue<double>(out var d)
                    ? new PropVariant { vt = VtR8, l = BitConverter.DoubleToInt64Bits(d) }
                    : new PropVariant { vt = VtLpwstr, p = Marshal.StringToCoTaskMemUni(value.ToString()) };
                try
                {
                    if (vt == 0) return src.vt == VtR8 ? src : throw new ArgumentException("no type");
                    Check(PropVariantChangeType(out pv, ref src, 0, vt));
                    return pv;
                }
                finally { if (src.vt == VtLpwstr) PropVariantClear(ref src); }
        }
    }

    /// <summary>A decimal degree as whole degrees, whole minutes and seconds (the sign left out: the Ref says it).</summary>
    internal static (double Deg, double Min, double Sec) Dms(double value)
    {
        var a = Math.Abs(value);
        var deg = Math.Floor(a);
        var minutes = (a - deg) * 60;
        var min = Math.Floor(minutes);
        var sec = Math.Round((minutes - min) * 60, 4);
        if (sec >= 60) { sec = 0; min++; }
        if (min >= 60) { min = 0; deg++; }
        return (deg, min, sec);
    }

    static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    static string Message(int hr) => Marshal.GetExceptionForHR(hr)?.Message ?? $"error 0x{hr:X8}";

    static readonly System.Text.RegularExpressions.Regex DirectionMarks = new("[\u200E\u200F\u202A-\u202E]");

    const string GpsReason = "A GPS position can be written to JPEG and TIFF files only";
    static bool GpsWritable(string path) => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".jfif" or ".tif" or ".tiff";
    const int GpsDefault = 0, GpsReadWrite = 2, PdtfIsInnate = 0x2;
    const ushort VtBstr = 8, VtBool = 11, VtR8 = 5, VtLpwstr = 31, VtFiletime = 64, VtVector = 0x1000;
    static readonly HashSet<ushort> NumberTypes = [2, 3, 4, 5, 16, 17, 18, 19, 20, 21, 22, 23];   // as ShellProps

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct PropertyKey
    {
        public Guid fmtid;
        public uint pid;
    }

    // PROPVARIANT: the type, 6 bytes reserved, then the value (8 bytes; a vector: its count, then its pointer).
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    struct PropVariant
    {
        [FieldOffset(0)] public ushort vt;
        [FieldOffset(8)] public long l;
        [FieldOffset(8)] public IntPtr p;
        [FieldOffset(16)] public IntPtr elems;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("c8e2d566-186e-4d49-bf41-6909ead56acc"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStoreCapabilities
    {
        [PreserveSig] int IsPropertyWritable(ref PropertyKey key);
    }

    // The methods up to GetEnumTypeList, in their order; the rest are not called.
    [ComImport, Guid("6f79d558-3e96-4549-a1d1-7d75d2288814"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyDescription
    {
        [PreserveSig] int GetPropertyKey(out PropertyKey key);
        [PreserveSig] int GetCanonicalName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int GetPropertyType(out ushort vt);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int GetEditInvitation(out IntPtr invitation);
        [PreserveSig] int GetTypeFlags(int mask, out int flags);
        [PreserveSig] int GetViewFlags(out int flags);
        [PreserveSig] int GetDefaultColumnWidth(out uint chars);
        [PreserveSig] int GetDisplayType(out int display);
        [PreserveSig] int GetColumnState(out int flags);
        [PreserveSig] int GetGroupingRange(out int range);
        [PreserveSig] int GetRelativeDescriptionType(out int type);
        [PreserveSig] int GetRelativeDescription(IntPtr a, IntPtr b, out IntPtr desc1, out IntPtr desc2);
        [PreserveSig] int GetSortDescription(out int sort);
        [PreserveSig] int GetSortDescriptionLabel(int descending, out IntPtr label);
        [PreserveSig] int GetAggregationType(out int type);
        [PreserveSig] int GetConditionType(out int condition, out int op);
        [PreserveSig] int GetEnumTypeList(ref Guid riid, out IPropertyEnumTypeList list);
    }

    [ComImport, Guid("a99400f4-3d84-4557-94ba-1242fb2cc9a6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyEnumTypeList
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, ref Guid riid, out IPropertyEnumType type);
    }

    [ComImport, Guid("11e1fbf9-2d56-4a6b-8db3-7cd193a471f2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyEnumType
    {
        [PreserveSig] int GetEnumType(out int type);
        [PreserveSig] int GetValue(out PropVariant value);
        [PreserveSig] int GetRangeMinValue(out PropVariant value);
        [PreserveSig] int GetRangeSetValue(out PropVariant value);
        [PreserveSig] int GetDisplayText([MarshalAs(UnmanagedType.LPWStr)] out string text);
    }

    [DllImport("propsys.dll")]
    static extern int PSGetPropertyDescription(ref PropertyKey key, ref Guid riid, out IPropertyDescription description);

    [DllImport("propsys.dll", CharSet = CharSet.Unicode)]
    static extern int PSGetPropertyKeyFromName(string name, out PropertyKey key);

    [DllImport("propsys.dll", CharSet = CharSet.Unicode)]
    static extern int PSFormatForDisplayAlloc(ref PropertyKey key, ref PropVariant value, int flags, [MarshalAs(UnmanagedType.LPWStr)] out string text);

    [DllImport("propsys.dll")]
    static extern int PropVariantToDouble(ref PropVariant value, out double d);

    [DllImport("propsys.dll")]
    static extern int PropVariantChangeType(out PropVariant dest, ref PropVariant src, int flags, ushort vt);

    [DllImport("propsys.dll", CharSet = CharSet.Unicode)]
    static extern int InitPropVariantFromStringVector([MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPWStr)] string[] values, uint count, out PropVariant pv);

    [DllImport("ole32.dll")]
    static extern int PropVariantClear(ref PropVariant value);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr bindContext, int flags, ref Guid riid, out IPropertyStore store);
}
