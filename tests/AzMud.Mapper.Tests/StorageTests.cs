using AzMud.Mapper.Model;
using AzMud.Mapper.Storage;
using Microsoft.Data.Sqlite;

namespace AzMud.Mapper.Tests;

public sealed class StorageTests
{
    [Fact]
    public void Loads_rooms_exits_zones_and_lookup_tables_by_column_name()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        Assert.Equal(10, db.Rooms.Count);
        Assert.Equal(2, db.Zones.Count);
        Assert.Equal(24, db.Exits.Count);
        Assert.Equal(3, db.ExitKinds.Count);
        Assert.Equal(10, db.DirectionRows.Count);

        var r5 = db.GetRoom(5)!;
        Assert.Equal("Room 5", r5.Name);
        Assert.Equal(105, r5.Vnum);
        Assert.Equal(240, r5.X);
        Assert.Equal(240, r5.Y);
        Assert.Equal(1, r5.ZoneId);
        Assert.Equal("Description of room 5.\r\nSecond line.", r5.Description);
        Assert.True(r5.Enabled);
        Assert.Equal("A shopkeeper\r\nA cat", r5.NoteText);
        Assert.True(db.GetRoom(8)!.DoNotEnter);

        var door = db.ExitsFrom(5).Single(e => e.Direction == MapDir.East);
        Assert.Equal(6, door.ToId);
        Assert.True(door.Kind!.IsDoor);
        Assert.Equal("gate", door.DoorName);
        Assert.Equal(door.Id, door.Reverse!.ReverseId);

        var portal = db.ExitsFrom(6).Single(e => e.IsOther);
        Assert.Equal("enter portal", portal.Command);
        Assert.True(portal.IsOneWay);

