namespace AzMud.Core.Mapping;

/// <summary>
/// Standard compass directions. 0..9 are the zMUD/cMUD DirType codes. Above 9 the numbering is azMUD's own:
/// cMUD map databases and packages use <b>10 = other</b> and <b>11 = none</b> and have no in/out directions (those
/// are "other" exits there). The mapper converts between the two (<c>MapDirs.ToCoreDirection</c>/<c>FromCoreDirection</c>).
/// </summary>
public enum Direction
{
    North = 0,
    NorthEast = 1,
    East = 2,
    SouthEast = 3,
    South = 4,
    SouthWest = 5,
    West = 6,
    NorthWest = 7,
    Up = 8,
    Down = 9,
    /// <summary>azMUD only: "in" (cMUD stores it as an "other" exit).</summary>
    In = 10,
    /// <summary>azMUD only: "out" (cMUD stores it as an "other" exit).</summary>
    Out = 11,
    /// <summary>Non-standard exit ("enter portal", "climb tree"); cMUD code 10.</summary>
    Other = 12,
}

public sealed record ExitInfo(
    Direction Direction,
    string Command,
    int ToRoomId,
    bool IsDoor,
    bool IsLocked,
    bool IsHidden);

/// <param name="Id">The map's room key.</param>
/// <param name="Vnum">The MUD's room number (cMUD <c>RefNum</c>), or null when the map has none for the room.</param>
public sealed record RoomInfo(
    int Id,
    string Name,
    string Description,
    int ZoneId,
    string ZoneName,
    int X,
    int Y,
    int Z,
    string? ShortName,
    string? Notes,
    IReadOnlyList<ExitInfo> Exits,
    IReadOnlyDictionary<string, string> Properties,
    int? Vnum = null);

/// <summary>A map zone (area) as scripts see it (<c>%zonename</c>, <c>%zonevnum</c>, <c>#ZONE</c>).</summary>
/// <param name="Id">The zone key (cMUD's zone "vnum", <c>ZoneTbl.ZoneId</c>).</param>
/// <param name="Name">The zone name.</param>
/// <param name="ParentId">The parent zone in the zone tree, or -1.</param>
public sealed record ZoneInfo(int Id, string Name, int ParentId = -1);

/// <summary>What the mapper does with the room text that answers the next look command (<see cref="IMapService.ExpectLook"/>).</summary>
public enum MapLookMode
{
    /// <summary><c>#LOOK</c>: reload the name, description and exits of the current room from the MUD's output.</summary>
    Reload,

    /// <summary><c>#FIND</c> (no arguments): find the room whose name and description match, and make it the current room.</summary>
    Find,
}

/// <summary>
/// Map operations exposed to scripts (zScript %roomname/%roomnum/#TELEPORT/#WALK/#MOVE..., Lua map API).
/// Implemented by AzMud.Mapper.
/// </summary>
/// <remarks>
/// The members after <see cref="CurrentRoomChanged"/> are optional (default interface members): the defaults do nothing
/// and report "not available" (-1, null, false or an empty list), so simple hosts only implement the core members.
/// Room ids are always room keys; <see cref="ResolveRoom"/> and <see cref="FormatRoom"/> convert to and from what
/// scripts write (a key or a vnum per <see cref="UseRoomKeys"/>, a short name, a room name).
/// </remarks>
public interface IMapService
{
    /// <summary>Current room id, or -1 if unknown.</summary>
    int CurrentRoomId { get; }

    RoomInfo? GetRoom(int id);

    /// <summary>Finds rooms whose name (or short name / id string) matches <paramref name="query"/>.</summary>
    IReadOnlyList<RoomInfo> FindRooms(string query);

    /// <summary>Sets the current location without moving (#TELEPORT).</summary>
    bool SetCurrentRoom(int id);

    /// <summary>Returns the list of commands to walk from <paramref name="fromId"/> to <paramref name="toId"/>, or null if no path.</summary>
    IReadOnlyList<string>? FindPath(int fromId, int toId);

    /// <summary>
    /// The rooms along the path from <paramref name="fromId"/> to <paramref name="toId"/>, both included (for highlighting
    /// a walk), or null if there is no path.
    /// </summary>
    IReadOnlyList<int>? FindPathRooms(int fromId, int toId) => null;

