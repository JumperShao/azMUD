using System.Globalization;
using System.Text.Json;

namespace AzMud.Mapper.Tracking;

/// <summary>
/// Which GMCP message carries room data and where its fields are, so that any MUD's <c>Room.Info</c> shape maps to a
/// <see cref="RoomObservation"/> without MUD-specific code. Each field lists paths tried in order; the first that is
/// present wins. The defaults cover the standard names (<c>num</c>, <c>name</c>, <c>area</c>, <c>environment</c>,
/// <c>exits</c>, <c>coords</c>) and the common variants (<c>zone</c>, <c>terrain</c>, <c>coord.x</c>...).
/// </summary>
/// <remarks>
/// A path is a dotted chain of keys, matched case-insensitively (<c>coord.x</c>). A path ending in <c>#n</c> takes the
/// n-th (0-based) comma-separated part of a string value: <c>coords#1</c> is <c>5</c> in <c>"45,5,4,0"</c>.
/// Exits are an object of direction → room number (<c>{"n": 1235}</c>) or an array of directions.
/// Stored in profile options under <c>azmud.gmcp.room.*</c> (<see cref="Load"/>, <see cref="Save"/>).
/// </remarks>
public sealed class GmcpRoomMapping
{
    /// <summary>Prefix of the profile option keys.</summary>
    public const string KeyPrefix = "azmud.gmcp.room.";

    /// <summary>The standard mapping.</summary>
    public static GmcpRoomMapping Default { get; } = new();

    /// <summary>The GMCP message with the room data (case-insensitive).</summary>
    public string Package { get; set; } = "Room.Info";

    /// <summary>The MUD's room number (matched against the map's vnums).</summary>
    public List<string> Num { get; set; } = ["num", "vnum", "id"];

    public List<string> Name { get; set; } = ["name"];

    public List<string> Zone { get; set; } = ["area", "zone"];

    public List<string> Terrain { get; set; } = ["environment", "terrain"];

    public List<string> Description { get; set; } = ["desc", "description"];

    public List<string> Exits { get; set; } = ["exits"];

    /// <summary>Room flags text (stored as the room's user flags in Map mode); none by default (cMUD ignores details).</summary>
    public List<string> Flags { get; set; } = [];

    public List<string> X { get; set; } = ["coord.x", "coords.x", "coords#1"];

    public List<string> Y { get; set; } = ["coord.y", "coords.y", "coords#2"];

    /// <summary>
    /// Room numbers above this are not real rooms (IRE: above 0x70000000 "the room is not mappable"); null = no limit.
    /// Negative numbers (Aardwolf's -1 for rooms that cannot be mapped) are never used.
    /// </summary>
    public int? MaxNum { get; set; }

