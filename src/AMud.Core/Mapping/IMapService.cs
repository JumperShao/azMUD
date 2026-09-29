namespace AMud.Core.Mapping;

/// <summary>
/// Standard compass directions, in zMUD/cMUD DirType order.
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
    In = 10,
    Out = 11,
    /// <summary>Non-standard exit ("enter portal", "climb tree").</summary>
    Other = 12,
}

public sealed record ExitInfo(
    Direction Direction,
    string Command,
    int ToRoomId,
    bool IsDoor,
    bool IsLocked,
    bool IsHidden);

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
    IReadOnlyDictionary<string, string> Properties);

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

    /// <summary>Returns a zMUD-style speedwalk string ("3n2e.enter portal") for the path, or null.</summary>
    string? GetSpeedwalk(int fromId, int toId);

    /// <summary>Notifies the mapper that the user issued a movement command (#MOVE / auto-detected on send).</summary>
    void NotifyMove(string command);

    /// <summary>Cancels the last pending move (#NODIR, "You can't go that way").</summary>
    void CancelMove();

    string? GetRoomProperty(int id, string key);
    void SetRoomProperty(int id, string key, string value);

    event EventHandler<int>? CurrentRoomChanged;
}
