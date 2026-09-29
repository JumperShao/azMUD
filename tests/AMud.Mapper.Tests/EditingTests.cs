using AMud.Mapper.Editing;
using AMud.Mapper.Model;

namespace AMud.Mapper.Tests;

public sealed class EditingTests
{
    private readonly MapDatabase _db = MapDatabase.Load(TestMaps.Grid());
    private MapEditor Editor => _editor ??= new MapEditor(_db);
    private MapEditor? _editor;

    [Fact]
    public void Add_room_and_undo_redo()
    {
        var room = Editor.AddRoom(1, 960, 0, 0, "Far East");
        Assert.NotNull(_db.GetRoom(room.Id));
        Assert.Equal(room.Id, room.Vnum);
        Assert.True(Editor.CanUndo);
        Editor.Undo();
        Assert.Null(_db.GetRoom(room.Id));
        Editor.Redo();
        Assert.Equal("Far East", _db.GetRoom(room.Id)!.Name);
    }

    [Fact]
    public void Delete_room_turns_inbound_links_into_stubs_and_undo_restores_everything()
    {
        var before = _db.ExitsFrom(2).Select(e => (e.Id, e.ToId, e.ReverseId)).ToList();
        var noteCount = _db.Notes.Count;
        Editor.DeleteRoom(5);
        Assert.Null(_db.GetRoom(5));
        Assert.Empty(_db.ExitsFrom(5));
        var southOf2 = _db.ExitsFrom(2).Single(e => e.Direction == MapDir.South);
        Assert.True(southOf2.IsStub);
        Assert.Equal(2, southOf2.ToId);
        Assert.Equal(noteCount - 1, _db.Notes.Count);

        Editor.Undo();
        var room = _db.GetRoom(5)!;
        Assert.Equal("Room 5", room.Name);
        Assert.Equal("A shopkeeper\r\nA cat", room.NoteText);
        Assert.Equal(before, _db.ExitsFrom(2).Select(e => (e.Id, e.ToId, e.ReverseId)).ToList());
        Assert.Equal(3, _db.ExitsFrom(5).Count);
        Assert.False(Editor.CanUndo);
    }

    [Fact]
    public void Move_rooms_and_undo()
    {
        Editor.MoveRooms([1, 2], 0, -240, 1);
        Assert.Equal((0, -240, 1), (_db.GetRoom(1)!.X, _db.GetRoom(1)!.Y, _db.GetRoom(1)!.Z));
        Assert.Equal(-240, _db.GetRoom(2)!.Y);
        Editor.Undo();
        Assert.Equal((0, 0, 0), (_db.GetRoom(1)!.X, _db.GetRoom(1)!.Y, _db.GetRoom(1)!.Z));
    }

    [Fact]
    public void Link_and_unlink_rooms()
    {
        var (fwd, back) = Editor.LinkRooms(1, MapDir.SouthEast, 5);
        Assert.Equal(5, fwd.ToId);
        Assert.Equal(MapDir.NorthWest, fwd.ArrivalDirection);
        Assert.NotNull(back);
        Assert.Equal(back!.Id, fwd.ReverseId);
        Assert.Equal(fwd.Id, back.ReverseId);
        Assert.Equal(MapDir.NorthWest, back.Direction);

        Editor.Unlink(fwd.Id);
        Assert.Null(_db.Exits.Get(fwd.Id));
        Assert.Null(_db.Exits.Get(back.Id));
        Editor.Undo();
        Assert.NotNull(_db.Exits.Get(fwd.Id));
        Assert.NotNull(_db.Exits.Get(back.Id));
    }

    [Fact]
    public void Linking_a_stub_direction_reuses_the_stub()
    {
        var stub = _db.ExitsFrom(3).Single(e => e.IsStub);
        var target = Editor.AddRoom(1, 480, -240, 0, "North");
        var (fwd, _) = Editor.LinkRooms(3, MapDir.North, target.Id);
        Assert.Equal(stub.Id, fwd.Id);
        Assert.False(fwd.IsStub);
    }

