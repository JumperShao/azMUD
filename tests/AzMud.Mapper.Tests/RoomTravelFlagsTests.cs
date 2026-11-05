using AzMud.Mapper.Directions;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;

namespace AzMud.Mapper.Tests;

/// <summary>
/// No Portal / No Recall rooms (words in <c>UserStr</c>, <c>%roomflags</c>) and portal types (a bit in
/// <c>PortalTbl.Flags</c>, or the command <c>recall</c>/<c>home</c>): reading and writing them, storing them, and the
/// paths found with them.
/// </summary>
public sealed class RoomTravelFlagsTests
{
    // ------------------------------------------------------------------ room flags

    [Theory]
    [InlineData("NoPortal", true, false)]
    [InlineData("noportal", true, false)]
    [InlineData("NoPortal(home)", true, false)]
    [InlineData("NoPortal(ERROR)", true, false)]
    [InlineData("NoPort(run 3n)", true, false)] // the 2021 map's older form, a space inside the brackets
    [InlineData("ImmortalHomes NoPortal(home)", true, false)]
    [InlineData("NoRecall", false, true)]
    [InlineData("NORECALL(home)", false, true)]
    [InlineData("norecall,noportal", true, true)] // a GMCP flag list
    [InlineData("safe; NoRecall; NoPortal", true, true)]
    [InlineData("NoPortalX", false, false)]
    [InlineData("MyNoPortal NoRecalls", false, false)]
    [InlineData("NoPortal(home)x", false, false)]
    [InlineData("NoPort", true, false)]
    [InlineData("ImmortalHomes", false, false)]
    [InlineData("", false, false)]
    public void Flags_are_whole_words_of_the_user_string(string flags, bool noPortal, bool noRecall)
    {
        Assert.Equal(noPortal, RoomTravelFlags.IsNoPortal(flags));
        Assert.Equal(noRecall, RoomTravelFlags.IsNoRecall(flags));
        var room = new MapRoom { UserString = flags };
        Assert.Equal(noPortal, room.IsNoPortal);
        Assert.Equal(noRecall, room.IsNoRecall);
    }

    [Theory]
    [InlineData("", "NoPortal")]
    [InlineData("ImmortalHomes", "ImmortalHomes NoPortal")]
    [InlineData("ImmortalHomes ", "ImmortalHomes NoPortal")]
    [InlineData("a,", "a,NoPortal")]
    [InlineData("NoPortal(home)", "NoPortal(home)")] // already set: unchanged
    [InlineData("noportal", "noportal")]
    public void Setting_No_Portal_appends_the_word_and_keeps_the_rest(string before, string after) =>
        Assert.Equal(after, RoomTravelFlags.SetNoPortal(before, true));

    [Theory]
    [InlineData("NoPortal", "")]
    [InlineData("ImmortalHomes NoPortal", "ImmortalHomes")]
    [InlineData("NoPortal ImmortalHomes", "ImmortalHomes")]
    [InlineData("A NoPortal(home) B", "A B")]
    [InlineData("NoPort(run 3n) NoRecall", "NoRecall")]
    [InlineData("x,noportal", "x")]
    [InlineData("NoPortal NoPortal(home) Keep", "Keep")]
    [InlineData("NoPortalX", "NoPortalX")]
    [InlineData("", "")]
    public void Clearing_No_Portal_removes_every_form_of_it_and_nothing_else(string before, string after) =>
        Assert.Equal(after, RoomTravelFlags.SetNoPortal(before, false));

    [Fact]
    public void No_Recall_is_set_and_cleared_alongside_other_words()
    {
        Assert.Equal("NoPortal NoRecall", RoomTravelFlags.SetNoRecall("NoPortal", true));
        Assert.Equal("NoPortal", RoomTravelFlags.SetNoRecall("NoPortal NoRecall(ERROR)", false));
        Assert.Equal(["NoRecall(ERROR)"], RoomTravelFlags.BracketedTokens("NoPortal NoRecall(ERROR)", recall: true));
        Assert.Equal(["NoPortal(home)", "NoPort(run 3n)"], RoomTravelFlags.BracketedTokens("NoPortal(home) NoPort(run 3n) NoPortal", recall: false));
        Assert.Empty(RoomTravelFlags.BracketedTokens("NoPortal", recall: false));
    }

