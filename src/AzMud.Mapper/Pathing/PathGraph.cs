using System.Runtime.CompilerServices;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Pathing;

/// <summary>
/// The map as a compact directed graph for <see cref="PathFinder"/>, immutable once built: nodes are int indices, links
/// are adjacency arrays (CSR: the links of node <c>u</c> are <c>EdgeStart[u]..EdgeStart[u+1]</c>), and each link's
/// weight already includes the cost of entering the room it leads to, so a search adds one number per link.
/// </summary>
/// <remarks>
/// <para><b>Nodes.</b> Nodes <c>0..HubCount-1</c> are <i>portal hubs</i>; the map's rooms follow. cMUD's portals
/// (<c>PortalTbl</c>) are commands usable from anywhere (global, <c>ZoneId</c> 0) or from any room of a zone; rather than
/// a link from every room to every portal destination, every room of a zone links to its zone's hubs at no cost and a
/// hub links to each of its portals' destinations with the portal's cost. A search that reaches a hub through room
/// <c>u</c> walks the portal from <c>u</c>.</para>
/// <para><b>Portal types.</b> Each zone (and the global portals) has a hub per <see cref="PortalType"/> that it has
/// portals of: a No Portal room (<see cref="RoomTravelFlags"/>) has no link to the <see cref="PortalType.Portal"/> hubs,
/// a No Recall room none to the <see cref="PortalType.Recall"/> hubs. The rule lives in the links themselves, so the
/// search needs no test of its own and the landmark distances (<see cref="PathLandmarks"/>, computed over these links)
/// stay lower bounds. Every room that may use a hub links to it, the global hubs included: a search reaches a global hub
/// first from its start room when the start may use it (at no cost, so no later room improves on it), and otherwise
/// from the cheapest room it walks to that may (a No Portal start walks out, then portals).</para>
/// <para><b>Left out.</b> Deleted rooms, self links, links to deleted rooms, links that are neither a standard direction
/// nor a command, links into disabled rooms, portals without a command, disabled portals and portal links to deleted or
/// disabled rooms: no search could use them.</para>
/// <para><b>Edits.</b> <see cref="Update"/> makes the graph of the map after some edits (the map's graph changes since
/// this graph's revision) from this one: the rooms keep their nodes (a removed room's node is left without links, a new
/// room gets a new node at the end), and only the links of the rooms the edits touch are read from the map again; the
/// rest are copied. Edits it cannot replay exactly (portals, link kinds, a link moved to another room, a reset) and many
/// removed rooms make it return null: the graph is then built afresh.</para>
/// </remarks>
internal sealed class PathGraph
{
    /// <summary>The <see cref="MapDatabase.GraphRevision"/> the graph was built from.</summary>
    public long Revision;

    /// <summary>Portal hubs are nodes <c>0..HubCount-1</c>; rooms follow.</summary>
    public int HubCount;

    /// <summary>Hubs plus room nodes (including the nodes of rooms removed since the graph was built afresh).</summary>
    public int NodeCount;

    /// <summary>Rooms in the graph (room nodes less removed ones).</summary>
    public int RoomCount;

    /// <summary>Made by <see cref="Update"/> from the previous graph (rather than built afresh).</summary>
    public bool Updated;

    /// <summary>Nodes of removed rooms (left without links by <see cref="Update"/>).</summary>
    public int RemovedCount;

    /// <summary>Per node: the room's id; -1 for hubs and removed rooms.</summary>
    public int[] RoomIds = [];

    /// <summary>Per node: the room; null for hubs and removed rooms.</summary>
    public MapRoom?[] Rooms = [];

    /// <summary>Room id → node.</summary>
    public Dictionary<int, int> Index = new();

    public int[] RoomZone = [];
    public bool[] DoNotEnter = [];

    /// <summary>Per node: a No Portal room (no links to the <see cref="PortalType.Portal"/> hubs).</summary>
    public bool[] NoPortal = [];

    /// <summary>Per node: a No Recall room (no links to the <see cref="PortalType.Recall"/> hubs).</summary>
    public bool[] NoRecall = [];
    public bool[] Enterable = [];

