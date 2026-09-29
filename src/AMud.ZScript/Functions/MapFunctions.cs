using AMud.Core.Mapping;
using AMud.ZScript.Commands;
using AMud.ZScript.Runtime;

namespace AMud.ZScript.Functions;

/// <summary>Mapper and path functions (via <see cref="IMapService"/>).</summary>
internal static partial class FunctionRegistrations
{
    private const string RoomNote = "reads RoomInfo; setting stores a room property through IMapService.SetRoomProperty";

    private static void RegisterMap()
    {
        RoomText("roomname", r => r.Name, "name");
        RoomText("roomdesc", r => r.Description, "desc");
        RoomText("roomnote", r => r.Notes ?? "", "notes");
        RoomText("roomid", r => r.ShortName ?? "", "shortname");
        RoomProperty("roomcost", "cost");
        RoomProperty("roomkind", "kind");
        RoomProperty("roomcol", "color");
        RoomProperty("roomflags", "flags");
        RoomProperty("roomint", "int");
        RoomProperty("roomload", "load");
        RoomProperty("roommob", "mobs");
        RoomProperty("roomobj", "objects");
        RoomProperty("roomcom", "script");
        RoomProperty("roomcontents", "contents");
        F("roomnum", c => RoomRef(c, 0) is { } id ? id : -1, "room keys and vnums are the same number in IMapService");
        F("roomkey", c => RoomRef(c, 0) is { } id ? id : -1, "room keys and vnums are the same number in IMapService");
        F("roomvnum", c => c.Int(0), "room keys and vnums are the same number in IMapService");
        F("mapvnum", c => c.Int(0), "room keys and vnums are the same number in IMapService");
        F("roomexit", c =>
        {
            if (Room(c, 0) is not { } room) return ZValue.Empty;
            var chars = room.Exits.Where(e => !e.IsHidden).Select(e => ExitChar(c, e)).Where(s => s.Length > 0);
            return ZValue.FromList(new ZList(chars.Select(ZValue.FromString)));
        });
        F("roomzone", c => Room(c, 0)?.ZoneId ?? -1);
        F("zonename", c =>
        {
            var map = c.Engine.Host?.Map;
            var room = map?.GetRoom(map.CurrentRoomId);
            if (room is null) return ZValue.Empty;
            return !c.Has(0) || c.Int(0) == room.ZoneId ? room.ZoneName : ZValue.Empty;
        }, "only the current room's zone is known");
        F("zonenum", c =>
        {
            var map = c.Engine.Host?.Map;
            var room = map?.GetRoom(map.CurrentRoomId);
            if (room is null) return -1;
            return !c.Has(0) || string.Equals(c.Text(0), room.ZoneName, StringComparison.OrdinalIgnoreCase) ? room.ZoneId : -1;
        }, "only the current room's zone is known");
        F("numrooms", c => c.Engine.Host?.Map?.FindRooms("").Count ?? 0, "counts IMapService.FindRooms(\"\")");
        F("doorname", c =>
        {
            if (Room(c, 0) is not { } room) return ZValue.Empty;
            var dir = DirectionTable.ParseMapDirection(c.Text(1));
            var exit = room.Exits.FirstOrDefault(e => e.Direction == dir || string.Equals(e.Command, c.Text(1), StringComparison.OrdinalIgnoreCase));
            return exit is { IsDoor: true } ? exit.Command : ZValue.Empty;
        }, "door names are not stored by IMapService; the exit command is returned for doors");
        F("walk", c =>
        {
            var map = c.Engine.Host?.Map;
            if (map is null) return ZValue.Empty;
            var target = CommandRegistrations.ResolveRoom(map, c.Text(0), c.Engine.Profile);
            return target is null ? ZValue.Empty : map.GetSpeedwalk(map.CurrentRoomId, target.Value) ?? "";
        });
        F("pathfrom", c =>
        {
            var map = c.Engine.Host?.Map;
            if (map is null) return ZValue.Empty;
            var from = c.Count >= 2 && c.Has(0) ? CommandRegistrations.ResolveRoom(map, c.Text(0), c.Engine.Profile) : map.CurrentRoomId;
            var to = CommandRegistrations.ResolveRoom(map, c.Text(c.Count >= 2 ? 1 : 0), c.Engine.Profile);
            return from is null || to is null ? ZValue.Empty : map.GetSpeedwalk(from.Value, to.Value) ?? "";
        });
        F("mapquery", c =>
        {
            var map = c.Engine.Host?.Map;
            if (map is null) return ZValue.Empty;
            return ZValue.FromList(new ZList(MapQuery.Run(map, c.Text(0)).Select(id => ZValue.FromInteger(id))));
        }, "a subset of SQL (AND/OR/NOT, LIKE, comparisons on Name, Desc, ZoneID, room id, IDName, Notes and room properties)");
        F("pathexpand", c => ZValue.FromList(new ZList(c.Engine.Directions.Expand(c.Text(0).TrimStart('.')).Select(ZValue.FromString))));
        F("pathcompress", c => c.Engine.Directions.Compress(c.Value(0).AsList().Strings));
        F("pathreverse", c => c.Engine.Directions.Reverse(c.Text(0).TrimStart('.')));
        F("reversedir", c =>
        {
            var dirs = c.Engine.Directions;
            var text = c.Text(0).Trim();
            var def = text.Length == 1 ? dirs.Get(text[0]) : dirs.FindByCommand(text);
            if (def?.Reverse is not { } rev || dirs.Get(rev) is not { } reverse) return ZValue.Empty;
            var full = c.Has(1) && c.Bool(1);
            return full ? reverse.Commands.LastOrDefault() ?? rev.ToString() : reverse.Char.ToString();
        });
        F("roommode", c =>
        {
            var previous = c.Engine.RoomMode;
            if (c.Has(0)) c.Engine.RoomMode = c.Bool(0) ? 1 : 0;
            return previous;
        }, "room keys and vnums are the same number in IMapService, so the mode has no effect");
        F("nextdir", c => c.Engine.Speedwalk.NextStep ?? "", "slow walks only");
        F("walkconfirm", c => B(c.Engine.Speedwalk.Confirmed), "slow walks only");
        F("walkactive", c => B(c.Engine.Speedwalk.SlowWalking && !c.Engine.Speedwalk.Paused), "slow walks only");
        F("inwalk", c => B(c.Engine.Speedwalk.SlowWalking), "slow walks only");
        F("walkmode", c => c.Engine.Speedwalk.SlowWalking ? 2 : 0, "reports slow (2) while #SLOW is active, else fast (0)");

        foreach (var name in new[] { "lastdir", "destroom", "nextroom", "walkroom", "look", "mapfilter", "maplocked", "parsemode",
                     "portal", "portalenable", "portalenabled", "roomlink", "roomportal", "numzones", "zonevnum" })
            Unsupported(name, "not available through IMapService");
    }