    /// <summary>Returns a cMUD speedwalk string (".3n2e(enter portal)w") for the path, or null.</summary>
    string? GetSpeedwalk(int fromId, int toId);

    /// <summary>
    /// <c>#WALK</c>/<c>#RUN</c>: the walk from <paramref name="fromId"/> to <paramref name="toId"/> as far as it goes before a
    /// maze (Maze rooms, whose way through the player finds by hand) or up to a Pause room, or null if there is no path. Null from a map
    /// without mazes support: then <see cref="FindPath"/>'s commands are the whole walk.
    /// </summary>
    MapWalkPlan? PlanWalk(int fromId, int toId) => null;

    /// <summary>
    /// After a walk stopped at a maze: runs <paramref name="resume"/> once the player has been in the maze and is out of
    /// it again. A new wait replaces the last; <see cref="CancelMazeWait"/> forgets it.
    /// </summary>
    void WaitOutMaze(int destination, Action resume) { }

    /// <summary>Forgets the walk waiting for the player to leave a maze (a new walk, #STOP).</summary>
    void CancelMazeWait() { }

    // ------------------------------------------------------------------ room types (KindTbl)

    /// <summary>The map's room types (<c>%roomkinds</c>), by number.</summary>
    IReadOnlyList<RoomKindInfo> RoomKinds => [];

    /// <summary>A room type by number or name (case-insensitive), or -1.</summary>
    int ResolveRoomKind(string numberOrName) => -1;

    /// <summary>
    /// <c>#ROOMKIND name [color] [number]</c>: adds a room type, or updates the one of that name (its colour; with a
    /// number, renumbers it). Returns its number, or -1 (the number is taken, or the map is locked). Needs Edit map.
    /// </summary>
    int SetRoomKind(string name, string? color = null, int? number = null) => -1;

    /// <summary><c>#UNROOMKIND</c>: removes a room type (its rooms become type 0). False when there is none. Needs Edit map.</summary>
    bool RemoveRoomKind(string numberOrName) => false;

    /// <summary>A room type's <c>name</c>, <c>num</c>, <c>color</c> or <c>desc</c>, or null when there is no such type.</summary>
    string? GetRoomKindProperty(string numberOrName, string property) => null;

    /// <summary>Sets a room type's <c>name</c>, <c>num</c> (renumbers it), <c>color</c> or <c>desc</c>. False when it cannot.</summary>
    bool SetRoomKindProperty(string numberOrName, string property, string value) => false;

    /// <summary>After a walk paused in a Pause room: runs <paramref name="resume"/> on <see cref="ResumeWaitingWalk"/>.</summary>
    void WaitForStep(int destination, Action resume) { }

    /// <summary>
    /// #STEP or Resume: goes on with the walk paused in a Pause room or waiting at a maze, from the current room. False when
    /// no walk is waiting.
    /// </summary>
    bool ResumeWaitingWalk() => false;

    /// <summary>A walk is waiting (at a maze or in a Pause room): <c>%walkactive</c> is false.</summary>
    bool WalkWaiting => false;

    /// <summary>
    /// A script's portal change (<c>%portalenable</c>, <c>%portalenabled</c>, <c>#PORTAL</c>, <c>#UNPORTAL</c>): until it is
    /// disposed, the map accepts edits while Edit map is off, so scripts can switch their portals as they play (the
    /// user's noport/allport aliases). Every other edit, a script's included, still needs Edit map.
    /// </summary>
    IDisposable ScriptEdits() => NoScope.Instance;

    /// <summary>
    /// Tells the mapper that a command is being sent to the MUD (#MOVE, or every sent command). Returns true if it was a
    /// movement (a direction, an exit command of the expected room, a portal...), which the mapper then queues.
    /// </summary>
    bool NotifyMove(string command);

    /// <summary>
    /// cMUD: a direction sent towards an exit that has its own command (an "other" link, such as north being
    /// <c>enter underbrush</c>) sends that command instead, without an alias. The command to send for
    /// <paramref name="command"/> from the room the next move starts in, or null to send it as it is.
    /// </summary>
    string? ExitCommandFor(string command) => null;