    /// <summary>
    /// Per node: the cost of entering the room (0 = 1, Do Not Enter = <see cref="PathFinder.DoNotEnterCost"/>, a Maze room
    /// <see cref="PathFinder.MazeCost"/> more).
    /// </summary>
    public long[] EnterCost = [];

    /// <summary>
    /// Forward links: node <c>u</c>'s are <c>EdgeStart[u]..EdgeStart[u+1]</c> (the link arrays may be longer than the
    /// links: <c>EdgeStart[NodeCount]</c> is their number).
    /// </summary>
    public int[] EdgeStart = [];
    public int[] EdgeTo = [];

    /// <summary>The link's <c>Distance</c> (0 or more) plus the entry cost of the room it leads to (portals: the portal's cost).</summary>
    public long[] EdgeWeight = [];

    /// <summary>The map link (null for the links to and from portal hubs).</summary>
    public MapExit?[] EdgeExit = [];

    /// <summary>Index in <see cref="Portals"/> of a hub's link to a portal destination, else -1.</summary>
    public int[] EdgePortal = [];

    /// <summary>The link's kind is a locked door (<see cref="PathOptions.AvoidLockedDoors"/>).</summary>
    public bool[] EdgeLocked = [];

    /// <summary>Reverse links (for the landmark distances to a room): node <c>v</c>'s incoming links.</summary>
    public int[] RevStart = [];
    public int[] RevFrom = [];
    public long[] RevWeight = [];

    /// <summary>The enabled portals with a command (their links lead only to rooms in the graph).</summary>
    public MapPortal[] Portals = [];

    /// <summary>For each hub node: its zone, 0 for the global hubs.</summary>
    public int[] HubZone = [];

    /// <summary>For each hub node: the type of its portals.</summary>
    public PortalType[] HubType = [];

    /// <summary>Zone (0 = global) → its hubs.</summary>
    private Dictionary<int, int[]> _zoneHubs = new();

    /// <summary>
    /// No portals, and every link costs 1 or exactly a Do-Not-Enter room's cost: then paths of the same cost have the same
    /// number of steps (a Do-Not-Enter room costs more than any path of ordinary steps), so the search need not count
    /// steps to prefer the shorter of two equally cheap paths (<c>PathFinder.StepBits</c>).
    /// </summary>
    public bool StepsFollowCost;

    /// <summary>The landmark distances (the search's lower bounds), or null on an empty map.</summary>
    public PathLandmarks? Landmarks;

    /// <summary>True for a portal hub.</summary>
    public bool IsHub(int node) => node < HubCount;

    /// <summary>The hub of zone <paramref name="zone"/> (0 = global) for portals of <paramref name="type"/>, or -1.</summary>
    public int HubOf(int zone, PortalType type)
    {
        for (var h = 0; h < HubCount; h++)
            if (HubZone[h] == zone && HubType[h] == type) return h;
        return -1;
    }

    /// <summary>Builds the graph of <paramref name="db"/>'s current state.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static PathGraph Build(MapDatabase db)
    {
        var g = new PathGraph { Revision = db.GraphRevision };
        var rooms = new List<MapRoom>(db.Rooms.Count);
        foreach (var r in db.Rooms)
            if (!r.IsDeleted) rooms.Add(r);

        // Portals and their hubs: one per zone (the global portals' zone is 0) and type with portals, in the order first seen.
        var portals = new List<MapPortal>();
        var hubs = new List<(int Zone, PortalType Type)>();
        foreach (var p in db.Portals)
        {
            if (!p.Enabled || p.Command.Length == 0) continue;
            portals.Add(p);
            var hub = (Math.Max(0, p.ZoneId), p.PortalType);
            if (!hubs.Contains(hub)) hubs.Add(hub);
        }
        g.Portals = portals.ToArray();
        g.HubZone = hubs.Select(h => h.Zone).ToArray();
        g.HubType = hubs.Select(h => h.Type).ToArray();
        g.HubCount = hubs.Count;
        g._zoneHubs = new Dictionary<int, int[]>();
        foreach (var zone in g.HubZone.Distinct())
            g._zoneHubs[zone] = Enumerable.Range(0, g.HubCount).Where(h => g.HubZone[h] == zone).ToArray();

        var n = g.HubCount + rooms.Count;
        g.NodeCount = n;
        g.RoomCount = rooms.Count;
        g.AllocateNodes(n);
        g.Index = new Dictionary<int, int>(rooms.Count);
        for (var i = 0; i < rooms.Count; i++)
        {
            var node = g.HubCount + i;
            g.Index[rooms[i].Id] = node;
            g.SetRoom(node, rooms[i]);
        }

        var edges = new EdgeBuilder(db.Exits.Count + (g.HubCount > 0 ? rooms.Count + g.Portals.Length : 0));
        var start = new int[n + 1];
        for (var u = 0; u < n; u++)
        {
            start[u] = edges.Count;
            g.AddLinks(db, u, edges);
        }
        start[n] = edges.Count;
        g.EdgeStart = start;
        edges.CopyTo(g);
        g.Finish();
        return g;
    }

