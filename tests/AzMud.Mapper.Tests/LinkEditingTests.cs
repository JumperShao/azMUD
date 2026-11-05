using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Tests;

/// <summary>MapEditor: link bends (MetaTbl), moving a link's end to another room, and moving rooms between levels.</summary>
public sealed class LinkEditingTests
{
    // The grid map: exits 1/2 = room 1 east ↔ room 2 west, 7/8 = room 5 east ↔ room 6 west (a door "gate"),
    // 17/18 = room 2 south ↔ room 5 north, 24 = an unexplored stub north of room 3. MetaTbl row 1 is not used by any exit.
    private readonly string _path = TestMaps.Grid();
    private readonly MapDatabase _db;
    private readonly MapEditor _editor;

    public LinkEditingTests()
    {
        _db = MapDatabase.Load(_path);
        _editor = new MapEditor(_db);
    }

    private MapExit Exit(int id) => _db.Exits.Get(id)!;

    private string? Sql(string sql) => TestMaps.Scalar(_path, sql)?.ToString();

    private int UndoDepth()
    {
        var n = 0;
        while (_editor.Undo()) n++;
        for (var i = 0; i < n; i++) _editor.Redo();
        return n;
    }

    // ------------------------------------------------------------------ bends

    [Fact]
    public void Bends_are_one_MetaTbl_row_shared_by_both_halves_and_every_edit_is_one_undo_step()
    {
        Assert.Empty(Exit(1).Bends);
        Assert.Equal(0, _editor.AddBend(1, 0, 120, 60));
        var metaId = Exit(1).MetaId;
        Assert.Equal(2, metaId); // VersTbl's MetaID counter
        Assert.Equal(metaId, Exit(2).MetaId);
        var meta = _db.Metas.Get(metaId)!;
        Assert.True(meta.HasData);
        Assert.True(meta.DrawData!.StoredAsText); // ZeosLib's %0-escaped TEXT, as cMUD writes it
        Assert.Equal([0, 0, 0, 0, 16, 0, 0, 0, 120, 0, 0, 0, 60, 0, 0, 0], meta.DrawData.Data);
        Assert.Equal([(120, 60)], Exit(2).Bends);
        Assert.Equal("Add bend", _editor.UndoDescription);

        // A second bend after the first (from room 1), and one next to room 2 given from the other half.
        _editor.AddBend(1, 1, 180, 60);
        Assert.Equal(0, _editor.AddBend(2, 0, 240, 60));
        Assert.Equal([(120, 60), (180, 60), (240, 60)], Exit(1).Bends);
        Assert.Equal([(240, 60), (180, 60), (120, 60)], Exit(2).Bends);
        // Stored once, in order from the FromID of the lower half (exit 1: room 1); the header is the blob's length.
        Assert.Equal([(120, 60), (180, 60), (240, 60)], meta.Points);
        Assert.Equal(32, BitConverter.ToInt32(meta.DrawData!.Data, 4));

        Assert.True(_editor.MoveBend(1, 1, 180, -60));
        Assert.False(_editor.MoveBend(1, 1, 180, -60)); // unchanged: no undo step
        Assert.False(_editor.MoveBend(1, 7, 0, 0));
        Assert.Equal((180, -60), Exit(1).Bends[1]);
        Assert.True(_editor.RemoveBend(2, 0)); // index 0 from room 2 = (240, 60)
        Assert.Equal([(120, 60), (180, -60)], Exit(1).Bends);
        Assert.Equal("Remove bend", _editor.UndoDescription);
        Assert.Equal(5, UndoDepth());

        // Straighten: MetaID -1 on both halves and the row deleted; undo brings back the exact row.
        var data = meta.DrawData;
        Assert.True(_editor.StraightenLink(2));
        Assert.False(_editor.StraightenLink(2));
        Assert.Equal((-1, -1), (Exit(1).MetaId, Exit(2).MetaId));
        Assert.Null(_db.Metas.Get(metaId));
        _editor.Undo();
        Assert.Same(meta, _db.Metas.Get(metaId));
        Assert.Same(data, meta.DrawData);
        Assert.Equal((metaId, metaId), (Exit(1).MetaId, Exit(2).MetaId));

        // Undo everything: the map is as loaded (the new row gone, exits without MetaID).
        while (_editor.Undo()) { }
        Assert.Equal((-1, -1), (Exit(1).MetaId, Exit(2).MetaId));
        Assert.Equal([1], _db.Metas.Select(m => m.Id));
        _editor.Redo();
        Assert.Equal([(120, 60)], Exit(1).Bends);
    }

