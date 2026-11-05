using AzMud.Core.Model;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Directions;

/// <summary>
/// One cMUD direction setting (package <c>kind=8</c>, or <c>#DIR dirchar[revchar] "cmd|cmd" mapdir</c>).
/// </summary>
/// <param name="SpeedwalkChar">The single speedwalk character (<c>name</c> column).</param>
/// <param name="Commands">MUD commands for the direction (<c>val</c> string list). The first is what speedwalking sends;
/// every item is recognised as a movement in this direction.</param>
/// <param name="MapDirection">The mapper direction (<c>subkind</c>).</param>
/// <param name="ReverseChar">Speedwalk character of the reverse direction (<c>opt</c>/<c>userint</c>), or <c>'\0'</c>.</param>
public sealed record DirectionDefinition(char SpeedwalkChar, IReadOnlyList<string> Commands, MapDir MapDirection, char ReverseChar = '\0')
{
    /// <summary>The command speedwalking sends (first item of <see cref="Commands"/>).</summary>
    public string Command => Commands.Count > 0 ? Commands[0] : SpeedwalkChar.ToString();

    /// <summary>The longest command, used for "full" names (<c>%reversedir(dir,1)</c>, door commands).</summary>
    public string LongCommand => Commands.Count > 0 ? Commands.MaxBy(c => c.Length)! : Command;

    /// <summary>
    /// Builds a definition from package columns: <c>name</c> (speedwalk char), <c>val</c> (commands, '|' separated),
    /// <c>subkind</c> (map direction) and <c>userint</c>/<c>opt</c> (ASCII of the reverse char).
    /// </summary>
    public static DirectionDefinition FromPackage(string name, string value, int subkind, int reverseAscii) =>
        new(name.Length > 0 ? name[0] : '\0',
            value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            MapDirs.FromCode(subkind),
            reverseAscii is > 0 and < 0x10000 ? (char)reverseAscii : '\0');

    /// <summary>
    /// Converts a direction setting from the profile tree (<see cref="DirectionSetting"/>: package kind 8, <c>#DIR</c>).
    /// Returns null for a setting with neither a character nor commands. A setting that is not a map direction
    /// (<see cref="DirectionSetting.MapDirection"/> null) becomes <see cref="MapDir.None"/>: it is still recognised as a
    /// command for speedwalks, but never moves the map.
    /// </summary>
    public static DirectionDefinition? FromSetting(DirectionSetting setting)
    {
        var commands = setting.Commands.Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        if (setting.Character.Length == 0 && commands.Count == 0) return null;
        var dir = setting.MapDirection is { } d ? MapDirs.FromCoreDirection(d) : MapDir.None;
        return new DirectionDefinition(
            setting.Character.Length > 0 ? setting.Character[0] : '\0',
            commands,
            dir,
            setting.ReverseCharacter is { Length: > 0 } r ? r[0] : '\0');
    }

    /// <summary>Parses the arguments of <c>#DIR dirchar[revchar] dircommand [mapdir]</c>.</summary>
    public static DirectionDefinition FromDirCommand(string chars, string commands, string? mapDir = null)
    {
        var dir = MapDirs.TryParse(mapDir, out var d) ? d : MapDir.Other;
        if (mapDir is null && commands.Length > 0)
        {
            var first = commands.Split('|')[0];
            if (MapDirs.TryParse(first, out var guessed)) dir = guessed;
        }
        return new DirectionDefinition(chars.Length > 0 ? chars[0] : '\0',
            commands.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            dir, chars.Length > 1 ? chars[1] : '\0');
    }
}

/// <summary>
/// The set of direction settings used for speedwalks and movement recognition. Defaults to cMUD's stock
/// "English Directions" package (n s e w u d, h=nw j=ne k=sw l=se).
/// </summary>
public sealed class DirectionTable
{
    private readonly List<DirectionDefinition> _definitions;
    private readonly Dictionary<char, DirectionDefinition> _byChar = new();
    private readonly Dictionary<string, DirectionDefinition> _byCommand = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<MapDir, DirectionDefinition> _byMapDir = new();

    /// <summary>Creates a table from definitions; earlier definitions win on conflicts.</summary>
    public DirectionTable(IEnumerable<DirectionDefinition> definitions)
    {
        _definitions = definitions.ToList();
        foreach (var d in _definitions)
        {
            if (d.SpeedwalkChar != '\0') _byChar.TryAdd(d.SpeedwalkChar, d);
            foreach (var c in d.Commands) _byCommand.TryAdd(c, d);
            if (d.MapDirection.IsStandard()) _byMapDir.TryAdd(d.MapDirection, d);
        }
    }

