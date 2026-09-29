using AMud.Core.Mapping;
using AMud.Core.Model;
using AMud.ZScript.Runtime;

namespace AMud.ZScript.Commands;

/// <summary>Mapper, speedwalking and slow walking commands (via <see cref="IMapService"/>).</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterMapper()
    {
        Reg("MAP", c =>
        {
            var dir = c.Text(0).Trim();
            c.Engine.Speedwalk.Recording?.Add(dir);
            c.Host.Map?.NotifyMove(dir);
            return Flow.Normal;
        }, "tells the mapper about the move (IMapService.NotifyMove) and records it in the current path");
        Reg("MOVE", c =>
        {
            c.Host.Map?.NotifyMove(c.Text(0).Trim());
            return Flow.Normal;
        }, "uses IMapService.NotifyMove");
        Reg("NODIR", c =>
        {
            if (c.Host.Map is not { } map) return Flow.Normal;
            map.CancelMove();
            return Flow.Normal;
        }, "removes only the last queued move (IMapService has no 'clear queue')");
        Reg("TELEPORT", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            if (ResolveRoom(map, c.Text(0)) is { } room) map.SetCurrentRoom(room);
            else c.Warn($"room \"{c.Text(0)}\" not found");
            return Flow.Normal;
        }, "zones are not used to disambiguate rooms");
        Reg("WALK", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var target = ResolveRoom(map, c.Text(0));
            if (target is null)
            {
                c.Warn($"room \"{c.Text(0)}\" not found");
                return Flow.Normal;
            }
            var path = map.FindPath(map.CurrentRoomId, target.Value);
            if (path is null)
            {
                c.Warn($"no path to room \"{c.Text(0)}\"");
                return Flow.Normal;
            }
            foreach (var step in path) c.Engine.SendCommand(step, c.Frame);
            c.Host.RaiseEvent("onWalkEnd");
            return Flow.Normal;
        }, "fast walk only; zones are not used to disambiguate rooms");
        Reg("TAG", c =>
        {
            var kinds = c.Raw(0).Trim();
            var line = c.Line?.Line.Text ?? "";
            var count = kinds.Split(',').Length;
            var values = new List<string> { kinds };
            for (var i = 1; i <= count; i++) values.Add(c.Has(i) ? TagValue(c, i) : line);
            c.Host.RaiseEvent(ZScriptEvents.MapTag, values.ToArray());
            return Flow.Normal;
        }, $"raises the {ZScriptEvents.MapTag} event for the mapper");
        Reg("NOMAP", c =>
        {
            if (c.Count > 0) CreateTrigger(c, c.Raw(0), "#NOMAP");
            else c.Host.RaiseEvent(ZScriptEvents.MapIgnoreLine, c.Line?.Line.Text ?? "");
            return Flow.Normal;
        }, $"raises the {ZScriptEvents.MapIgnoreLine} event for the mapper");
        Reg("DESCRIBE", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var id = c.HasValue(0) ? ResolveRoom(map, c.Text(0)) : map.CurrentRoomId;
            if (id is null || map.GetRoom(id.Value) is not { } room)
            {
                c.Warn("room not found");
                return Flow.Normal;
            }
            c.Echo(room.Name);
            if (room.Description.Length > 0) c.Echo(room.Description);
            c.Echo("Exits: " + string.Join(", ", room.Exits.Select(e => e.Command)));
            return Flow.Normal;
        });
        RegAsync("LMAP", LMap);

        Reg("OK", c =>
        {
            c.Engine.Speedwalk.Ok(c.HasValue(0) && c.Expr(0).AsBool(), c.Frame);
            return Flow.Normal;
        }, "slow walking only: the next step is sent on #OK (not on the prompt)");
        Reg("STEP", c =>
        {
            c.Engine.Speedwalk.Step(c.HasValue(0) ? c.Text(0) : null, c.Frame);
            return Flow.Normal;
        });
        Reg("STOP", c =>
        {
            if (c.HasValue(0))
            {
                if (!c.Engine.StopThread(c.Text(0))) c.Warn($"thread \"{c.Text(0)}\" not found");
            }
            else c.Engine.Speedwalk.Stop();
            return Flow.Normal;
        });
        Reg("PAUSE", c =>
        {
            c.Engine.Speedwalk.Pause();
            return Flow.Normal;
        });
        Reg("SLOW", c =>
        {
            c.Engine.Speedwalk.StartSlow(c.Text(0).TrimStart(c.Profile.Syntax.SpeedwalkChar), c.Frame);
            return Flow.Normal;
        });
        Reg("MARK", c =>
        {
            c.Engine.Speedwalk.StartRecording();
            return Flow.Normal;
        });
        Reg("BACKUP", c =>
        {
            if (c.Engine.Speedwalk.Backup() is { } back) c.Engine.Speedwalk.SendUnrecorded(back, c.Frame);
            return Flow.Normal;
        });
        Reg("RETRACE", c =>
        {
            var path = c.HasValue(0) ? c.Engine.Speedwalk.Resolve(c.Text(0)) : c.Engine.Speedwalk.RecordedPath;
            c.Engine.Speedwalk.Run(path, reverse: true, c.Frame);
            return Flow.Normal;
        });

        foreach (var (name, why) in new[]
                 {
                     ("DOOR", "IMapService cannot edit exits"), ("MAKEROOM", "IMapService cannot create rooms"),
                     ("MERGE", "IMapService cannot merge rooms"), ("PORTAL", "IMapService has no portals"),
                     ("UNPORTAL", "IMapService has no portals"), ("ZONE", "IMapService has no zones API"),
                     ("LOCATION", "IMapService has no location markers"), ("WITHLOC", "IMapService has no location markers"),
                     ("TRACK", "IMapService has no location markers"), ("UNLOC", "IMapService has no location markers"),
                     ("QUEUE", "IMapService has no direction queue access"), ("PATHHIGH", "IMapService cannot highlight paths"),
                     ("CONFIGURE", "no mapper configuration files"),
                     ("RECALL", "IMapService has no recall room"), ("LOOK", "the mapper reads rooms itself"),
                     ("FIND", "the mapper reads rooms itself; the database module is not implemented"),
                 })
            Unsupported(name, why);
    }

    private static IMapService? RequireMap(CommandContext c)
    {
        if (c.Host.Map is { } map) return map;
        c.Warn("no map is loaded");
        return null;
    }

    /// <summary>Resolves a room reference: a room id, or a name / short name.</summary>
    internal static int? ResolveRoom(IMapService map, string reference)
    {
        reference = reference.Trim();
        if (reference.Length == 0) return map.CurrentRoomId >= 0 ? map.CurrentRoomId : null;
        if (int.TryParse(reference, out var id)) return map.GetRoom(id) is null ? null : id;
        var rooms = map.FindRooms(reference);
        return rooms.Count > 0 ? rooms[0].Id : null;
    }

    /// <summary>#TAG values are literal, except that a single variable reference is expanded.</summary>
    private static string TagValue(CommandContext c, int i)
    {
        var raw = c.Raw(i);
        return raw.StartsWith('@') || raw.StartsWith('%') || raw.StartsWith('$') ? c.Text(i) : raw;
    }

    private static ValueTask<Flow> LMap(CommandContext c)
    {
        if (c.Host.Map is not { } map || map.CurrentRoomId < 0) return new ValueTask<Flow>(Flow.Normal);
        var rooms = new List<ZValue> { map.CurrentRoomId };
        var current = map.CurrentRoomId;
        foreach (var step in c.Engine.Directions.Expand(c.Text(0)))
        {
            var room = map.GetRoom(current);
            var dir = c.Engine.Directions.FindByCommand(step)?.MapDirection;
            var exit = room?.Exits.FirstOrDefault(e => string.Equals(e.Command, step, StringComparison.OrdinalIgnoreCase))
                       ?? room?.Exits.FirstOrDefault(e => dir is { } d && e.Direction == d);
            if (exit is null || exit.ToRoomId < 0) break;
            current = exit.ToRoomId;
            rooms.Add(current);
        }
        return Iterate(c, rooms, c.Block(1));
    }
}
