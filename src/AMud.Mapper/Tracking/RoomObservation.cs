using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AMud.Mapper.Tracking;

/// <summary>An exit reported by the MUD for the room just entered.</summary>
/// <param name="Direction">Exit keyword as sent by the MUD ("n", "north", "enter portal").</param>
/// <param name="ToVnum">Destination room number when the MUD provides it (GMCP <c>exits</c> map).</param>
/// <param name="IsDoor">The exit is a (closed) door.</param>
public sealed record ObservedExit(string Direction, int? ToVnum = null, bool IsDoor = false);

/// <summary>
/// What the MUD told us about the room we are in: from GMCP <c>Room.Info</c>, MXP room tags (<c>RoomName</c>,
/// <c>RoomDesc</c>, <c>RoomExit</c>, <c>RoomNum</c>), <c>#TAG</c>, or text capture. Every field is optional.
/// </summary>
public sealed record RoomObservation
{
    /// <summary>MUD room number (GMCP <c>num</c>, MXP <c>RoomNum</c>, <c>#TAG vnum</c>). Matched against <c>RefNum</c>.</summary>
    public int? Vnum { get; init; }

    /// <summary>Room name.</summary>
    public string? Name { get; init; }

    /// <summary>Room description (lines joined with CRLF, as cMUD stores them).</summary>
    public string? Description { get; init; }

    /// <summary>Zone/area name (GMCP <c>zone</c>/<c>area</c>).</summary>
    public string? Zone { get; init; }

    /// <summary>Exits; null when unknown (as opposed to empty = no exits).</summary>
    public IReadOnlyList<ObservedExit>? Exits { get; init; }

    /// <summary>
    /// Room flags text from <c>#TAG flags</c>. In Map mode (and on <c>#LOOK</c>) it is stored as the room's user flags
    /// (<c>%roomflags</c>).
    /// </summary>
    public string? Flags { get; init; }

    /// <summary>Terrain / environment (GMCP <c>terrain</c>/<c>environment</c>), informational.</summary>
    public string? Terrain { get; init; }

    /// <summary>MUD-provided coordinates (e.g. Aardwolf <c>coord.x/y</c>), informational.</summary>
    public (int X, int Y)? Coordinates { get; init; }

    /// <summary>Where this came from (diagnostics).</summary>
    public string Source { get; init; } = "";

    /// <summary>
    /// Parses a GMCP <c>Room.Info</c> payload. Handles the IRE form (<c>num, name, area, environment, exits{dir:num}</c>)
    /// and the Aardwolf form (<c>num, name, zone, terrain, details, exits{dir:num}, coord{x,y}</c>). Returns null for
    /// unparsable JSON.
    /// </summary>
    public static RoomObservation? FromGmcpRoomInfo(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            int? vnum = null;
            if (TryGet(root, "num", out var num) || TryGet(root, "vnum", out num) || TryGet(root, "id", out num))
                vnum = AsInt(num);
            string? name = TryGet(root, "name", out var n) ? AsString(n) : null;
            string? zone = TryGet(root, "zone", out var z) ? AsString(z) : TryGet(root, "area", out z) ? AsString(z) : null;
            string? terrain = TryGet(root, "terrain", out var t) ? AsString(t) : TryGet(root, "environment", out t) ? AsString(t) : null;
            string? desc = TryGet(root, "desc", out var d) ? AsString(d) : TryGet(root, "description", out d) ? AsString(d) : null;
            List<ObservedExit>? exits = null;
            if (TryGet(root, "exits", out var ex))
            {
                exits = new List<ObservedExit>();
                if (ex.ValueKind == JsonValueKind.Object)
                    foreach (var p in ex.EnumerateObject()) exits.Add(new ObservedExit(p.Name, AsInt(p.Value)));
                else if (ex.ValueKind == JsonValueKind.Array)
                    foreach (var item in ex.EnumerateArray())
                        if (AsString(item) is { Length: > 0 } s) exits.Add(new ObservedExit(s));
            }
            (int, int)? coords = null;
            if (TryGet(root, "coord", out var c) && c.ValueKind == JsonValueKind.Object &&
                TryGet(c, "x", out var cx) && TryGet(c, "y", out var cy) && AsInt(cx) is { } x && AsInt(cy) is { } y)
                coords = (x, y);
            return new RoomObservation
            {
                Vnum = vnum, Name = name, Zone = zone, Terrain = terrain, Description = desc?.Replace("\r\n", "\n").Replace("\n", "\r\n"),
                Exits = exits, Coordinates = coords, Source = "GMCP",
            };
        }
        catch (JsonException)
        {
            return null;
        }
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