    [Fact]
    public void Bends_encode_like_cMUD_3()
    {
        // [0][byte length] then X,Y pairs: 16 for one point, 24 for two, 32 for three (the 2011 sample map).
        foreach (var n in new[] { 1, 2, 3 })
        {
            var blob = MapMeta.EncodePoints(Enumerable.Range(0, n).Select(i => (i * 60, -i)).ToList());
            Assert.Equal(8 + 8 * n, blob.Data.Length);
            Assert.Equal(0, BitConverter.ToInt32(blob.Data, 0));
            Assert.Equal(8 + 8 * n, BitConverter.ToInt32(blob.Data, 4));
            Assert.True(blob.StoredAsText);
        }
        // The one-point rows of the 2009 map (header 0, 0) still decode.
        Assert.Equal([(19079, 30664)], _db.Metas.Get(1)!.Points);
    }

    [Fact]
    public void Bends_survive_save_and_reload_in_cMUDs_schema()
    {
        Assert.True(_editor.SetBends(18, [(300, 120), (300, 180)])); // given from room 5 (exit 18 is 5 → 2)
        var metaId = Exit(17).MetaId;
        _db.Save();
        Assert.Equal("text", Sql($"SELECT typeof(DrawData) FROM MetaTbl WHERE MetaId={metaId}"));
        Assert.Equal("Y", Sql($"SELECT HasData FROM MetaTbl WHERE MetaId={metaId}"));
        Assert.Equal(metaId.ToString(), Sql("SELECT MetaID FROM ExitTbl WHERE ExitId=17"));
        Assert.Equal(metaId.ToString(), Sql("SELECT MetaID FROM ExitTbl WHERE ExitId=18"));
        Assert.Equal((metaId + 1).ToString(), Sql("SELECT MetaID FROM VersTbl"));

        var reloaded = MapDatabase.Load(_path);
        Assert.Equal([(300, 180), (300, 120)], reloaded.Exits.Get(17)!.Bends); // from room 2
        Assert.Equal([(300, 120), (300, 180)], reloaded.Exits.Get(18)!.Bends);
        Assert.Equal([(300, 180), (300, 120)], reloaded.Metas.Get(metaId)!.Points);

        // Straightening deletes the row from the file.
        var editor = new MapEditor(reloaded);
        editor.StraightenLink(17);
        reloaded.Save();
        Assert.Equal("0", Sql($"SELECT count(*) FROM MetaTbl WHERE MetaId={metaId}"));
        Assert.Equal("-1", Sql("SELECT MetaID FROM ExitTbl WHERE ExitId=17"));
        Assert.Equal("1", Sql("SELECT count(*) FROM MetaTbl WHERE MetaId=1")); // other rows stay
    }

