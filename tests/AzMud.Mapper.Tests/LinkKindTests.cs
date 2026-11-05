using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Services;

namespace AzMud.Mapper.Tests;

/// <summary>Custom exit types (<c>ExitKindTbl</c>): added, removed, saved, and the Door / Locked Door kinds whose scripts are the door strings.</summary>
public sealed class LinkKindTests
{
    [Fact]
    public void The_door_kinds_are_the_first_door_and_locked_door_kinds()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        Assert.Equal(1, db.DoorKind(locked: false)!.Id);
        Assert.Equal(2, db.DoorKind(locked: true)!.Id);
        Assert.Equal("unlock %1;open %1", db.DoorKind(locked: true)!.Script);
        Assert.Equal(2, db.LinksOfKind(1)); // the gate between rooms 5 and 6, both halves
    }

    [Fact]
    public void A_kind_is_added_saved_and_removed_its_links_becoming_normal_exits()
    {
        var path = TestMaps.Grid();
        var map = new MapService(MapDatabase.Load(path), DirectionTable.English);
        var road = map.Editor.AddExitKind("Road");
        map.Editor.SetProperty(road, nameof(MapExitKind.Style), 1);
        map.Editor.SetProperty(road, nameof(MapExitKind.Color), new CmudColor(0x0000FF));
        var link = map.Database.FindExit(1, MapDir.East)!;
        map.Editor.SetProperty(link, nameof(MapExit.KindId), road.Id);
        Assert.True(road.Id > 2);
        map.Save();

        var reloaded = MapDatabase.Load(path);
        var saved = reloaded.ExitKinds.Get(road.Id)!;
        Assert.Equal("Road", saved.Name);
        Assert.Equal(1, saved.Style);
        Assert.Equal(road.Id, reloaded.FindExit(1, MapDir.East)!.KindId);

        // Removed: its links are normal exits again; undo brings both back.
        Assert.True(map.Editor.RemoveExitKind(road.Id));
        Assert.Null(map.Database.ExitKinds.Get(road.Id));
        Assert.Equal(0, link.KindId);
        Assert.Equal("Remove link kind", map.Editor.UndoDescription);
        map.Editor.Undo();
        Assert.NotNull(map.Database.ExitKinds.Get(road.Id));
        Assert.Equal(road.Id, link.KindId);
        Assert.False(map.Editor.RemoveExitKind(0)); // Normal Exit stays
    }

    [Fact]
    public void A_custom_door_kind_opens_its_doors_with_its_own_script_while_walking()
    {
        var map = new MapService(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);
        var portcullis = map.Editor.AddExitKind("Portcullis", MapExitKind.DoorFlag, "raise %2");
        var gate = map.Database.FindExit(5, MapDir.East)!;
        map.Editor.SetProperty(gate, nameof(MapExit.KindId), portcullis.Id);
        var path = map.PathFinder.FindPath(4, 6, map.PathOptions with { SendDoorCommands = true })!;
        Assert.Contains("raise gate", path.Commands);
    }
}
