using AMud.Mapper.Directions;
using AMud.Mapper.Model;

namespace AMud.Mapper.Pathing;

/// <summary>Options for <see cref="PathFinder"/>. Defaults follow cMUD's defaults (<c>AutoDoor=1</c>, <c>SaveDoorPath=0</c>).</summary>
public sealed record PathOptions
{
    /// <summary>Default options.</summary>
    public static PathOptions Default { get; } = new();

    /// <summary>Emit the link kind's door script (<c>open %1</c>) before door links in <see cref="MapPath.Commands"/> (cMUD <c>AutoDoor</c>).</summary>
    public bool SendDoorCommands { get; init; } = true;

    /// <summary>Include door commands in speedwalk strings (cMUD <c>SaveDoorPath</c>, off by default).</summary>
    public bool DoorCommandsInSpeedwalk { get; init; }

    /// <summary>
    /// Door name used for <c>%2</c> in a door script when the link has no door name (cMUD's <c>DefDoor</c> ini option,
    /// Map Preferences › Strings and Doors › "Default door name if %2 is not defined"). Null = <c>door</c>.
    /// </summary>
    public string? DefaultDoorName { get; init; }

    /// <summary>
    /// A door link's step sends its door command in place of the move (cMUD's <c>SendDoorDir</c>, Map Preferences ›
    /// Strings and Doors › "Only send door command, do not send direction"; INFERRED key): for door scripts that move
    /// you themselves. Only when door commands are sent (<see cref="SendDoorCommands"/>).
    /// </summary>
    public bool DoorCommandOnly { get; init; }

    /// <summary>Consider <c>PortalTbl</c> portals (commands usable from anywhere).</summary>
    public bool UsePortals { get; init; } = true;

    /// <summary>
    /// When true, Do-Not-Enter rooms are never entered (except as the destination). When false (default, cMUD behaviour)
    /// they cost 2 billion, so they are used only if nothing else works.
    /// </summary>
    public bool DoNotEnterImpassable { get; init; }

    /// <summary>Never traverse locked doors.</summary>
    public bool AvoidLockedDoors { get; init; }

    /// <summary>Only walk through rooms of this zone (<c>%walk(room,-1)</c>).</summary>
    public int? RestrictToZone { get; init; }

    /// <summary>Additional exit filter (return false to forbid the exit).</summary>
    public Func<MapExit, bool>? ExitFilter { get; init; }

    /// <summary>Additional room filter (return false to forbid entering the room).</summary>
    public Func<MapRoom, bool>? RoomFilter { get; init; }
}

/// <summary>One step of a path: a link (or portal) followed from one room to the next.</summary>
public sealed record PathStep(
    int FromRoomId,
    int ToRoomId,
    MapExit? Exit,
    MapPortal? Portal,
    IReadOnlyList<string> DoorCommands,
    IReadOnlyList<string> MoveCommands,
    MapDir Direction)
{
    /// <summary>The raw movement text: the exit's command override, or the direction command, or the portal command.</summary>
    public string MoveText => string.Join(";", MoveCommands);
}

/// <summary>A computed path.</summary>
public sealed class MapPath
{
    internal MapPath(IReadOnlyList<int> rooms, IReadOnlyList<PathStep> steps, long cost, PathOptions options)
    {
        Rooms = rooms;
        Steps = steps;
        Cost = cost;
        Options = options;
    }

    /// <summary>Room keys along the path, including start and destination.</summary>
    public IReadOnlyList<int> Rooms { get; }

    public IReadOnlyList<PathStep> Steps { get; }

    /// <summary>Total path cost.</summary>
    public long Cost { get; }

    public PathOptions Options { get; }

    /// <summary>Commands to send, one per item (door commands first when <see cref="PathOptions.SendDoorCommands"/>).</summary>
    public IReadOnlyList<string> Commands
    {
        get
        {
            var list = new List<string>();
            foreach (var s in Steps) list.AddRange(CommandsFor(s));
            return list;
        }
    }

    /// <summary>
    /// cMUD speedwalk string, e.g. <c>.3n2e(enter portal)w</c>. Door commands are included (as one parenthesised
    /// group per door) only when <see cref="PathOptions.DoorCommandsInSpeedwalk"/> is set.
    /// </summary>
    public string ToSpeedwalk(DirectionTable dirs, char? leadingChar = '.') => ToSpeedwalk(Steps, Options, dirs, leadingChar);