    // ------------------------------------------------------------------ portal types

    [Theory]
    [InlineData("recall", 0, PortalType.Recall)]
    [InlineData(" Home ", 0, PortalType.Recall)]
    [InlineData("HOME", 0, PortalType.Recall)]
    [InlineData("port aylor", 0, PortalType.Portal)]
    [InlineData("recall 2", 0, PortalType.Portal)]
    [InlineData("port aylor", MapPortal.RecallTypeFlag, PortalType.Recall)]
    [InlineData("home", MapPortal.PortalTypeFlag, PortalType.Portal)]
    [InlineData("home", MapPortal.RecallTypeFlag | MapPortal.PortalTypeFlag, PortalType.Recall)]
    public void A_portals_type_is_its_flag_bit_else_its_command(string command, int flags, PortalType type) =>
        Assert.Equal(type, new MapPortal { Command = command, Flags = flags }.PortalType);

    [Fact]
    public void Setting_a_type_keeps_the_other_flag_bits()
    {
        Assert.Equal(MapPortal.RecallTypeFlag | 5, MapPortal.WithType(5, PortalType.Recall, "port aylor"));
        Assert.Equal(5, MapPortal.WithType(MapPortal.RecallTypeFlag | 5, PortalType.Portal, "port aylor"));
        // A "home" portal made a portal needs the bit that overrides its command.
        Assert.Equal(MapPortal.PortalTypeFlag | 5, MapPortal.WithType(MapPortal.RecallTypeFlag | 5, PortalType.Portal, "home"));
        Assert.Equal(MapPortal.RecallTypeFlag, MapPortal.WithType(MapPortal.PortalTypeFlag, PortalType.Recall, "home"));
    }

    [Fact]
    public void Portal_flags_and_room_flags_round_trip_through_the_cmud_file()
    {
        var path = TestMaps.Grid();
        var db = MapDatabase.Load(path);
        db.CreatePortal("port nine", 9, cost: 1).Flags = MapPortal.RecallTypeFlag | 0x4; // 0x4: a bit azMUD does not know
        db.CreatePortal("recall", 1, cost: 50);
        db.GetRoom(1)!.UserString = RoomTravelFlags.SetNoRecall("ImmortalHomes NoPortal(home)", true);
        db.Save();
        Assert.Equal((long)(MapPortal.RecallTypeFlag | 0x4), TestMaps.Scalar(path, "SELECT Flags FROM PortalTbl WHERE Name='port nine'"));
        Assert.Equal(0L, TestMaps.Scalar(path, "SELECT Flags FROM PortalTbl WHERE Name='recall'")); // as cMUD writes it
        Assert.Equal("ImmortalHomes NoPortal(home) NoRecall", TestMaps.Scalar(path, "SELECT UserStr FROM ObjectTbl WHERE ObjId=1"));

        var loaded = MapDatabase.Load(path);
        var port = loaded.Portals.Single(p => p.Command == "port nine");
        Assert.Equal(PortalType.Recall, port.PortalType);
        Assert.Equal(MapPortal.RecallTypeFlag | 0x4, port.Flags);
        Assert.Equal(PortalType.Recall, loaded.Portals.Single(p => p.Command == "recall").PortalType);
        Assert.True(loaded.GetRoom(1)!.IsNoPortal);
        Assert.True(loaded.GetRoom(1)!.IsNoRecall);
    }

    // ------------------------------------------------------------------ paths

    // The grid map: 1-2-3 / 4-5-6 / 7-8-9 (8 is Do Not Enter), columns 1-4-7, 2-5, 3-6-9; 6 leads one way to 10 (no exits).
    private readonly MapDatabase _db = MapDatabase.Load(TestMaps.Grid());