    /// <summary>
    /// The graph of <paramref name="db"/> after <paramref name="changes"/> (its graph changes since this graph's
    /// <see cref="Revision"/>), sharing nothing with this one, which is left as it was; null when it has to be built
    /// afresh (see the remarks). <paramref name="touched"/> receives the nodes whose links were read again (new rooms
    /// among them): the landmark values need checking only along their links.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public PathGraph? Update(MapDatabase db, IReadOnlyList<MapDatabase.GraphChange> changes, List<int> touched)
    {
        touched.Clear();
        var refresh = new HashSet<int>();     // rooms (by id) whose own state may have changed
        var linksFrom = new HashSet<int>();   // rooms (by id) whose links may have changed
        foreach (var c in changes)
        {
            switch (c.Record)
            {
                case MapRoom room:
                    refresh.Add(room.Id);
                    break;
                case MapExit exit:
                    // A link moved to another room: the room it left is not known.
                    if (c.Kind == MapChangeKind.Modified && c.Property is null or nameof(MapExit.FromId)) return null;
                    linksFrom.Add(exit.FromId);
                    break;
                default:
                    return null; // portals, link kinds (locked doors), a reset
            }
        }

        var g = new PathGraph
        {
            Revision = db.GraphRevision,
            Updated = true,
            HubCount = HubCount,
            HubZone = HubZone,
            HubType = HubType,
            _zoneHubs = _zoneHubs,
            Portals = Portals,
            RoomCount = RoomCount,
            RemovedCount = RemovedCount,
            Index = Index, // copied before the first room is added or removed
        };
        var added = 0;
        foreach (var id in refresh)
            if (!Index.ContainsKey(id) && db.Rooms.Get(id) is { IsDeleted: false }) added++;
        var n = NodeCount + added;
        g.NodeCount = n;
        g.AllocateNodes(n);
        Array.Copy(RoomIds, g.RoomIds, NodeCount);
        Array.Copy(Rooms, g.Rooms, NodeCount);
        Array.Copy(RoomZone, g.RoomZone, NodeCount);
        Array.Copy(DoNotEnter, g.DoNotEnter, NodeCount);
        Array.Copy(NoPortal, g.NoPortal, NodeCount);
        Array.Copy(NoRecall, g.NoRecall, NodeCount);
        Array.Copy(Enterable, g.Enterable, NodeCount);
        Array.Copy(EnterCost, g.EnterCost, NodeCount);

        var isTouched = new bool[n];
        void Touch(int node)
        {
            if (isTouched[node]) return;
            isTouched[node] = true;
            touched.Add(node);
        }
        void TouchLinksInto(int roomId, int node)
        {
            // The links into the room carry its entry cost (or are left out while it is disabled or removed).
            if (node < NodeCount)
                for (var e = RevStart[node]; e < RevStart[node + 1]; e++) Touch(RevFrom[e]);
            foreach (var e in db.ExitsTo(roomId))
                if (g.Index.TryGetValue(e.FromId, out var from)) Touch(from);
            for (var h = 0; h < HubCount; h++) Touch(h);
        }

        var next = NodeCount;
        foreach (var id in refresh)
        {
            var room = db.Rooms.Get(id);
            var present = room is { IsDeleted: false };
            if (g.Index.TryGetValue(id, out var node))
            {
                if (present)
                    g.SetRoom(node, room!);
                else
                {
                    if (ReferenceEquals(g.Index, Index)) g.Index = new Dictionary<int, int>(Index);
                    g.Index.Remove(id);
                    g.RoomIds[node] = -1;
                    g.Rooms[node] = null;
                    g.Enterable[node] = false;
                    g.RoomCount--;
                    g.RemovedCount++;
                }
                Touch(node);
                TouchLinksInto(id, node);
            }
            else if (present)
            {
                node = next++;
                if (ReferenceEquals(g.Index, Index)) g.Index = new Dictionary<int, int>(Index);
                g.Index[id] = node;
                g.SetRoom(node, room!);
                g.RoomCount++;
                Touch(node);
                TouchLinksInto(id, node);
            }
        }
        foreach (var id in linksFrom)
            if (g.Index.TryGetValue(id, out var node)) Touch(node);
        if (g.RemovedCount * 10 > n) return null; // many holes: build afresh (compact)

        var edges = new EdgeBuilder(EdgeStart[NodeCount] + 16 * touched.Count);
        var start = new int[n + 1];
        for (var u = 0; u < n;)
        {
            if (isTouched[u])
            {
                start[u] = edges.Count;
                g.AddLinks(db, u, edges);
                u++;
                continue;
            }
            // A run of untouched nodes: their links in one copy, their starts shifted by the same amount.
            var run = u;
            while (run < n && !isTouched[run]) run++;
            var shift = edges.Count - EdgeStart[u];
            for (var v = u; v < run; v++) start[v] = EdgeStart[v] + shift;
            edges.CopyFrom(this, EdgeStart[u], EdgeStart[run]);
            u = run;
        }
        start[n] = edges.Count;
        g.EdgeStart = start;
        edges.CopyTo(g);
        g.Finish();
        return g;
    }