    /// <summary>cMUD's stock English Directions package.</summary>
    public static DirectionTable English { get; } = new(
    [
        new('n', ["n", "north"], MapDir.North, 's'),
        new('s', ["s", "south"], MapDir.South, 'n'),
        new('w', ["w", "west"], MapDir.West, 'e'),
        new('e', ["e", "east"], MapDir.East, 'w'),
        new('u', ["u", "up"], MapDir.Up, 'd'),
        new('d', ["d", "down"], MapDir.Down, 'u'),
        new('h', ["nw", "northwest"], MapDir.NorthWest, 'l'),
        new('j', ["ne", "northeast"], MapDir.NorthEast, 'k'),
        new('k', ["sw", "southwest"], MapDir.SouthWest, 'j'),
        new('l', ["se", "southeast"], MapDir.SouthEast, 'h'),
    ]);

    /// <summary>
    /// Builds a table from a map's <c>DirTbl</c> (speedwalk chars and reverse ids), using English command names.
    /// </summary>
    public static DirectionTable FromMap(MapDatabase db)
    {
        if (db.DirectionRows.Count == 0) return English;
        var rows = db.DirectionRows.OrderBy(r => r.Id).ToList();
        var defs = new List<DirectionDefinition>();
        foreach (var row in rows)
        {
            var dir = row.Direction;
            if (!dir.IsStandard() || row.SpeedwalkChar == '\0') continue;
            var reverse = db.DirectionRows.Get(row.ReverseId)?.SpeedwalkChar ?? '\0';
            var english = English.ForMapDirection(dir);
            IReadOnlyList<string> commands = english?.Commands ?? [dir.ShortName(), dir.LongName()];
            defs.Add(new DirectionDefinition(row.SpeedwalkChar, commands, dir, reverse));
        }
        return defs.Count == 0 ? English : new DirectionTable(defs);
    }

    /// <summary>Returns a new table where <paramref name="overrides"/> (e.g. package direction settings) take precedence.</summary>
    public DirectionTable With(IEnumerable<DirectionDefinition> overrides) => new(overrides.Concat(_definitions));

    /// <summary>
    /// Returns a new table where the enabled direction settings of <paramref name="profile"/>
    /// (<c>Profile.Active&lt;DirectionSetting&gt;()</c>, in priority order) take precedence over this table.
    /// </summary>
    public DirectionTable With(Profile profile) =>
        With(profile.Active<DirectionSetting>().Select(DirectionDefinition.FromSetting).OfType<DirectionDefinition>());

    /// <summary>All definitions, in priority order.</summary>
    public IReadOnlyList<DirectionDefinition> Definitions => _definitions;

    /// <summary>Definition for a speedwalk character (case-sensitive, like cMUD).</summary>
    public DirectionDefinition? ForChar(char c) => _byChar.GetValueOrDefault(c);

    /// <summary>Definition whose command list contains <paramref name="command"/> (case-insensitive).</summary>
    public DirectionDefinition? ForCommand(string command) => _byCommand.GetValueOrDefault(command.Trim());

    /// <summary>Definition for a standard map direction.</summary>
    public DirectionDefinition? ForMapDirection(MapDir dir) => _byMapDir.GetValueOrDefault(dir);

    /// <summary>The command sent for a standard map direction (e.g. <c>n</c>, <c>ne</c>).</summary>
    public string CommandFor(MapDir dir) => ForMapDirection(dir)?.Command ?? dir.ShortName();

    /// <summary>The long command for a map direction (e.g. <c>north</c>).</summary>
    public string LongCommandFor(MapDir dir) => ForMapDirection(dir)?.LongCommand ?? dir.LongName();

    /// <summary>The speedwalk character for a map direction, or <c>'\0'</c>.</summary>
    public char CharFor(MapDir dir) => ForMapDirection(dir)?.SpeedwalkChar ?? '\0';

    /// <summary>
    /// Resolves a movement command to its map direction: first the command lists, then speedwalk characters, then
    /// cMUD direction names ("north", "ne"...).
    /// </summary>
    public bool TryGetDirection(string command, out MapDir dir)
    {
        var def = ForCommand(command);
        if (def is not null)
        {
            dir = def.MapDirection;
            return true;
        }
        return MapDirs.TryParse(command, out dir) && dir.IsStandard();
    }

    /// <summary>The reverse definition of <paramref name="def"/> (via its reverse char, or the opposite map direction).</summary>
    public DirectionDefinition? Reverse(DirectionDefinition def)
    {
        if (def.ReverseChar != '\0' && ForChar(def.ReverseChar) is { } byChar) return byChar;
        var rev = def.MapDirection.Reverse();
        return rev == MapDir.None ? null : ForMapDirection(rev);
    }

    /// <summary>Reverses a direction given as a command or speedwalk char (<c>%reversedir</c>).</summary>
    /// <param name="direction">Command (<c>north</c>, <c>n</c>) or speedwalk char.</param>
    /// <param name="full">Return the long command instead of the speedwalk character.</param>
    public string? ReverseDirection(string direction, bool full = false)
    {
        var def = ForCommand(direction) ?? (direction.Length == 1 ? ForChar(direction[0]) : null);
        if (def is null && MapDirs.TryParse(direction, out var md)) def = ForMapDirection(md);
        if (def is null) return null;
        var rev = Reverse(def);
        if (rev is null) return null;
        return full ? rev.LongCommand : rev.SpeedwalkChar.ToString();
    }
}
