using AzMud.Core.Mapping;

namespace AzMud.Mapper.Model;

/// <summary>
/// cMUD map direction codes, exactly as stored in <c>ExitTbl.DirType</c>/<c>DirToType</c>,
/// <c>ObjectTbl.LabelDir</c> and package direction settings (<c>kind=8.subkind</c>).
/// Note that these differ from <see cref="Direction"/> in AzMud.Core above 9.
/// </summary>
public enum MapDir
{
    North = 0,
    NorthEast = 1,
    East = 2,
    SouthEast = 3,
    South = 4,
    SouthWest = 5,
    West = 6,
    NorthWest = 7,
    Up = 8,
    Down = 9,
    /// <summary>Non-standard exit; the command is in <c>ExitTbl.Name</c>.</summary>
    Other = 10,
    /// <summary>No direction (not drawn; as DirToType: no reverse / unknown).</summary>
    None = 11,
}

/// <summary>Helpers for <see cref="MapDir"/>.</summary>
public static class MapDirs
{
    /// <summary>The ten standard (drawable, speedwalkable) directions.</summary>
    public static readonly IReadOnlyList<MapDir> Standard =
    [
        MapDir.North, MapDir.NorthEast, MapDir.East, MapDir.SouthEast, MapDir.South,
        MapDir.SouthWest, MapDir.West, MapDir.NorthWest, MapDir.Up, MapDir.Down,
    ];

    /// <summary>Converts a raw stored code to a <see cref="MapDir"/> (unknown codes become <see cref="MapDir.None"/>).</summary>
    public static MapDir FromCode(int code) => code is >= 0 and <= 11 ? (MapDir)code : MapDir.None;

    /// <summary>True for n..nw, up and down.</summary>
    public static bool IsStandard(this MapDir d) => d is >= MapDir.North and <= MapDir.Down;

    /// <summary>True for the eight compass directions (drawn as lines between room edges).</summary>
    public static bool IsCompass(this MapDir d) => d is >= MapDir.North and <= MapDir.NorthWest;

    /// <summary>Opposite direction (n↔s, ne↔sw, u↔d). Other/None map to <see cref="MapDir.None"/>.</summary>
    public static MapDir Reverse(this MapDir d) => d switch
    {
        MapDir.North => MapDir.South,
        MapDir.NorthEast => MapDir.SouthWest,
        MapDir.East => MapDir.West,
        MapDir.SouthEast => MapDir.NorthWest,
        MapDir.South => MapDir.North,
        MapDir.SouthWest => MapDir.NorthEast,
        MapDir.West => MapDir.East,
        MapDir.NorthWest => MapDir.SouthEast,
        MapDir.Up => MapDir.Down,
        MapDir.Down => MapDir.Up,
        _ => MapDir.None,
    };

    /// <summary>Unit grid step for the direction: X east, Y south (screen), Z up.</summary>
    public static (int Dx, int Dy, int Dz) Delta(this MapDir d) => d switch
    {
        MapDir.North => (0, -1, 0),
        MapDir.NorthEast => (1, -1, 0),
        MapDir.East => (1, 0, 0),
        MapDir.SouthEast => (1, 1, 0),
        MapDir.South => (0, 1, 0),
        MapDir.SouthWest => (-1, 1, 0),
        MapDir.West => (-1, 0, 0),
        MapDir.NorthWest => (-1, -1, 0),
        MapDir.Up => (0, 0, 1),
        MapDir.Down => (0, 0, -1),
        _ => (0, 0, 0),
    };

    /// <summary>cMUD's short direction names as used by <c>DirTbl</c> and <c>#DIR</c> (n, ne, e, ..., u, d, other).</summary>
    public static string ShortName(this MapDir d) => d switch
    {
        MapDir.North => "n",
        MapDir.NorthEast => "ne",
        MapDir.East => "e",
        MapDir.SouthEast => "se",
        MapDir.South => "s",
        MapDir.SouthWest => "sw",
        MapDir.West => "w",
        MapDir.NorthWest => "nw",
        MapDir.Up => "u",
        MapDir.Down => "d",
        MapDir.Other => "other",
        _ => "",
    };

    /// <summary>Long direction names (north, northeast, ...).</summary>
    public static string LongName(this MapDir d) => d switch
    {
        MapDir.North => "north",
        MapDir.NorthEast => "northeast",
        MapDir.East => "east",
        MapDir.SouthEast => "southeast",
        MapDir.South => "south",
        MapDir.SouthWest => "southwest",
        MapDir.West => "west",
        MapDir.NorthWest => "northwest",
        MapDir.Up => "up",
        MapDir.Down => "down",
        MapDir.Other => "other",
        _ => "",
    };

    /// <summary>Parses a mapper direction name as accepted by <c>#DIR</c>'s mapdir argument and <c>%roomlink</c>
    /// (n, north, ne, northeast, u, up, other, ...).</summary>
    public static bool TryParse(string? text, out MapDir dir)
    {
        dir = MapDir.None;
        if (string.IsNullOrWhiteSpace(text)) return false;
        switch (text.Trim().ToLowerInvariant())
        {
            case "n": case "north": dir = MapDir.North; return true;
            case "ne": case "northeast": case "north-east": dir = MapDir.NorthEast; return true;
            case "e": case "east": dir = MapDir.East; return true;
            case "se": case "southeast": case "south-east": dir = MapDir.SouthEast; return true;
            case "s": case "south": dir = MapDir.South; return true;
            case "sw": case "southwest": case "south-west": dir = MapDir.SouthWest; return true;
            case "w": case "west": dir = MapDir.West; return true;
            case "nw": case "northwest": case "north-west": dir = MapDir.NorthWest; return true;
            case "u": case "up": dir = MapDir.Up; return true;
            case "d": case "down": dir = MapDir.Down; return true;
            case "o": case "other": dir = MapDir.Other; return true;
            default: return false;
        }
    }

    /// <summary>
    /// Converts to the AzMud.Core <see cref="Direction"/> enum. "Other" exits whose command is
    /// <c>in</c>/<c>enter</c> or <c>out</c>/<c>leave</c> map to <see cref="Direction.In"/>/<see cref="Direction.Out"/>.
    /// </summary>
    public static Direction ToCoreDirection(this MapDir d, string? command = null)
    {
        if (d.IsStandard()) return (Direction)(int)d;
        return command?.Trim().ToLowerInvariant() switch
        {
            "in" or "enter" => Direction.In,
            "out" or "leave" or "exit" => Direction.Out,
            _ => Direction.Other,
        };
    }

    /// <summary>Converts an AzMud.Core <see cref="Direction"/> to the cMUD code (In/Out become <see cref="MapDir.Other"/>).</summary>
    public static MapDir FromCoreDirection(Direction d) => (int)d <= 9 ? (MapDir)(int)d : MapDir.Other;
}
