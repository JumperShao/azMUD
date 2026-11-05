using System.Runtime.CompilerServices;

namespace AzMud.Mapper.Pathing;

/// <summary>
/// Landmark distances for A* with the triangle inequality ("ALT", Goldberg and Harrelson): the cheapest-path costs from
/// a few well-spread landmark rooms to every node (<see cref="To"/>) and from every node to them (<see cref="From"/>).
/// For a search to target <c>t</c>, <c>d(v,t) ≥ d(L,t) − d(L,v)</c> and <c>d(v,t) ≥ d(v,L) − d(t,L)</c> for every
/// landmark <c>L</c>, so the largest of these is a lower bound on the cost still to go from <c>v</c> that works across
/// zones (room coordinates are per zone). Each bound is also <i>consistent</i> (it never drops by more than a link's
/// weight along the link), so the search settles each room once and finds exactly the cheapest path.
/// </summary>
/// <remarks>
/// <para><b>Values.</b> Stored as ints, node-major (<c>To[v * Count + i]</c>, so the bounds of one node are read from one
/// cache line), capped at <see cref="Cap"/>; <see cref="Unreachable"/> when there is no path. Capping keeps the bounds
/// valid (a capped difference is never larger than the true one), and <c>Unreachable − finite</c> is larger than any
/// real bound (≥ <see cref="PruneAt"/>), which proves that the node cannot reach the target at all: a room the search can
/// skip. Columns beyond the landmarks chosen are 0 (no bound).</para>
/// <para><b>Options.</b> The distances are those of the whole graph with every link a search could take (locked doors,
/// Do-Not-Enter rooms at their cost, portals from every room that may use them: the No Portal and No Recall rooms have no
/// link to the hubs they block, <see cref="PathGraph"/>). A search's options only take links away (<see cref="PathOptions"/>), which
/// only makes paths dearer, so the bounds stay valid lower bounds for every search.</para>
/// <para><b>Feasible is enough.</b> The bounds only need the stored values to be <i>feasible potentials</i>: along every
/// link <c>u→v</c> of weight <c>w</c>, <c>To[v] ≤ To[u] + w</c> and <c>From[u] ≤ From[v] + w</c>, and no link from a
/// reachable value to an unreachable one. Exact distances are, and so are distances computed with lighter links: the
/// distances are computed with each link's weight capped at <see cref="MaxLandmarkWeight"/> (a bucket queue instead of a
/// heap), which only bounds less tightly the rare paths through dear rooms.</para>
/// <para><b>After edits.</b> When the map's graph changes, <see cref="Update"/> (the graph updated in place, the same
/// nodes) or <see cref="CarryOver"/> (the graph built afresh, the values matched by room id) keeps the previous values and
/// lowers those that a new or cheaper link breaks, propagating along the links (a Dijkstra seeded with the broken links);
/// <see cref="Update"/> only looks at the links the edits touched. Removed links and dearer rooms break nothing. The
/// bounds may grow weaker than freshly computed ones, but the paths found stay exact; after larger changes (rooms added
/// or removed by more than a tenth) the landmarks are chosen and computed afresh.</para>
/// </remarks>
internal sealed class PathLandmarks
{
    /// <summary>Landmarks per map (a multiple of 4, for the vectorised bound).</summary>
    public const int Count = 16;

    /// <summary>Distances are stored capped at this.</summary>
    public const int Cap = 1 << 29;

    /// <summary>Stored when there is no path.</summary>
    public const int Unreachable = int.MaxValue;

    /// <summary>A bound this large proves the target cannot be reached.</summary>
    public const int PruneAt = 1 << 30;

    /// <summary>Capped cost from landmark <c>i</c> to node <c>v</c>: <c>To[v * Count + i]</c>.</summary>
    public int[] To = [];

    /// <summary>Capped cost from node <c>v</c> to landmark <c>i</c>: <c>From[v * Count + i]</c>.</summary>
    public int[] From = [];

    /// <summary>The landmark rooms (map room ids).</summary>
    public int[] RoomIds = [];

    /// <summary>The number of rooms when the landmarks were chosen (to know when to choose afresh).</summary>
    public int ChosenForRooms;

    /// <summary>Whether the values were carried over from an earlier graph (rather than computed for this one).</summary>
    public bool CarriedOver;