        var stub = db.ExitsFrom(3).Single(e => e.Direction == MapDir.North);
        Assert.True(stub.IsStub);
        Assert.Equal(42, db.Version.SchemaVersion);
        Assert.Equal(11, db.Version.GetCounter("ObjID"));
    }

    [Fact]
    public void Unknown_columns_are_loaded_as_extra_columns()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        Assert.Equal("city", db.GetRoom(1)!.ExtraColumns["Terrain"]);
        Assert.Null(db.GetRoom(2)!.ExtraColumns["Terrain"]);
    }

    [Fact]
    public void Meta_draw_data_is_unescaped_to_bend_points()
    {
        var db = MapDatabase.Load(TestMaps.Grid());
        var meta = db.Metas.Get(1)!;
        Assert.True(meta.DrawData!.StoredAsText);
        Assert.Equal([(19079, 30664)], meta.Points);
    }

    [Fact]
    public void Incremental_save_writes_only_changed_rows_and_preserves_everything_else()
    {
        var path = TestMaps.Grid();
        var db = MapDatabase.Load(path);
        Assert.False(db.HasChanges);
        db.GetRoom(1)!.Name = "Town Gate";
        db.Save();
        Assert.False(db.HasChanges);

        // Untouched row keeps its original Modified timestamp; the changed row got a fresh one.
        Assert.Equal("2009-01-01 10:00:00", TestMaps.Scalar(path, "SELECT Modified FROM ObjectTbl WHERE ObjId=2"));
        Assert.NotEqual("2009-01-01 10:00:00", TestMaps.Scalar(path, "SELECT Modified FROM ObjectTbl WHERE ObjId=1"));
        Assert.Equal("Town Gate", TestMaps.Scalar(path, "SELECT Name FROM ObjectTbl WHERE ObjId=1"));
        // Unknown column of the changed row and the unknown table survive.
        Assert.Equal("city", TestMaps.Scalar(path, "SELECT Terrain FROM ObjectTbl WHERE ObjId=1"));
        Assert.Equal("keep me", TestMaps.Scalar(path, "SELECT Data FROM ExtraTbl WHERE Id=1"));
        // Booleans keep the 'Y'/'N' text convention.
        Assert.Equal("Y", TestMaps.Scalar(path, "SELECT Enabled FROM ObjectTbl WHERE ObjId=1"));
        Assert.Equal("text", TestMaps.Scalar(path, "SELECT typeof(Enabled) FROM ObjectTbl WHERE ObjId=1"));
    }

    [Fact]
    public void Round_trip_preserves_all_values()
    {
        var path = TestMaps.Grid();
        var before = Dump(path);
        var db = MapDatabase.Load(path);
        // Touch every room so they are all rewritten, then compare everything except the Modified timestamps.
        foreach (var r in db.Rooms) r.Touch();
        foreach (var e in db.Exits) e.Touch();
        foreach (var m in db.Metas) m.Touch();
        db.Save();
        var after = Dump(path);
        Assert.Equal(before.Count, after.Count);
        // Modified timestamps are refreshed and cached zone bounds (MinX..MaxZ) recomputed on save; all else is identical.
        foreach (var (key, value) in before)
        {
            if (key.EndsWith(".Modified", StringComparison.Ordinal)) continue;
            if (key.StartsWith("ZoneTbl.", StringComparison.Ordinal) && (key.Contains(".Min") || key.Contains(".Max"))) continue;
            Assert.Equal(value, after[key]);
        }
    }

    [Fact]
    public void New_rows_use_and_bump_VersTbl_counters()
    {
        var path = TestMaps.Grid();
        var db = MapDatabase.Load(path);
        var room = db.CreateRoom(1, 720, 0, 0, "New Room");
        Assert.Equal(11, room.Id);
        Assert.Equal(11, room.Vnum);
        var exit = db.CreateExit(3, room.Id, MapDir.East, MapDir.West);
        Assert.Equal(25, exit.Id);
        db.Save();
        Assert.Equal(12L, TestMaps.Scalar(path, "SELECT ObjID FROM VersTbl"));
        Assert.Equal(26L, TestMaps.Scalar(path, "SELECT ExitID FROM VersTbl"));
        Assert.Equal("New Room", TestMaps.Scalar(path, "SELECT Name FROM ObjectTbl WHERE ObjId=11"));
        Assert.Equal(11L, TestMaps.Scalar(path, "SELECT count(*) FROM ObjectTbl"));
    }

    [Fact]
    public void Deleted_rows_are_removed_from_the_file()
    {
        var path = TestMaps.Grid();
        var db = MapDatabase.Load(path);
        db.Remove(db.Exits, 1);
        db.Save();
        Assert.Equal(0L, TestMaps.Scalar(path, "SELECT count(*) FROM ExitTbl WHERE ExitId=1"));
        Assert.Equal(23L, TestMaps.Scalar(path, "SELECT count(*) FROM ExitTbl"));
    }

    [Fact]
    public void Create_new_map_has_full_schema_and_seed_rows()
    {
        var path = TestMaps.TempPath("new");
        var db = CmudMapStore.CreateFile(path);
        Assert.Equal(path, db.FilePath);
        using (var c = TestMaps.Open(path))
        {
            foreach (var t in new[] { "ObjectTbl", "ExitTbl", "ZoneTbl", "KindTbl", "ExitKindTbl", "DrawTbl", "MetaTbl", "NoteTbl", "PortalTbl", "StyleTbl", "IconTbl", "FavTbl", "DirTbl", "VersTbl" })
            {
                using var cmd = c.CreateCommand();
                cmd.CommandText = $"SELECT count(*) FROM sqlite_master WHERE type='table' AND name='{t}'";
                Assert.Equal(1L, cmd.ExecuteScalar());
            }
        }
        Assert.Equal(10L, TestMaps.Scalar(path, "SELECT count(*) FROM DirTbl"));
        Assert.Equal(106L, TestMaps.Scalar(path, "SELECT DirRef FROM DirTbl WHERE DirId=2")); // 'j' = ne
        Assert.Equal("unlock %1;open %1", TestMaps.Scalar(path, "SELECT Script FROM ExitKindTbl WHERE ExitKindId=2"));
        Assert.Equal(42L, TestMaps.Scalar(path, "SELECT VersNum FROM VersTbl"));
        Assert.Equal(3L, TestMaps.Scalar(path, "SELECT ExitKindID FROM VersTbl"));
        Assert.Equal(11L, TestMaps.Scalar(path, "SELECT DirID FROM VersTbl"));
        Assert.Equal("Y", TestMaps.Scalar(path, "SELECT DrawDef FROM KindTbl"));

        // Build on it and reload.
        var zone = db.CreateZone("Start");
        var a = db.CreateRoom(zone.Id, 0, 0, 0, "A");
        var b = db.CreateRoom(zone.Id, 240, 0, 0, "B");
        db.CreateExit(a.Id, b.Id, MapDir.East, MapDir.West);
        db.Save();
        var re = MapDatabase.Load(path);
        Assert.Equal(2, re.Rooms.Count);
        Assert.Single(re.Zones);
        Assert.Equal("B", re.GetRoom(re.ExitsFrom(a.Id).Single().ToId)!.Name);
        Assert.Equal(3, re.Version.GetCounter("ObjID"));
    }

    [Fact]
    public void Save_as_copies_the_original_file_including_unknown_tables()
    {
        var path = TestMaps.Grid();
        var db = MapDatabase.Load(path);
        db.GetRoom(2)!.Color = CmudColor.FromRgb(255, 0, 0);
        var copy = TestMaps.TempPath("copy");
        db.SaveAs(copy);
        Assert.Equal(copy, db.FilePath);
        Assert.Equal(255L, TestMaps.Scalar(copy, "SELECT Color FROM ObjectTbl WHERE ObjId=2"));
        Assert.Equal("keep me", TestMaps.Scalar(copy, "SELECT Data FROM ExtraTbl"));
        Assert.Equal(536870911L, TestMaps.Scalar(path, "SELECT Color FROM ObjectTbl WHERE ObjId=2"));
    }

    [Fact]
    public void Ansi_text_is_decoded_and_written_back_as_cp1252()
    {
        var path = TestMaps.Grid();
        using (var c = TestMaps.Open(path))
            TestMaps.Exec(c, "UPDATE ObjectTbl SET Name=CAST(X'417572E96C6965' AS TEXT) WHERE ObjId=1"); // "Aurélie" in cp1252
        var db = MapDatabase.Load(path);
        Assert.Equal("Aurélie", db.GetRoom(1)!.Name);
        db.GetRoom(1)!.Name = "Café";
        db.GetRoom(2)!.Name = "日本"; // not representable in cp1252: written as UTF-8
        db.Save();
        Assert.Equal("436166E9", Convert.ToHexString((byte[])TestMaps.Scalar(path, "SELECT CAST(Name AS BLOB) FROM ObjectTbl WHERE ObjId=1")!));
        Assert.Equal("text", TestMaps.Scalar(path, "SELECT typeof(Name) FROM ObjectTbl WHERE ObjId=1"));
        var re = MapDatabase.Load(path);
        Assert.Equal("Café", re.GetRoom(1)!.Name);
        Assert.Equal("日本", re.GetRoom(2)!.Name);
    }

    [Fact]
    public void Null_columns_stay_null_when_a_row_is_rewritten()
    {
        var path = TestMaps.Grid();
        var db = MapDatabase.Load(path);
        db.GetRoom(3)!.X = 480; // Script, Param, UserStr... are NULL in the source row
        db.Save();
        Assert.Equal(DBNull.Value, TestMaps.Scalar(path, "SELECT Script FROM ObjectTbl WHERE ObjId=3"));
        Assert.Equal(DBNull.Value, TestMaps.Scalar(path, "SELECT Terrain FROM ObjectTbl WHERE ObjId=3"));
    }

    [Fact]
    public void Zeos_blob_escaping_round_trips()
    {
        byte[] data = [0, 1, 0x25, 0x30, 0, 0xFF];
        var escaped = MapBlob.Escape(data);
        Assert.Equal(data, MapBlob.Unescape(escaped));
        Assert.Equal("%0"u8.ToArray(), MapBlob.Escape([0]));
    }

    [Fact]
    public void Colors_decode_bgr_and_clNone()
    {
        Assert.True(new CmudColor(536870911).IsNone);
        Assert.Equal("#FF0000", new CmudColor(255).ToHex());
        Assert.Equal("#0000FF", new CmudColor(16711680).ToHex());
        Assert.Equal("#FFFF00", new CmudColor(65535).ToHex());
        Assert.True(CmudColor.TryParse("$00FF00", out var g));
        Assert.Equal(0x00FF00 << 0, g.ToRgb24());
        Assert.True(CmudColor.TryParse("blue", out var b));
        Assert.Equal(16711680, b.Value);
        Assert.Equal("#FFFFFF", new CmudColor(-16777196).ToHex()); // COLOR_BTNHIGHLIGHT
    }

    private static Dictionary<string, object?> Dump(string path)
    {
        var d = new Dictionary<string, object?>();
        using var c = TestMaps.Open(path);
        foreach (var table in new[] { "ObjectTbl", "ExitTbl", "MetaTbl", "ZoneTbl", "NoteTbl", "DrawTbl" })
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT * FROM {table}";
            using var r = cmd.ExecuteReader();
            var row = 0;
            while (r.Read())
            {
                for (var i = 0; i < r.FieldCount; i++)
                {
                    var v = r.IsDBNull(i) ? null : r.GetFieldType(i) == typeof(string) ? Convert.ToHexString(r.GetFieldValue<byte[]>(i)) + ":text" : r.GetValue(i);
                    if (v is byte[] bytes) v = Convert.ToHexString(bytes);
                    d[$"{table}.{row}.{r.GetName(i)}"] = v;
                }
                row++;
            }
        }
        return d;
    }
}
