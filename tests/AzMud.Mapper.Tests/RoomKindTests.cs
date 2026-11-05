using AzMud.Core.Mapping;
using AzMud.Core.Scripting;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.ZScript;

namespace AzMud.Mapper.Tests;

/// <summary>
/// The map's room types (<c>KindTbl</c>): adding, renumbering and removing them (with their rooms), and the zScript
/// commands and functions that do it (<c>#ROOMKIND</c>, <c>#UNROOMKIND</c>, <c>%roomkinds</c>, <c>%roomkindname</c>…).
/// </summary>
public sealed class RoomKindTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    private MapRoom Room(int id) => _map.Database.GetRoom(id)!;

    [Fact]
    public void Types_are_added_renumbered_with_their_rooms_and_removed_each_as_one_undo_step()
    {
        var editor = _map.Editor;
        var shop = editor.AddRoomKind("shop", 64);
        Assert.Equal(64, shop.Id);
        Assert.Throws<ArgumentException>(() => editor.AddRoomKind("again", 64));
        Assert.Throws<ArgumentException>(() => editor.AddRoomKind("zero", 0));
        editor.SetRoomKind(1, 64);
        editor.SetRoomKind(2, 64);

        Assert.True(editor.RenumberRoomKind(64, 70));
        Assert.Null(_map.Database.RoomKinds.Get(64));
        Assert.Equal("shop", _map.Database.RoomKinds.Get(70)!.Name);
        Assert.Equal(70, Room(1).KindId);
        Assert.Equal(70, Room(2).KindId);
        editor.Undo(); // one step
        Assert.Equal("shop", _map.Database.RoomKinds.Get(64)!.Name);
        Assert.Null(_map.Database.RoomKinds.Get(70));
        Assert.Equal(64, Room(1).KindId);

        Assert.False(editor.RenumberRoomKind(64, 0));
        Assert.False(editor.RenumberRoomKind(0, 5));
        Assert.True(editor.RemoveRoomKind(64));
        Assert.Null(_map.Database.RoomKinds.Get(64));
        Assert.Equal(0, Room(1).KindId);
        editor.Undo();
        Assert.Equal(64, Room(1).KindId);
        Assert.False(editor.RemoveRoomKind(0));
    }

    [Fact]
    public void Scripts_list_add_change_and_remove_types()
    {
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new ZScriptEngine();
        engine.Initialize(host);
        void Run(string script) => engine.Execute(script, new ScriptContext());
        string Eval(string expression) => engine.EvaluateExpression(expression).AsString();

        Run("#ROOMKIND shop red 64;#ROOMKIND clanexit");
        Assert.Equal("shop", Eval("%roomkindname(64)"));
        Assert.Equal("64", Eval("%roomkindnum(shop)"));
        Assert.Equal(new CmudColor(0x0000FF).Value.ToString(), Eval("%roomkindcolor(shop)")); // red, BGR
        Assert.Equal("shop", Eval("%db(%roomkinds(), 64)"));
        var clanexit = _map.ResolveRoomKind("clanexit");
        Assert.True(clanexit > 0);

        Run("#CALL %roomkindname(64, store);#CALL %roomkinddesc(store, \"buys and sells\")");
        Assert.Equal("store", _map.Database.RoomKinds.Get(64)!.Name);
        Assert.Equal("buys and sells", Eval("%roomkinddesc(64)"));
        Run("#CALL %roomkind(1, store)"); // a room's type by its name
        Assert.Equal(64, Room(1).KindId);
        Assert.Equal("64", Eval($"%roomkindnum(store, {clanexit})")); // clanexit's number: refused, still 64
        Assert.Equal("70", Eval("%roomkindnum(store, 70)")); // renumbered, its room with it
        Assert.Equal(70, Room(1).KindId);
        Run("#ROOMKIND store blue 71"); // an existing type: its colour, and a new number
        Assert.Equal(71, Room(1).KindId);
        Assert.Equal(new CmudColor(0xFF0000).Value, _map.Database.RoomKinds.Get(71)!.Color.Value);

        Run("#UNROOMKIND 71;#UNROOMKIND clanexit");
        Assert.Equal(0, Room(1).KindId);
        Assert.Equal("-1", Eval("%roomkindnum(store)"));
        Assert.Equal(-1, _map.ResolveRoomKind("clanexit"));
        Assert.Empty(host.Errors);

        Run("#ROOMKIND");
        Assert.Contains(host.Echoes, e => e.StartsWith("0: ", StringComparison.Ordinal));
    }

    [Fact]
    public void Changing_types_needs_Edit_map_reading_them_does_not()
    {
        _map.EnforceLock = true;
        _map.Locked = true;
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new ZScriptEngine();
        engine.Initialize(host);
        engine.Execute("#ROOMKIND shop red 64", new ScriptContext());
        Assert.Null(_map.Database.RoomKinds.Get(64));
        Assert.NotEmpty(engine.EvaluateExpression("%roomkinds()").AsString());
        _map.Locked = false;
        engine.Execute("#ROOMKIND shop red 64", new ScriptContext());
        Assert.Equal("shop", _map.Database.RoomKinds.Get(64)!.Name);
    }

    /// <summary>The user's Mapper package's onRoomInfo event (October 2026): GMCP's terrain sets the room's type by name.</summary>
    private const string OnRoomInfo = """
        #if (%maplocked() == 0 && %roomnum() == $RoomInfo.num && $RoomInfo.terrain != "") {
          // GMCP's terrain is the room's type, by name: a terrain the map has no type for yet becomes one.
          #if (%roomkindnum($RoomInfo.terrain) < 0) {#roomkind $RoomInfo.terrain}
          #if (%roomkindname(%roomtype($RoomKey)) != $RoomInfo.terrain) {#call %roomtype($RoomKey, $RoomInfo.terrain)}
        }
        """;

    [Fact]
    public void The_users_onRoomInfo_sets_the_type_by_terrain_name_and_adds_new_terrains()
    {
        _map.Editor.AddRoomKind("shop", 64);
        _map.Editor.AddRoomKind("inside", 66);
        _map.SetCurrentRoom(1); // vnum 101
        var host = new ZScriptMapperTests.ScriptHost(_map);
        var engine = new ZScriptEngine();
        engine.Initialize(host);
        void Visit(string terrain) =>
            engine.Execute($"$RoomKey = 1\n$RoomInfo = %addkey(\"\", num, 101, terrain, {terrain})\n" + OnRoomInfo, new ScriptContext());

        _map.Locked = false; // Edit map on (the script only types rooms then)
        Visit("inside");
        Assert.Equal(66, Room(1).KindId);
        Assert.False(Room(1).ForceEntry); // cMUD's %roomkind(,66) made it Force Entry + field
        Visit("shop");
        Assert.Equal(64, Room(1).KindId);
        var changes = 0;
        _map.Database.Changed += (_, _) => changes++;
        Visit("shop"); // nothing to change: nothing written
        Assert.Equal(0, changes);

        Visit("lavafield"); // a terrain the map has no type for: added, then set
        var lava = _map.ResolveRoomKind("lavafield");
        Assert.True(lava > 66);
        Assert.Equal(lava, Room(1).KindId);
        Assert.Empty(host.Errors);

        // Edit map off: nothing changes, and nothing complains.
        _map.EnforceLock = true;
        _map.Locked = true;
        Visit("inside");
        Assert.Equal(lava, Room(1).KindId);
        Assert.Empty(host.Errors);
    }
}