    /// <summary>Chooses landmarks for <paramref name="g"/> and computes their distances.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static PathLandmarks? Compute(PathGraph g)
    {
        var n = g.NodeCount;
        if (g.RoomCount == 0) return null;
        var lm = new PathLandmarks
        {
            To = new int[n * Count],
            From = new int[n * Count],
            ChosenForRooms = g.RoomCount,
        };
        var chosen = new List<int>();
        var dist = new long[n];
        var rdist = new long[n];
        var dear = new bool[n];
        var rdear = new bool[n];
        var queue = new BucketQueue();

        // Landmarks go to the larger strongly connected parts of the map, in proportion to their size: a query inside a
        // small part is cheap anyway, and the landmarks of a big part also bound (or rule out) paths into the others.
        var (comp, compCount) = StrongComponents(g);
        var sizes = new int[compCount];
        for (var v = g.HubCount; v < n; v++)
            if (g.RoomIds[v] >= 0) sizes[comp[v]]++;
        var order = Enumerable.Range(0, compCount).Where(c => sizes[c] >= Math.Max(16, g.RoomCount / (4 * Count)))
            .OrderByDescending(c => sizes[c]).Take(Count).ToList();
        if (order.Count == 0) order.Add(Enumerable.Range(0, compCount).MaxBy(c => sizes[c]));
        var total = order.Sum(c => sizes[c]);
        var share = order.Select(c => Math.Max(1, (int)((long)Count * sizes[c] / total))).ToArray();
        for (var extra = Count - share.Sum(); extra > 0; extra--) share[0]++;
        for (var over = share.Sum() - Count; over > 0; over--)
        {
            var biggest = Array.IndexOf(share, share.Max());
            share[biggest]--;
        }

        var score = new long[n];
        var scoreDear = new bool[n];
        for (var k = 0; k < order.Count; k++)
        {
            var c = order[k];
            var members = new List<int>(sizes[c]);
            for (var v = g.HubCount; v < n; v++)
                if (comp[v] == c && g.RoomIds[v] >= 0) members.Add(v);
            foreach (var v in members) score[v] = long.MaxValue;
            // First landmark: the room farthest from an arbitrary room of the part; then each next one the room farthest
            // (there and back) from the landmarks so far.
            Sssp(g, members[0], reverse: false, dist, dear, queue);
            var next = Farthest(members, dist, dear);
            for (var j = 0; j < share[k] && next >= 0 && chosen.Count < Count; j++)
            {
                var i = chosen.Count;
                chosen.Add(next);
                Sssp(g, next, reverse: false, dist, dear, queue);
                Sssp(g, next, reverse: true, rdist, rdear, queue);
                Store(lm.To, i, dist);
                Store(lm.From, i, rdist);
                foreach (var v in members)
                {
                    var both = dist[v] == long.MaxValue || rdist[v] == long.MaxValue ? long.MaxValue : dist[v] + rdist[v];
                    if (both < score[v])
                    {
                        score[v] = both;
                        scoreDear[v] = dear[v] || rdear[v];
                    }
                }
                next = Farthest(members, score, scoreDear);
                if (next >= 0 && score[next] == 0) next = -1;
            }
        }
        lm.RoomIds = chosen.Select(v => g.RoomIds[v]).ToArray();
        return lm;
    }

    /// <summary>
    /// The landmark values for <paramref name="g"/>, a new graph of the same map built afresh: <paramref name="old"/>'s
    /// values (for the rooms and hubs that are still there, by room id, and by zone and portal type), repaired where a link breaks them (see
    /// the remarks); or freshly computed ones when the map changed a lot.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static PathLandmarks? CarryOver(PathLandmarks? old, PathGraph oldGraph, PathGraph g)
    {
        if (old is null || ChangedALot(old, g)) return Compute(g);
        var lm = Carried(old, g.NodeCount);
        for (var v = 0; v < g.NodeCount; v++)
        {
            var o = g.IsHub(v) ? oldGraph.HubOf(g.HubZone[v], g.HubType[v])
                : g.RoomIds[v] >= 0 && oldGraph.Index.TryGetValue(g.RoomIds[v], out var oi) ? oi : -1;
            if (o >= 0)
            {
                Array.Copy(old.To, o * Count, lm.To, v * Count, Count);
                Array.Copy(old.From, o * Count, lm.From, v * Count, Count);
            }
            else
            {
                Array.Fill(lm.To, Unreachable, v * Count, Count);
                Array.Fill(lm.From, Unreachable, v * Count, Count);
            }
        }
        Repair(lm, g, null);
        return lm;
    }

