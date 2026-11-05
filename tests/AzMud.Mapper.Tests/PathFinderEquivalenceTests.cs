using AzMud.Mapper.Directions;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using Xunit.Abstractions;

namespace AzMud.Mapper.Tests;

/// <summary>
/// The path finder (A* with landmark bounds over a compact graph, updated in place after edits) against a plain
/// Dijkstra search written straight over the map, as azMUD searched before: on random maps with every kind of link the
/// search handles (one-way links, doors and locked doors, room costs, Do-Not-Enter rooms, disabled and deleted rooms, link
/// distances, command links, stubs, zone links, global and zone portals of both types, No Portal and No Recall rooms) and
/// with every option, the paths found cost
/// exactly the same, have the fewest steps of the paths of that cost, and follow real links the options allow. After
/// random edits the updated graph is the graph built afresh, and the landmark values still bound every link.
/// </summary>
public sealed class PathFinderEquivalenceTests(ITestOutputHelper output)
{
    // ------------------------------------------------------------------ reference search

    /// <summary>
    /// The cheapest (cost, steps) from <paramref name="fromId"/> to every room it reaches, by a plain Dijkstra search over
    /// the map's own tables, with the rules of azMUD's search before landmarks: room entry cost (0 = 1, Do Not Enter =
    /// 2 billion), link distance, links into enabled rooms only, global portals from any room and zone portals from any
    /// room of their zone, except Portal-type portals from No Portal rooms and Recall-type ones from No Recall rooms;
    /// Do-Not-Enter rooms, when impassable, only as the destination.
    /// </summary>
    private static Dictionary<int, (long Cost, int Steps)> Reference(MapDatabase db, int fromId, PathOptions o)
    {
        var dist = new Dictionary<int, (long Cost, int Steps)>();
        var done = new HashSet<int>();
        var queue = new PriorityQueue<int, (long Cost, int Steps)>();
        if (db.Rooms.Get(fromId) is not { IsDeleted: false } start) return dist;
        dist[fromId] = (0, 0);
        queue.Enqueue(fromId, (0, 0));
        while (queue.TryDequeue(out var u, out var du))
        {
            if (!done.Add(u) || du != dist[u]) continue;
            var room = db.Rooms.Get(u)!;
            if (u != fromId && o.DoNotEnterImpassable && room.Cost == MapRoom.DoNotEnterCost) continue; // a destination only
            foreach (var e in db.ExitsFrom(u))
            {
                if (e.ToId == u || (e.Command.Length == 0 && !e.Direction.IsStandard())) continue;
                if (o.AvoidLockedDoors && (e.Kind?.IsLocked ?? false)) continue;
                if (o.ExitFilter is { } f && !f(e)) continue;
                if (!CanEnter(e.ToId, out var to)) continue;
                Relax(e.ToId, (du.Cost + Math.Max(0, e.Distance) + Enter(to), du.Steps + 1));
            }
            if (o.UsePortals)
                foreach (var p in db.Portals)
                    if ((p.ZoneId <= 0 || p.ZoneId == room.ZoneId) && !Blocked(room, p)) RelaxPortal(u, p);
        }
        return dist;

        bool CanEnter(int id, out MapRoom room)
        {
            room = db.Rooms.Get(id)!;
            if (room is not { IsDeleted: false, Enabled: true }) return false;
            if (o.RestrictToZone is { } z && room.ZoneId != z) return false;
            return o.RoomFilter is not { } f || f(room);
        }

        static bool Blocked(MapRoom r, MapPortal p) =>
            p.PortalType == PortalType.Recall ? RoomTravelFlags.IsNoRecall(r.UserString) : RoomTravelFlags.IsNoPortal(r.UserString);

        static long Enter(MapRoom r) => r.Cost == MapRoom.DoNotEnterCost ? PathFinder.DoNotEnterCost : Math.Max(1, r.Cost);

        void RelaxPortal(int from, MapPortal p)
        {
            if (!p.Enabled || p.Command.Length == 0 || p.ToId == from || !CanEnter(p.ToId, out var to)) return;
            var d = dist[from];
            Relax(p.ToId, (d.Cost + Math.Max(1, p.Cost) + Enter(to), d.Steps + 1));
        }

        void Relax(int v, (long Cost, int Steps) d)
        {
            if (done.Contains(v) || (dist.TryGetValue(v, out var old) && old.CompareTo(d) <= 0)) return;
            dist[v] = d;
            queue.Enqueue(v, d);
        }
    }

