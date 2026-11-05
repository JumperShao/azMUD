using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Pathing;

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

    /// <summary>Total path cost (for a path cut short by <see cref="Take"/>, the whole path's).</summary>
    public long Cost { get; }

    /// <summary>The path's first <paramref name="steps"/> steps (a walk that stops at a maze); itself when that is all of it.</summary>
    public MapPath Take(int steps) =>
        steps >= Steps.Count ? this : new MapPath(Rooms.Take(Math.Max(0, steps) + 1).ToList(), Steps.Take(Math.Max(0, steps)).ToList(), Cost, Options);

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
/// Cheapest paths over the map: room entry cost (<c>Cost</c>, 0 = 1, Do Not Enter = 2 billion), link <c>Distance</c> as
/// extra cost, one-way links, disabled rooms, doors, portals (at their <c>Cost</c>, at least 1) and zone links. A
/// <see cref="PortalType.Portal"/> portal is not used from a No Portal room, nor a <see cref="PortalType.Recall"/> one
/// from a No Recall room (<see cref="RoomTravelFlags"/>): from such a start the path may walk to a room that allows it
/// first, when that is cheapest.
/// </summary>
/// <remarks>
/// <para><b>Search.</b> A* with landmark bounds (<see cref="PathLandmarks"/>, "ALT"): Dijkstra's search, but each room's
/// order also counts a lower bound on the cost still to go, so a search towards a target settles few rooms that lead
/// elsewhere (and none that provably cannot reach it). The bounds are consistent, so the cost found is exactly the
/// cheapest, as Dijkstra's. Between several paths of the same cost the search prefers the one it reaches first
/// (rooms nearer the target first, then the deeper one); which of them that is can differ from the plain Dijkstra search
/// azMUD used before (it took whichever its queue gave first), but never the cost.</para>
/// <para><b>Graph.</b> The map's graph (<see cref="PathGraph"/>: rooms as int nodes, links as adjacency arrays with the
/// entry costs folded in) and its landmark distances are built once and rebuilt when the map's
/// <see cref="MapDatabase.GraphRevision"/> changes (an edit that adds a room or link, or changes a cost); a rebuild keeps
/// the landmark distances, repaired where the edit lowered costs. The graph is immutable once built and shared by every
/// path finder on the same map (each session on a shared map has its own finder); the work arrays of a search are each
/// finder's own (a finder is used from one thread at a time). <see cref="Prepare"/> does all of this when the map is
/// opened, so that the first path a player asks for is as quick as the rest.</para>
/// </remarks>
public sealed class PathFinder
{
    /// <summary>Cost cMUD uses for Do-Not-Enter rooms.</summary>
    public const long DoNotEnterCost = 2_000_000_000;

    /// <summary>
    /// What entering a Maze room adds to its cost (<see cref="RoomTravelFlags"/>): paths go through a maze only when there
    /// is no other way (or the other way is longer than a million steps), but rather than through a Do Not Enter room.
    /// </summary>
    public const long MazeCost = 1_000_000;

    /// <summary>With more targets than this, <see cref="FindPathToAny"/> searches without landmark bounds.</summary>
    private const int MaxBoundedTargets = 4;

    /// <summary>The current graph of each map (immutable once built), shared by its path finders.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MapDatabase, SharedGraph> Graphs = new();

    private sealed class SharedGraph
    {
        public PathGraph? Graph;
    }

    private readonly MapDatabase _db;
    private PathGraph? _graph;
    private Work? _work;

    public PathFinder(MapDatabase db, DirectionTable? directions = null)
    {
        _db = db;
        Directions = directions ?? DirectionTable.FromMap(db);
    }

    /// <summary>Direction settings used for commands.</summary>
    public DirectionTable Directions { get; set; }

    /// <summary>
    /// Builds the path graph of <paramref name="db"/> and its landmark distances now (rather than at the first path asked
    /// for), and runs a few searches so that their code is compiled: call it where the map is opened, before the map is
    /// shown or shared (the map's loading thread is fine; nothing else may use the map meanwhile). Returns the time taken.
    /// </summary>
    public static TimeSpan Prepare(MapDatabase db)
    {
        var started = Stopwatch.GetTimestamp();
        var finder = new PathFinder(db, DirectionTable.English);
        var g = finder.GetGraph();
        if (g.RoomCount > 1)
        {
            var ids = g.Landmarks is { RoomIds.Length: > 1 } lm ? lm.RoomIds : [g.RoomIds[g.HubCount], g.RoomIds[^1]];
            finder.FindPath(ids[0], ids[1]);
            finder.FindPath(ids[^1], ids[0]);
            // And the update after an edit (the result is thrown away).
            var touched = new List<int>();
            if (g.Update(db, [], touched) is { } copy) PathLandmarks.Update(g.Landmarks, copy, touched);
        }
        return Stopwatch.GetElapsedTime(started);
    }