    /// <summary>
    /// cMUD: a direction typed (or sent) towards a door link of the room the next move starts in opens the door first,
    /// as walks do (the link kind's door script, <c>open %1</c>). The door commands to run before <paramref name="command"/>,
    /// or empty when it is not a move through a door or door commands are off ("Open doors while walking").
    /// </summary>
    IReadOnlyList<string> DoorCommandsFor(string command) => [];

    /// <summary>"Only send door command, do not send direction" (<c>SendDoorDir</c>): the door commands replace the move.</summary>
    bool DoorCommandReplacesMove => false;

    /// <summary>Cancels the last pending move, or all of them (#NODIR [1], "You can't go that way").</summary>
    void CancelMove(bool all = false);

    /// <summary>Confirms the oldest pending move without room information (#OK).</summary>
    void ConfirmMove() { }

    string? GetRoomProperty(int id, string key);
    void SetRoomProperty(int id, string key, string value);

    event EventHandler<int>? CurrentRoomChanged;

    // ================================================================== optional members (zScript mapper commands)

    // ------------------------------------------------------------------ room references

    /// <summary>
    /// <c>%roommode</c>: true when room numbers in scripts are room keys (mode 1), false when they are vnums (mode 0).
    /// </summary>
    bool UseRoomKeys { get => true; set { } }