    /// <summary>True when <paramref name="package"/> is <see cref="Package"/> (case-insensitive).</summary>
    public bool Matches(string package) => package.Trim().Equals(Package.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>A copy.</summary>
    public GmcpRoomMapping Clone() => new()
    {
        Package = Package, MaxNum = MaxNum, Num = [.. Num], Name = [.. Name], Zone = [.. Zone], Terrain = [.. Terrain],
        Description = [.. Description], Exits = [.. Exits], Flags = [.. Flags], X = [.. X], Y = [.. Y],
    };

    /// <summary>Parses a room message; null when it is not a JSON object.</summary>
    public RoomObservation? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            int? vnum = First(root, Num) is { } n ? RoomNumber(AsInt(n)) : null;
            // Aardwolf colours its room names (ESC[1;31mThe Warzone ESC[0;37m): the map stores the text.
            var name = First(root, Name) is { } nm ? StripAnsi(AsString(nm)) : null;
            var zone = First(root, Zone) is { } z ? StripAnsi(AsString(z)) : null;
            var terrain = First(root, Terrain) is { } t ? AsString(t) : null;
            var desc = First(root, Description) is { } d ? StripAnsi(AsString(d)) : null;
            var flags = First(root, Flags) is { } f ? AsFlags(f) : null;
            List<ObservedExit>? exits = null;
            if (First(root, Exits) is { } ex)
            {
                exits = new List<ObservedExit>();
                if (ex.Element.ValueKind == JsonValueKind.Object)
                    foreach (var p in ex.Element.EnumerateObject()) exits.Add(new ObservedExit(p.Name, RoomNumber(AsInt(new Found(p.Value, null)))));
                else if (ex.Element.ValueKind == JsonValueKind.Array)
                    foreach (var item in ex.Element.EnumerateArray())
                        if (AsString(new Found(item, null)) is { Length: > 0 } s) exits.Add(new ObservedExit(s));
            }
            (int, int)? coords = First(root, X) is { } fx && First(root, Y) is { } fy && AsInt(fx) is { } x && AsInt(fy) is { } y
                ? (x, y)
                : null;
            return new RoomObservation
            {
                Vnum = vnum, Name = name, Zone = zone, Terrain = terrain, Flags = flags,
                Description = desc?.Replace("\r\n", "\n").Replace("\n", "\r\n"),
                Exits = exits, Coordinates = coords, Source = "GMCP",
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A room number, or null when it is not one (negative, or above <see cref="MaxNum"/>).</summary>
    private int? RoomNumber(int? n) => n is { } v && v >= 0 && (MaxNum is not { } max || v <= max) ? v : null;

    // ------------------------------------------------------------------ persistence

    /// <summary>Reads the mapping from profile options (missing keys keep the defaults).</summary>
    public static GmcpRoomMapping Load(IReadOnlyDictionary<string, string> options)
    {
        var m = new GmcpRoomMapping();
        List<string> L(string key, List<string> d) => options.TryGetValue(KeyPrefix + key, out var v)
            ? v.Split(['|', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList()
            : d;
        if (options.TryGetValue(KeyPrefix + "package", out var package) && package.Trim().Length > 0) m.Package = package.Trim();
        if (options.TryGetValue(KeyPrefix + "maxnum", out var maxNum))
        {
            var text = maxNum.Trim();
            var hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
            if (int.TryParse(hex ? text[2..] : text, hex ? NumberStyles.HexNumber : NumberStyles.Integer, CultureInfo.InvariantCulture, out var max))
                m.MaxNum = max;
        }
        m.Num = L("num", m.Num);
        m.Name = L("name", m.Name);
        m.Zone = L("zone", m.Zone);
        m.Terrain = L("terrain", m.Terrain);
        m.Description = L("desc", m.Description);
        m.Exits = L("exits", m.Exits);
        m.Flags = L("flags", m.Flags);
        m.X = L("x", m.X);
        m.Y = L("y", m.Y);
        return m;
    }

    /// <summary>Writes the mapping into profile options; fields at their default are removed.</summary>
    public void Save(IDictionary<string, string> options)
    {
        var d = Default;
        void Put(string key, List<string> value, List<string> def)
        {
            if (value.SequenceEqual(def, StringComparer.OrdinalIgnoreCase)) options.Remove(KeyPrefix + key);
            else options[KeyPrefix + key] = string.Join('|', value);
        }
        if (Matches(d.Package)) options.Remove(KeyPrefix + "package");
        else options[KeyPrefix + "package"] = Package.Trim();
        if (MaxNum is { } mx) options[KeyPrefix + "maxnum"] = mx.ToString(CultureInfo.InvariantCulture);
        else options.Remove(KeyPrefix + "maxnum");
        Put("num", Num, d.Num);
        Put("name", Name, d.Name);
        Put("zone", Zone, d.Zone);
        Put("terrain", Terrain, d.Terrain);
        Put("desc", Description, d.Description);
        Put("exits", Exits, d.Exits);
        Put("flags", Flags, d.Flags);
        Put("x", X, d.X);
        Put("y", Y, d.Y);
    }

    // ------------------------------------------------------------------ paths

    /// <summary>A value found at a path, with the comma-part index of a <c>#n</c> path.</summary>
    private readonly record struct Found(JsonElement Element, int? Part);

    private static Found? First(JsonElement root, IEnumerable<string> paths)
    {
        foreach (var path in paths)
            if (Resolve(root, path) is { } found) return found;
        return null;
    }

    private static Found? Resolve(JsonElement root, string path)
    {
        int? part = null;
        var hash = path.LastIndexOf('#');
        if (hash >= 0)
        {
            if (!int.TryParse(path[(hash + 1)..], NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) || p < 0) return null;
            part = p;
            path = path[..hash];
        }
        var e = root;
        foreach (var key in path.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (e.ValueKind != JsonValueKind.Object || !TryGet(e, key, out e)) return null;
        }
        if (e.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined) return null;
        if (part is { } i)
        {
            if (e.ValueKind != JsonValueKind.String) return null;
            var parts = (e.GetString() ?? "").Split(',', StringSplitOptions.TrimEntries);
            if (i >= parts.Length) return null;
        }
        return new Found(e, part);
    }

    private static bool TryGet(JsonElement obj, string name, out JsonElement value)
    {
        foreach (var p in obj.EnumerateObject())
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = p.Value;
                return true;
            }
        value = default;
        return false;
    }

    private static string? Text(Found f)
    {
        var e = f.Element;
        var s = e.ValueKind switch
        {
            JsonValueKind.String => e.GetString(),
            JsonValueKind.Number => e.GetRawText(),
            _ => null,
        };
        if (s is null || f.Part is not { } i) return s;
        var parts = s.Split(',', StringSplitOptions.TrimEntries);
        return i < parts.Length ? parts[i] : null;
    }

    private static string? AsString(Found f) => Text(f);

    /// <summary>The text without ANSI escape sequences (SGR colours and other CSI codes).</summary>
    private static string? StripAnsi(string? s) =>
        s is null || s.IndexOf('\u001b') < 0 ? s : System.Text.RegularExpressions.Regex.Replace(s, "\u001b\\[[0-9;?]*[ -/]*[@-~]", "");

    private static int? AsInt(Found f)
    {
        if (f.Part is null && f.Element.ValueKind == JsonValueKind.Number)
            return f.Element.TryGetInt64(out var l) ? (int)Math.Clamp(l, int.MinValue, int.MaxValue) : (int)f.Element.GetDouble();
        return int.TryParse(Text(f), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : null;
    }

    /// <summary>Flags: a string as sent, or an array of strings joined with commas.</summary>
    private static string? AsFlags(Found f) => f.Element.ValueKind == JsonValueKind.Array
        ? string.Join(",", f.Element.EnumerateArray().Select(e => AsString(new Found(e, null))).Where(s => s is { Length: > 0 }))
        : AsString(f);
}
