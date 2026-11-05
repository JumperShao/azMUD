using AzMud.Core.Mapping;

namespace AzMud.Lua.Tests.Fakes;

public sealed class FakeMapService : IMapService
{
    private readonly Dictionary<int, RoomInfo> _rooms = new();
    private readonly Dictionary<string, string> _props = new();

    public int CurrentRoomId { get; private set; } = -1;
    public Dictionary<(int From, int To), List<string>> Paths { get; } = new();
    public List<string> Moves { get; } = new();
    public int CancelledMoves { get; private set; }
    public int CancelledAllMoves { get; private set; }
    public int ConfirmedMoves { get; private set; }
    public Dictionary<(int From, int To), List<int>> PathRooms { get; } = new();

    /// <summary>Commands <see cref="NotifyMove"/> recognises as movement.</summary>
    public HashSet<string> MoveCommands { get; } = new(StringComparer.OrdinalIgnoreCase) { "n", "s", "e", "w", "u", "d", "north", "south" };

    public event EventHandler<int>? CurrentRoomChanged;

    public FakeMapService AddRoom(int id, string name, string zone = "Town", params ExitInfo[] exits) => AddRoom(id, name, zone, null, exits);

    public FakeMapService AddRoom(int id, string name, string zone, int? vnum, params ExitInfo[] exits)
    {
        _rooms[id] = new RoomInfo(id, name, $"Description of {name}.", 1, zone, id, 0, 0, null, null, exits,
            new Dictionary<string, string> { ["terrain"] = "road" }, vnum);
        return this;
    }

    public RoomInfo? GetRoom(int id) => _rooms.GetValueOrDefault(id);

    public IReadOnlyList<RoomInfo> FindRooms(string query) =>
        _rooms.Values.Where(r => r.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).OrderBy(r => r.Id).ToList();

    public bool SetCurrentRoom(int id)
    {
        if (!_rooms.ContainsKey(id)) return false;
        CurrentRoomId = id;
        CurrentRoomChanged?.Invoke(this, id);
        return true;
    }

    public IReadOnlyList<string>? FindPath(int fromId, int toId) => Paths.GetValueOrDefault((fromId, toId));

    public string? GetSpeedwalk(int fromId, int toId) =>
        Paths.TryGetValue((fromId, toId), out var p) ? string.Concat(p.Select(c => c.Length == 1 ? c : "." + c)) : null;

    public IReadOnlyList<int>? FindPathRooms(int fromId, int toId) => PathRooms.GetValueOrDefault((fromId, toId));

    public bool NotifyMove(string command)
    {
        Moves.Add(command);
        return MoveCommands.Contains(command);
    }

    public void CancelMove(bool all = false)
    {
        if (all) CancelledAllMoves++;
        else CancelledMoves++;
    }

    public void ConfirmMove() => ConfirmedMoves++;

    public string? GetRoomProperty(int id, string key) => _props.GetValueOrDefault($"{id}:{key}");
    public void SetRoomProperty(int id, string key, string value) => _props[$"{id}:{key}"] = value;
}