    /// <summary>
    /// Resolves a room reference as cMUD's map functions do: empty = the current room; a number = a room key or a vnum
    /// (per <see cref="UseRoomKeys"/>, rooms of the current zone first); otherwise a short name (<c>IDName</c>), then a
    /// room name. <paramref name="zone"/> (a zone name or number, "-1" = the current zone only) restricts the search.
    /// Location markers (<c>:name</c>) are resolved by the caller. Returns the room key, or -1.
    /// </summary>
    int ResolveRoom(string reference, string? zone = null)
    {
        var s = reference.Trim();
        if (s.Length == 0) return CurrentRoomId;
        if (int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var id))
            return GetRoom(id) is null ? -1 : id;
        var rooms = FindRooms(s);
        return rooms.Count > 0 ? rooms[0].Id : -1;
    }

    /// <summary>A room key as scripts see it: the key (<see cref="UseRoomKeys"/>) or the room's vnum; "-1" for none.</summary>
    string FormatRoom(int roomId) => roomId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// <c>%roomkey(vnum, zone)</c>: the key of the room with that vnum, whatever the room mode. <paramref name="zone"/>:
    /// null or "-1" = any zone (the current zone first), "0" = the current zone, else a zone name or number. -1 if none.
    /// </summary>
    int RoomKeyOfVnum(int vnum, string? zone = null) => -1;

    /// <summary>Sets the current location; <paramref name="clearQueue"/> false keeps the direction queue (<c>#TELEPORT room noclear</c>).</summary>
    bool SetCurrentRoom(int id, bool clearQueue) => SetCurrentRoom(id);

    // ------------------------------------------------------------------ filters and queries

    /// <summary>
    /// <c>%mapfilter</c>: an SQL/ADO filter expression (<c>ZoneID = 3</c>) limiting the rooms seen by
    /// <see cref="FilteredRoomCount"/> and <see cref="FilteredRoom"/>; empty = every room.
    /// </summary>
    string MapFilter { get => ""; set { } }

    /// <summary><c>%numrooms</c>: the number of rooms in the current <see cref="MapFilter"/>.</summary>
    int FilteredRoomCount => FindRooms("").Count;

    /// <summary><c>%mapvnum(n)</c>: the key of the n-th room (1-based, by key) of the current filter, or -1.</summary>
    int FilteredRoom(int index) => -1;

    /// <summary>
    /// <c>%mapquery(where)</c>: runs an SQL WHERE clause over the map's rooms and returns the matching room keys, or null
    /// when the map cannot run SQL (the caller then evaluates the clause itself).
    /// </summary>
    IReadOnlyList<int>? QueryRooms(string whereClause) => null;

    // ------------------------------------------------------------------ exits, doors, portals

    /// <summary><c>%roomlink(room, dir)</c>: the key the link in that direction (or exit command) leads to; -2 for an unexplored stub, -1 for none.</summary>
    int GetRoomLink(int roomId, string direction) => -1;

    /// <summary>
    /// Sets <c>%roomlink(room, dir, value, revdir)</c>: <paramref name="toRoomId"/> -1 deletes the link, -2 makes an unknown
    /// stub, -3 links the room to itself; otherwise a two-way link to that room (the far end leaves in
    /// <paramref name="reverseDirection"/>, default the opposite direction).
    /// </summary>
    bool SetRoomLink(int roomId, string direction, int toRoomId, string? reverseDirection = null) => false;

    /// <summary><c>%roomportal(room, exitname)</c>: the destination of the room's non-standard exit; -2 for a stub, -1 when there is no such exit.</summary>
    int GetRoomPortal(int roomId, string exitName) => -1;

    /// <summary>Sets <c>%roomportal(room, exitname, dest)</c>: creates or retargets a one-way non-standard exit.</summary>
    bool SetRoomPortal(int roomId, string exitName, int toRoomId) => false;

    /// <summary><c>%doorname(room, dir)</c>: the door name of the link in that direction ("" for an unnamed door or no door), or null when unsupported.</summary>
    string? DoorName(int roomId, string direction) => null;

    /// <summary><c>#DOOR dir [name]</c>: makes the room's link (or a new stub) in that direction a door with the optional name.</summary>
    bool SetDoor(int roomId, string direction, string? name = null) => false;

    /// <summary><c>%portal(name)</c>: the destination room key of a mapper portal, or -1.</summary>
    int GetPortal(string name) => -1;

    /// <summary><c>#PORTAL name room</c>, <c>%portal(name, room)</c>: creates or retargets a portal.</summary>
    bool SetPortal(string name, int toRoomId) => false;

    /// <summary><c>#UNPORTAL name</c>: removes a portal. Returns false when there is none.</summary>
    bool RemovePortal(string name) => false;

    /// <summary><c>%portalenabled(name[, value])</c>: the state before the call (null when the portal does not exist); a value sets it.</summary>
    bool? PortalEnabled(string name, bool? value = null) => null;

    // ------------------------------------------------------------------ editing

    /// <summary>
    /// <c>#MAKEROOM dir [name] [desc]</c>: creates a room next to <paramref name="fromRoomId"/> (-1 = the current room),
    /// links it and, from the current room, moves there. <paramref name="direction"/> may be <c>"cmd|mapdir|returncmd"</c>;
    /// empty = the direction at the top of the queue, filled with the room text captured so far. Returns the new key or -1.
    /// </summary>
    int MakeRoom(string direction, string? name = null, string? description = null, int fromRoomId = -1) => -1;

    /// <summary><c>#MERGE</c>: merges the rooms stacked on <paramref name="roomId"/>'s position into it. Returns the number merged.</summary>
    int MergeRooms(int roomId) => 0;

    /// <summary>The map's zones, by key.</summary>
    IReadOnlyList<ZoneInfo> Zones => [];

    /// <summary>Sets <c>%zonename(num, name)</c>.</summary>
    bool RenameZone(int zoneId, string name) => false;

    /// <summary>
    /// <c>#ZONE name</c>: switches to the named zone, creating it when it does not exist; while mapping, the current room
    /// moves into it so that new rooms are created there. Returns the zone key, or -1.
    /// </summary>
    int SwitchZone(string name) => -1;

    // ------------------------------------------------------------------ queue, walking, highlighting

    /// <summary>The direction queue (<c>%lastdir</c>, <c>%inwalk</c>): the commands of the moves waiting for the MUD, oldest first.</summary>
    IReadOnlyList<string> PendingMoves => [];

    /// <summary><c>%nextroom</c>: the room the oldest queued move is expected to reach, or -1.</summary>
    int NextRoomId => -1;

    /// <summary>
    /// <c>#QUEUE [path]</c>: puts <paramref name="commands"/> in front of the direction queue and recomputes every queued
    /// move from the current room (after <c>#TELEPORT room noclear</c>).
    /// </summary>
    void RequeueMoves(IReadOnlyList<string> commands) { }

    /// <summary><c>#MOVE dir</c>, <c>#MAP dir</c>: moves the current room one step along the link, without sending anything.</summary>
    bool MoveCurrentRoom(string direction, bool clearQueue = false) => false;

    /// <summary><c>#RECALL</c>: the map's start (recall) room, or -1.</summary>
    int RecallRoomId => -1;

    /// <summary><c>#PATHHIGH</c>: highlights these rooms on the map (an empty list clears the highlight).</summary>
    void HighlightPath(IReadOnlyList<int> roomIds) { }

    /// <summary><c>%walkmode</c>: the mapper's speedwalk mode, 0 fast, 1 safe, 2 slow.</summary>
    int WalkMode { get => 0; set { } }

    // ------------------------------------------------------------------ room text, modes, configuration

    /// <summary>
    /// <c>#TAG kind value</c>: room data from a script. <paramref name="kind"/> is name, desc, exit, vnum, flags, prompt,
    /// descpara or exitpara; the room is complete on a prompt tag, a new name tag or the next movement.
    /// </summary>
    void TagRoom(string kind, string value) { }

    /// <summary><c>#NOMAP</c>: the mapper's text capture ignores this line.</summary>
    void IgnoreLine(string text) { }

    /// <summary><c>%look</c>: the command that shows the current room (cMUD default "look").</summary>
    string LookCommand { get => "look"; set { } }

    /// <summary>
    /// The next room text that arrives without a queued move answers a look command: <see cref="MapLookMode.Reload"/>
    /// reloads the current room (<c>#LOOK</c>), <see cref="MapLookMode.Find"/> locates the room on the map (<c>#FIND</c>).
    /// The caller sends <see cref="LookCommand"/> afterwards.
    /// </summary>
    void ExpectLook(MapLookMode mode) { }

    /// <summary><c>%maplocked</c>: whether the map is locked against editing (null when the mapper is not available).</summary>
    bool? MapLocked { get => null; set { } }

    /// <summary><c>%parsemode</c>: 0 full (name, description and exits), 1 brief (no description), 2 look (descriptions only from look).</summary>
    int ParseMode { get => 0; set { } }

    /// <summary><c>#CONFIG file</c>: loads a mapper configuration file (<c>.zfg</c> assumed) next to the map. Returns false if not found.</summary>
    bool LoadConfiguration(string fileName) => false;

    // ------------------------------------------------------------------ location markers

    /// <summary>Defines or moves a location marker (<c>#LOCATION</c>), so that the map can show it.</summary>
    void SetLocation(string name, int roomId) { }

    /// <summary>Removes a location marker (<c>#UNLOC</c>).</summary>
    void RemoveLocation(string name) { }
}