    /// <summary>Finds the cheapest path from <paramref name="fromId"/> to <paramref name="toId"/>, or null.</summary>
    public MapPath? FindPath(int fromId, int toId, PathOptions? options = null) => FindPathToAny(fromId, [toId], options);

    /// <summary>Finds the cheapest path to the nearest of <paramref name="targets"/>, or null.</summary>
    public MapPath? FindPathToAny(int fromId, IEnumerable<int> targets, PathOptions? options = null)
    {
        options ??= PathOptions.Default;
        var g = GetGraph();
        if (!g.Index.TryGetValue(fromId, out var start)) return null;

        // Work arrays are reused between searches; a generation stamp marks which entries belong to this one.
        var w = _work is { } current && current.Size >= g.NodeCount ? current : _work = new Work(g.NodeCount + 1024);
        var stamp = w.NextStamp();
        var targetList = w.Targets;
        targetList.Clear();
        foreach (var t in targets)
            if (g.Index.TryGetValue(t, out var ti) && w.Target[ti] != stamp)
            {
                w.Target[ti] = stamp;
                targetList.Add(ti);
            }
        if (targetList.Count == 0) return null;
        if (w.Target[start] == stamp) return new MapPath([fromId], [], 0, options);

        var found = Search(g, w, stamp, start, options);
        if (found < 0) return null;

        // Reconstruct, from the target back: a room reached through a portal hub was reached by the portal from the room
        // before the hub.
        var nodes = new List<int>();
        var steps = new List<PathStep>();
        for (var v = found; v != start; v = w.Prev[v])
        {
            if (g.IsHub(v)) continue;
            nodes.Add(g.RoomIds[v]);
            var e = w.PrevEdge[v];
            var u = w.Prev[v];
            steps.Add(g.EdgeExit[e] is { } exit
                ? MakeStep(exit, options)
                : MakePortalStep(g.RoomIds[w.Prev[u]], g.Portals[g.EdgePortal[e]]));
        }
        nodes.Add(fromId);
        nodes.Reverse();
        steps.Reverse();
        return new MapPath(nodes, steps, w.G[found] >> StepBits(g), options);
    }

    /// <summary>
    /// The search orders paths by cost, then by number of steps: it adds up <c>cost &lt;&lt; StepBits + steps</c>, with
    /// enough bits that the steps of a path (fewer than the graph's nodes) never reach into the cost. On a map where the
    /// cost of a path tells its steps (<see cref="PathGraph.StepsFollowCost"/>) it adds up the cost alone (0 bits): then
    /// the search can prefer the deeper of two rooms of the same bound, which settles far fewer rooms on a map's many
    /// equally cheap paths.
    /// </summary>
    private static int StepBits(PathGraph g) => g.StepsFollowCost ? 0 : BitOperations.Log2((uint)g.NodeCount) + 1;