    /// <summary>
    /// Checks that <paramref name="path"/> goes from <paramref name="fromId"/> to <paramref name="toId"/> along real
    /// links and portals that <paramref name="o"/> allows, and returns its cost and steps worked out from them.
    /// </summary>
    private static (long Cost, int Steps) Check(MapDatabase db, MapPath path, int fromId, int toId, PathOptions o)
    {
        Assert.Equal(fromId, path.Rooms[0]);
        Assert.Equal(toId, path.Rooms[^1]);
        Assert.Equal(path.Rooms.Count - 1, path.Steps.Count);
        long cost = 0;
        for (var i = 0; i < path.Steps.Count; i++)
        {
            var s = path.Steps[i];
            Assert.Equal(path.Rooms[i], s.FromRoomId);
            Assert.Equal(path.Rooms[i + 1], s.ToRoomId);
            var to = db.Rooms.Get(s.ToRoomId)!;
            Assert.False(to.IsDeleted);
            Assert.True(to.Enabled);
            if (o.RestrictToZone is { } z) Assert.Equal(z, to.ZoneId);
            if (o.RoomFilter is { } rf) Assert.True(rf(to));
            if (o.DoNotEnterImpassable && i < path.Steps.Count - 1) Assert.NotEqual(MapRoom.DoNotEnterCost, to.Cost);
            var enter = to.Cost == MapRoom.DoNotEnterCost ? PathFinder.DoNotEnterCost : Math.Max(1, to.Cost);
            if (s.Exit is { } e)
            {
                Assert.Same(e, db.Exits.Get(e.Id));
                Assert.Equal(s.FromRoomId, e.FromId);
                Assert.Equal(s.ToRoomId, e.ToId);
                Assert.True(e.Command.Length > 0 || e.Direction.IsStandard());
                if (o.AvoidLockedDoors) Assert.False(e.Kind?.IsLocked ?? false);
                if (o.ExitFilter is { } ef) Assert.True(ef(e));
                cost += Math.Max(0, e.Distance) + enter;
            }
            else
            {
                var p = s.Portal!;
                Assert.True(o.UsePortals && p.Enabled && p.Command.Length > 0);
                Assert.Equal(s.ToRoomId, p.ToId);
                var from = db.Rooms.Get(s.FromRoomId)!;
                if (p.ZoneId > 0) Assert.Equal(p.ZoneId, from.ZoneId);
                // Not from a room that blocks the portal's type.
                Assert.False(p.PortalType == PortalType.Recall ? from.IsNoRecall : from.IsNoPortal, $"{p} from {from.UserString}");
                cost += Math.Max(1, p.Cost) + enter;
            }
        }
        Assert.Equal(cost, path.Cost);
        return (cost, path.Steps.Count);
    }

    // ------------------------------------------------------------------ random maps