    private static int? RoomRef(FunctionContext c, int i)
    {
        var map = c.Engine.Host?.Map;
        if (map is null) return null;
        return c.Has(i) ? CommandRegistrations.ResolveRoom(map, c.Text(i), c.Engine.Profile) : map.CurrentRoomId >= 0 ? map.CurrentRoomId : null;
    }

    private static RoomInfo? Room(FunctionContext c, int i)
    {
        var map = c.Engine.Host?.Map;
        return map is not null && RoomRef(c, i) is { } id ? map.GetRoom(id) : null;
    }

    private static string ExitChar(FunctionContext c, ExitInfo exit)
    {
        var def = c.Engine.Directions.All.FirstOrDefault(d => d.MapDirection == exit.Direction && exit.Direction != Direction.Other);
        return def?.Char.ToString() ?? exit.Command;
    }

    /// <summary>A room function that reads a RoomInfo field, or sets it as a room property when a value is given.</summary>
    private static void RoomText(string name, Func<RoomInfo, string> get, string property) =>
        F(name, c =>
        {
            var map = c.Engine.Host?.Map;
            if (map is null || RoomRef(c, 0) is not { } id) return ZValue.Empty;
            if (c.Count >= 2)
            {
                map.SetRoomProperty(id, property, c.Text(1));
                return c.Text(1);
            }
            return map.GetRoom(id) is { } room ? get(room) : ZValue.Empty;
        }, RoomNote);

    /// <summary>A room function backed by a room property.</summary>
    private static void RoomProperty(string name, string property) =>
        F(name, c =>
        {
            var map = c.Engine.Host?.Map;
            if (map is null || RoomRef(c, 0) is not { } id) return ZValue.Empty;
            if (c.Count >= 2)
            {
                map.SetRoomProperty(id, property, c.Text(1));
                return c.Text(1);
            }
            var room = map.GetRoom(id);
            if (room is not null && room.Properties.TryGetValue(property, out var p)) return p;
            return map.GetRoomProperty(id, property) ?? "";
        }, "stored as a room property through IMapService");
}
