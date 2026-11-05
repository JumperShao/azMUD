using AzMud.Core.Mapping;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Tests;

public sealed class DirectionTests
{
    private static readonly DirectionTable Dirs = DirectionTable.English;

    [Theory]
    [InlineData("n", MapDir.North)]
    [InlineData("north", MapDir.North)]
    [InlineData("NE", MapDir.NorthEast)]
    [InlineData("southwest", MapDir.SouthWest)]
    [InlineData("u", MapDir.Up)]
    [InlineData("down", MapDir.Down)]
    public void Commands_map_to_cmud_direction_codes(string command, MapDir expected)
    {
        Assert.True(Dirs.TryGetDirection(command, out var d));
        Assert.Equal(expected, d);
    }

    [Fact]
    public void Direction_codes_match_the_dbm_enum()
    {
        Assert.Equal(0, (int)MapDir.North);
        Assert.Equal(7, (int)MapDir.NorthWest);
        Assert.Equal(8, (int)MapDir.Up);
        Assert.Equal(10, (int)MapDir.Other);
        Assert.Equal(11, (int)MapDir.None);
        Assert.Equal(MapDir.SouthWest, MapDir.NorthEast.Reverse());
        Assert.Equal(MapDir.Down, MapDir.Up.Reverse());
        Assert.Equal((0, -1, 0), MapDir.North.Delta()); // Y grows south
        Assert.Equal(Direction.In, MapDir.Other.ToCoreDirection("enter"));
        Assert.Equal(Direction.West, MapDir.West.ToCoreDirection());
    }

    [Fact]
    public void Stock_english_directions_use_hjkl_for_diagonals()
    {
        Assert.Equal('h', Dirs.CharFor(MapDir.NorthWest));
        Assert.Equal('j', Dirs.CharFor(MapDir.NorthEast));
        Assert.Equal('k', Dirs.CharFor(MapDir.SouthWest));
        Assert.Equal('l', Dirs.CharFor(MapDir.SouthEast));
        Assert.Equal("ne", Dirs.ForChar('j')!.Command);
    }

    [Fact]
    public void Reverse_dir_short_and_full()
    {
        Assert.Equal("s", Dirs.ReverseDirection("north"));
        Assert.Equal("s", Dirs.ReverseDirection("n"));
        Assert.Equal("south", Dirs.ReverseDirection("north", full: true));
        Assert.Equal("k", Dirs.ReverseDirection("ne"));
        Assert.Equal("up", Dirs.ReverseDirection("d", full: true));
    }

    [Fact]
    public void Package_and_dir_command_definitions()
    {
        var d = DirectionDefinition.FromPackage("n", "n|north", 0, 's');
        Assert.Equal('n', d.SpeedwalkChar);
        Assert.Equal(["n", "north"], d.Commands);
        Assert.Equal('s', d.ReverseChar);

        // #DIR ns "n|north" n, and a custom "o" = "out" direction mapped to "other".
        var custom = Dirs.With([DirectionDefinition.FromDirCommand("oi", "out|leave", "other"), DirectionDefinition.FromDirCommand("io", "in|enter", "other")]);
        Assert.Equal("out", custom.ForChar('o')!.Command);
        Assert.Equal("i", custom.ReverseDirection("out"));
        Assert.Equal(MapDir.Other, custom.ForCommand("leave")!.MapDirection);
    }

    [Fact]
    public void Direction_table_from_map_dirtbl()
    {
        var db = MapDatabase.CreateNew();
        var table = DirectionTable.FromMap(db);
        Assert.Equal('j', table.CharFor(MapDir.NorthEast));
        Assert.Equal("north", table.LongCommandFor(MapDir.North));
    }

    [Theory]
    [InlineData(".3n2e", "n,n,n,e,e")]
    [InlineData("3n2e", "n,n,n,e,e")]
    [InlineData(".n2esuwd", "n,e,e,s,u,w,d")]
    [InlineData(".2j(open door)s", "ne,ne,open door,s")]
    [InlineData(".3n2w(unlock door;open door)s", "n,n,n,w,w,unlock door,open door,s")]
    [InlineData(".(enter portal)2w", "enter portal,w,w")]
    public void Speedwalk_parsing(string path, string expected)
    {
        Assert.Equal(expected.Split(','), Speedwalk.Parse(path, Dirs));
    }

    [Fact]
    public void Speedwalk_formatting_counts_runs_and_wraps_other_commands()
    {
        Assert.Equal(".3n2e", Speedwalk.Format(["n", "n", "north", "e", "east"], Dirs));
        Assert.Equal(".2n;.(enter portal)w", Speedwalk.Format(["n", "n", "enter portal", "w"], Dirs));
        Assert.Equal(".j;.(unlock door;open door)l", Speedwalk.Format(["ne", "unlock door;open door", "se"], Dirs));
        Assert.Equal("3new", Speedwalk.Compress("n|n|n|e|w", Dirs));
        var many = Enumerable.Repeat("s", 1001).ToList();
        Assert.Equal(".999s2s", Speedwalk.Format(many, Dirs));
    }

    [Fact]
    public void Speedwalk_round_trip()
    {
        var cmds = new[] { "n", "n", "e", "enter portal", "d", "sw", "sw", "sw" };
        var sw = Speedwalk.Format(cmds, Dirs);
        Assert.Equal(".2ne;.(enter portal)d3k", sw);
        Assert.Equal(cmds, Speedwalk.Parse(sw, Dirs));
    }

    [Fact]
    public void Path_reverse_and_expand_follow_cmud_examples()
    {
        Assert.Equal("ns3w", Speedwalk.Reverse("3ens", Dirs));
        Assert.Equal(".s2e2n", Speedwalk.Reverse(".2s2wn", Dirs));
        Assert.Equal(["n", "n", "n", "w", "e", "open door", "n"], Speedwalk.Expand("3nwe;open door;n", Dirs));
    }
}