    private void AllocateNodes(int n)
    {
        RoomIds = new int[n];
        Rooms = new MapRoom?[n];
        RoomZone = new int[n];
        DoNotEnter = new bool[n];
        NoPortal = new bool[n];
        NoRecall = new bool[n];
        Enterable = new bool[n];
        EnterCost = new long[n];
        Array.Fill(RoomIds, -1, 0, Math.Min(n, HubCount));
    }

    private void SetRoom(int node, MapRoom r)
    {
        RoomIds[node] = r.Id;
        Rooms[node] = r;
        RoomZone[node] = r.ZoneId;
        Enterable[node] = r.Enabled;
        DoNotEnter[node] = r.Cost == MapRoom.DoNotEnterCost;
        NoPortal[node] = r.IsNoPortal;
        NoRecall[node] = r.IsNoRecall;
        EnterCost[node] = r.Cost == MapRoom.DoNotEnterCost ? PathFinder.DoNotEnterCost
            : Math.Max(1, r.Cost) + (r.IsMaze ? PathFinder.MazeCost : 0);
    }

    /// <summary>Adds node <paramref name="u"/>'s links: a room's map links and portal hub links, or a hub's portals.</summary>
    private void AddLinks(MapDatabase db, int u, EdgeBuilder edges)
    {
        if (u < HubCount)
        {
            for (var p = 0; p < Portals.Length; p++)
            {
                var portal = Portals[p];
                if (Math.Max(0, portal.ZoneId) != HubZone[u] || portal.PortalType != HubType[u]) continue;
                if (!Index.TryGetValue(portal.ToId, out var ti) || !Enterable[ti]) continue;
                edges.Add(ti, Math.Max(1, portal.Cost) + EnterCost[ti], null, p, false);
            }
            return;
        }
        var fromId = RoomIds[u];
        if (fromId < 0) return; // removed
        foreach (var e in db.ExitsFrom(fromId))
        {
            if (e.ToId == fromId) continue;
            if (!Index.TryGetValue(e.ToId, out var ti) || !Enterable[ti]) continue;
            if (e.Command.Length == 0 && !e.Direction.IsStandard()) continue;
            edges.Add(ti, Math.Max(0, e.Distance) + EnterCost[ti], e, -1, e.Kind?.IsLocked ?? false);
        }
        if (HubCount == 0) return;
        // The room's zone hubs, then the global hubs: those of the portal types the room does not block.
        if (RoomZone[u] > 0 && _zoneHubs.TryGetValue(RoomZone[u], out var zoneHubs)) AddHubLinks(u, zoneHubs, edges);
        if (_zoneHubs.TryGetValue(0, out var globalHubs)) AddHubLinks(u, globalHubs, edges);
    }