    /// <summary>
    /// The landmark values for <paramref name="g"/>, made by <see cref="PathGraph.Update"/> from the graph
    /// <paramref name="old"/> belongs to (same nodes, new rooms at the end): the old values, repaired along the links of
    /// the <paramref name="touched"/> nodes (the only links that changed); or freshly computed ones when the map changed a lot.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static PathLandmarks? Update(PathLandmarks? old, PathGraph g, List<int> touched)
    {
        if (old is null || ChangedALot(old, g)) return Compute(g);
        var lm = Carried(old, g.NodeCount);
        Array.Copy(old.To, lm.To, old.To.Length);
        Array.Copy(old.From, lm.From, old.From.Length);
        lm.To.AsSpan(old.To.Length).Fill(Unreachable);
        lm.From.AsSpan(old.From.Length).Fill(Unreachable);
        Repair(lm, g, touched);
        return lm;
    }

    /// <summary>Rooms were added or removed by more than a tenth since the landmarks were chosen: choose them afresh.</summary>
    private static bool ChangedALot(PathLandmarks old, PathGraph g) =>
        g.RoomCount == 0 || Math.Abs(g.RoomCount - old.ChosenForRooms) * 10 > old.ChosenForRooms;

    private static PathLandmarks Carried(PathLandmarks old, int nodes) => new()
    {
        To = new int[nodes * Count],
        From = new int[nodes * Count],
        RoomIds = old.RoomIds,
        ChosenForRooms = old.ChosenForRooms,
        CarriedOver = true,
    };

    /// <summary>
    /// Makes the values feasible again: along each link <c>u→v</c> (of the given nodes, or of all), lowers
    /// <c>To[v]</c> to <c>To[u] + w</c> and <c>From[u]</c> to <c>From[v] + w</c> where they are higher, then lowers what that
    /// breaks in turn (a Dijkstra from the lowered nodes, column by column).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Repair(PathLandmarks lm, PathGraph g, List<int>? nodes)
    {
        var to = lm.To;
        var from = lm.From;
        var lowerTo = new List<int>?[Count];
        var lowerFrom = new List<int>?[Count];
        var count = nodes?.Count ?? g.NodeCount;
        for (var k = 0; k < count; k++)
        {
            var u = nodes?[k] ?? k;
            var pu = u * Count;
            for (var e = g.EdgeStart[u]; e < g.EdgeStart[u + 1]; e++)
            {
                var v = g.EdgeTo[e];
                var pv = v * Count;
                var w = g.EdgeWeight[e];
                for (var i = 0; i < Count; i++)
                {
                    var a = to[pu + i];
                    if (a != Unreachable && Math.Min(a + w, Cap) < to[pv + i])
                    {
                        to[pv + i] = (int)Math.Min(a + w, Cap);
                        (lowerTo[i] ??= new List<int>()).Add(v);
                    }
                    var b = from[pv + i];
                    if (b != Unreachable && Math.Min(b + w, Cap) < from[pu + i])
                    {
                        from[pu + i] = (int)Math.Min(b + w, Cap);
                        (lowerFrom[i] ??= new List<int>()).Add(u);
                    }
                }
            }
        }
        var heap = new PathHeap();
        Propagate(to, g.EdgeStart, g.EdgeTo, g.EdgeWeight, lowerTo, heap);
        Propagate(from, g.RevStart, g.RevFrom, g.RevWeight, lowerFrom, heap);
    }

