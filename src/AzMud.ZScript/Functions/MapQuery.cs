using System.Globalization;
using System.Text.RegularExpressions;
using AzMud.Core.Mapping;

namespace AzMud.ZScript.Functions;

/// <summary>
/// Runs the SQL WHERE clauses used with <c>%mapquery</c> and <c>#MAPQUERY</c> (e.g. <c>[Name] like 'road%' AND ZoneID = 12</c>).
/// The map runs them itself when it can (<see cref="IMapService.QueryRooms"/>: SQLite over the cMUD map file). For
/// other maps they are evaluated here against <see cref="IMapService"/> rooms. Supported: <c>AND</c>, <c>OR</c>, <c>NOT</c>,
/// parentheses, <c>LIKE</c> (with <c>%</c> and <c>_</c>) and the comparison operators; columns <c>Name</c>, <c>Desc</c>,
/// <c>ZoneID</c>, <c>ObjID</c>/<c>RefNum</c> (room id), <c>IDName</c> (short name), <c>Notes</c>, and room properties by name.
/// </summary>
internal static class MapQuery
{
    /// <summary>The keys of the matching rooms. Throws when the map rejects the SQL.</summary>
    public static List<int> Run(IMapService map, string where)
    {
        if (map.QueryRooms(where) is { } keys) return keys.ToList();
        return Evaluate(map, where);
    }

    /// <summary>Evaluates the clause against the rooms of <paramref name="map"/> (no SQL engine).</summary>
    public static List<int> Evaluate(IMapService map, string where)
    {
        var tokens = Tokenize(where);
        var pos = 0;
        var predicate = ParseOr(tokens, ref pos);
        // Narrow the candidates with the longest literal of a Name LIKE, then filter exactly.
        var hint = tokens.Select((t, i) => (t, i))
            .Where(x => x.i + 2 < tokens.Count && IsColumn(x.t, "name") && tokens[x.i + 1].Equals("like", StringComparison.OrdinalIgnoreCase))
            .Select(x => Unquote(tokens[x.i + 2]).Split('%', '_').OrderByDescending(s => s.Length).FirstOrDefault() ?? "")
            .FirstOrDefault() ?? "";
        var candidates = map.FindRooms(hint);
        if (candidates.Count == 0 && hint.Length > 0) candidates = map.FindRooms("");
        return candidates.Where(r => predicate(r)).Select(r => r.Id).ToList();
    }

    private static List<string> Tokenize(string s)
    {
        var tokens = new List<string>();
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '\'')
            {
                var j = i + 1;
                while (j < s.Length && !(s[j] == '\'' && (j + 1 >= s.Length || s[j + 1] != '\''))) j += s[j] == '\'' ? 2 : 1;
                tokens.Add(s[i..Math.Min(s.Length, j + 1)]);
                i = j + 1;
                continue;
            }
            if (c == '[')
            {
                var j = s.IndexOf(']', i);
                if (j < 0) j = s.Length - 1;
                tokens.Add(s[(i + 1)..j]);
                i = j + 1;
                continue;
            }
            if (c is '(' or ')' or '=') { tokens.Add(c.ToString()); i++; continue; }
            if (c is '<' or '>' or '!')
            {
                if (i + 1 < s.Length && s[i + 1] is '=' or '>') { tokens.Add(s.Substring(i, 2)); i += 2; }
                else { tokens.Add(c.ToString()); i++; }
                continue;
            }
            var k = i;
            while (k < s.Length && !char.IsWhiteSpace(s[k]) && s[k] is not ('(' or ')' or '=' or '<' or '>' or '!' or '\'')) k++;
            tokens.Add(s[i..k]);
            i = k;
        }
        return tokens;
    }

    private static bool IsColumn(string token, string name) => string.Equals(token, name, StringComparison.OrdinalIgnoreCase);

    private static string Unquote(string token) => token.Length >= 2 && token[0] == '\'' ? token[1..^1].Replace("''", "'") : token;

    private static Func<RoomInfo, bool> ParseOr(List<string> t, ref int pos)
    {
        var left = ParseAnd(t, ref pos);
        while (pos < t.Count && t[pos].Equals("or", StringComparison.OrdinalIgnoreCase))
        {
            pos++;
            var l = left;
            var r = ParseAnd(t, ref pos);
            left = room => l(room) || r(room);
        }
        return left;
    }

    private static Func<RoomInfo, bool> ParseAnd(List<string> t, ref int pos)
    {
        var left = ParseFactor(t, ref pos);
        while (pos < t.Count && t[pos].Equals("and", StringComparison.OrdinalIgnoreCase))
        {
            pos++;
            var l = left;
            var r = ParseFactor(t, ref pos);
            left = room => l(room) && r(room);
        }
        return left;
    }

    private static Func<RoomInfo, bool> ParseFactor(List<string> t, ref int pos)
    {
        if (pos >= t.Count) return _ => true;
        if (t[pos].Equals("not", StringComparison.OrdinalIgnoreCase))
        {
            pos++;
            var inner = ParseFactor(t, ref pos);
            return room => !inner(room);
        }
        if (t[pos] == "(")
        {
            pos++;
            var inner = ParseOr(t, ref pos);
            if (pos < t.Count && t[pos] == ")") pos++;
            return inner;
        }
        var column = t[pos++];
        if (pos + 1 > t.Count) return _ => false;
        var op = t[pos++].ToLowerInvariant();
        var negate = false;
        if (op == "not" && pos < t.Count)
        {
            negate = true;
            op = t[pos++].ToLowerInvariant();
        }
        var value = pos < t.Count ? Unquote(t[pos++]) : "";
        if (op == "like")
        {
            var regex = new Regex("^" + Regex.Escape(value).Replace("%", ".*").Replace("_", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            return room => regex.IsMatch(Column(room, column)) != negate;
        }
        return room =>
        {
            var actual = Column(room, column);
            int cmp;
            if (double.TryParse(actual, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) &&
                double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var b)) cmp = a.CompareTo(b);
            else cmp = string.Compare(actual, value, StringComparison.OrdinalIgnoreCase);
            return op switch
            {
                "=" => cmp == 0,
                "<>" or "!=" => cmp != 0,
                "<" => cmp < 0,
                ">" => cmp > 0,
                "<=" => cmp <= 0,
                ">=" => cmp >= 0,
                _ => false,
            };
        };
    }

    private static string Column(RoomInfo room, string column) => column.ToLowerInvariant() switch
    {
        "name" => room.Name,
        "desc" or "description" => room.Description,
        "zoneid" or "zone" => room.ZoneId.ToString(CultureInfo.InvariantCulture),
        "objid" or "refnum" or "id" or "roomid" => room.Id.ToString(CultureInfo.InvariantCulture),
        "idname" or "shortname" => room.ShortName ?? "",
        "notes" => room.Notes ?? "",
        _ => room.Properties.TryGetValue(column, out var p) ? p : "",
    };
}