    /// <summary>
    /// A random map of <paramref name="zones"/> zones of <paramref name="side"/>² rooms: grid links (mostly two-way, some
    /// one-way, some missing), doors and locked doors, room costs, Do-Not-Enter, disabled and soft-deleted rooms, link
    /// distances, command links, non-standard links without a command (unusable), stubs, zone links, and global, zone,
    /// disabled and command-less portals.
    /// </summary>
    internal static MapDatabase RandomMap(int seed, int zones = 4, int side = 12, bool portals = true)
    {
        var rng = new Random(seed);
        var db = MapDatabase.CreateNew();
        var door = db.Add(db.ExitKinds, new MapExitKind { Name = "test door", Flags = MapExitKind.DoorFlag });
        var locked = db.Add(db.ExitKinds, new MapExitKind { Name = "test locked door", Flags = MapExitKind.DoorFlag | MapExitKind.LockedFlag });
        var rooms = new List<MapRoom>();
        var grid = new Dictionary<(int Zone, int Row, int Col), MapRoom>();
        var zoneIds = new List<int>();
        for (var z = 0; z < zones; z++)
        {
            var zone = db.CreateZone($"Zone {z}");
            zoneIds.Add(zone.Id);
            for (var r = 0; r < side; r++)
                for (var c = 0; c < side; c++)
                {
                    var room = db.CreateRoom(zone.Id, c * 120, r * 120, 0, $"Room {z}/{r}/{c}");
                    var roll = rng.Next(100);
                    if (roll < 6) room.Cost = rng.Next(2, 6);
                    else if (roll < 8) room.Cost = MapRoom.DoNotEnterCost;
                    else if (roll < 10) room.Enabled = false;
                    else if (roll < 11) room.IsDeleted = true;
                    // No Portal / No Recall rooms, in the forms players write.
                    var flags = rng.Next(100);
                    if (flags < 12) room.UserString = flags switch
                    {
                        < 4 => "NoPortal",
                        < 6 => "ImmortalHomes NoPortal(home)",
                        < 9 => "NoRecall",
                        < 11 => "norecall, noportal",
                        _ => "NoPort(run 3n) NoRecall(ERROR)",
                    };
                    else if (flags < 14) room.UserString = "NoPortalX MyNoRecall"; // neither
                    grid[(z, r, c)] = room;
                    rooms.Add(room);
                }
        }
        void Link(MapRoom a, MapRoom b, MapDir dir, MapDir back)
        {
            var roll = rng.Next(100);
            if (roll < 10) return; // no link
            var oneWay = roll < 22;
            var forward = rng.Next(2) == 0;
            var (from, to, d, r) = forward || !oneWay ? (a, b, dir, back) : (b, a, back, dir);
            Decorate(db.CreateExit(from.Id, to.Id, d, r));
            if (!oneWay) Decorate(db.CreateExit(to.Id, from.Id, r, d));
        }
        void Decorate(MapExit e)
        {
            var roll = rng.Next(100);
            if (roll < 5) e.KindId = door.Id;
            else if (roll < 8) e.KindId = locked.Id;
            if (rng.Next(100) < 6) e.Distance = rng.Next(1, 4);
        }
        for (var z = 0; z < zones; z++)
            for (var r = 0; r < side; r++)
                for (var c = 0; c < side; c++)
                {
                    if (c + 1 < side) Link(grid[(z, r, c)], grid[(z, r, c + 1)], MapDir.East, MapDir.West);
                    if (r + 1 < side) Link(grid[(z, r, c)], grid[(z, r + 1, c)], MapDir.South, MapDir.North);
                }
        for (var z = 0; z + 1 < zones; z++)
            for (var k = 0; k < 3; k++)
                Link(grid[(z, rng.Next(side), side - 1)], grid[(z + 1, rng.Next(side), 0)], MapDir.East, MapDir.West);
        for (var k = 0; k < rooms.Count / 20; k++)
        {
            var a = rooms[rng.Next(rooms.Count)];
            var b = rooms[rng.Next(rooms.Count)];
            switch (rng.Next(4))
            {
                case 0: db.CreateExit(a.Id, b.Id, MapDir.Other, MapDir.None, "enter hole"); break; // a command link
                case 1: db.CreateExit(a.Id, b.Id, MapDir.Other); break; // neither a direction nor a command: unusable
                case 2: db.CreateExit(a.Id, a.Id, MapDir.Up); break; // a stub
                default: Decorate(db.CreateExit(a.Id, b.Id, MapDir.Down, MapDir.Up)); break;
            }
        }
        if (portals)
        {
            for (var k = 0; k < 3; k++) db.CreatePortal($"port {k}", rooms[rng.Next(rooms.Count)].Id, cost: rng.Next(0, 12), zoneId: k == 0 ? 0 : -1);
            // Recalls: by their command (no type bit), by the type bit, and a "home" made a portal by its bit.
            db.CreatePortal("recall", rooms[rng.Next(rooms.Count)].Id, cost: rng.Next(5, 40));
            db.CreatePortal("home", rooms[rng.Next(rooms.Count)].Id, cost: 1);
            db.CreatePortal("pray", rooms[rng.Next(rooms.Count)].Id, cost: rng.Next(0, 12)).Flags = MapPortal.RecallTypeFlag | 4;
            db.CreatePortal(" Home ", rooms[rng.Next(rooms.Count)].Id, cost: rng.Next(0, 4), zoneId: zoneIds[0]).Flags = MapPortal.PortalTypeFlag;
            for (var k = 0; k < 4; k++)
            {
                var zp = db.CreatePortal($"zone portal {k}", rooms[rng.Next(rooms.Count)].Id, cost: rng.Next(0, 6), zoneId: zoneIds[rng.Next(zoneIds.Count)]);
                if (k % 2 == 1) zp.Flags = MapPortal.RecallTypeFlag;
            }
            db.CreatePortal("disabled portal", rooms[0].Id, cost: 0).Enabled = false;
            db.CreatePortal("", rooms[1].Id, cost: 0);
        }
        return db;
    }