    /// <summary>
    /// From the lowered nodes of each column, lowers <c>p[v]</c> to <c>p[u] + w</c> along the links <c>u→v</c> of the
    /// given adjacency wherever it is higher.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static void Propagate(int[] p, int[] start, int[] to, long[] weight, List<int>?[] lowered, PathHeap heap)
    {
        for (var i = 0; i < Count; i++)
        {
            if (lowered[i] is not { } seeds) continue;
            heap.Clear();
            foreach (var v in seeds) heap.Push(p[v * Count + i], 0, v);
            while (heap.TryPop(out var key, out _, out var u))
            {
                var pu = p[u * Count + i];
                if (key != pu) continue;
                for (var e = start[u]; e < start[u + 1]; e++)
                {
                    var v = to[e];
                    var cand = (int)Math.Min(pu + weight[e], Cap);
                    if (cand < p[v * Count + i])
                    {
                        p[v * Count + i] = cand;
                        heap.Push(cand, 0, v);
                    }
                }
            }
        }
    }

    /// <summary>Stores <paramref name="dist"/> (long.MaxValue = no path) as column <paramref name="i"/> of <paramref name="values"/>.</summary>
    private static void Store(int[] values, int i, long[] dist)
    {
        for (var v = 0; v < dist.Length; v++)
            values[v * Count + i] = dist[v] == long.MaxValue ? Unreachable : (int)Math.Min(dist[v], Cap);
    }

    /// <summary>
    /// The member with the largest finite value, preferring members reached without a link dearer than
    /// <see cref="MaxLandmarkWeight"/> (a room behind a Do-Not-Enter room makes a poor landmark); -1 if none.
    /// </summary>
    private static int Farthest(List<int> members, long[] values, bool[] dear)
    {
        int best = -1, bestAny = -1;
        foreach (var v in members)
        {
            var d = values[v];
            if (d == long.MaxValue) continue;
            if (!dear[v] && (best < 0 || d > values[best])) best = v;
            if (bestAny < 0 || d > values[bestAny]) bestAny = v;
        }
        return best >= 0 ? best : bestAny;
    }

    /// <summary>Links dearer than this count as this much in the landmark distances (see <see cref="Sssp"/>).</summary>
    internal const int MaxLandmarkWeight = 1023;

    /// <summary>
    /// Cheapest-path costs from (or, <paramref name="reverse"/>, to) <paramref name="source"/> over the whole graph, with
    /// each link's weight capped at <see cref="MaxLandmarkWeight"/>: Dial's bucket queue (most links cost 1), so a full
    /// pass is a few times quicker than with a heap. Capping a weight only lowers distances, which keeps them valid
    /// (feasible) landmark values; they only bound less tightly the rare paths through dear rooms (Do Not Enter).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void Sssp(PathGraph g, int source, bool reverse, long[] dist, bool[] dear, BucketQueue queue)
    {
        var start = reverse ? g.RevStart : g.EdgeStart;
        var to = reverse ? g.RevFrom : g.EdgeTo;
        var weight = reverse ? g.RevWeight : g.EdgeWeight;
        Array.Fill(dist, long.MaxValue);
        dist[source] = 0;
        dear[source] = false;
        queue.Clear();
        queue.Push(0, source);
        for (long current = 0; queue.Count > 0; current++)
            while (queue.TryPop(current, out var u))
            {
                if (dist[u] != current) continue;
                for (var e = start[u]; e < start[u + 1]; e++)
                {
                    var v = to[e];
                    var w = weight[e];
                    var cand = current + Math.Min(w, MaxLandmarkWeight);
                    if (cand < dist[v])
                    {
                        dist[v] = cand;
                        dear[v] = dear[u] || w > MaxLandmarkWeight;
                        queue.Push(cand, v);
                    }
                }
            }
    }