    private void AddHubLinks(int u, int[] hubs, EdgeBuilder edges)
    {
        foreach (var h in hubs)
            if (!(HubType[h] == PortalType.Recall ? NoRecall[u] : NoPortal[u])) edges.Add(h, 0, null, -1, false);
    }

    /// <summary>Works out <see cref="StepsFollowCost"/> and builds the reverse links.</summary>
    private void Finish()
    {
        StepsFollowCost = HubCount == 0;
        for (var e = 0; e < EdgeStart[NodeCount] && StepsFollowCost; e++)
            StepsFollowCost = EdgeWeight[e] is 1 or PathFinder.DoNotEnterCost;
        BuildReverse();
    }

    /// <summary>Builds the reverse links (a counting sort of the links by destination).</summary>
    private void BuildReverse()
    {
        var n = NodeCount;
        var m = EdgeStart[n];
        var revStart = new int[n + 1];
        for (var e = 0; e < m; e++) revStart[EdgeTo[e] + 1]++;
        for (var v = 0; v < n; v++) revStart[v + 1] += revStart[v];
        var fill = revStart.AsSpan(0, n).ToArray();
        var revFrom = new int[m];
        var revWeight = new long[m];
        for (var u = 0; u < n; u++)
            for (var e = EdgeStart[u]; e < EdgeStart[u + 1]; e++)
            {
                var slot = fill[EdgeTo[e]]++;
                revFrom[slot] = u;
                revWeight[slot] = EdgeWeight[e];
            }
        RevStart = revStart;
        RevFrom = revFrom;
        RevWeight = revWeight;
    }

    /// <summary>The link arrays while they are being filled.</summary>
    private sealed class EdgeBuilder(int capacity)
    {
        private int[] _to = new int[Math.Max(16, capacity)];
        private long[] _weight = new long[Math.Max(16, capacity)];
        private MapExit?[] _exit = new MapExit?[Math.Max(16, capacity)];
        private int[] _portal = new int[Math.Max(16, capacity)];
        private bool[] _locked = new bool[Math.Max(16, capacity)];

        public int Count { get; private set; }

        public void Add(int to, long weight, MapExit? exit, int portal, bool locked)
        {
            Reserve(1);
            _to[Count] = to;
            _weight[Count] = weight;
            _exit[Count] = exit;
            _portal[Count] = portal;
            _locked[Count] = locked;
            Count++;
        }

        /// <summary>Copies links <paramref name="from"/>..<paramref name="to"/> (exclusive) of <paramref name="g"/>.</summary>
        public void CopyFrom(PathGraph g, int from, int to)
        {
            var count = to - from;
            if (count == 0) return;
            Reserve(count);
            Array.Copy(g.EdgeTo, from, _to, Count, count);
            Array.Copy(g.EdgeWeight, from, _weight, Count, count);
            Array.Copy(g.EdgeExit, from, _exit, Count, count);
            Array.Copy(g.EdgePortal, from, _portal, Count, count);
            Array.Copy(g.EdgeLocked, from, _locked, Count, count);
            Count += count;
        }

        /// <summary>Hands the arrays to <paramref name="g"/> (they may be longer than the links: <c>EdgeStart[NodeCount]</c> is the count).</summary>
        public void CopyTo(PathGraph g)
        {
            g.EdgeTo = _to;
            g.EdgeWeight = _weight;
            g.EdgeExit = _exit;
            g.EdgePortal = _portal;
            g.EdgeLocked = _locked;
        }

        private void Reserve(int more)
        {
            if (Count + more <= _to.Length) return;
            var size = Math.Max(Count + more, _to.Length * 2);
            Array.Resize(ref _to, size);
            Array.Resize(ref _weight, size);
            Array.Resize(ref _exit, size);
            Array.Resize(ref _portal, size);
            Array.Resize(ref _locked, size);
        }
    }
}
