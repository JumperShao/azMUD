using System.Text;
using AMud.Core.Mapping;
using AMud.Core.Model;

namespace AMud.ZScript.Runtime;

/// <summary>A speedwalk direction (cMUD Direction setting / <c>#DIR</c>).</summary>
/// <param name="Char">The single speedwalk character.</param>
/// <param name="Reverse">The reverse direction character, if any.</param>
/// <param name="Commands">MUD commands for this direction; the first is what speedwalking sends.</param>
/// <param name="MapDirection">The mapper direction.</param>
public sealed record DirectionDefinition(char Char, char? Reverse, IReadOnlyList<string> Commands, Direction MapDirection);

/// <summary>
/// The speedwalk direction table. Defaults to cMUD's stock "English Directions" package
/// (<c>n s e w u d</c> plus <c>h</c>=nw, <c>j</c>=ne, <c>k</c>=sw, <c>l</c>=se). Changes made with <c>#DIR</c> are
/// persisted in <see cref="Profile.Options"/> under <see cref="OptionKey"/>.
/// </summary>
public sealed class DirectionTable
{
    /// <summary>Profile option holding user-defined directions.</summary>
    public const string OptionKey = "ZScript.Directions";

    private readonly Dictionary<char, DirectionDefinition> _byChar = new();

    public DirectionTable() => Reset();

    public IReadOnlyCollection<DirectionDefinition> All => _byChar.Values;

    public void Reset()
    {
        _byChar.Clear();
        Define('n', 's', ["n", "north"], Direction.North);
        Define('s', 'n', ["s", "south"], Direction.South);
        Define('e', 'w', ["e", "east"], Direction.East);
        Define('w', 'e', ["w", "west"], Direction.West);
        Define('u', 'd', ["u", "up"], Direction.Up);
        Define('d', 'u', ["d", "down"], Direction.Down);
        Define('h', 'l', ["nw", "northwest"], Direction.NorthWest);
        Define('j', 'k', ["ne", "northeast"], Direction.NorthEast);
        Define('k', 'j', ["sw", "southwest"], Direction.SouthWest);
        Define('l', 'h', ["se", "southeast"], Direction.SouthEast);
    }

    public void Define(char c, char? reverse, IReadOnlyList<string> commands, Direction dir) =>
        _byChar[char.ToLowerInvariant(c)] = new DirectionDefinition(char.ToLowerInvariant(c), reverse, commands, dir);

    public bool Remove(char c) => _byChar.Remove(char.ToLowerInvariant(c));

    public DirectionDefinition? Get(char c) => _byChar.GetValueOrDefault(char.ToLowerInvariant(c));

    /// <summary>Every command that is a movement (for <c>%t</c> and mapper notification).</summary>
    public IEnumerable<string> AllCommands => _byChar.Values.SelectMany(d => d.Commands).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>The direction whose command list contains <paramref name="command"/>.</summary>
    public DirectionDefinition? FindByCommand(string command)
    {
        command = command.Trim();
        foreach (var d in _byChar.Values)
            if (d.Commands.Any(c => string.Equals(c, command, StringComparison.OrdinalIgnoreCase))) return d;
        return null;
    }

    public bool IsMovement(string command) => FindByCommand(command) is not null;

    /// <summary>Parses a mapper direction name (<c>n ne e se s sw w nw u d in out other</c> or the long names).</summary>
    public static Direction ParseMapDirection(string s) => s.Trim().ToLowerInvariant() switch
    {
        "n" or "north" => Direction.North,
        "ne" or "northeast" => Direction.NorthEast,
        "e" or "east" => Direction.East,
        "se" or "southeast" => Direction.SouthEast,
        "s" or "south" => Direction.South,
        "sw" or "southwest" => Direction.SouthWest,
        "w" or "west" => Direction.West,
        "nw" or "northwest" => Direction.NorthWest,
        "u" or "up" => Direction.Up,
        "d" or "down" => Direction.Down,
        "in" => Direction.In,
        "out" => Direction.Out,
        _ => Direction.Other,
    };

    // ------------------------------------------------------------------ persistence

