using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;

namespace AzMud.Mapper.Tests;

/// <summary>The mapper reads directions and location markers from the profile's settings tree (Core model).</summary>
public sealed class ProfileSettingsTests
{
    private readonly MapService _map = new(MapDatabase.Load(TestMaps.Grid()), DirectionTable.English);

    private static DirectionSetting Dir(ClassFolder cls, string ch, Direction? dir, params string[] commands)
    {
        var d = cls.Add(new DirectionSetting { Character = ch, MapDirection = dir });
        d.Commands.AddRange(commands);
        return d;
    }

    [Fact]
    public void Direction_settings_convert_to_mapper_directions()
    {
        var p = new Profile();
        var h = Dir(p.Root, "h", Direction.NorthWest, "nw", "northwest");
        h.ReverseCharacter = "l";
        var d = DirectionDefinition.FromSetting(h)!;
        Assert.Equal(('h', 'l', MapDir.NorthWest), (d.SpeedwalkChar, d.ReverseChar, d.MapDirection));
        Assert.Equal(["nw", "northwest"], d.Commands);
        Assert.Equal(MapDir.None, DirectionDefinition.FromSetting(Dir(p.Root, "p", null, "enter portal"))!.MapDirection); // cMUD "none"
        Assert.Equal(MapDir.Other, DirectionDefinition.FromSetting(Dir(p.Root, "i", Direction.In, "in"))!.MapDirection);
        Assert.Null(DirectionDefinition.FromSetting(new DirectionSetting()));
    }

    [Fact]
    public void Active_direction_settings_override_the_table_in_priority_order()
    {
        var p = new Profile();
        var cls = p.Root.Add(new ClassFolder { Name = "Dirs" });
        Dir(cls, "x", Direction.North, "xnorth");
        Dir(cls, "q", Direction.South, "qsouth").Enabled = false;
        var off = p.Root.Add(new ClassFolder { Name = "Off", Enabled = false });
        Dir(off, "z", Direction.East, "zeast");
        Dir(p.Root, "y", Direction.North, "ynorth").Priority = -1; // earlier: wins the north slot

        var table = DirectionTable.English.With(p);
        Assert.True(table.TryGetDirection("xnorth", out var n) && n == MapDir.North);
        Assert.False(table.TryGetDirection("qsouth", out _));   // disabled setting
        Assert.False(table.TryGetDirection("zeast", out _));    // disabled class
        Assert.True(table.TryGetDirection("south", out _));     // the base table is still there
        Assert.Equal("ynorth", table.CommandFor(MapDir.North));
    }

    [Fact]
    public void Apply_profile_sets_directions_speedwalk_char_and_locations()
    {
        var p = new Profile();
        p.Syntax.SpeedwalkChar = ',';
        Dir(p.Root, "x", Direction.East, "xeast");
        p.Root.Add(new LocationSetting { Name = "me", RoomId = 5 });
        p.Root.Add(new LocationSetting { Name = "gone", RoomId = 99999 });
        p.Root.Add(new LocationSetting { Name = "off", RoomId = 6, Enabled = false });

        Assert.Equal(5, _map.ApplyProfile(p));
        Assert.Equal(',', _map.SpeedwalkChar);
        Assert.True(_map.Directions.TryGetDirection("xeast", out _));
        Assert.Equal(new Dictionary<string, int> { ["me"] = 5 }, _map.Locations);
        Assert.Equal(5, _map.ResolveRoom(":me"));
    }

    [Fact]
    public void Core_map_service_reports_moves_cancels_confirms_and_path_rooms()
    {
        IMapService svc = _map;
        Assert.True(svc.SetCurrentRoom(1));
        Assert.True(svc.NotifyMove("east"));
        Assert.False(svc.NotifyMove("say hello"));
        Assert.True(svc.NotifyMove("e"));
        Assert.Equal(2, _map.Tracker.Queue.Count);
        svc.CancelMove();
        Assert.Single(_map.Tracker.Queue);
        svc.ConfirmMove(); // #OK
        Assert.Empty(_map.Tracker.Queue);
        Assert.Equal(2, svc.CurrentRoomId);
        svc.NotifyMove("e");
        svc.NotifyMove("s");
        svc.CancelMove(all: true);
        Assert.Empty(_map.Tracker.Queue);

        Assert.Equal([1, 2, 3], svc.FindPathRooms(1, 3));
        Assert.Null(svc.FindPathRooms(10, 1));
        Assert.Equal(105, svc.GetRoom(5)!.Vnum);
    }
}