    /// <summary>Strongly connected components (iterative Tarjan): each node's component and the number of components.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static (int[] Component, int Count) StrongComponents(PathGraph g)
    {
        var n = g.NodeCount;
        var index = new int[n];
        var low = new int[n];
        var comp = new int[n];
        var onStack = new bool[n];
        Array.Fill(index, -1);
        var stack = new Stack<int>();
        var call = new Stack<(int Node, int Edge)>();
        int counter = 0, comps = 0;
        for (var root = 0; root < n; root++)
        {
            if (index[root] >= 0) continue;
            call.Push((root, g.EdgeStart[root]));
            index[root] = low[root] = counter++;
            stack.Push(root);
            onStack[root] = true;
            while (call.Count > 0)
            {
                var (u, e) = call.Pop();
                if (e < g.EdgeStart[u + 1])
                {
                    call.Push((u, e + 1));
                    var v = g.EdgeTo[e];
                    if (index[v] < 0)
                    {
                        index[v] = low[v] = counter++;
                        stack.Push(v);
                        onStack[v] = true;
                        call.Push((v, g.EdgeStart[v]));
                    }
                    else if (onStack[v]) low[u] = Math.Min(low[u], index[v]);
                    continue;
                }
                if (low[u] == index[u])
                {
                    int w;
                    do
                    {
                        w = stack.Pop();
                        onStack[w] = false;
                        comp[w] = comps;
                    } while (w != u);
                    comps++;
                }
                if (call.Count > 0)
                {
                    var parent = call.Peek().Node;
                    low[parent] = Math.Min(low[parent], low[u]);
                }
            }
        }
        return (comp, comps);
    }
}

/// <summary>
/// A binary min-heap of (key, then larger tiebreak first, node) entries for the searches; entries are not removed when
/// a node gets a better key (the search skips the stale ones).
/// </summary>
internal sealed class PathHeap
{
    private long[] _key = new long[256];
    private long[] _tie = new long[256];
    private int[] _node = new int[256];
    private int _count;

    public int Count => _count;

    public void Clear() => _count = 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Before(long k1, long t1, long k2, long t2) => k1 < k2 || (k1 == k2 && t1 > t2);

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public void Push(long key, long tie, int node)
    {
        if (_count == _key.Length)
        {
            Array.Resize(ref _key, _count * 2);
            Array.Resize(ref _tie, _count * 2);
            Array.Resize(ref _node, _count * 2);
        }
        var i = _count++;
        while (i > 0)
        {
            var parent = (i - 1) >> 1;
            if (!Before(key, tie, _key[parent], _tie[parent])) break;
            _key[i] = _key[parent];
            _tie[i] = _tie[parent];
            _node[i] = _node[parent];
            i = parent;
        }
        _key[i] = key;
        _tie[i] = tie;
        _node[i] = node;
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public bool TryPop(out long key, out long tie, out int node)
    {
        if (_count == 0)
        {
            key = tie = 0;
            node = -1;
            return false;
        }
        key = _key[0];
        tie = _tie[0];
        node = _node[0];
        var last = --_count;
        if (last == 0) return true;
        var lk = _key[last];
        var lt = _tie[last];
        var ln = _node[last];
        var i = 0;
        while (true)
        {
            var child = 2 * i + 1;
            if (child >= last) break;
            if (child + 1 < last && Before(_key[child + 1], _tie[child + 1], _key[child], _tie[child])) child++;
            if (!Before(_key[child], _tie[child], lk, lt)) break;
            _key[i] = _key[child];
            _tie[i] = _tie[child];
            _node[i] = _node[child];
            i = child;
        }
        _key[i] = lk;
        _tie[i] = lt;
        _node[i] = ln;
        return true;
    }
}

/// <summary>
/// Dial's bucket queue for <see cref="PathLandmarks.Sssp"/>: a ring of <c>MaxLandmarkWeight + 1</c> buckets, so that
/// every pending key (from the current one to the current one plus the dearest link) has its own bucket.
/// </summary>
internal sealed class BucketQueue
{
    private const int Size = PathLandmarks.MaxLandmarkWeight + 1;
    private readonly int[][] _buckets = new int[Size][];
    private readonly int[] _counts = new int[Size];

    /// <summary>Entries pending (stale ones included).</summary>
    public int Count { get; private set; }

    public void Clear()
    {
        Array.Clear(_counts);
        Count = 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Push(long key, int node)
    {
        var b = (int)(key % Size);
        var bucket = _buckets[b] ??= new int[16];
        if (_counts[b] == bucket.Length) Array.Resize(ref _buckets[b], bucket.Length * 2);
        _buckets[b][_counts[b]++] = node;
        Count++;
    }

    /// <summary>Takes a node of key <paramref name="key"/> (the current one: its bucket holds no other key).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryPop(long key, out int node)
    {
        var b = (int)(key % Size);
        if (_counts[b] == 0)
        {
            node = -1;
            return false;
        }
        node = _buckets[b][--_counts[b]];
        Count--;
        return true;
    }
}