    /// <summary>The speedwalk string of some steps of a path (e.g. the rest of a walk), formatted like <see cref="ToSpeedwalk(DirectionTable, char?)"/>.</summary>
    public static string ToSpeedwalk(IEnumerable<PathStep> steps, PathOptions options, DirectionTable dirs, char? leadingChar = '.')
    {
        var items = new List<string>();
        foreach (var s in steps)
        {
            var door = options.DoorCommandsInSpeedwalk && s.DoorCommands.Count > 0;
            if (door) items.Add(string.Join(";", s.DoorCommands));
            if (!door || !options.DoorCommandOnly) items.Add(s.MoveText);
        }
        return Speedwalk.Format(items, dirs, leadingChar);
    }

    /// <summary>
    /// The commands of one step: door commands first (when <see cref="PathOptions.SendDoorCommands"/>), then the move (not
    /// after a door command with <see cref="PathOptions.DoorCommandOnly"/>).
    /// </summary>
    public IReadOnlyList<string> CommandsFor(PathStep step) =>
        !Options.SendDoorCommands || step.DoorCommands.Count == 0 ? step.MoveCommands
        : Options.DoorCommandOnly ? step.DoorCommands
        : [.. step.DoorCommands, .. step.MoveCommands];
}

/// <summary>
/// Weighted shortest paths (Dijkstra) over the map: room entry cost (<c>Cost</c>, 0 = 1, Do Not Enter = 2 billion),
/// link <c>Distance</c> as extra cost, one-way links, disabled rooms, doors, portals and zone links.
/// The graph is built lazily and rebuilt when the map's <see cref="MapDatabase.GraphRevision"/> changes; it is shared by
/// every path finder on the same map (each session on a shared map has its own), while the work arrays of a search are
/// each finder's own.
/// </summary>
public sealed class PathFinder
{
    /// <summary>Cost cMUD uses for Do-Not-Enter rooms.</summary>
    public const long DoNotEnterCost = 2_000_000_000;

    /// <summary>The current graph of each map (immutable once built), shared by its path finders.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MapDatabase, SharedGraph> Graphs = new();

    private sealed class SharedGraph
    {
        public Graph? Graph;
    }

    private readonly MapDatabase _db;
    private Graph? _graph;
    private Work? _work;

    public PathFinder(MapDatabase db, DirectionTable? directions = null)
    {
        _db = db;
        Directions = directions ?? DirectionTable.FromMap(db);
    }

    /// <summary>Direction settings used for commands.</summary>
    public DirectionTable Directions { get; set; }

    /// <summary>Finds the cheapest path from <paramref name="fromId"/> to <paramref name="toId"/>, or null.</summary>
    public MapPath? FindPath(int fromId, int toId, PathOptions? options = null) => FindPathToAny(fromId, [toId], options);