    /// <summary>
    /// A* from <paramref name="start"/> to the nearest node marked as a target with <paramref name="stamp"/>: the target
    /// found (its cost and steps in <c>w.G</c>, see <see cref="StepBits"/>; the way back in <c>w.Prev</c>/<c>w.PrevEdge</c>),
    /// or -1.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static int Search(PathGraph g, Work w, int stamp, int start, PathOptions options)
    {
        var hubs = g.HubCount;
        var shift = StepBits(g);
        var step = shift == 0 ? 0 : 1;
        var seen = w.Seen;
        var done = w.Done;
        var target = w.Target;
        var gCost = w.G;
        var bound = w.H;
        var prev = w.Prev;
        var prevEdge = w.PrevEdge;
        var heap = w.Heap;
        var edgeStart = g.EdgeStart;
        var edgeTo = g.EdgeTo;
        var edgeWeight = g.EdgeWeight;
        var edgeExit = g.EdgeExit;
        var edgeLocked = g.EdgeLocked;
        var avoidLocked = options.AvoidLockedDoors;
        var exitFilter = options.ExitFilter;
        var roomFilter = options.RoomFilter;
        var restrict = options.RestrictToZone is { } rz;
        var zone = options.RestrictToZone ?? 0;
        var doNotEnterImpassable = options.DoNotEnterImpassable;
        var usePortals = options.UsePortals;

        // The targets' landmark values, for the bounds.
        var lm = g.Landmarks;
        var targetCount = w.Targets.Count;
        var bounded = lm is not null && targetCount <= MaxBoundedTargets;
        if (bounded)
            for (var t = 0; t < targetCount; t++)
            {
                Array.Copy(lm!.To, w.Targets[t] * PathLandmarks.Count, w.TargetTo, t * PathLandmarks.Count, PathLandmarks.Count);
                Array.Copy(lm.From, w.Targets[t] * PathLandmarks.Count, w.TargetFrom, t * PathLandmarks.Count, PathLandmarks.Count);
            }

        heap.Clear();
        var hs = bounded ? Bound(lm!, w, targetCount, start) : 0;
        if (hs >= PathLandmarks.PruneAt) return -1; // the landmarks prove there is no path
        seen[start] = stamp;
        gCost[start] = 0;
        bound[start] = hs;
        prev[start] = -1;
        heap.Push((long)hs << shift, 0, start);

        while (heap.TryPop(out _, out var gu, out var u))
        {
            if (done[u] == stamp || gu != gCost[u]) continue;
            done[u] = stamp;
            if (target[u] == stamp) return u;
            if (u != start && doNotEnterImpassable && g.DoNotEnter[u]) continue;

            for (var e = edgeStart[u]; e < edgeStart[u + 1]; e++)
            {
                var v = edgeTo[e];
                if (done[v] == stamp) continue;
                if (edgeExit[e] is { } exit)
                {
                    if (avoidLocked && edgeLocked[e]) continue;
                    if (exitFilter is not null && !exitFilter(exit)) continue;
                }
                else if (v < hubs && !usePortals)
                    continue; // a portal hub (only the rooms that may use its portals link to it)
                if (v >= hubs)
                {
                    if (restrict && g.RoomZone[v] != zone) continue;
                    if (roomFilter is not null && !roomFilter(g.Rooms[v]!)) continue; // a link only leads to a room in the graph
                    if (doNotEnterImpassable && g.DoNotEnter[v] && target[v] != stamp) continue;
                }
                var cost = gu + (edgeWeight[e] << shift) + (v >= hubs ? step : 0); // a portal is one step (into its hub: none)
                if (seen[v] != stamp)
                {
                    seen[v] = stamp;
                    var hv = bounded ? Bound(lm!, w, targetCount, v) : 0;
                    if (hv >= PathLandmarks.PruneAt)
                    {
                        done[v] = stamp; // cannot reach a target
                        continue;
                    }
                    bound[v] = hv;
                }
                else if (cost >= gCost[v]) continue;
                gCost[v] = cost;
                prev[v] = u;
                prevEdge[v] = e;
                heap.Push(cost + ((long)bound[v] << shift), cost, v);
            }
        }
        return -1;
    }

