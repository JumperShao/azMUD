namespace AMud.Core.Mapping;

/// <summary>
/// Standard compass directions. 0..9 are the zMUD/cMUD DirType codes. Above 9 the numbering is aMUD's own:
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
    /// <summary>aMUD only: "in" (cMUD stores it as an "other" exit).</summary>
    In = 10,
    /// <summary>aMUD only: "out" (cMUD stores it as an "other" exit).</summary>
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

/// <summary>
/// Map operations exposed to scripts (zScript %roomname/%roomnum/#TELEPORT/#WALK/#MOVE..., Lua map API).
/// Implemented by AMud.Mapper.
/// </summary>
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
    /// Tells the mapper that a command is being sent to the MUD (#MOVE, or every sent command). Returns true if it was a
    /// movement (a direction, an exit command of the expected room, a portal...), which the mapper then queues.
    /// </summary>
    bool NotifyMove(string command);

    /// <summary>Cancels the last pending move, or all of them (#NODIR [1], "You can't go that way").</summary>
    void CancelMove(bool all = false);

    /// <summary>Confirms the oldest pending move without room information (#OK).</summary>
    void ConfirmMove() { }

    string? GetRoomProperty(int id, string key);
    void SetRoomProperty(int id, string key, string value);

    event EventHandler<int>? CurrentRoomChanged;
}