    /// <summary>Finds the cheapest path to the nearest of <paramref name="targets"/>, or null.</summary>
    public MapPath? FindPathToAny(int fromId, IEnumerable<int> targets, PathOptions? options = null)
    {
        options ??= PathOptions.Default;
        var g = GetGraph();
        if (!g.Index.TryGetValue(fromId, out var start)) return null;
        var targetSet = new HashSet<int>();
        foreach (var t in targets)
            if (g.Index.TryGetValue(t, out var ti)) targetSet.Add(ti);
        if (targetSet.Count == 0) return null;
        if (targetSet.Contains(start)) return new MapPath([fromId], [], 0, options);

        // Work arrays are reused between queries; a generation stamp marks which entries belong to this query.
        var w = _work is { } current && current.Size == g.RoomIds.Length ? current : _work = new Work(g.RoomIds.Length);
        var stamp = w.NextStamp();
        var seen = w.Stamp;
        var dist = w.Dist;
        var prevEdge = w.PrevEdge;   // >=0 edge index, <= -2 portal index (-2 - p)
        var prevNode = w.PrevNode;
        var doneStamp = w.Done;
        var queue = w.Queue;
        queue.Clear();
        seen[start] = stamp;
        dist[start] = 0;
        prevNode[start] = -1;
        queue.Enqueue(start, 0);

        if (options.UsePortals)
            for (var p = 0; p < g.Portals.Length; p++)
                if (g.Portals[p].ZoneId <= 0) RelaxPortal(start, p);

        var zonesWithPortalsDone = new HashSet<int>();
        var found = -1;
        while (queue.TryDequeue(out var u, out var du))
        {
            if (doneStamp[u] == stamp || du != dist[u]) continue;
            doneStamp[u] = stamp;
            if (targetSet.Contains(u))
            {
                found = u;
                break;
            }
            if (u != start && !CanPassThrough(u)) continue;

            for (var e = g.EdgeStart[u]; e < g.EdgeStart[u + 1]; e++)
            {
                var v = g.EdgeTo[e];
                if (doneStamp[v] == stamp) continue;
                var exit = g.EdgeExit[e];
                if (options.AvoidLockedDoors && g.EdgeLocked[e]) continue;
                if (options.ExitFilter is not null && !options.ExitFilter(exit)) continue;
                if (!CanEnter(v)) continue;
                var cost = du + g.EdgeCost[e] + EnterCost(v);
                if (seen[v] != stamp || cost < dist[v])
                {
                    seen[v] = stamp;
                    dist[v] = cost;
                    prevEdge[v] = e;
                    prevNode[v] = u;
                    queue.Enqueue(v, cost);
                }
            }

            if (options.UsePortals && g.ZonePortals.Count > 0 && zonesWithPortalsDone.Add(g.RoomZone[u]) &&
                g.ZonePortals.TryGetValue(g.RoomZone[u], out var zp))
                foreach (var p in zp) RelaxPortal(u, p);
        }
        if (found < 0) return null;

        // Reconstruct.
        var nodes = new List<int>();
        var steps = new List<PathStep>();
        for (var v = found; v != start; v = prevNode[v])
        {
            nodes.Add(v);
            var u = prevNode[v];
            steps.Add(prevEdge[v] >= 0
                ? MakeStep(g.EdgeExit[prevEdge[v]], options)
                : MakePortalStep(g.RoomIds[u], g.Portals[-2 - prevEdge[v]]));
        }
        nodes.Add(start);
        nodes.Reverse();
        steps.Reverse();
        return new MapPath(nodes.Select(i => g.RoomIds[i]).ToList(), steps, dist[found], options);

        bool CanEnter(int v)
        {
            if (!g.Enterable[v]) return false;
            if (options.RestrictToZone is { } z && g.RoomZone[v] != z) return false;
            if (options.RoomFilter is not null && !options.RoomFilter(g.Rooms[v])) return false;
            if (options.DoNotEnterImpassable && g.DoNotEnter[v] && !targetSet.Contains(v)) return false;
            return true;
        }

        bool CanPassThrough(int v) => !(options.DoNotEnterImpassable && g.DoNotEnter[v]);

        long EnterCost(int v) => g.EnterCost[v];

        void RelaxPortal(int from, int p)
        {
            var portal = g.Portals[p];
            if (!g.Index.TryGetValue(portal.ToId, out var v) || v == from || doneStamp[v] == stamp || !CanEnter(v)) return;
            var cost = dist[from] + Math.Max(1, portal.Cost) + EnterCost(v);
            if (seen[v] != stamp || cost < dist[v])
            {
                seen[v] = stamp;
                dist[v] = cost;
                prevEdge[v] = -2 - p;
                prevNode[v] = from;
                queue.Enqueue(v, cost);
            }
        }
    }

    /// <summary>Builds the step (door and movement commands) for traversing <paramref name="exit"/>.</summary>
    public PathStep MakeStep(MapExit exit, PathOptions? options = null)
    {
        options ??= PathOptions.Default;
        var dir = exit.Direction;
        IReadOnlyList<string> move = exit.Command.Length > 0
            ? Speedwalk.SplitCommands(exit.Command)
            : [Directions.CommandFor(dir)];
        IReadOnlyList<string> doors = [];
        var kind = exit.Kind;
        if (kind is { IsDoor: true })
        {
            // cMUD (Map Preferences › Strings and Doors): "Use %1 for the direction of the door, and %2 for the door name";
            // the stock script "open %1" opens a door to the north with "open north" whatever its name.
            var doorName = exit.DoorName.Length > 0 ? exit.DoorName : options.DefaultDoorName is { Length: > 0 } d ? d : "door";
            var direction = dir.IsStandard() ? Directions.LongCommandFor(dir) : doorName;
            var script = kind.Script.Length > 0 ? kind.Script : "open %1";
            doors = Speedwalk.SplitCommands(script.Replace("%1", direction, StringComparison.Ordinal)
                .Replace("%2", doorName, StringComparison.Ordinal));
        }
        return new PathStep(exit.FromId, exit.ToId, exit, null, doors, move, dir);
    }

    private static PathStep MakePortalStep(int fromId, MapPortal portal) =>
        new(fromId, portal.ToId, null, portal, [], Speedwalk.SplitCommands(portal.Command), MapDir.Other);

    /// <summary>Forces the graph to be rebuilt on next use.</summary>
    public void Invalidate()
    {
        _graph = null;
        var shared = Graphs.GetValue(_db, _ => new SharedGraph());
        lock (shared) shared.Graph = null;
    }