    private static int? AsInt(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number when e.TryGetInt64(out var l) => (int)Math.Clamp(l, int.MinValue, int.MaxValue),
        JsonValueKind.Number => (int)e.GetDouble(),
        JsonValueKind.String when int.TryParse(e.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) => i,
        _ => null,
    };

    private static string? AsString(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.GetRawText(),
        _ => null,
    };
}

/// <summary>
/// Accumulates tagged room data (MXP <c>&lt;RoomName&gt;</c>, <c>&lt;RoomDesc&gt;</c>, <c>&lt;RoomExit&gt;</c>,
/// <c>&lt;RoomNum&gt;</c>, or zScript <c>#TAG name,desc,exit,vnum</c>) until the room is complete, then yields a
/// <see cref="RoomObservation"/>. Call <see cref="Complete"/> on the prompt (or when a new room name starts).
/// </summary>
public sealed class RoomTagAccumulator
{
    private string? _name;
    private readonly StringBuilder _desc = new();
    private string? _exits;
    private int? _vnum;
    private string? _flags;
    private bool _any;

    /// <summary>Sets the room name (MXP RoomName / #TAG name). A second name first completes the pending room.</summary>
    public RoomObservation? Name(string text)
    {
        RoomObservation? completed = null;
        if (_name is not null) completed = Complete();
        _name = text.Trim();
        _any = true;
        return completed;
    }

    /// <summary>Appends description text (MXP RoomDesc / #TAG desc).</summary>
    public void Description(string text)
    {
        if (_desc.Length > 0) _desc.Append("\r\n");
        _desc.Append(text.TrimEnd());
        _any = true;
    }

    /// <summary>Sets the exit text (MXP RoomExit / #TAG exit), e.g. <c>north, east and down</c>.</summary>
    public void Exits(string text)
    {
        _exits = text;
        _any = true;
    }

    /// <summary>Sets the room number (MXP RoomNum / #TAG vnum).</summary>
    public void Vnum(string text)
    {
        if (int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) _vnum = v;
        _any = true;
    }

    /// <summary>Sets the room flags (#TAG flags).</summary>
    public void Flags(string text)
    {
        _flags = text.Trim();
        _any = true;
    }

    /// <summary>True when some room data is pending.</summary>
    public bool HasData => _any;

    /// <summary>Returns the accumulated observation (or null if nothing was tagged) and resets.</summary>
    public RoomObservation? Complete()
    {
        if (!_any) return null;
        var obs = new RoomObservation
        {
            Name = _name, Description = _desc.Length > 0 ? _desc.ToString() : null, Vnum = _vnum,
            Exits = _exits is null ? null : ExitParser.Parse(_exits), Flags = _flags, Source = "Tags",
        };
        _flags = null;
        _name = null;
        _desc.Clear();
        _exits = null;
        _vnum = null;
        _any = false;
        return obs;
    }
}

/// <summary>Splits exit lines like <c>[Exits: north east (south)]</c> or <c>Obvious exits: n, e and d.</c> into exits.</summary>
public static class ExitParser
{
    private static readonly string[] Keywords = ["obvious exits", "obvious exit", "exits", "exit", "you see exits leading", "there are no obvious exits"];

    /// <summary>Parses an exit list. Parenthesised/bracketed words (<c>(south)</c>) are treated as closed doors.</summary>
    public static IReadOnlyList<ObservedExit> Parse(string text)
    {
        var s = text.Trim().Trim('[', ']', '.', ' ');
        foreach (var k in Keywords)
            if (s.StartsWith(k, StringComparison.OrdinalIgnoreCase))
            {
                s = s[k.Length..].TrimStart(':', ' ', '-');
                break;
            }
        if (s.Equals("none", StringComparison.OrdinalIgnoreCase)) return [];
        var list = new List<ObservedExit>();
        foreach (var part in s.Replace(" and ", ",", StringComparison.OrdinalIgnoreCase)
                     .Split([',', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            var p = part.Trim().TrimEnd('.');
            if (p.Length == 0 || p.Equals("none", StringComparison.OrdinalIgnoreCase)) continue;
            var door = false;
            if ((p.StartsWith('(') && p.EndsWith(')')) || (p.StartsWith('[') && p.EndsWith(']')) || (p.StartsWith('<') && p.EndsWith('>')))
            {
                door = true;
                p = p[1..^1];
            }
            if (p.Length > 0) list.Add(new ObservedExit(p, null, door));
        }
        return list;
    }
}