    private PathFinder Finder => new(_db, DirectionTable.English);

    [Fact]
    public void A_No_Portal_start_walks_to_a_room_it_may_portal_from()
    {
        _db.CreatePortal("port nine", 9, cost: 1);
        _db.GetRoom(4)!.UserString = "NoPortal"; // so that east is the one way out
        Assert.Equal(["port nine"], Finder.FindPath(1, 9)!.Commands); // 2, against 4 walking
        _db.GetRoom(1)!.UserString = "ImmortalHomes NoPortal(home)";
        var p = Finder.FindPath(1, 9)!;
        Assert.Equal(["e", "port nine"], p.Commands); // 1 + 2, against 4 walking
        Assert.Equal(3, p.Cost);
        // No Recall does not block a portal.
        _db.GetRoom(1)!.UserString = "NoRecall";
        Assert.Equal(["port nine"], Finder.FindPath(1, 9)!.Commands);
    }

    [Fact]
    public void A_dear_recall_is_taken_only_when_it_saves_more_than_it_costs()
    {
        // Recall costs half the player's moves: a high cost keeps it for the long trips.
        _db.CreatePortal("recall", 1, cost: 50);
        Assert.Equal(["recall", "e", "e"], Finder.FindPath(10, 3)!.Commands); // the tower's only way out
        var walk = Finder.FindPath(9, 1)!;
        Assert.DoesNotContain("recall", walk.Commands); // 4 walking, against 51
        Assert.Equal(4, walk.Cost);
        // From a No Recall room there is no way out of the tower; a No Portal room still recalls.
        _db.GetRoom(10)!.UserString = "NoPortal";
        Assert.Equal(["recall", "e", "e"], Finder.FindPath(10, 3)!.Commands);
        _db.GetRoom(10)!.UserString = "NoPortal NoRecall";
        Assert.Null(Finder.FindPath(10, 3));
    }

    [Fact]
    public void Home_is_a_cheap_recall()
    {
        _db.CreatePortal("home", 7, cost: 1);
        _db.GetRoom(6)!.UserString = "NoPortal NoRecall"; // so that west is the one way out
        Assert.Equal(["home"], Finder.FindPath(3, 7)!.Commands);
        _db.GetRoom(3)!.UserString = "NoRecall";
        Assert.Equal(["w", "home"], Finder.FindPath(3, 7)!.Commands);
        _db.GetRoom(3)!.UserString = "NoPortal"; // home is a recall: No Portal does not stop it
        Assert.Equal(["home"], Finder.FindPath(3, 7)!.Commands);
        // Made a portal (its type bit), No Portal stops it.
        var home = _db.Portals.Single();
        home.Flags = MapPortal.WithType(home.Flags, PortalType.Portal, home.Command);
        Assert.Equal(["w", "home"], Finder.FindPath(3, 7)!.Commands);
    }

    [Fact]
    public void Toggling_a_rooms_flags_updates_the_path_graph_in_place()
    {
        _db.CreatePortal("port nine", 9, cost: 1);
        var editor = new MapEditor(_db);
        var finder = Finder;
        _db.GetRoom(4)!.UserString = "NoPortal"; // so that east is the one way out
        Assert.Equal(["port nine"], finder.FindPath(1, 9)!.Commands);
        var revision = _db.GraphRevision;
        editor.SetProperty(_db.GetRoom(1)!, nameof(MapRoom.UserString), RoomTravelFlags.SetNoPortal("", true));
        Assert.True(_db.GraphRevision > revision);
        Assert.Equal(["e", "port nine"], finder.FindPath(1, 9)!.Commands);
        Assert.True(finder.GetGraph().Updated);
        editor.Undo();
        Assert.Equal(["port nine"], finder.FindPath(1, 9)!.Commands);
        Assert.True(finder.GetGraph().Updated);
    }
}