    [Fact]
    public void One_way_and_doors()
    {
        var e = _db.ExitsFrom(1).Single(x => x.Direction == MapDir.East);
        var reverseId = e.ReverseId;
        Editor.MakeOneWay(e.Id);
        Assert.True(e.IsOneWay);
        Assert.Null(_db.Exits.Get(reverseId));
        Editor.SetDoor(e.Id, 2, "portcullis");
        Assert.True(e.Kind!.IsLocked);
        Assert.Equal("portcullis", e.DoorName);
        Editor.Undo();
        Editor.Undo();
        Assert.False(e.IsOneWay);
        Assert.Equal(0, e.KindId);
    }

    [Fact]
    public void Set_properties_colour_kind_and_notes()
    {
        Editor.SetRoomColor(1, CmudColor.FromRgb(255, 0, 0));
        Assert.Equal(255, _db.GetRoom(1)!.Color.Value);
        Editor.SetProperty(_db.GetRoom(1)!, nameof(MapRoom.Name), "Renamed");
        Editor.SetRoomNote(1, "first note");
        Assert.Equal("first note", _db.GetRoom(1)!.NoteText);
        Editor.SetRoomNote(5, "replaced");
        Assert.Equal("replaced", _db.GetRoom(5)!.NoteText);
        Editor.SetRoomNote(5, "");
        Assert.Equal("", _db.GetRoom(5)!.NoteText);

        while (Editor.CanUndo) Editor.Undo();
        Assert.Equal("Room 1", _db.GetRoom(1)!.Name);
        Assert.True(_db.GetRoom(1)!.Color.IsNone);
        Assert.Equal("", _db.GetRoom(1)!.NoteText);
        Assert.Equal("A shopkeeper\r\nA cat", _db.GetRoom(5)!.NoteText);
    }

    [Fact]
    public void Move_rooms_to_zone_marks_zone_links()
    {
        var zone = Editor.AddZone("Annex");
        Editor.MoveRoomsToZone([3], zone.Id);
        Assert.Equal(zone.Id, _db.GetRoom(3)!.ZoneId);
        Assert.Contains(_db.GetRoom(3)!, _db.RoomsInZone(zone.Id));
        Assert.DoesNotContain(_db.GetRoom(3)!, _db.RoomsInZone(1));
        var toThree = _db.ExitsFrom(2).Single(e => e.ToId == 3);
        Assert.True(toThree.Flags.HasFlag(ExitFlags.ZoneStub));
        Editor.Undo();
        Assert.Equal(1, _db.GetRoom(3)!.ZoneId);
        Assert.False(toThree.Flags.HasFlag(ExitFlags.ZoneStub));
    }

    [Fact]
    public void Groups_merge_into_one_undo_step_and_changes_are_saved()
    {
        var path = TestMaps.Grid();
        var db = MapDatabase.Load(path);
        var ed = new MapEditor(db);
        int id;
        using (ed.Group("Build"))
        {
            id = ed.AddRoom(1, 0, 720, 0, "South Gate").Id;
            ed.LinkRooms(7, MapDir.South, id);
            ed.AddLabel(1, 0, 800, 0, "Gate");
        }
        Assert.Equal("Build", ed.UndoDescription);
        db.Save();
        Assert.Equal("South Gate", TestMaps.Scalar(path, $"SELECT Name FROM ObjectTbl WHERE ObjId={id}"));
        ed.Undo();
        Assert.Equal(1, ed.RedoDescription is null ? 0 : 1);
        db.Save();
        Assert.Equal(0L, TestMaps.Scalar(path, $"SELECT count(*) FROM ObjectTbl WHERE ObjId={id}"));
        Assert.Equal(1L, TestMaps.Scalar(path, "SELECT count(*) FROM DrawTbl"));
    }

    [Fact]
    public void Changed_event_fires_and_batches_collapse()
    {
        var events = new List<MapChangeKind>();
        _db.Changed += (_, e) => events.Add(e.Kind);
        _db.GetRoom(1)!.Name = "X";
        Assert.Equal([MapChangeKind.Modified], events);
        events.Clear();
        Editor.MoveRooms([1, 2, 3], 240, 0);
        Assert.Equal([MapChangeKind.Reset], events);
    }
}