    [Fact]
    public void Bends_keep_their_order_when_a_link_becomes_one_way_or_loses_a_half()
    {
        _editor.SetBends(2, [(200, -60), (40, -60)]); // from room 2 (the higher half)
        var meta = _db.Metas.Get(Exit(1).MetaId)!;
        Assert.Equal([(40, -60), (200, -60)], meta.Points); // stored from room 1 (exit 1, the lower half)

        // Exit 1 (the half the row is ordered from) goes: exit 2 keeps its bends, now stored from room 2.
        _editor.MakeOneWay(2);
        Assert.Null(_db.Exits.Get(1));
        Assert.Equal([(200, -60), (40, -60)], Exit(2).Bends);
        Assert.Equal([(200, -60), (40, -60)], meta.Points);
        _editor.Undo();
        Assert.Equal([(40, -60), (200, -60)], meta.Points);
        Assert.Equal([(40, -60), (200, -60)], Exit(1).Bends);

        // Deleting one half the same way; deleting the whole link deletes the row.
        _editor.Unlink(1, bothHalves: false);
        Assert.Equal([(200, -60), (40, -60)], Exit(2).Bends);
        _editor.Undo();
        _editor.Unlink(1);
        Assert.Null(_db.Metas.Get(meta.Id));
        _editor.Undo();
        Assert.Same(meta, _db.Metas.Get(meta.Id));
        Assert.Equal([(40, -60), (200, -60)], Exit(1).Bends);
    }

    // ------------------------------------------------------------------ link ends

    [Fact]
    public void Moving_a_two_way_links_end_moves_both_halves_and_keeps_the_door()
    {
        // Exit 7 = room 5 east → room 6 (arrives west), exit 8 = room 6 west → room 5; a door named "gate".
        Assert.True(_editor.MoveLinkEnd(7, 6, 9, MapDir.North));
        var (fwd, back) = (Exit(7), Exit(8));
        Assert.Equal((5, 9, MapDir.East, MapDir.North), (fwd.FromId, fwd.ToId, fwd.Direction, fwd.ArrivalDirection));
        Assert.Equal((9, 5, MapDir.North, MapDir.East), (back.FromId, back.ToId, back.Direction, back.ArrivalDirection));
        Assert.Equal((8, 7), (fwd.ReverseId, back.ReverseId));
        Assert.Same(back, fwd.Reverse);
        Assert.Equal((1, "gate", 1, "gate"), (fwd.KindId, fwd.DoorName, back.KindId, back.DoorName));
        Assert.DoesNotContain(back, _db.ExitsFrom(6));
        Assert.Contains(back, _db.ExitsFrom(9));
        Assert.Contains(fwd, _db.ExitsTo(9));
        Assert.Equal("Move link end", _editor.UndoDescription);

        _editor.Undo();
        Assert.Equal((5, 6, MapDir.West), (fwd.FromId, fwd.ToId, fwd.ArrivalDirection));
        Assert.Equal((6, 5, MapDir.West), (back.FromId, back.ToId, back.Direction));
        Assert.Contains(back, _db.ExitsFrom(6));
        Assert.DoesNotContain(_db.ExitsFrom(9), e => e.ToId == 5);
        _editor.Redo();
        Assert.Equal(9, fwd.ToId);
    }

    [Fact]
    public void Moving_the_source_end_changes_the_leaving_room_and_replaces_its_stub()
    {
        // Exit 17 = room 2 south → room 5; room 3 has an unexplored stub north (exit 24).
        Assert.True(_editor.MoveLinkEnd(17, 2, 3, MapDir.North));
        Assert.Null(_db.Exits.Get(24));
        Assert.Equal((3, 5, MapDir.North), (Exit(17).FromId, Exit(17).ToId, Exit(17).Direction));
        Assert.Equal((5, 3, MapDir.North), (Exit(18).FromId, Exit(18).ToId, Exit(18).ArrivalDirection));
        Assert.Same(Exit(18), Exit(17).Reverse);
        _editor.Undo();
        Assert.NotNull(_db.Exits.Get(24));
        Assert.Equal((2, MapDir.South), (Exit(17).FromId, Exit(17).Direction));
        Assert.Equal((2, MapDir.South), (Exit(18).ToId, Exit(18).ArrivalDirection));
        Assert.False(_editor.CanUndo); // one step
    }

