using System.Text;
using AzMud.Core.Model;

namespace AzMud.Client.Triggers;

/// <summary>
/// Assigns trigger captures that target variables (cMUD <c>&amp;var</c>, <c>&amp;{var}</c>, regex <c>(?var:...)</c>):
/// the host does this for every match, before the trigger's script runs.
/// </summary>
public static class VariableCaptureAssigner
{
    /// <summary>
    /// Stores <paramref name="value"/> in the variable named by <paramref name="path"/>, resolved and created as
    /// <see cref="Profile.ResolveVariable"/> does relative to <paramref name="scope"/> (the trigger's class). A path
    /// <c>name.key</c> sets one key of a record (database) variable. Returns the variable, or null when the path is
    /// unusable (cMUD's <c>&amp;7.key</c> / <c>&amp;.key</c> database-record forms are not supported).
    /// </summary>
    public static Variable? Assign(Profile profile, string path, string value, ClassFolder? scope)
    {
        path = path.Trim();
        var slash = path.LastIndexOf('/');
        var dot = path.IndexOf('.', slash + 1);
        if (dot == 0 || dot == slash + 1 && dot >= 0) return null;
        if (dot > 0)
        {
            var key = path[(dot + 1)..];
            if (key.Length == 0 || path[(slash + 1)..dot].All(char.IsAsciiDigit)) return null;
            var record = profile.ResolveVariable(path[..dot], scope, create: true);
            if (record is null) return null;
            record.Value = SetKey(record.Value, key, value);
            if (record.Type is VariableType.Auto or VariableType.String) record.Type = VariableType.Record;
            return record;
        }
        var v = profile.ResolveVariable(path, scope, create: true);
        if (v is null) return null;
        v.Value = value;
        if (v.Type is VariableType.StringList or VariableType.Record or VariableType.Json) v.Type = VariableType.Auto;
        return v;
    }

    /// <summary>Sets <paramref name="key"/> in a cMUD record text (<c>key=value|key2=value2</c>), quoting values that need it.</summary>
    public static string SetKey(string record, string key, string value)
    {
        var items = SplitItems(record);
        var formatted = key + "=" + (value.Contains('|') || value.Contains('"') ? "\"" + value.Replace("\"", "") + "\"" : value);
        var index = items.FindIndex(i => i.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase));
        if (index >= 0) items[index] = formatted;
        else items.Add(formatted);
        return string.Join('|', items.Where(i => i.Length > 0));
    }

    /// <summary>Splits record text on top-level <c>|</c>, keeping quoted and bracketed values intact.</summary>
    private static List<string> SplitItems(string text)
    {
        var items = new List<string>();
        if (string.IsNullOrEmpty(text)) return items;
        var sb = new StringBuilder();
        var depth = 0;
        var quoted = false;
        foreach (var c in text)
        {
            if (c == '"') quoted = !quoted;
            else if (!quoted && c is '(' or '{' or '[') depth++;
            else if (!quoted && c is ')' or '}' or ']') depth = Math.Max(0, depth - 1);
            if (c == '|' && !quoted && depth == 0)
            {
                items.Add(sb.ToString());
                sb.Clear();
                continue;
            }
            sb.Append(c);
        }
        items.Add(sb.ToString());
        return items;
    }
}