    /// <summary>The map's current graph: the one another finder on the map built, or a new one.</summary>
    private Graph GetGraph()
    {
        if (_graph is not null && _graph.Revision == _db.GraphRevision) return _graph;
        var shared = Graphs.GetValue(_db, _ => new SharedGraph());
        lock (shared)
        {
            if (shared.Graph is null || shared.Graph.Revision != _db.GraphRevision) shared.Graph = Graph.Build(_db);
            return _graph = shared.Graph;
        }
    }

    /// <summary>The per-search arrays of one finder (single-threaded use), sized for a graph of <see cref="Size"/> rooms.</summary>
    private sealed class Work(int size)
    {
        public readonly int Size = size;
        public readonly int[] Stamp = new int[size];
        public readonly int[] Done = new int[size];
        public readonly long[] Dist = new long[size];
        public readonly int[] PrevEdge = new int[size];
        public readonly int[] PrevNode = new int[size];
        public readonly PriorityQueue<int, long> Queue = new();
        private int _stamp;

        /// <summary>A new search: its stamp marks the entries it set (the arrays are not cleared between searches).</summary>
        public int NextStamp()
        {
            if (++_stamp == int.MaxValue)
            {
                Array.Clear(Stamp);
                Array.Clear(Done);
                _stamp = 1;
            }
            return _stamp;
        }
    }

    private sealed class Graph
    {
        public long Revision;
        public int[] RoomIds = [];
        public MapRoom[] Rooms = [];
        public Dictionary<int, int> Index = new();
        public int[] RoomZone = [];
        public long[] EnterCost = [];
        public bool[] Enterable = [];
        public bool[] DoNotEnter = [];
        public int[] EdgeStart = [];
        public int[] EdgeTo = [];
        public long[] EdgeCost = [];
        public bool[] EdgeLocked = [];
        public MapExit[] EdgeExit = [];
        public MapPortal[] Portals = [];
        public Dictionary<int, List<int>> ZonePortals = new();

        public static Graph Build(MapDatabase db)
        {
            var g = new Graph { Revision = db.GraphRevision };
            var rooms = db.Rooms.Where(r => !r.IsDeleted).ToArray();
            var n = rooms.Length;
            g.Rooms = rooms;
            g.RoomIds = new int[n];
            g.RoomZone = new int[n];
            g.EnterCost = new long[n];
            g.Enterable = new bool[n];
            g.DoNotEnter = new bool[n];
            g.Index = new Dictionary<int, int>(n);
            for (var i = 0; i < n; i++)
            {
                var r = rooms[i];
                g.RoomIds[i] = r.Id;
                g.Index[r.Id] = i;
                g.RoomZone[i] = r.ZoneId;
                g.Enterable[i] = r.Enabled;
                g.DoNotEnter[i] = r.Cost == MapRoom.DoNotEnterCost;
                g.EnterCost[i] = r.Cost == MapRoom.DoNotEnterCost ? DoNotEnterCost : Math.Max(1, r.Cost);
            }

            var start = new int[n + 1];
            var to = new List<int>(db.Exits.Count);
            var cost = new List<long>(db.Exits.Count);
            var locked = new List<bool>(db.Exits.Count);
            var exits = new List<MapExit>(db.Exits.Count);
            for (var i = 0; i < n; i++)
            {
                start[i] = to.Count;
                foreach (var e in db.ExitsFrom(g.RoomIds[i]))
                {
                    if (e.ToId == e.FromId) continue;
                    if (!g.Index.TryGetValue(e.ToId, out var ti)) continue;
                    if (e.Command.Length == 0 && !e.Direction.IsStandard()) continue;
                    to.Add(ti);
                    cost.Add(Math.Max(0, e.Distance));
                    locked.Add(e.Kind?.IsLocked ?? false);
                    exits.Add(e);
                }
            }
            start[n] = to.Count;
            g.EdgeStart = start;
            g.EdgeTo = to.ToArray();
            g.EdgeCost = cost.ToArray();
            g.EdgeLocked = locked.ToArray();
            g.EdgeExit = exits.ToArray();

            g.Portals = db.Portals.Where(p => p.Enabled && p.Command.Length > 0 && g.Index.ContainsKey(p.ToId)).ToArray();
            for (var p = 0; p < g.Portals.Length; p++)
            {
                var z = g.Portals[p].ZoneId;
                if (z <= 0) continue;
                if (!g.ZonePortals.TryGetValue(z, out var list)) g.ZonePortals[z] = list = new List<int>();
                list.Add(p);
            }
            return g;
        }
    }
}