    [Fact]
    public void Moving_a_link_end_without_a_side_keeps_it_and_refuses_what_cannot_be_linked()
    {
        _editor.MakeOneWay(1); // room 1 east → room 2, arriving west
        Assert.True(_editor.MoveLinkEnd(1, 2, 5));
        Assert.Equal((5, MapDir.West, -1), (Exit(1).ToId, Exit(1).ArrivalDirection, Exit(1).ReverseId));
        Assert.Equal(2, UndoDepth());

        Assert.False(_editor.MoveLinkEnd(1, 5, 1));               // onto the room at the other end
        Assert.False(_editor.MoveLinkEnd(1, 5, 5));               // where it already is
        Assert.False(_editor.MoveLinkEnd(1, 5, 5, MapDir.West));  // ...on the same side
        Assert.False(_editor.MoveLinkEnd(1, 7, 8));               // no end at room 7
        Assert.False(_editor.MoveLinkEnd(1, 5, 999));             // no such room
        Assert.False(_editor.MoveLinkEnd(24, 3, 2));              // an unexplored stub
        Assert.True(_editor.MoveLinkEnd(1, 5, 5, MapDir.NorthWest)); // the same room, another side
        Assert.Equal(MapDir.NorthWest, Exit(1).ArrivalDirection);
        Assert.Equal(3, UndoDepth());
    }

    [Fact]
    public void Moving_a_link_end_into_another_zone_makes_it_a_zone_link()
    {
        Assert.True(_editor.MoveLinkEnd(3, 3, 10)); // room 2 east → room 3, now → Tower Top (zone 2)
        Assert.True((Exit(3).Flags & ExitFlags.ZoneStub) != 0);
        Assert.True((Exit(4).Flags & ExitFlags.ZoneStub) != 0);
        _editor.Undo();
        Assert.Equal(ExitFlags.DrawLink, Exit(3).Flags);
    }

    // ------------------------------------------------------------------ levels

    [Fact]
    public void Moving_rooms_and_labels_to_another_level_is_one_undo_step()
    {
        _editor.MoveObjectsToLevel([1, 2], [1], 2, dx: 240, dy: -120);
        Assert.Equal((240, -120, 2), (_db.GetRoom(1)!.X, _db.GetRoom(1)!.Y, _db.GetRoom(1)!.Z));
        Assert.Equal((480, -120, 2), (_db.GetRoom(2)!.X, _db.GetRoom(2)!.Y, _db.GetRoom(2)!.Z));
        Assert.Equal((120, -360, 2), (_db.Labels.Get(1)!.X, _db.Labels.Get(1)!.Y, _db.Labels.Get(1)!.Z));
        Assert.Equal(0, _db.GetRoom(3)!.Z);
        Assert.Equal("Move to level", _editor.UndoDescription);
        Assert.Equal(1, UndoDepth());
        _editor.Undo();
        Assert.Equal((0, 0, 0), (_db.GetRoom(1)!.X, _db.GetRoom(1)!.Y, _db.GetRoom(1)!.Z));
        Assert.Equal((240, 0, 0), (_db.GetRoom(2)!.X, _db.GetRoom(2)!.Y, _db.GetRoom(2)!.Z));
        Assert.Equal((-120, -240, 0), (_db.Labels.Get(1)!.X, _db.Labels.Get(1)!.Y, _db.Labels.Get(1)!.Z));

        // Rooms on several levels all go to the target level; a level only (no shift) keeps X/Y.
        _editor.MoveRooms([5], 0, 0, -1);
        _editor.MoveObjectsToLevel([4, 5], [], 3);
        Assert.Equal((3, 3), (_db.GetRoom(4)!.Z, _db.GetRoom(5)!.Z));
        Assert.Equal((240, 240), (_db.GetRoom(5)!.X, _db.GetRoom(5)!.Y));
        _db.Save();
        Assert.Equal("3", Sql("SELECT Z FROM ObjectTbl WHERE ObjId=5"));
    }
}
