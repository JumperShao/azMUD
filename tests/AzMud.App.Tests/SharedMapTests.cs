using System.Security.Cryptography;
using AzMud.App.Mapping;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.Client.Threading;
using AzMud.Core.Model;
using AzMud.Mapper.Model;
using AzMud.Mapper.Tracking;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// Several sessions on one map file (<see cref="SharedMapRegistry"/>): one in-memory map, a tracker per session, edits
/// seen by every session's map panel, one writer at a time, the other sessions drawn and followed on the map (Select
/// tracking location, Set current location's drop-down, Track session window changes), and Follow mode never writing.
/// </summary>
public sealed class SharedMapTests
{
    private static SessionMapper Session(string name, SharedMapRegistry registry, MapperMode mode = MapperMode.Follow) =>
        new(new Profile { Name = name }, dispatcher: new ManualDispatcher()) { Registry = registry, AutoSaveInterval = TimeSpan.Zero, Mode = mode };

    private static MapperViewModel Panel(SessionMapper mapper, params SessionMapper[] all)
    {
        var vm = new MapperViewModel { SessionMappers = () => all };
        vm.Attach(mapper);
        return vm;
    }

    private static string Hash(string path)
    {
        using var s = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(s));
    }

    [AvaloniaFact]
    public void Two_sessions_on_one_map_file_see_each_others_edits_and_locations_in_their_map_panels()
    {
        using var dir = new TempDir();
        var path = dir.File("shared.dbm");
        LoopbackMud.CreateMap(path);
        var registry = new SharedMapRegistry();
        using var a = Session("Ann", registry);
        using var b = Session("Bob", registry);
        Assert.True(a.Open(path));
        Assert.True(b.Open(path));
        var panelA = Panel(a, a, b);
        var panelB = Panel(b, a, b);
        var db = a.Map!.Database;
        Assert.Same(db, b.Map!.Database);
        Assert.Same(db, panelB.View.Database);
        var square = db.RoomsByVnum(1001).Single().Id;
        var tavern = db.RoomsByVnum(1011).Single().Id;
        var market = db.RoomsByVnum(1004).Single().Id;
        a.Teleport(square);
        b.Teleport(tavern);
        a.Map.Locked = false; // Edit map on in Ann's session (Bob's switches on with Map mode below)

        // An edit in Ann's panel is in Bob's at once (his view redraws).
        var redraws = 0;
        panelB.View.Invalidated += (_, _) => redraws++;
        a.Map.Editor.SetProperty(db.GetRoom(square)!, nameof(MapRoom.Name), "Fountain Square");
        Assert.Equal("Fountain Square", panelB.View.Database!.GetRoom(square)!.Name);
        Assert.True(redraws > 0);

        // Bob maps a room; Ann's map has it.
        b.Mode = MapperMode.Map;
        b.Map.NotifyMove("n");
        b.Map.OnRoomInfo(new RoomObservation { Name = "Hayloft", Description = "Straw everywhere." });
        Assert.Contains(a.Map.Database.Rooms, r => r.Name == "Hayloft");
        var hayloft = b.Map.CurrentRoomId;

        // Each panel draws the other session as a location marker, which moves with it.
        panelA.RefreshTrackers();
        panelB.RefreshTrackers();
        Assert.Contains(panelA.View.Locations, m => m.Name == "Bob" && m.RoomId == hayloft);
        Assert.Contains(panelB.View.Locations, m => m.Name == "Ann" && m.RoomId == square);
        b.Teleport(market);
        Assert.Contains(panelA.View.Locations, m => m.Name == "Bob" && m.RoomId == market);
        Assert.Equal(square, panelA.View.CurrentRoomId); // Ann's own room is the panel's current room

        // Closing: one write, by the last session to let go.
        panelA.Attach(null);
        panelB.Attach(null);
        a.Close();
        Assert.Equal(0, registry.SaveCount(path));
        var saves = 0;
        registry.Saved += _ => saves++;
        b.Close();
        Assert.Equal(1, saves);
        var saved = MapDatabase.Load(path);
        Assert.Equal("Fountain Square", saved.GetRoom(square)!.Name);
        Assert.Contains(saved.Rooms, r => r.Name == "Hayloft");
    }

    [AvaloniaFact]
    public void Select_tracking_location_follows_another_session_on_the_map_until_this_one_is_chosen_again()
    {
        using var dir = new TempDir();
        var path = dir.File("follow.dbm");
        LoopbackMud.CreateMap(path);
        var registry = new SharedMapRegistry();
        using var a = Session("Ann", registry);
        using var b = Session("Bob", registry);
        a.Open(path);
        b.Open(path);
        var db = a.Map!.Database;
        int Key(int vnum) => db.RoomsByVnum(vnum).Single().Id;
        a.Teleport(Key(1001));
        b.Teleport(Key(1011));
        var panel = Panel(a, a, b);
        panel.RefreshTrackers();
        var bob = panel.Trackers.Single(t => t.Kind == MapTrackerKind.OtherSession);
        Assert.Same(b, bob.Session);

        // The status bar's Select tracking location: the view follows Bob (centred, kept in sight as he moves).
        panel.ShowTracker(bob);
        Assert.True(panel.IsViewingOtherSession);
        Assert.Same(b, panel.ViewedSession);
        Assert.Equal(Key(1011), panel.View.CurrentRoomId);
        Assert.True(panel.FollowCurrentRoom);
        Assert.StartsWith("Bob: ", panel.StatusText);
        b.Teleport(Key(1004));
        Assert.Equal(Key(1004), panel.View.CurrentRoomId);
        var marketRoom = db.GetRoom(Key(1004))!;
        Assert.Equal(new Avalonia.Point(marketRoom.X, marketRoom.Y), panel.View.Center);
        // Ann is drawn as a marker now; walking is still hers.
        Assert.Contains(panel.View.Locations, m => m.Name == "Ann" && m.RoomId == Key(1001));
        Assert.Equal(Key(1001), a.Map.CurrentRoomId);

        // Bob lets go of the map: the view follows Ann again.
        b.Close();
        Assert.False(panel.IsViewingOtherSession);
        Assert.Equal(Key(1001), panel.View.CurrentRoomId);
        Assert.DoesNotContain(panel.Trackers, t => t.Kind == MapTrackerKind.OtherSession);
        b.Open(path);
        panel.RefreshTrackers();
        panel.ShowTracker(panel.Trackers.Single(t => t.Kind == MapTrackerKind.OtherSession));
        Assert.True(panel.IsViewingOtherSession);

        // Choosing this session again.
        panel.ShowTracker(panel.Trackers[0]);
        Assert.False(panel.IsViewingOtherSession);
        Assert.Equal(Key(1001), panel.View.CurrentRoomId);
        Assert.DoesNotContain(panel.View.Locations, m => m.Name == "Ann");

        // Set current location's drop-down chooses Bob as the tracked location without scrolling away from the room selected.
        panel.View.Select(Key(1012));
        panel.View.CenterOnRoom(Key(1012));
        var center = panel.View.Center;
        panel.SelectTrackerCommand.Execute(panel.Trackers.Single(t => t.Kind == MapTrackerKind.OtherSession));
        Assert.Same(b, panel.ViewedSession);
        Assert.Equal(center, panel.View.Center);
        Assert.True(panel.MoveTrackerToSelectedRoom());
        Assert.Equal(Key(1012), b.Map!.CurrentRoomId);
        Assert.Equal(Key(1012), panel.View.CurrentRoomId);
        panel.Attach(null);
        a.Close(save: false);
        b.Close(save: false);
    }

    [AvaloniaFact]
    public void Track_session_window_changes_follows_the_active_session_on_the_same_map()
    {
        using var dir = new TempDir();
        var path = dir.File("track.dbm");
        LoopbackMud.CreateMap(path);
        var other = dir.File("other.dbm");
        LoopbackMud.CreateMap(other);
        var registry = new SharedMapRegistry();
        using var a = Session("Ann", registry);
        using var b = Session("Bob", registry);
        using var c = Session("Cy", registry);
        a.Open(path);
        b.Open(path);
        c.Open(other);
        int Key(int vnum) => a.Map!.Database.RoomsByVnum(vnum).Single().Id;
        a.Teleport(Key(1001));
        b.Teleport(Key(1009));
        SessionMapper active = a;
        var panel = Panel(a, a, b, c);
        panel.ActiveSessionMapper = () => active;
        Assert.True(a.Map!.Preferences.TrackWindow); // cMUD's default

        active = b;
        panel.OnActiveSessionChanged();
        Assert.Same(b, panel.ViewedSession);
        Assert.Equal(Key(1009), panel.View.CurrentRoomId);
        Assert.Equal(MapTrackerKind.OtherSession, panel.SelectedTracker!.Kind);
        active = c; // another map: the view stays on Bob
        panel.OnActiveSessionChanged();
        Assert.Same(b, panel.ViewedSession);
        active = a;
        panel.OnActiveSessionChanged();
        Assert.Null(panel.ViewedSession);
        Assert.Equal(Key(1001), panel.View.CurrentRoomId);

        // Switched off in Map Preferences (the map's .ini): every session on the map has it off, and the view stays.
        var prefs = a.Map.Preferences.Clone();
        prefs.TrackWindow = false;
        a.Map.SavePreferences(prefs);
        Assert.False(b.Map!.Preferences.TrackWindow); // handed to the other session on the map
        Assert.True(c.Map!.Preferences.TrackWindow); // not to a session on another map
        Assert.Contains("TrackWindow=0", File.ReadAllText(Path.ChangeExtension(path, ".ini")));
        active = b;
        panel.OnActiveSessionChanged();
        Assert.Null(panel.ViewedSession);
        panel.Attach(null);
        a.Close(save: false);
        b.Close(save: false);
        c.Close(save: false);
    }

    [AvaloniaFact]
    public async Task The_session_tab_tells_its_map_panel_which_session_is_active()
    {
        await using var h = await LoopbackHarness.StartAsync();
        Assert.Same(h.Mapper, h.MapperView.ActiveSessionMapper!());
    }

    [Fact]
    public async Task Saves_from_two_sessions_never_overlap_one_writer_at_a_time()
    {
        using var dir = new TempDir();
        var path = dir.File("writers.dbm");
        LoopbackMud.CreateMap(path);
        var registry = new SharedMapRegistry();
        using var a = Session("Ann", registry, MapperMode.Map);
        using var b = Session("Bob", registry, MapperMode.Map);
        a.Open(path);
        b.Open(path);
        int writing = 0, most = 0;
        registry.Writing += _ =>
        {
            var now = Interlocked.Increment(ref writing);
            InterlockedMax(ref most, now);
            Thread.Sleep(15); // long enough for a second writer to collide, were there one
            Interlocked.Decrement(ref writing);
        };
        var room = a.Map!.Database.Rooms.First();
        for (var i = 0; i < 8; i++)
        {
            (i % 2 == 0 ? a : b).Map!.SetRoomProperty(room.Id, "note", "edit " + i);
            var saves = registry.SaveCount(path);
            using var go = new ManualResetEventSlim();
            var both = new[] { a, b }.Select(s => Task.Run(() => { go.Wait(); return s.Save(); })).ToList();
            go.Set();
            Assert.All(await Task.WhenAll(both), Assert.True);
            Assert.Equal(saves + 1, registry.SaveCount(path)); // one of them wrote; the other had nothing left to write
        }
        Assert.Equal(1, most);
        Assert.Equal("edit 7", MapDatabase.Load(path).GetRoom(room.Id)!.NoteText);
        a.Close();
        b.Close();
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int seen;
        while ((seen = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, seen) != seen) { }
    }

    [Fact]
    public void Follow_mode_sessions_on_a_shared_map_never_write_it()
    {
        using var dir = new TempDir();
        var path = dir.File("follow-only.dbm");
        LoopbackMud.CreateMap(path);
        var hash = Hash(path);
        var written = File.GetLastWriteTimeUtc(path);
        var registry = new SharedMapRegistry();
        var saves = 0;
        registry.Writing += _ => saves++;
        using var a = Session("Ann", registry);
        using var b = Session("Bob", registry);
        a.Open(path);
        b.Open(path);
        var db = a.Map!.Database;
        var changes = 0;
        db.Changed += (_, _) => changes++;
        int Key(int vnum) => db.RoomsByVnum(vnum).Single().Id;
        a.Teleport(Key(1001));
        b.Teleport(Key(1001));

        // Known rooms, a room the map does not have, a move with no link; GMCP-style room numbers too.
        foreach (var (who, move, name, vnum) in new (SessionMapper Who, string Move, string Name, int? Vnum)[]
                 {
                     (a, "e", "Market Street", 1004), (a, "n", "Library", 1012), (a, "n", "Rooftops", null),
                     (b, "w", "Tavern Lane", 1010), (b, "w", "The Prancing Pony", 1011), (b, "s", "A Cellar Not On The Map", 2001),
                 })
        {
            who.Map!.NotifyMove(move);
            who.Map!.OnRoomInfo(new RoomObservation { Name = name, Vnum = vnum });
        }
        Assert.Equal(Key(1012), a.Map.CurrentRoomId);
        Assert.Equal(Key(1011), b.Map!.CurrentRoomId);
        Assert.Equal(0, changes);
        Assert.False(db.HasChanges);
        Assert.True(a.Save());
        Assert.True(b.Save());
        a.Close();
        b.Close();
        Assert.Equal(0, saves);
        Assert.Equal(hash, Hash(path));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void A_follow_mode_session_adds_nothing_to_a_map_another_session_is_mapping()
    {
        using var dir = new TempDir();
        var path = dir.File("mixed.dbm");
        LoopbackMud.CreateMap(path);
        var registry = new SharedMapRegistry();
        using var follower = Session("Ann", registry);
        using var mapper = Session("Bob", registry, MapperMode.Map);
        follower.Open(path);
        mapper.Open(path);
        var db = follower.Map!.Database;
        int Key(int vnum) => db.RoomsByVnum(vnum).Single().Id;
        follower.Teleport(Key(1003));
        mapper.Teleport(Key(1003));
        mapper.Map!.NotifyMove("n");
        mapper.Map.OnRoomInfo(new RoomObservation { Name = "Bell Tower", Exits = [new ObservedExit("south", null, false)] });
        var tower = mapper.Map.CurrentRoomId;
        Assert.True(db.HasChanges);

        var changes = 0;
        db.Changed += (_, _) => changes++;
        follower.Map.NotifyMove("n");
        follower.Map.OnRoomInfo(new RoomObservation { Name = "Bell Tower" });
        follower.Map.NotifyMove("u");
        follower.Map.OnRoomInfo(new RoomObservation { Name = "Belfry Not Mapped Yet" });
        Assert.Equal(tower, follower.Map.CurrentRoomId);
        Assert.Equal(0, changes);

        var writes = 0;
        registry.Writing += _ => writes++;
        follower.Close();
        mapper.Close();
        Assert.Equal(1, writes); // Bob's room, written once
        Assert.Contains(MapDatabase.Load(path).Rooms, r => r.Name == "Bell Tower");
        Assert.DoesNotContain(MapDatabase.Load(path).Rooms, r => r.Name == "Belfry Not Mapped Yet");
    }
}