    /// <summary>
    /// The landmark lower bound on the cost from node <paramref name="v"/> to the nearest target:
    /// <c>max(0, max_i(d(L_i,t) − d(L_i,v)), max_i(d(v,L_i) − d(t,L_i)))</c>, the least over the targets.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Bound(PathLandmarks lm, Work w, int targetCount, int v)
    {
        const int k = PathLandmarks.Count;
        ref var to = ref MemoryMarshal.GetArrayDataReference(lm.To);
        ref var from = ref MemoryMarshal.GetArrayDataReference(lm.From);
        ref var tTo = ref MemoryMarshal.GetArrayDataReference(w.TargetTo);
        ref var tFrom = ref MemoryMarshal.GetArrayDataReference(w.TargetFrom);
        var offset = (nuint)(v * k);
        var best = int.MaxValue;
        for (var t = 0; t < targetCount; t++)
        {
            var toff = (nuint)(t * k);
            int h;
            if (Vector128.IsHardwareAccelerated)
            {
                var m = Vector128<int>.Zero;
                for (nuint i = 0; i < k; i += 4)
                {
                    var forward = Vector128.LoadUnsafe(ref tTo, toff + i) - Vector128.LoadUnsafe(ref to, offset + i);
                    var backward = Vector128.LoadUnsafe(ref from, offset + i) - Vector128.LoadUnsafe(ref tFrom, toff + i);
                    m = Vector128.Max(m, Vector128.Max(forward, backward));
                }
                h = Math.Max(Math.Max(m.GetElement(0), m.GetElement(1)), Math.Max(m.GetElement(2), m.GetElement(3)));
            }
            else
            {
                h = 0;
                for (nuint i = 0; i < k; i++)
                {
                    h = Math.Max(h, Unsafe.Add(ref tTo, toff + i) - Unsafe.Add(ref to, offset + i));
                    h = Math.Max(h, Unsafe.Add(ref from, offset + i) - Unsafe.Add(ref tFrom, toff + i));
                }
            }
            if (h < best) best = h;
        }
        return best;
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
            // cMUD (Map Preferences › Strings and Doors): "Use %1 for the direction of the door, and %2 for the door name".
            // %1 is the short direction: cMUD 3.34 sends "open n" for "open %1" (checked October 2026).
            // The stock script "open %1" opens a door to the north with "open n" whatever its name.
            var doorName = exit.DoorName.Length > 0 ? exit.DoorName : options.DefaultDoorName is { Length: > 0 } d ? d : "door";
            var direction = dir.IsStandard() ? Directions.CommandFor(dir) : doorName;
            var script = kind.Script.Length > 0 ? kind.Script : "open %1";
            doors = Speedwalk.SplitCommands(script.Replace("%1", direction, StringComparison.Ordinal)
                .Replace("%2", doorName, StringComparison.Ordinal));
        }
        return new PathStep(exit.FromId, exit.ToId, exit, null, doors, move, dir);
    }

    private static PathStep MakePortalStep(int fromId, MapPortal portal) =>
        new(fromId, portal.ToId, null, portal, [], Speedwalk.SplitCommands(portal.Command), MapDir.Other);

    /// <summary>Forces the graph (and its landmarks) to be rebuilt from scratch on next use.</summary>
    public void Invalidate()
    {
        _graph = null;
        var shared = Graphs.GetValue(_db, _ => new SharedGraph());
        lock (shared) shared.Graph = null;
    }

    /// <summary>
    /// The map's current graph: the one another finder on the map built, or a new one. After edits the new one is made
    /// from the previous graph of the map (only the links the edits touched are read from the map again, and the landmark
    /// distances are repaired along them), or else built afresh with the landmark distances carried over.
    /// </summary>
    internal PathGraph GetGraph()
    {
        if (_graph is not null && _graph.Revision == _db.GraphRevision) return _graph;
        var shared = Graphs.GetValue(_db, _ => new SharedGraph());
        lock (shared)
        {
            if (shared.Graph is null || shared.Graph.Revision != _db.GraphRevision)
            {
                var old = shared.Graph;
                PathGraph g;
                var touched = new List<int>();
                if (old is not null && _db.TryGetGraphChanges(old.Revision, out var changes) && old.Update(_db, changes, touched) is { } updated)
                {
                    g = updated;
                    g.Landmarks = PathLandmarks.Update(old.Landmarks, g, touched);
                }
                else
                {
                    g = PathGraph.Build(_db);
                    g.Landmarks = old is null ? PathLandmarks.Compute(g) : PathLandmarks.CarryOver(old.Landmarks, old, g);
                }
                _db.ForgetGraphChanges(g.Revision);
                shared.Graph = g;
            }
            return _graph = shared.Graph;
        }
    }

    /// <summary>The per-search arrays of one finder (single-threaded use), sized for a graph of <see cref="Size"/> nodes.</summary>
    private sealed class Work(int size)
    {
        public readonly int Size = size;
        public readonly int[] Seen = new int[size];
        public readonly int[] Done = new int[size];
        public readonly int[] Target = new int[size];
        public readonly long[] G = new long[size];
        public readonly int[] H = new int[size];
        public readonly int[] PrevEdge = new int[size];
        public readonly int[] Prev = new int[size];
        public readonly PathHeap Heap = new();
        public readonly List<int> Targets = new();
        public readonly int[] TargetTo = new int[MaxBoundedTargets * PathLandmarks.Count];
        public readonly int[] TargetFrom = new int[MaxBoundedTargets * PathLandmarks.Count];
        private int _stamp;

        /// <summary>A new search: its stamp marks the entries it set (the arrays are not cleared between searches).</summary>
        public int NextStamp()
        {
            if (++_stamp == int.MaxValue)
            {
                Array.Clear(Seen);
                Array.Clear(Done);
                Array.Clear(Target);
                _stamp = 1;
            }
            return _stamp;
        }
    }
}
