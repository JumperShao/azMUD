using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Storage;

namespace AzMud.Mapper.Tests;

/// <summary>
/// The Contents cross-link (<c>ObjectTbl.Content</c>, <c>%roomcontents</c>): a <c>|</c>-separated list of Database-module
/// record references (<c>1eq|3mo</c>), stored verbatim (docs/formats/cmud-map-dbm.md §14).
/// </summary>
public sealed class RoomContentsTests
{
    [Fact]
    public void References_are_parsed_for_display()
    {
        var items = RoomContents.Parse("2sa|6sa|12|x y|3MO");
        Assert.Equal([(2, "sa"), (6, "sa"), (12, null), (null, null), (3, "mo")], items.Select(i => (i.Record, i.Database)));
        Assert.Equal("record 2 of the sa database", items[0].Description);
        Assert.Equal("record 12 of the current database", items[2].Description);
        Assert.Equal("x y", items[3].Raw);
        Assert.Empty(RoomContents.Parse(null));
        Assert.Empty(RoomContents.Parse(""));
    }

    [Fact]
    public void Contents_round_trip_verbatim_and_null_stays_null()
    {
        var path = TestMaps.Grid();
        var map = MapService.Open(path);
        const string value = "1eq|3mo| 7xx |odd item";
        map.SetRoomProperty(4, "contents", value);
        Assert.Equal(value, map.GetRoomProperty(4, "contents"));
        map.Database.GetRoom(3)!.X += 1; // another row rewritten: its NULL Content stays NULL
        map.Database.Save();

        Assert.Equal(value, TestMaps.Scalar(path, "SELECT Content FROM ObjectTbl WHERE ObjId=4"));
        Assert.Equal(DBNull.Value, TestMaps.Scalar(path, "SELECT Content FROM ObjectTbl WHERE ObjId=3"));
        var again = MapDatabase.Load(path);
        Assert.Equal(value, again.GetRoom(4)!.Content);
        Assert.Equal("", again.GetRoom(3)!.Content);
    }

    [Fact]
    public void Room_object_and_mob_counts_are_not_stored()
    {
        // zMUD 7 made %roomobj/%roommob no-ops; no .mdb or .dbm has a column for them, so azMUD keeps them in memory only.
        var path = TestMaps.Grid();
        var map = MapService.Open(path);
        map.SetRoomProperty(4, "objects", "3");
        map.Database.GetRoom(4)!.X += 1;
        map.Database.Save();
        var columns = new List<string>();
        using (var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path}"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT name FROM pragma_table_info('ObjectTbl')";
            using var r = cmd.ExecuteReader();
            while (r.Read()) columns.Add(r.GetString(0));
        }
        Assert.DoesNotContain(columns, c => c.Contains("mob", StringComparison.OrdinalIgnoreCase) || c.Contains("obj", StringComparison.OrdinalIgnoreCase) && c != "ObjId");
        Assert.Equal("3", map.GetRoomProperty(4, "objects"));
    }
}