/// <summary>
/// A walk as far as it goes before a maze or a Pause room (<see cref="IMapService.PlanWalk"/>): the commands to send, the
/// rooms along them (start and last room included), why it stops short, and whether it goes on afterwards (false when the
/// destination is in the maze).
/// </summary>
public sealed record MapWalkPlan(IReadOnlyList<string> Commands, IReadOnlyList<int> Rooms, WalkStop Stop, bool Resumes)
{
    public bool StopsAtMaze => Stop == WalkStop.Maze;
}

/// <summary>Why a walk stops short of its destination (<see cref="IMapService.PlanWalk"/>).</summary>
public enum WalkStop
{
    /// <summary>It does not: the walk goes all the way.</summary>
    None,
    /// <summary>At a maze: it goes on by itself once the player is out of it.</summary>
    Maze,
    /// <summary>In a Pause room ("Pause when speedwalking"): it goes on with #STEP or Resume.</summary>
    Pause,
}

/// <summary>A scope that does nothing (<see cref="IMapService.ScriptEdits"/> of a map without an edit lock).</summary>
internal sealed class NoScope : IDisposable
{
    public static readonly NoScope Instance = new();

    public void Dispose() { }
}

/// <summary>A room type of the map (<c>KindTbl</c>): its number (what <c>%roomkind</c> sets), name, description and colour (TColor).</summary>
public sealed record RoomKindInfo(int Id, string Name, string Description, int Color);
