using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AzMud.Core.Mapping;
using AzMud.ZScript.Commands;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Functions;

/// <summary>
/// Mapper and path functions (via <see cref="IMapService"/>). A room argument is a room key or vnum (per
/// <c>%roommode</c>), a short name, a room name or a <c>:location</c>; a missing one is the scripting location's room
/// (<see cref="MapperState"/>). Room numbers are returned as keys or vnums per <c>%roommode</c>.
/// </summary>
internal static partial class FunctionRegistrations
{
    private static readonly HashSet<string> NumericRoomProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "cost", "kind", "color", "userint", "load", "mobs", "objects", "vnum", "zone",
    };

    private static void RegisterMap()
    {
        RegisterRoomKinds();
        RoomProperty("roomname", "name", r => r.Name);
        RoomProperty("roomdesc", "desc", r => r.Description);
        RoomProperty("roomnote", "notes", r => r.Notes ?? "");
        RoomProperty("roomid", "shortname", r => r.ShortName ?? "");
        RoomProperty("roomcost", "cost");
        RoomProperty("roomkind", "kind");
        // cMUD's %roomkind reads 64 and more as Force Entry (+64) and Do Not Enter (+128). When the map has a room type
        // of that very number the script most likely meant the type: say so, once (a room type of 64 or more is
        // %roomtype's). A plain +128 or +64 on a map without such a type is cMUD's own use and passes quietly.
        var roomkind = FunctionTable.Get("roomkind").Handler!;
        FunctionTable.Get("roomkind").Handler = c =>
        {
            if (c.Count >= 2 && c.Has(1) && Number(c.Text(1)) is >= 64 and var n && Map(c)?.ResolveRoomKind(n.ToString(CultureInfo.InvariantCulture)) >= 0)
                c.Engine.WarnOnce($"roomkind:{n}", $"%roomkind: {n} is read as cMUD's flags " +
                    $"({((n & 64) != 0 ? "Force Entry" : "")}{((n & 192) == 192 ? " + " : "")}{((n & 128) != 0 ? "Do Not Enter" : "")} + type {n & ~192}); " +
                    "for a room type of 64 or more use %roomtype, for the flags %roomforceentry and %roomdonotenter");
            return roomkind(c);
        };
        RoomProperty("roomcol", "color");
        RoomProperty("roomflags", "roomflags");
        RoomProperty("roomint", "userint");
        RoomProperty("roomload", "load");
        RoomProperty("roommob", "mobs", note: "obsolete since zMUD 7; no storage in .mdb or .dbm");
        RoomProperty("roomobj", "objects", note: "obsolete since zMUD 7; no storage in .mdb or .dbm");
        RoomProperty("roomcom", "script");
        RoomProperty("roomcontents", "contents");
        RoomProperty("roomzone", "zone", r => r.ZoneId.ToString(CultureInfo.InvariantCulture));
        F("roomnum", c =>
        {
            // The vnum, whatever %roommode says; a second argument sets it.
            if (Map(c) is not { } map || RoomRef(c, 0) is not { } id) return -1;
            if (c.Count >= 2 && c.Has(1))
            {
                map.SetRoomProperty(id, "vnum", c.Int(1).ToString(CultureInfo.InvariantCulture));
                return c.Int(1);
            }
            return Number(map.GetRoomProperty(id, "vnum")) ?? map.GetRoom(id)?.Vnum ?? id;
        });
        F("roomkey", c =>
        {
            if (Map(c) is not { } map) return -1;
            var zone = c.Has(1) ? c.Text(1).Trim() : null;
            if (!c.Has(0) || c.Text(0).Trim() == "-1") return State(c).CurrentRoom(map);
            var text = c.Text(0).Trim();
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var vnum))
            {
                if (vnum == -1) return State(c).CurrentRoom(map);
                var key = map.RoomKeyOfVnum(vnum, zone);
                // Maps without a vnum lookup: a room whose vnum is its key.
                return key >= 0 ? key : RoomKeyFallback(map, vnum);
            }
            return State(c).Resolve(map, text, zone);
        });
        F("roomvnum", MapVnum);
        F("mapvnum", MapVnum);
        F("roomexit", c =>
        {
            if (Map(c) is not { } map || RoomRef(c, 0) is not { } id) return ZValue.Empty;
            if (c.Count >= 2)
            {
                map.SetRoomProperty(id, "exits", c.Text(1));
                return c.Text(1);
            }
            if (map.GetRoom(id) is not { } room) return ZValue.Empty;
            var chars = room.Exits.Where(e => !e.IsHidden).Select(e => ExitChar(c, e)).Where(s => s.Length > 0).Distinct();
            return ZValue.FromList(new ZList(chars.Select(ZValue.FromString)));
        });
        F("roomlink", c =>
        {
            if (Map(c) is not { } map || RoomRef(c, 0) is not { } id) return -1;
            var dir = c.Text(1).Trim();
            if (c.Count >= 3 && c.Has(2))
            {
                var value = c.Value(2);
                var to = value.AsString().Trim() is "-1" or "-2" or "-3" ? (int)value.AsInteger() : State(c).Resolve(map, value.AsString());
                if (to == -1 && value.AsString().Trim() != "-1") return -1;
                map.SetRoomLink(id, dir, to, c.Count >= 4 && c.Has(3) ? c.Text(3).Trim() : null);
            }
            var dest = map.GetRoomLink(id, dir);
            return dest < 0 ? dest : MapperState.Format(map, dest);
        });
        F("roomportal", c =>
        {
            if (Map(c) is not { } map || RoomRef(c, 0) is not { } id) return ZValue.Empty;
            var name = c.Text(1).Trim();
            if (c.Count >= 3 && c.Has(2))
            {
                var zone = c.Count >= 4 && c.Has(3) ? c.Text(3).Trim() : null;
                var to = State(c).Resolve(map, c.Text(2), zone);
                if (to < 0 || !map.SetRoomPortal(id, name, to)) return ZValue.Empty;
            }
            var dest = map.GetRoomPortal(id, name);
            return dest == -1 ? ZValue.Empty : ZValue.FromList(new ZList([name, MapperState.Format(map, dest)]));
        });
        F("doorname", c =>
        {
            // %doorname(room, dir); the reference page also shows %doorname(dir) for the current room.
            if (Map(c) is not { } map) return ZValue.Empty;
            var (roomArg, dirArg) = c.Count >= 2 ? (0, 1) : (-1, 0);
            var id = roomArg < 0 ? State(c).CurrentRoom(map) : RoomRef(c, roomArg) ?? -1;
            if (id < 0) return ZValue.Empty;
            var dir = c.Text(dirArg).Trim();
            if (map.DoorName(id, dir) is { } name) return name;
            return ZValue.Empty;
        });

        F("numrooms", c => Map(c)?.FilteredRoomCount ?? 0);
        F("mapfilter", c =>
        {
            if (Map(c) is not { } map) return ZValue.Empty;
            if (c.Count > 0 && c.Args[0].Raw.Length > 0) map.MapFilter = c.Text(0);
            return map.MapFilter;
        });
        F("mapquery", c =>
        {
            if (Map(c) is not { } map) return ZValue.Empty;
            List<int> rooms;
            try
            {
                rooms = MapQuery.Run(map, c.Text(0));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                c.Engine.WarnOnce("mapquery:" + c.Text(0), $"%mapquery: invalid query: {ex.Message}");
                return ZValue.Empty;
            }
            return ZValue.FromList(new ZList(rooms.Select(id => ZValue.FromInteger(id))));
        });
        F("roommode", c =>
        {
            var map = Map(c);
            var previous = map is null ? c.Engine.RoomMode : map.UseRoomKeys ? 1 : 0;
            if (c.Has(0))
            {
                var keys = c.Bool(0);
                c.Engine.RoomMode = keys ? 1 : 0;
                if (map is not null) map.UseRoomKeys = keys;
            }
            return previous;
        });

        // ------------------------------------------------------------------ zones
        F("numzones", c => Map(c)?.Zones.Count ?? 0);
        F("zonevnum", c =>
        {
            var zones = Map(c)?.Zones;
            var i = (int)c.Int(0);
            return zones is not null && i >= 1 && i <= zones.Count ? zones[i - 1].Id : -1;
        });
        F("zonename", c =>
        {
            if (Map(c) is not { } map) return ZValue.Empty;
            var id = !c.Has(0) || c.Text(0).Trim() == "-1" ? State(c).CurrentZone(map) : ZoneId(map, c.Text(0));
            if (id < 0) return ZValue.Empty;
            if (c.Count >= 2 && c.Has(1))
            {
                map.RenameZone(id, c.Text(1).Trim());
                return c.Text(1).Trim();
            }
            return ZoneName(c, map, id);
        });
        F("zonenum", c =>
        {
            if (Map(c) is not { } map) return -1;
            return !c.Has(0) || c.Text(0).Trim() == "-1" ? State(c).CurrentZone(map) : ZoneId(map, c.Text(0));
        });

        // ------------------------------------------------------------------ portals
        F("portal", c =>
        {
            if (Map(c) is not { } map) return -1;
            var name = c.Text(0).Trim();
            if (c.Count >= 2 && c.Has(1))
            {
                var to = State(c).Resolve(map, c.Text(1));
                if (to >= 0) map.SetPortal(name, to);
            }
            return map.GetPortal(name);
        });
        F("portalenabled", PortalEnabled);
        F("portalenable", PortalEnabled);

        // ------------------------------------------------------------------ paths and walking
        F("walk", c =>
        {
            if (Map(c) is not { } map) return ZValue.Empty;
            var state = State(c);
            var target = state.Resolve(map, c.Text(0), c.Count >= 2 && c.Has(1) ? c.Text(1) : null);
            var from = state.CurrentRoom(map);
            return target < 0 || from < 0 ? ZValue.Empty : map.GetSpeedwalk(from, target) ?? "";
        });
        F("pathfrom", c =>
        {
            if (Map(c) is not { } map) return ZValue.Empty;
            var state = State(c);
            var from = c.Count >= 2 && c.Has(0) ? state.Resolve(map, c.Text(0)) : state.CurrentRoom(map);
            var to = state.Resolve(map, c.Text(c.Count >= 2 ? 1 : 0));
            return from < 0 || to < 0 ? ZValue.Empty : map.GetSpeedwalk(from, to) ?? "";
        });
        F("pathexpand", c => ZValue.FromList(new ZList(c.Engine.Directions.Expand(c.Text(0).TrimStart('.'), keepLeadingCommand: true).Select(ZValue.FromString))));
        // cMUD 3.34 starts both with the speedwalk character: %pathcompress(n|n) is .2n.
        F("pathcompress", c =>
        {
            var sw = c.Engine.Profile.Syntax.SpeedwalkChar;
            return sw + c.Engine.Directions.Compress(c.Value(0).AsList().Strings, ";" + sw);
        });
        F("pathreverse", PathReverse);
        F("reversedir", c =>
        {
            var dirs = c.Engine.Directions;
            var text = c.Text(0).Trim();
            var def = text.Length == 1 ? dirs.Get(text[0]) : dirs.FindByCommand(text);
            if (def?.Reverse is not { } rev || dirs.Get(rev) is not { } reverse) return ZValue.Empty;
            var full = c.Has(1) && c.Bool(1);
            // The reverse direction's first command (cMUD 3.34: %reversedir(ne) is "sw", not the speedwalk character "k").
            return (full ? reverse.Commands.LastOrDefault() : reverse.Commands.FirstOrDefault()) ?? rev.ToString();
        });
        F("lastdir", c => Map(c)?.PendingMoves.FirstOrDefault() ?? "");
        F("nextdir", c => c.Engine.Speedwalk.NextStep ?? Map(c)?.PendingMoves.FirstOrDefault() ?? "");
        F("nextroom", c =>
        {
            if (Map(c) is not { } map) return -1;
            var next = map.NextRoomId;
            if (next < 0) next = State(c).NextWalkRoom(map.CurrentRoomId);
            return next < 0 ? -1 : MapperState.Format(map, next);
        });
        F("destroom", c => State(c).Destination);
        F("walkroom", c =>
        {
            var room = State(c).WalkRoom;
            return room >= 0 && Map(c) is { } map ? MapperState.Format(map, room) : -1;
        });
        F("inwalk", c =>
        {
            var walking = c.Engine.Speedwalk.SlowWalking || State(c).Destination >= 0;
            return B(walking || Map(c) is { PendingMoves.Count: > 0 });
        });
        F("walkconfirm", c =>
        {
            if (c.Has(0)) c.Engine.Speedwalk.SetConfirmed(c.Bool(0));
            return B(c.Engine.Speedwalk.Confirmed);
        });
        F("walkactive", c =>
        {
            // A map walk waiting in a Pause room (or at a maze) is not active; %walkactive(1) resumes one paused in a room.
            if (c.Has(0))
            {
                if (c.Bool(0)) c.Engine.Host?.Map?.ResumeWaitingWalk();
                c.Engine.Speedwalk.SetActive(c.Bool(0), c.Frame);
            }
            return B(!c.Engine.Speedwalk.Paused && c.Engine.Host?.Map?.WalkWaiting != true);
        });
        F("walkmode", c =>
        {
            var map = Map(c);
            if (c.Has(0))
            {
                var text = c.Text(0).Trim().ToLowerInvariant();
                var mode = text switch
                {
                    "fast" => 0,
                    "safe" => 1,
                    "slow" => 2,
                    _ => (int)Math.Clamp(c.Int(0), 0, 2),
                };
                if (map is not null) map.WalkMode = mode;
                else State(c).WalkModeWithoutMap = mode;
            }
            return map?.WalkMode ?? State(c).WalkModeWithoutMap;
        });

        // ------------------------------------------------------------------ mapper settings
        F("look", c =>
        {
            if (Map(c) is not { } map) return ZValue.Empty;
            if (c.Has(0)) map.LookCommand = c.Text(0).Trim();
            return map.LookCommand;
        });
        F("maplocked", c =>
        {
            if (Map(c) is not { } map) return ZValue.Null;
            if (c.Has(0)) map.MapLocked = c.Bool(0);
            return map.MapLocked is { } locked ? B(locked) : ZValue.Null;
        });
        F("parsemode", c =>
        {
            if (Map(c) is not { } map) return 0;
            if (c.Has(0)) map.ParseMode = (int)Math.Clamp(c.Int(0), 0, 2);
            return map.ParseMode;
        });

        // With no map open cMUD 3.34 answers "" for the mapper's rooms, zones and walks (%roomnum(), %numzones,
        // %walkactive()...), not -1 or 0. The path functions (%pathexpand, %reversedir...) work without a map.
        foreach (var name in (string[])["roomnum", "roomkey", "roomvnum", "mapvnum", "roomexit", "roomlink", "roomportal", "doorname",
                     "numrooms", "mapfilter", "mapquery", "roommode", "numzones", "zonevnum", "zonename", "zonenum", "portal",
                     "portalenabled", "portalenable", "walk", "pathfrom", "look", "maplocked", "parsemode",
                     "lastdir", "nextroom", "destroom", "walkroom", "inwalk", "walkconfirm", "walkactive", "walkmode"])
        {
            var info = FunctionTable.Get(name);
            var handler = info.Handler!;
            // The walk functions also answer for a slow walk of a speedwalk, which needs no map.
            var walk = name is "lastdir" or "nextroom" or "destroom" or "walkroom" or "inwalk" or "walkconfirm" or "walkactive" or "walkmode";
            info.Handler = c => Map(c) is null && !(walk && c.Engine.Speedwalk.SlowWalking) ? ZValue.Empty : handler(c);
        }
    }

    /// <summary>
    /// %pathreverse as cMUD 3.34 gives it: characters that are not directions are dropped with their counts ("" when
    /// nothing is left: %pathreverse(2fb)), the result starts with the speedwalk character, and a command after directions
    /// starts a new speedwalk (%pathreverse(3n(open)e) is .w;.(open)3s).
    /// </summary>
    private static ZValue PathReverse(FunctionContext c)
    {
        var dirs = c.Engine.Directions;
        var path = c.Text(0).TrimStart('.');
        var kept = new StringBuilder();
        for (var i = 0; i < path.Length;)
        {
            var start = i;
            while (i < path.Length && char.IsAsciiDigit(path[i])) i++;
            if (i >= path.Length) break;
            if (path[i] == '(' && path.IndexOf(')', i) is var close and > 0)
            {
                kept.Append(path, start, close + 1 - start);
                i = close + 1;
            }
            else
            {
                if (dirs.Get(path[i]) is not null) kept.Append(path, start, i + 1 - start);
                i++;
            }
        }
        if (kept.Length == 0) return ZValue.Empty;
        var sw = c.Engine.Profile.Syntax.SpeedwalkChar;
        var reversed = dirs.Reverse(kept.ToString());
        return sw + Regex.Replace(reversed, @"(?<=[A-Za-z])(\d*\()", ";" + sw + "$1");
    }

    private static IMapService? Map(FunctionContext c) => c.Engine.Host?.Map;

    private static MapperState State(FunctionContext c) => MapperState.For(c.Engine);

    private static int? RoomRef(FunctionContext c, int i)
    {
        if (Map(c) is not { } map) return null;
        var id = c.Has(i) ? State(c).Resolve(map, c.Text(i)) : State(c).CurrentRoom(map);
        return id >= 0 ? id : null;
    }

    private static int RoomKeyFallback(IMapService map, int vnum) => map.GetRoom(vnum) is { } r && (r.Vnum ?? r.Id) == vnum ? r.Id : -1;

    private static long? Number(string? text) =>
        long.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>%mapvnum(n) / %roomvnum(n): the n-th room of the current map filter (a short name is resolved instead).</summary>
    private static ZValue MapVnum(FunctionContext c)
    {
        if (Map(c) is not { } map) return -1;
        var text = c.Text(0).Trim();
        var key = int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
            ? map.FilteredRoom(index)
            : State(c).Resolve(map, text);
        return key < 0 ? -1 : MapperState.Format(map, key);
    }

    /// <summary>
    /// azMUD's room type functions (the map's <c>KindTbl</c>, what <c>%roomkind</c> sets). A type is its number or its name.
    /// Reading works at any time; changing needs Edit map, like every other change to the map.
    /// </summary>
    private static void RegisterRoomKinds()
    {
        // A room's type and its flags, each on its own (%roomkind packs them as cMUD does).
        Ext("roomtype", "Expression?,String?", c =>
        {
            if (Map(c) is not { } map || RoomRef(c, 0) is not { } id) return -1;
            if (c.Count >= 2 && c.Has(1))
            {
                var type = map.ResolveRoomKind(c.Text(1));
                if (type < 0)
                {
                    c.Engine.WarnOnce($"roomtype:{c.Text(1).Trim()}", $"%roomtype: the map has no room type \"{c.Text(1).Trim()}\" (#ROOMKIND adds one)");
                    return -1;
                }
                map.SetRoomProperty(id, "type", type.ToString(CultureInfo.InvariantCulture));
                return type;
            }
            return Number(map.GetRoomProperty(id, "type")) ?? -1;
        }, "a room's type, by number or name (the map's types, any number); a second argument sets it (Edit map). Never Force Entry or Do Not Enter");
        RoomFlag("roomforceentry", "forceentry", "Force Entry: a move into the room is accepted without waiting for its room text");
        RoomFlag("roompause", "pause", "Pause when speedwalking: a walk that reaches the room pauses there until #STEP");
        RoomFlag("roomdonotenter", "donotenter", "Do Not Enter: paths avoid the room unless it is where they go (its cost is 2147483647)");
        Ext("roomkinds", "", c =>
        {
            var rec = new ZRecord();
            if (Map(c) is { } map)
                foreach (var k in map.RoomKinds) rec[k.Id.ToString(CultureInfo.InvariantCulture)] = k.Name;
            return ZValue.FromRecord(rec);
        }, "the map's room types as a database variable, number=name (%db(%roomkinds(), 64) is type 64's name)");
        Ext("roomkindname", "Expression,String?", c => RoomKindProperty(c, "name"),
            "a room type's name (by number or name); a second argument renames it (Edit map)");
        Ext("roomkindnum", "String,Expression?", c => RoomKindProperty(c, "num"),
            "a room type's number (-1 when there is none); a second argument renumbers it, its rooms with it (Edit map)");
        Ext("roomkindcolor", "Expression,String?", c => RoomKindProperty(c, "color"),
            "a room type's colour; a second argument sets it (a colour name, #RRGGBB or a number; empty: none) (Edit map)");
        Ext("roomkinddesc", "Expression,String?", c => RoomKindProperty(c, "desc"),
            "a room type's description; a second argument sets it (Edit map)");
    }

    /// <summary>A room flag on its own: 1 or 0; a second argument sets it (Edit map).</summary>
    private static void RoomFlag(string name, string property, string note) =>
        Ext(name, "Expression?,Expression?", c =>
        {
            if (Map(c) is not { } map || RoomRef(c, 0) is not { } id) return ZValue.Empty;
            if (c.Count >= 2 && c.Has(1)) map.SetRoomProperty(id, property, c.Bool(1) ? "1" : "0");
            return B(map.GetRoomProperty(id, property) == "1");
        }, $"{note}; a second argument (1 or 0) sets it (Edit map)");

    private static ZValue RoomKindProperty(FunctionContext c, string property)
    {
        if (Map(c) is not { } map) return ZValue.Empty;
        var kind = c.Text(0).Trim();
        var changed = c.Count >= 2 && c.Has(1) && map.SetRoomKindProperty(kind, property, c.Text(1));
        // A rename or renumber that went through: read the type back by what it is now.
        var value = map.GetRoomKindProperty(changed && property is "name" or "num" ? c.Text(1).Trim() : kind, property);
        if (property == "num") return value is null ? -1 : Number(value) ?? -1;
        return property == "color" && value is not null ? Number(value) ?? 0 : value ?? "";
    }

    private static ZValue PortalEnabled(FunctionContext c)
    {
        if (Map(c) is not { } map) return ZValue.Empty;
        bool? value = c.Count >= 2 && c.Has(1) ? c.Bool(1) : null;
        // Portal state changes with Edit map off too (scripts switch their portals as they play: noport, allport).
        using (map.ScriptEdits()) return map.PortalEnabled(c.Text(0).Trim(), value) is { } state ? B(state) : ZValue.Empty;
    }

    private static int ZoneId(IMapService map, string text)
    {
        var t = text.Trim();
        var zones = map.Zones;
        if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
            return zones.Count == 0 || zones.Any(z => z.Id == id) ? id : -1;
        return zones.FirstOrDefault(z => string.Equals(z.Name, t, StringComparison.OrdinalIgnoreCase))?.Id ?? -1;
    }

    private static string ZoneName(FunctionContext c, IMapService map, int zoneId)
    {
        if (map.Zones.FirstOrDefault(z => z.Id == zoneId) is { } zone) return zone.Name;
        var room = map.GetRoom(State(c).CurrentRoom(map));
        return room is not null && room.ZoneId == zoneId ? room.ZoneName : "";
    }

    private static string ExitChar(FunctionContext c, ExitInfo exit)
    {
        var def = c.Engine.Directions.All.FirstOrDefault(d => d.MapDirection == exit.Direction && exit.Direction != Direction.Other);
        return def?.Char.ToString() ?? exit.Command;
    }

    /// <summary>
    /// A <c>%room*(room, value)</c> function: reads the room property (falling back to <paramref name="info"/> or the
    /// <see cref="RoomInfo.Properties"/> for maps that do not have it), or sets it when a value is given.
    /// </summary>
    private static void RoomProperty(string name, string property, Func<RoomInfo, string>? info = null, string? note = null) =>
        F(name, c =>
        {
            if (Map(c) is not { } map || RoomRef(c, 0) is not { } id) return ZValue.Empty;
            if (c.Count >= 2)
            {
                map.SetRoomProperty(id, property, c.Text(1));
                return c.Value(1);
            }
            var value = map.GetRoomProperty(id, property);
            if (value is null && map.GetRoom(id) is { } room)
                value = info is not null ? info(room) : room.Properties.TryGetValue(property, out var p) ? p : null;
            value ??= "";
            return NumericRoomProperties.Contains(property) && Number(value) is { } n ? n : value;
        }, note);
}