    public void Load(Profile profile)
    {
        Reset();
        if (!profile.Options.TryGetValue(OptionKey, out var data) || string.IsNullOrWhiteSpace(data)) return;
        _byChar.Clear();
        foreach (var line in data.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length < 4 || parts[0].Length != 1) continue;
            char? rev = parts[1].Length == 1 ? parts[1][0] : null;
            Define(parts[0][0], rev, parts[2].Split('|'), Enum.TryParse<Direction>(parts[3], out var d) ? d : Direction.Other);
        }
    }

    public void Save(Profile profile) =>
        profile.Options[OptionKey] = string.Join('\n', _byChar.Values.Select(d =>
            $"{d.Char}\t{d.Reverse}\t{string.Join('|', d.Commands)}\t{d.MapDirection}"));

    // ------------------------------------------------------------------ speedwalk strings

    /// <summary>True if <paramref name="s"/> consists only of counts, direction characters and <c>(commands)</c>.</summary>
    public bool IsSpeedwalk(string s)
    {
        if (s.Length == 0) return false;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (char.IsAsciiDigit(c) || char.IsWhiteSpace(c)) continue;
            if (c == '(')
            {
                var close = s.IndexOf(')', i);
                if (close < 0) return false;
                i = close;
                continue;
            }
            if (Get(c) is null) return false;
        }
        return true;
    }

    /// <summary>
    /// Expands a speedwalk (<c>3n2e(open door;n)s</c>) into commands. <c>;</c> outside parentheses separates
    /// literal commands (<c>%pathexpand("3nwe;open door;n")</c>). Counts are limited to 999.
    /// </summary>
    public List<string> Expand(string path)
    {
        var result = new List<string>();
        foreach (var segment in SplitTopLevel(path))
        {
            var seg = segment.Trim();
            if (seg.Length == 0) continue;
            if (!IsSpeedwalk(seg))
            {
                result.Add(seg);
                continue;
            }
            var i = 0;
            while (i < seg.Length)
            {
                var count = 0;
                var hasCount = false;
                while (i < seg.Length && char.IsAsciiDigit(seg[i]))
                {
                    count = Math.Min(999, count * 10 + (seg[i] - '0'));
                    hasCount = true;
                    i++;
                }
                if (!hasCount) count = 1;
                if (i >= seg.Length) break;
                var c = seg[i];
                if (char.IsWhiteSpace(c))
                {
                    i++;
                    continue;
                }
                if (c == '(')
                {
                    var close = seg.IndexOf(')', i);
                    var inner = seg[(i + 1)..close];
                    for (var k = 0; k < count; k++)
                        foreach (var cmd in inner.Split(';'))
                            if (cmd.Trim().Length > 0) result.Add(cmd.Trim());
                    i = close + 1;
                    continue;
                }
                var def = Get(c);
                var send = def is { Commands.Count: > 0 } ? def.Commands[0] : c.ToString();
                for (var k = 0; k < count; k++) result.Add(send);
                i++;
            }
        }
        return result;
    }

    private static IEnumerable<string> SplitTopLevel(string path)
    {
        var depth = 0;
        var start = 0;
        for (var i = 0; i < path.Length; i++)
        {
            if (path[i] == '(') depth++;
            else if (path[i] == ')' && depth > 0) depth--;
            else if (path[i] == ';' && depth == 0)
            {
                yield return path[start..i];
                start = i + 1;
            }
        }
        yield return path[start..];
    }

    /// <summary>Compresses commands into a speedwalk string: <c>n|n|n|e|w</c> → <c>3new</c>.</summary>
    public string Compress(IEnumerable<string> commands)
    {
        var sb = new StringBuilder();
        char? last = null;
        var count = 0;
        void Flush()
        {
            if (last is null) return;
            if (count > 1) sb.Append(count);
            sb.Append(last.Value);
            last = null;
            count = 0;
        }
        foreach (var raw in commands)
        {
            var cmd = raw.Trim();
            if (cmd.Length == 0) continue;
            var d = FindByCommand(cmd);
            if (d is null)
            {
                Flush();
                sb.Append('(').Append(cmd).Append(')');
                continue;
            }
            if (last == d.Char && count < 999) count++;
            else
            {
                Flush();
                last = d.Char;
                count = 1;
            }
        }
        Flush();
        return sb.ToString();
    }

    /// <summary>Reverses a speedwalk: order reversed and each direction replaced by its reverse (<c>2s2wn</c> → <c>s2e2n</c>).</summary>
    public string Reverse(string path)
    {
        var steps = new List<string>();
        var i = 0;
        while (i < path.Length)
        {
            var start = i;
            while (i < path.Length && char.IsAsciiDigit(path[i])) i++;
            if (i >= path.Length) break;
            if (path[i] == '(')
            {
                var close = path.IndexOf(')', i);
                if (close < 0) close = path.Length - 1;
                steps.Add(path[start..(close + 1)]);
                i = close + 1;
                continue;
            }
            if (char.IsWhiteSpace(path[i]) || path[i] == ';')
            {
                i++;
                continue;
            }
            var count = path[start..i];
            var def = Get(path[i]);
            var rev = def?.Reverse ?? path[i];
            steps.Add(count + rev);
            i++;
        }
        steps.Reverse();
        return string.Concat(steps);
    }
}
