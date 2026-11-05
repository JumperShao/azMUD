using System.Globalization;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Commands;

/// <summary>
/// Mapper, speedwalking and slow walking commands (via <see cref="IMapService"/>). Room arguments and "the current room"
/// follow the scripting location (<see cref="MapperState"/>: <c>#LOCATION</c>, <c>#WITHLOC</c>, <c>#TRACK</c>).
/// </summary>
internal static partial class CommandRegistrations
{
    private static void RegisterMapper()
    {
        Reg("MAP", c =>
        {
            // #MAP dir [noclear]: records the step in the path being recorded and moves on the map.
            var dir = c.Text(0).Trim();
            var noclear = HasNoClear(c, 1);
            c.Engine.Speedwalk.Recording?.Add(dir);
            if (c.Host.Map is { } map) MoveOnMap(c, map, dir, clearQueue: !noclear);
            return Flow.Normal;
        });
        Reg("MOVE", c =>
        {
            if (c.Host.Map is { } map) MoveOnMap(c, map, c.Text(0).Trim(), clearQueue: false);
            return Flow.Normal;
        });
        Reg("NODIR", c =>
        {
            // #NODIR [1]: cancels the last queued move, or (1) the whole queue.
            c.Host.Map?.CancelMove(all: c.HasValue(0) && c.Expr(0).AsBool());
            return Flow.Normal;
        });
        Reg("TELEPORT", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var noclear = HasNoClear(c, 1) || HasNoClear(c, 2);
            var zone = c.HasValue(1) && !HasNoClear(c, 1) ? c.Text(1) : null;
            var state = MapperState.For(c.Engine);
            var room = state.Resolve(map, c.Text(0), zone);
            if (room < 0 || !state.MoveScriptingLocation(map, room, clearQueue: !noclear)) c.Warn($"room \"{c.Text(0)}\" not found");
            return Flow.Normal;
        });
        Reg("WALK", c => Walk(c, run: false));
        Reg("RUN", Run);
        Reg("TAG", c =>
        {
            var kinds = c.Raw(0).Trim();
            var line = c.Line?.Line.Text ?? "";
            var names = kinds.Split(',', StringSplitOptions.TrimEntries);
            var values = new List<string> { kinds };
            for (var i = 1; i <= names.Length; i++) values.Add(c.Has(i) ? TagValue(c, i) : line);
            if (c.Host.Map is { } map)
                for (var i = 0; i < names.Length; i++)
                    map.TagRoom(names[i], values[i + 1]);
            c.Host.RaiseEvent(ZScriptEvents.MapTag, values.ToArray());
            return Flow.Normal;
        });
        Reg("NOMAP", c =>
        {
            if (c.Count > 0)
            {
                CreateTrigger(c, c.Raw(0), "#NOMAP");
                return Flow.Normal;
            }
            var line = c.Line?.Line.Text ?? "";
            c.Host.Map?.IgnoreLine(line);
            c.Host.RaiseEvent(ZScriptEvents.MapIgnoreLine, line);
            return Flow.Normal;
        });
        Reg("DESCRIBE", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var id = MapperState.For(c.Engine).Resolve(map, c.Text(0), c.HasValue(1) ? c.Text(1) : null);
            if (map.GetRoom(id) is not { } room)
            {
                c.Warn("room not found");
                return Flow.Normal;
            }
            c.Echo(room.Name);
            if (room.Description.Length > 0) c.Echo(room.Description);
            c.Echo("Exits: " + string.Join(", ", room.Exits.Select(e => e.Command)));
            // cMUD: "displaying the room name, description, exit information, and contents" (%roomcontents).
            var contents = map.GetRoomProperty(id, "contents") ?? room.Properties.GetValueOrDefault("contents");
            if (!string.IsNullOrWhiteSpace(contents)) c.Echo("Contents: " + contents);
            return Flow.Normal;
        });
        RegAsync("LMAP", LMap);
        Reg("MAPQUERY", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            List<int> rooms;
            try
            {
                rooms = Functions.MapQuery.Run(map, c.Text(0));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                c.Warn($"invalid query: {ex.Message}");
                return Flow.Normal;
            }
            // The Find Room results: listed in the output; a map window can show them from the event.
            foreach (var id in rooms) c.Echo($"{id}: {map.GetRoom(id)?.Name}");
            c.Host.RaiseEvent(ZScriptEvents.MapCommand, "MAPQUERY", c.Text(0), string.Join('|', rooms));
            return Flow.Normal;
        });

        Reg("OK", c =>
        {
            c.Host.Map?.ConfirmMove();
            c.Engine.Speedwalk.Ok(c.HasValue(0) && c.Expr(0).AsBool(), c.Frame);
            return Flow.Normal;
        });
        Reg("LOCATION", Location);
        Reg("UNLOC", c =>
        {
            var name = c.Text(0).Trim();
            MapperState.For(c.Engine).Forget(name);
            c.Host.Map?.RemoveLocation(name);
            return RemoveSetting<LocationSetting>(c, l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
        });
        RegAsync("WITHLOC", WithLoc);
        Reg("TRACK", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var name = c.Text(0).Trim().TrimStart(':');
            var state = MapperState.For(c.Engine);
            var location = state.FindLocation(name);
            if (location is null)
            {
                // Tracking a new marker starts it on the current room.
                if (name.Length == 0) return Flow.Normal;
                location = Upsert<LocationSetting>(TargetClass(c, null), c.Profile, l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
                location.Name = name;
                location.RoomId = map.CurrentRoomId >= 0 ? map.CurrentRoomId : null;
                c.Engine.OnSettingsChanged(location);
            }
            state.Track(map, location);
            return Flow.Normal;
        });

        Reg("DOOR", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var room = MapperState.For(c.Engine).CurrentRoom(map);
            if (!map.SetDoor(room, c.Text(0).Trim(), c.HasValue(1) ? c.Text(1).Trim() : null))
                c.Warn($"cannot put a door in direction \"{c.Text(0)}\"");
            return Flow.Normal;
        });
        Reg("MAKEROOM", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var state = MapperState.For(c.Engine);
            var tracked = state.ScriptingIsTracked;
            var from = tracked ? -1 : state.CurrentRoom(map);
            var room = map.MakeRoom(c.Text(0).Trim(), c.HasValue(1) ? c.Text(1) : null, c.HasValue(2) ? c.Text(2) : null, from);
            if (room < 0) c.Warn(c.HasValue(0) ? $"cannot create a room in direction \"{c.Text(0)}\"" : "no direction is queued");
            else if (!tracked) state.MoveScriptingLocation(map, room);
            return Flow.Normal;
        });
        Reg("MERGE", c =>
        {
            if (RequireMap(c) is { } map) map.MergeRooms(MapperState.For(c.Engine).CurrentRoom(map));
            return Flow.Normal;
        });
        Reg("PORTAL", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var state = MapperState.For(c.Engine);
            var room = c.HasValue(1) ? state.Resolve(map, c.Text(1)) : state.CurrentRoom(map);
            bool set;
            using (map.ScriptEdits()) set = room >= 0 && map.SetPortal(c.Text(0).Trim(), room); // portals: with Edit map off too
            if (!set) c.Warn(room < 0 ? "room not found" : $"cannot create portal \"{c.Text(0)}\"");
            return Flow.Normal;
        });
        // azMUD's room types (the map's KindTbl): #ROOMKIND lists, adds or changes one, #UNROOMKIND removes one (Edit map).
        Reg("ROOMKIND", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            if (!c.HasValue(0))
            {
                foreach (var k in map.RoomKinds) c.Echo($"{k.Id}: {k.Name}");
                return Flow.Normal;
            }
            int? number = null;
            if (c.HasValue(2))
            {
                if (!int.TryParse(c.Text(2).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                {
                    c.Warn($"\"{c.Text(2)}\" is not a room type number");
                    return Flow.Normal;
                }
                number = n;
            }
            var color = c.HasValue(1) ? c.Text(1) : null;
            if (map.SetRoomKind(c.Text(0), color, number) < 0)
                c.Warn(number is { } taken ? $"room type number {taken} is taken (or below 1)" : $"cannot set room type \"{c.Text(0)}\"");
            return Flow.Normal;
        });
        Reg("UNROOMKIND", c =>
        {
            if (RequireMap(c) is { } map && !map.RemoveRoomKind(c.Text(0))) c.Warn($"room type \"{c.Text(0)}\" not found (type 0 cannot be removed)");
            return Flow.Normal;
        });
        Reg("UNPORTAL", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            bool removed;
            using (map.ScriptEdits()) removed = map.RemovePortal(c.Text(0).Trim()); // portals: with Edit map off too
            if (!removed) c.Warn($"portal \"{c.Text(0)}\" not found");
            return Flow.Normal;
        });
        Reg("ZONE", c =>
        {
            if (RequireMap(c) is { } map && map.SwitchZone(c.Text(0).Trim()) < 0) c.Warn($"cannot switch to zone \"{c.Text(0)}\"");
            return Flow.Normal;
        });
        Reg("QUEUE", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var path = c.HasValue(0) ? c.Engine.Speedwalk.Resolve(c.Text(0).Trim().TrimStart(c.Profile.Syntax.SpeedwalkChar)) : "";
            map.RequeueMoves(path.Length > 0 ? c.Engine.Directions.Expand(path) : []);
            return Flow.Normal;
        });
        Reg("RECALL", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var room = map.RecallRoomId;
            if (room < 0 || !MapperState.For(c.Engine).MoveScriptingLocation(map, room)) c.Warn("the map has no start (recall) location");
            return Flow.Normal;
        });
        Reg("PATHHIGH", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            var state = MapperState.For(c.Engine);
            var from = c.HasValue(1) ? state.Resolve(map, c.Text(1)) : state.CurrentRoom(map);
            var path = c.Engine.Speedwalk.Resolve(c.Text(0).Trim().TrimStart(c.Profile.Syntax.SpeedwalkChar));
            map.HighlightPath(from < 0 ? [] : RoomsAlongPath(c.Engine, map, from, path));
            return Flow.Normal;
        });
        Reg("CONFIGURE", c =>
        {
            if (RequireMap(c) is { } map && !map.LoadConfiguration(c.Text(0).Trim()))
                c.Warn($"mapper configuration \"{c.Text(0)}\" not found next to the map");
            return Flow.Normal;
        });
        Reg("LOOK", c =>
        {
            if (RequireMap(c) is not { } map) return Flow.Normal;
            map.ExpectLook(MapLookMode.Reload);
            c.Engine.SendCommand(c.HasValue(0) ? c.Text(0) : map.LookCommand, c.Frame);
            return Flow.Normal;
        });

        Reg("STEP", c =>
        {
            // A map walk paused in a Pause room (or waiting at a maze) goes on; otherwise the slow walk's next step.
            if (!c.HasValue(0) && c.Host.Map?.ResumeWaitingWalk() == true) return Flow.Normal;
            c.Engine.Speedwalk.Step(c.HasValue(0) ? c.Text(0).Trim().TrimStart(c.Profile.Syntax.SpeedwalkChar) : null, c.Frame);
            return Flow.Normal;
        });
        Reg("STOP", c =>
        {
            if (c.HasValue(0))
            {
                if (!c.Engine.StopThread(c.Text(0))) c.Warn($"thread \"{c.Text(0)}\" not found");
            }
            else
            {
                c.Engine.Speedwalk.Stop();
                c.Host.Map?.CancelMazeWait();
            }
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
    }

    private static bool HasNoClear(CommandContext c, int i) =>
        c.HasValue(i) && string.Equals(c.Text(i).Trim(), "noclear", StringComparison.OrdinalIgnoreCase);

    /// <summary>#MOVE / #MAP: moves the scripting location one step along the map link, without sending anything.</summary>
    private static void MoveOnMap(CommandContext c, IMapService map, string direction, bool clearQueue)
    {
        var state = MapperState.For(c.Engine);
        if (state.ScriptingIsTracked)
        {
            map.MoveCurrentRoom(direction, clearQueue);
            return;
        }
        var to = StepRoom(c.Engine, map, state.CurrentRoom(map), direction);
        if (to >= 0) state.MoveScriptingLocation(map, to);
    }

    /// <summary>
    /// #RUN room [zone] | #RUN path (azMUD's): as #WALK, but the steps go with the MUD's own speedwalk command (the
    /// session's run command: <c>run 3en</c>) in one line; a speedwalk path (<c>#RUN 2n3e</c>) is sent the same way.
    /// Without a run command it is #WALK (a path: a speedwalk). The mapper still follows every step.
    /// </summary>
    private static Flow Run(CommandContext c)
    {
        var text = c.Text(0).Trim();
        if (c.Host.Map is { } map && MapperState.For(c.Engine).Resolve(map, text, c.HasValue(1) ? c.Text(1) : null) >= 0)
            return Walk(c, run: true);
        var path = c.Engine.Speedwalk.Resolve(text).TrimStart(c.Profile.Syntax.SpeedwalkChar);
        if (path.Length == 0) return Flow.Normal;
        c.Engine.Speedwalk.RunWithCommand(path, c.Frame);
        return Flow.Normal;
    }

    /// <summary>#WALK room [zone]: speedwalks along the map path in the mapper's walk mode (fast, safe or slow).</summary>
    private static Flow Walk(CommandContext c, bool run)
    {
        if (RequireMap(c) is not { } map) return Flow.Normal;
        var state = MapperState.For(c.Engine);
        var target = state.Resolve(map, c.Text(0), c.HasValue(1) ? c.Text(1) : null);
        if (target < 0)
        {
            c.Warn($"room \"{c.Text(0)}\" not found");
            return Flow.Normal;
        }
        // The walk moves the character: it starts from the tracked location (the mapper's current room).
        if (map.CurrentRoomId == target) return Flow.Normal;
        map.CancelMazeWait(); // a new walk replaces one waiting for the player to leave a maze
        if (!WalkTo(c.Engine, map, target, run, c.Frame)) c.Warn($"no path to room \"{c.Text(0)}\"");
        return Flow.Normal;
    }

    /// <summary>
    /// Sends the walk from the current room to <paramref name="target"/> (#WALK, or #RUN with the run command) as far as
    /// it goes before a maze or up to a Pause room (<see cref="IMapService.PlanWalk"/>). A walk that stops at a maze says so,
    /// raises <c>onWalkMaze</c> and, unless the destination is in the maze, goes on by itself once the player is out of it;
    /// one that pauses in a Pause room goes on with #STEP.
    /// False when there is no path.
    /// </summary>
    private static bool WalkTo(ZScriptEngine engine, IMapService map, int target, bool run, ExecutionFrame frame)
    {
        var from = map.CurrentRoomId;
        if (from < 0) return false;
        if (from == target) return true;
        IReadOnlyList<string>? path;
        IReadOnlyList<int>? rooms;
        var stop = WalkStop.None;
        var resumes = false;
        if (map.PlanWalk(from, target) is { } plan) (path, rooms, stop, resumes) = (plan.Commands, plan.Rooms, plan.Stop, plan.Resumes);
        else
        {
            path = map.FindPath(from, target);
            rooms = path is null ? null : map.FindPathRooms(from, target);
        }
        if (path is null) return false;
        // #RUN: the MUD walks the whole path at once (as a Fast or Safe walk; never step by step).
        var mode = run && engine.Speedwalk.RunCommand is not null && map.WalkMode == 2 ? 1 : map.WalkMode;
        var state = MapperState.For(engine);
        state.BeginWalk(map, target, rooms, slow: mode == 2);
        // The walk goes on (#STEP, %walkactive(1), or out of the maze): onWalkResume, then the rest of the way.
        void Resume()
        {
            engine.Host?.RaiseEvent("onWalkResume", MapperState.Format(map, target));
            WalkTo(engine, map, target, run, new ExecutionFrame(AzMud.Core.Scripting.ScriptContext.Empty, null));
        }
        if (stop == WalkStop.Pause)
        {
            // cMUD's "Pause when speedwalking" room: the walk pauses there, once it gets there, until #STEP (or %walkactive(1)).
            var name = MapperState.Format(map, target);
            var pauseRoom = rooms is { Count: > 0 } ? rooms[^1] : target;
            state.WhenWalkReaches(pauseRoom, () =>
            {
                engine.EchoText($"The walk pauses in a Pause room: #STEP goes on to {name}.", frame);
                engine.Host?.RaiseEvent("onWalkPause", MapperState.Format(map, pauseRoom), name);
                map.WaitForStep(target, Resume);
            });
        }
        if (stop == WalkStop.Maze)
        {
            var name = MapperState.Format(map, target);
            engine.EchoText(resumes
                ? $"The walk stops at a maze: find your way through it, and the walk goes on to {name} once you are out."
                : $"The walk stops at a maze: {name} is inside it.", frame);
            engine.Host?.RaiseEvent("onWalkMaze", name);
            // Resumed after the move that left the maze has been handled (not inside the mapper's room-changed event).
            if (resumes) map.WaitOutMaze(target, () =>
            {
                if (engine.Host is { } host) host.Schedule(TimeSpan.Zero, Resume);
                else Resume();
            });
        }
        if (path.Count == 0) return true;
        if (mode == 2)
        {
            engine.Speedwalk.StartSlow(path, frame, mapperWalk: true);
            return true;
        }
        if (run) engine.Speedwalk.RunWithCommand(path, frame);
        else foreach (var step in path) engine.SendCommand(step, frame);
        // Fast: the map moves to the walk's last room at once; safe: the mapper follows the MUD's room output.
        if (mode == 0) map.SetCurrentRoom(rooms is { Count: > 0 } ? rooms[^1] : target, clearQueue: true);
        return true;
    }

    /// <summary>
    /// #LOCATION [name [roomkey] [color]]: creates or moves a map location marker (a <see cref="LocationSetting"/>) and
    /// makes it the scripting location. A new marker without a room starts on the mapper's current room.
    /// <c>#LOC 123</c> moves the scripting location to room 123. With no arguments the markers are listed.
    /// </summary>
    private static Flow Location(CommandContext c)
    {
        var map = c.Host.Map;
        var state = MapperState.For(c.Engine);
        if (c.Count == 0 || !c.HasValue(0))
        {
            List<LocationSetting>(c, l =>
            {
                var room = map is not null ? state.LocationRoom(map, l.Name) : l.RoomId ?? -1;
                return $"{l.Name}: {(room >= 0 ? room.ToString(CultureInfo.InvariantCulture) : "?")}";
            });
            return Flow.Normal;
        }
        var name = c.Text(0).Trim().TrimStart(':');
        if (map is not null && !c.HasValue(1) && int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var key) && state.FindLocation(name) is null)
        {
            // #LOC 123: moves the current (scripting) location marker to room key 123.
            if (!state.MoveScriptingLocation(map, key)) c.Warn($"room \"{name}\" not found");
            return Flow.Normal;
        }
        int? room = null;
        string? color = null;
        if (c.HasValue(1))
        {
            // The second argument is the room key, unless it is not a number: then it is the colour.
            var second = c.Text(1).Trim();
            if (int.TryParse(second, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) room = n;
            else if (second.Length > 1 && second[0] == ':' && map is not null) room = state.Resolve(map, second);
            else color = second;
            if (room is { } r0 && map is not null && map.GetRoom(r0) is null)
            {
                c.Warn($"room \"{second}\" not found");
                room = null;
            }
        }
        if (c.HasValue(2)) color = c.Text(2).Trim();
        var existing = state.FindLocation(name);
        room ??= existing?.RoomId is null && map is { CurrentRoomId: >= 0 } m ? m.CurrentRoomId : null;
        var location = existing ?? Upsert<LocationSetting>(TargetClass(c, null), c.Profile, l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));
        location.Name = name;
        if (room is >= 0) location.RoomId = room;
        if (color is not null)
        {
            if (Colors.TryParse(color, out var spec) && spec.Foreground is { } rgb) location.Color = rgb;
            else c.Warn($"unknown color \"{color}\"");
        }
        c.Engine.OnSettingsChanged(location);
        state.ScriptLocation = location.Name;
        if (map is not null && location.RoomId is { } r)
        {
            map.SetLocation(location.Name, r);
            if (state.ScriptingIsTracked && room is >= 0 && r != map.CurrentRoomId) map.SetCurrentRoom(r);
        }
        return Flow.Normal;
    }

    /// <summary>#WITHLOC location {commands}: runs the commands with the marker as the scripting location.</summary>
    private static async ValueTask<Flow> WithLoc(CommandContext c)
    {
        var state = MapperState.For(c.Engine);
        var name = c.Text(0).Trim().TrimStart(':');
        if (state.FindLocation(name) is not { } location)
        {
            c.Warn($"location \"{name}\" not found");
            return Flow.Normal;
        }
        if (c.Count < 2)
        {
            state.ScriptLocation = location.Name;
            return Flow.Normal;
        }
        var previous = state.ScriptLocation;
        state.ScriptLocation = location.Name;
        try
        {
            return await c.RunBlockAsync(1);
        }
        finally
        {
            state.ScriptLocation = previous;
        }
    }

    private static IMapService? RequireMap(CommandContext c)
    {
        if (c.Host.Map is { } map) return map;
        c.Warn("no map is loaded");
        return null;
    }

    /// <summary>#TAG values are literal, except that a single variable reference is expanded.</summary>
    private static string TagValue(CommandContext c, int i)
    {
        var raw = c.Raw(i);
        return raw.StartsWith('@') || raw.StartsWith('%') || raw.StartsWith('$') ? c.Text(i) : raw;
    }

    /// <summary>The room one step from <paramref name="room"/> (an exit command or direction), or -1.</summary>
    internal static int StepRoom(ZScriptEngine engine, IMapService map, int room, string step)
    {
        var to = map.GetRoomLink(room, step);
        if (to >= 0) return to;
        if (to == -2) return -1;
        // Hosts without GetRoomLink: follow the RoomInfo exits.
        var info = map.GetRoom(room);
        var dir = engine.Directions.FindByCommand(step)?.MapDirection;
        var exit = info?.Exits.FirstOrDefault(e => string.Equals(e.Command, step, StringComparison.OrdinalIgnoreCase))
                   ?? info?.Exits.FirstOrDefault(e => dir is { } d && e.Direction == d);
        return exit is null || exit.ToRoomId < 0 ? -1 : exit.ToRoomId;
    }

    /// <summary>The rooms visited walking <paramref name="path"/> from <paramref name="from"/> (included); stops at a missing link.</summary>
    internal static List<int> RoomsAlongPath(ZScriptEngine engine, IMapService map, int from, string path)
    {
        var rooms = new List<int> { from };
        var current = from;
        foreach (var step in engine.Directions.Expand(path))
        {
            var next = StepRoom(engine, map, current, step);
            if (next < 0) break;
            rooms.Add(current = next);
        }
        return rooms;
    }

    private static ValueTask<Flow> LMap(CommandContext c)
    {
        if (c.Host.Map is not { } map) return new ValueTask<Flow>(Flow.Normal);
        var from = MapperState.For(c.Engine).CurrentRoom(map);
        if (from < 0) return new ValueTask<Flow>(Flow.Normal);
        var rooms = RoomsAlongPath(c.Engine, map, from, c.Text(0).Trim().TrimStart(c.Profile.Syntax.SpeedwalkChar));
        return Iterate(c, rooms.Select(r => (ZValue)MapperState.Format(map, r)), c.Block(1));
    }
}