    private static IEnumerable<(string Name, Func<MapDatabase, int, PathOptions> Options)> OptionSets() =>
    [
        ("default", (_, _) => PathOptions.Default),
        ("avoid locked doors", (_, _) => new PathOptions { AvoidLockedDoors = true }),
        ("Do Not Enter impassable", (_, _) => new PathOptions { DoNotEnterImpassable = true }),
        ("no portals", (_, _) => new PathOptions { UsePortals = false }),
        ("this zone only", (db, from) => new PathOptions { RestrictToZone = db.Rooms.Get(from)!.ZoneId }),
        ("exit filter", (_, _) => new PathOptions { ExitFilter = e => e.Id % 7 != 0 }),
        ("room filter", (_, _) => new PathOptions { RoomFilter = r => r.Id % 11 != 0 }),
    ];

    /// <summary>
    /// Compares the finder with the reference from <paramref name="starts"/> random rooms to <paramref name="targets"/>
    /// random rooms each; returns the number of pairs compared and how many had a path.
    /// </summary>
    private static (int Pairs, int Found) Compare(MapDatabase db, PathFinder finder, Random rng, int starts, int targets,
        Func<MapDatabase, int, PathOptions> options)
    {
        var ids = db.Rooms.Select(r => r.Id).ToArray(); // deleted rooms too: no path from or to them
        int pairs = 0, found = 0;
        for (var s = 0; s < starts; s++)
        {
            var from = ids[rng.Next(ids.Length)];
            var o = db.Rooms.Get(from)!.IsDeleted ? PathOptions.Default : options(db, from);
            var reference = Reference(db, from, o);
            for (var t = 0; t < targets; t++)
            {
                var to = ids[rng.Next(ids.Length)];
                var path = finder.FindPath(from, to, o);
                pairs++;
                if (!reference.TryGetValue(to, out var expected))
                {
                    Assert.Null(path);
                    continue;
                }
                Assert.NotNull(path);
                found++;
                // The same cost, and the fewest steps of the paths of that cost.
                Assert.Equal(expected, Check(db, path, from, to, o));
            }
        }
        return (pairs, found);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Paths_cost_the_same_as_a_plain_Dijkstra_search_on_random_maps_with_every_option(int seed)
    {
        var db = RandomMap(seed);
        var finder = new PathFinder(db, DirectionTable.English);
        var rng = new Random(seed * 100);
        foreach (var (name, options) in OptionSets())
        {
            var (pairs, found) = Compare(db, finder, rng, starts: 25, targets: 20, options);
            output.WriteLine($"seed {seed}, {name}: {pairs} pairs, {found} with a path");
            Assert.True(found > pairs / 20, $"{name}: only {found} of {pairs} pairs have a path");
        }
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(33)]
    public void Paths_from_No_Portal_and_No_Recall_rooms_cost_the_same_as_a_plain_Dijkstra_search(int seed)
    {
        // Blocked starts: the global portals are not taken from the start, so the cheapest path may walk out first.
        var db = RandomMap(seed);
        var finder = new PathFinder(db, DirectionTable.English);
        var rng = new Random(seed);
        var blocked = db.Rooms.Where(r => !r.IsDeleted && (r.IsNoPortal || r.IsNoRecall)).Select(r => r.Id).ToArray();
        Assert.True(blocked.Length > 20);
        var ids = db.Rooms.Select(r => r.Id).ToArray();
        int pairs = 0, viaPortal = 0, walkedFirst = 0;
        foreach (var from in blocked.Take(40))
        {
            var reference = Reference(db, from, PathOptions.Default);
            for (var t = 0; t < 25; t++)
            {
                var to = ids[rng.Next(ids.Length)];
                var path = finder.FindPath(from, to);
                pairs++;
                if (!reference.TryGetValue(to, out var expected))
                {
                    Assert.Null(path);
                    continue;
                }
                Assert.NotNull(path);
                Assert.Equal(expected, Check(db, path, from, to, PathOptions.Default));
                var first = path.Steps.Select((s, i) => (s, i)).FirstOrDefault(x => x.s.Portal is not null);
                if (first.s is not null)
                {
                    viaPortal++;
                    if (first.i > 0) walkedFirst++;
                }
            }
        }
        output.WriteLine($"seed {seed}: {pairs} pairs, {viaPortal} by a portal, {walkedFirst} walking out first");
        Assert.True(walkedFirst > 0);
    }

    [Fact]
    public void Paths_without_portals_cost_the_same_as_a_plain_Dijkstra_search()
    {
        // No portals and plain rooms: the search adds up costs alone (paths of one cost have the same number of steps).
        var db = RandomMap(11, portals: false);
        foreach (var room in db.Rooms) if (room.Cost != MapRoom.DoNotEnterCost) room.Cost = 0;
        foreach (var exit in db.Exits) exit.Distance = 0;
        var finder = new PathFinder(db, DirectionTable.English);
        Assert.True(finder.GetGraph().StepsFollowCost);
        var rng = new Random(11);
        foreach (var (_, options) in OptionSets()) Compare(db, finder, rng, starts: 25, targets: 20, options);
    }

    [Fact]
    public void Paths_on_the_large_synthetic_map_cost_the_same_as_a_plain_Dijkstra_search()
    {
        var db = MapDatabase.Load(TestMaps.LargeWorld());
        var rng = new Random(5);
        var ids = db.Rooms.Select(r => r.Id).ToArray();
        // Some of what a real map has: dear and Do-Not-Enter rooms, a one-way shortcut, a locked door, portals.
        for (var i = 0; i < 300; i++) db.GetRoom(ids[rng.Next(ids.Length)])!.Cost = rng.Next(2, 6);
        for (var i = 0; i < 40; i++) db.GetRoom(ids[rng.Next(ids.Length)])!.Cost = MapRoom.DoNotEnterCost;
        db.CreateExit(ids[100], ids[^100], MapDir.Other, MapDir.None, "enter rift");
        db.CreatePortal("recall", ids[5000], cost: 30);
        db.CreatePortal("zone portal", ids[20000], cost: 4, zoneId: db.GetRoom(ids[1])!.ZoneId);
        var finder = new PathFinder(db, DirectionTable.English);
        var (pairs, found) = Compare(db, finder, rng, starts: 30, targets: 30, (_, _) => PathOptions.Default);
        var (pairs2, found2) = Compare(db, finder, rng, starts: 10, targets: 30, (_, _) => new PathOptions { DoNotEnterImpassable = true, AvoidLockedDoors = true });
        output.WriteLine($"{pairs + pairs2} pairs, {found + found2} with a path");
        Assert.True(found > pairs / 2);
    }

    // ------------------------------------------------------------------ edits

    /// <summary>The links of a graph by room: (from room, to room, weight, link or portal, locked), sorted.</summary>
    private static List<(int From, int To, long Weight, int Exit, int Portal, bool Locked)> Links(PathGraph g)
    {
        var list = new List<(int, int, long, int, int, bool)>();
        for (var u = 0; u < g.NodeCount; u++)
            for (var e = g.EdgeStart[u]; e < g.EdgeStart[u + 1]; e++)
            {
                var v = g.EdgeTo[e];
                list.Add((Node(u), Node(v),
                    g.EdgeWeight[e], g.EdgeExit[e]?.Id ?? -1, g.EdgePortal[e] >= 0 ? g.Portals[g.EdgePortal[e]].Id : -1, g.EdgeLocked[e]));
            }
        list.Sort();
        return list;
        int Node(int u) => g.IsHub(u) ? -1 - (g.HubZone[u] * 2 + (int)g.HubType[u]) : g.RoomIds[u];
    }

    /// <summary>The landmark values bound every link: <c>To[v] ≤ To[u] + w</c>, <c>From[u] ≤ From[v] + w</c>, none from reachable to unreachable.</summary>
    private static void AssertFeasible(PathGraph g)
    {
        var lm = g.Landmarks!;
        const int k = PathLandmarks.Count;
        for (var u = 0; u < g.NodeCount; u++)
            for (var e = g.EdgeStart[u]; e < g.EdgeStart[u + 1]; e++)
            {
                var v = g.EdgeTo[e];
                var w = g.EdgeWeight[e];
                for (var i = 0; i < k; i++)
                {
                    long to = lm.To[u * k + i], toV = lm.To[v * k + i], from = lm.From[u * k + i], fromV = lm.From[v * k + i];
                    if (to != PathLandmarks.Unreachable) Assert.True(toV <= Math.Min(to + w, PathLandmarks.Cap), $"To[{i}] along {u}->{v}");
                    if (fromV != PathLandmarks.Unreachable) Assert.True(from <= Math.Min(fromV + w, PathLandmarks.Cap), $"From[{i}] along {u}->{v}");
                }
            }
    }

    [Theory]
    [InlineData(21)]
    [InlineData(22)]
    [InlineData(23)]
    public void After_random_edits_the_updated_graph_is_the_graph_built_afresh_and_paths_stay_exact(int seed)
    {
        var db = RandomMap(seed, zones: 3, side: 10);
        var editor = new MapEditor(db);
        var finder = new PathFinder(db, DirectionTable.English);
        var rng = new Random(seed);
        PathFinder.Prepare(db);
        int updated = 0, rebuilt = 0;
        for (var round = 0; round < 60; round++)
        {
            finder.GetGraph();
            for (var k = rng.Next(1, 5); k > 0; k--) RandomEdit(db, editor, rng);
            var g = finder.GetGraph();
            if (g.Updated) updated++;
            else rebuilt++;
            // The graph made from the previous one is the graph of the map as it is now.
            Assert.Equal(Links(PathGraph.Build(db)), Links(g));
            AssertFeasible(g);
            Compare(db, finder, rng, starts: 3, targets: 10, (_, _) => PathOptions.Default);
        }
        output.WriteLine($"seed {seed}: {updated} graphs updated, {rebuilt} built afresh");
        Assert.True(updated > 20, $"{updated} updated");
    }

    /// <summary>One random edit, of the kinds the automapper and the map editor make.</summary>
    private static void RandomEdit(MapDatabase db, MapEditor editor, Random rng)
    {
        var rooms = db.Rooms.Where(r => !r.IsDeleted).ToList();
        var room = rooms[rng.Next(rooms.Count)];
        var other = rooms[rng.Next(rooms.Count)];
        var exits = db.ExitsFrom(room.Id);
        switch (rng.Next(18))
        {
            case 16: // No Portal / No Recall toggled (the room menu, Room Properties, a script's %roomflags)
                editor.SetProperty(room, nameof(MapRoom.UserString), rng.Next(2) == 0
                    ? RoomTravelFlags.SetNoPortal(room.UserString, !room.IsNoPortal)
                    : RoomTravelFlags.SetNoRecall(room.UserString, !room.IsNoRecall));
                break;
            case 17 when db.Portals.Any(): // a portal's type: the graph is built afresh
                var portal = db.Portals.ElementAt(rng.Next(db.Portals.Count));
                portal.Flags = MapPortal.WithType(portal.Flags,
                    portal.PortalType == PortalType.Recall ? PortalType.Portal : PortalType.Recall, portal.Command);
                break;
            case 13 or 14 when db.Portals.Any(): // a portal's destination: dearer, Do Not Enter, disabled or back
                var target = db.GetRoom(db.Portals.ElementAt(rng.Next(db.Portals.Count)).ToId);
                if (target is null || target.IsDeleted) break;
                if (rng.Next(3) == 0) target.Enabled = !target.Enabled;
                else target.Cost = rng.Next(3) switch { 0 => 0, 1 => rng.Next(2, 9), _ => MapRoom.DoNotEnterCost };
                break;
            case 0 or 1: // a new room linked both ways (the automapper)
                var created = db.CreateRoom(room.ZoneId, room.X + 60, room.Y + 60, 0, "new room");
                db.CreateExit(room.Id, created.Id, MapDir.NorthEast, MapDir.SouthWest);
                db.CreateExit(created.Id, room.Id, MapDir.SouthWest, MapDir.NorthEast);
                break;
            case 2: // a one-way link
                db.CreateExit(room.Id, other.Id, MapDir.Down);
                break;
            case 3 when exits.Count > 0: // a link removed
                db.Remove(db.Exits, exits[rng.Next(exits.Count)].Id);
                break;
            case 4: // a room's cost
                room.Cost = rng.Next(4) switch { 0 => 0, 1 => rng.Next(2, 9), 2 => MapRoom.DoNotEnterCost, _ => 1 };
                break;
            case 5:
                room.Enabled = !room.Enabled;
                break;
            case 6: // deleted (links into it become stubs), sometimes undone
                editor.DeleteRoom(room.Id);
                if (rng.Next(2) == 0) editor.Undo();
                break;
            case 7 when exits.Count > 0: // a link's distance
                exits[rng.Next(exits.Count)].Distance = rng.Next(0, 5);
                break;
            case 8 when exits.Count > 0: // a link sent elsewhere
                exits[rng.Next(exits.Count)].ToId = other.Id;
                break;
            case 9: // into another zone
                room.ZoneId = other.ZoneId;
                break;
            case 10 when exits.Count > 0: // a link's kind (a locked door): the graph is built afresh
                exits[rng.Next(exits.Count)].KindId = db.ExitKinds.First(k => k.IsLocked).Id;
                break;
            case 11: // a portal: the graph is built afresh
                db.CreatePortal($"portal {db.Portals.Count}", other.Id, cost: rng.Next(0, 5), zoneId: rng.Next(2) == 0 ? -1 : room.ZoneId);
                break;
            case 12: // soft-deleted and back
                room.IsDeleted = true;
                if (rng.Next(2) == 0) room.IsDeleted = false;
                break;
            default: // a command link
                db.CreateExit(room.Id, other.Id, MapDir.Other, MapDir.None, "climb");
                break;
        }
    }
}
