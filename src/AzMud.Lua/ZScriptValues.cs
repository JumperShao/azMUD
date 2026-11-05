using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AzMud.Core.Model;

namespace AzMud.Lua;

/// <summary>
/// Conversions between the plain .NET values that cross the Lua ⇄ zScript boundary (see <see cref="IZScriptBridge"/>)
/// and cMUD's textual representations: string lists (<c>a|b|c</c>), records (<c>key=value|key2=value2</c>) and
/// numbers. Nested structures are represented as JSON, as cMUD 3.x does internally.
/// </summary>
public static class ZScriptValues
{
    /// <summary>Formats a number the way Lua 5.1 / cMUD print it: integral values without a decimal point, otherwise up to 14 significant digits.</summary>
    public static string FormatNumber(double value)
    {
        if (double.IsNaN(value)) return "nan";
        if (double.IsPositiveInfinity(value)) return "inf";
        if (double.IsNegativeInfinity(value)) return "-inf";
        if (Math.Abs(value) < 1e15 && value == Math.Floor(value))
            return ((long)value).ToString(CultureInfo.InvariantCulture);
        return value.ToString("G14", CultureInfo.InvariantCulture).Replace("E+", "e+").Replace("E-", "e-");
    }

    /// <summary>
    /// Converts a value to cMUD text: null → "", booleans → "1"/"0", numbers per <see cref="FormatNumber"/>,
    /// flat lists → <c>a|b|c</c> (items containing '|' are double-quoted), flat records → <c>k=v|k2=v2</c>,
    /// nested structures → JSON.
    /// </summary>
    public static string ToText(object? value)
    {
        switch (value)
        {
            case null: return "";
            case string s: return s;
            case bool b: return b ? "1" : "0";
            case double d: return FormatNumber(d);
            case float f: return FormatNumber(f);
            case decimal m: return FormatNumber((double)m);
            case IConvertible c when IsInteger(value): return Convert.ToInt64(c, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
            case SettingItem item: return item.Name;
        }
        if (AsDictionary(value) is { } dict)
        {
            if (dict.Values.Any(IsStructured) || dict.Any(kv => kv.Key.IndexOfAny(['|', '=']) >= 0 || ToText(kv.Value).Contains('|')))
                return ToJson(value);
            return string.Join("|", dict.Select(kv => kv.Key + "=" + ToText(kv.Value)));
        }
        if (AsList(value) is { } list)
        {
            if (list.Any(IsStructured)) return ToJson(value);
            return string.Join("|", list.Select(item =>
            {
                var s = ToText(item);
                return s.Contains('|') ? "\"" + s + "\"" : s;
            }));
        }
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary>Splits a cMUD string list. Items wrapped in double quotes may contain '|'. A JSON array is also accepted.</summary>
    public static List<string> ParseList(string text)
    {
        var result = new List<string>();
        if (text.Length == 0) return result;
        if (text[0] == '[' && TryParseJson(text, out var json) && json is List<object?> jl)
        {
            result.AddRange(jl.Select(ToText));
            return result;
        }
        var sb = new StringBuilder();
        var quoted = false;
        var depth = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"' && depth == 0) { quoted = !quoted; continue; }
            if (!quoted)
            {
                if (c is '{' or '(') depth++;
                else if (c is '}' or ')' && depth > 0) depth--;
                else if (c == '|' && depth == 0)
                {
                    result.Add(sb.ToString());
                    sb.Clear();
                    continue;
                }
            }
            sb.Append(c);
        }
        result.Add(sb.ToString());
        return result;
    }

    /// <summary>Parses a cMUD record (<c>key=value|key2=value2</c>) or a JSON object into a dictionary (keys case-insensitive).</summary>
    public static Dictionary<string, object?> ParseRecord(string text)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (text.Length == 0) return result;
        if (text[0] == '{' && TryParseJson(text, out var json) && json is Dictionary<string, object?> jd)
        {
            foreach (var kv in jd) result[kv.Key] = kv.Value;
            return result;
        }
        foreach (var item in ParseList(text))
        {
            var eq = item.IndexOf('=');
            if (eq < 0) result[item] = "";
            else result[item[..eq]] = item[(eq + 1)..];
        }
        return result;
    }

    /// <summary>
    /// Returns a variable's value as a .NET value according to its type: numbers for Integer/Float (and Auto values that
    /// are canonical numbers), lists for string lists (and Auto values containing '|'), dictionaries for records, parsed
    /// JSON for Json. Literal and expanded strings, azMUD expressions and COM values are returned as their stored text
    /// (expanding or evaluating them is the zScript engine's job).
    /// </summary>
    public static object? FromVariable(Variable variable)
    {
        var v = variable.Value ?? "";
        switch (variable.Type)
        {
            case VariableType.String:
            case VariableType.ExpandedString:
            case VariableType.Expression:
            case VariableType.Array:
            case VariableType.ComObject:
                return v;
            case VariableType.Integer:
                if (long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l)) return l;
                return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var di) ? di : v;
            case VariableType.Float:
                return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var df) ? df : v;
            case VariableType.StringList:
                return ParseList(v).Cast<object?>().ToList();
            case VariableType.Record:
                return ParseRecord(v);
            case VariableType.Json:
                return TryParseJson(v, out var j) ? j : v;
            default:
                if (TryParseCanonicalNumber(v, out var n)) return n;
                if (v.Contains('|')) return ParseList(v).Cast<object?>().ToList();
                return v;
        }
    }

    /// <summary>
    /// Stores a .NET value into a variable, choosing the cMUD type: lists become string lists (sorted when the variable
    /// is <see cref="Variable.Sorted"/>), dictionaries records, nested structures JSON. Integer/Float/String types are
    /// kept when the new value fits them; literal/expanded strings and expressions keep their type for string values.
    /// </summary>
    public static void AssignVariable(Variable variable, object? value)
    {
        switch (value)
        {
            case null:
                variable.Value = "";
                return;
            case string s:
                variable.Value = s;
                if (variable.Type is VariableType.Integer or VariableType.Float && !TryParseCanonicalNumber(s, out _)
                    || variable.Type is VariableType.StringList or VariableType.Record or VariableType.Json)
                    variable.Type = VariableType.Auto;
                return;
            case bool b:
                variable.Value = b ? "1" : "0";
                if (variable.Type is not (VariableType.Integer or VariableType.String)) variable.Type = VariableType.Auto;
                return;
            case double or float or decimal:
                var d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                variable.Value = FormatNumber(d);
                if (variable.Type == VariableType.Integer && d != Math.Floor(d)) variable.Type = VariableType.Float;
                else if (variable.Type is not (VariableType.Integer or VariableType.Float or VariableType.String)) variable.Type = VariableType.Auto;
                return;
        }
        if (IsInteger(value))
        {
            variable.Value = ToText(value);
            if (variable.Type is not (VariableType.Integer or VariableType.Float or VariableType.String)) variable.Type = VariableType.Auto;
            return;
        }
        if (AsDictionary(value) is { } dict)
        {
            variable.Value = ToText(dict);
            variable.Type = VariableType.Record;
            return;
        }
        if (AsList(value) is { } list)
        {
            var nested = list.Any(IsStructured);
            if (!nested && variable.Sorted)
                list = list.Select(ToText).Order(StringComparer.OrdinalIgnoreCase).Cast<object?>().ToList();
            variable.Value = nested ? ToJson(list) : ToText(list);
            variable.Type = nested ? VariableType.Json : VariableType.StringList;
            return;
        }
        variable.Value = ToText(value);
    }

    /// <summary>
    /// cMUD's numeric variable type codes (<c>%vartype</c>, Lua <c>vartype</c>): 0 Auto, 1 Integer, 2 String (expanded),
    /// 3 String (literal), 4 String list, 5 Record, 6 Array, 7 Float, 8 COM object. azMUD's JSON variables report 5 and
    /// its expression variables 2.
    /// </summary>
    public static int ToCmudVarType(VariableType type) => type switch
    {
        VariableType.Integer => 1,
        VariableType.ExpandedString or VariableType.Expression => 2,
        VariableType.String => 3,
        VariableType.StringList => 4,
        VariableType.Record or VariableType.Json => 5,
        VariableType.Array => 6,
        VariableType.Float => 7,
        VariableType.ComObject => 8,
        _ => 0,
    };

    /// <summary>Inverse of <see cref="ToCmudVarType"/> (2 is an expanded string; unknown codes are Auto).</summary>
    public static VariableType FromCmudVarType(int code) => code switch
    {
        1 => VariableType.Integer,
        2 => VariableType.ExpandedString,
        3 => VariableType.String,
        4 => VariableType.StringList,
        5 => VariableType.Record,
        6 => VariableType.Array,
        7 => VariableType.Float,
        8 => VariableType.ComObject,
        _ => VariableType.Auto,
    };

    /// <summary>Parses JSON into null/bool/long/double/string/<see cref="List{T}"/>/<see cref="Dictionary{TKey,TValue}"/>.</summary>
    public static bool TryParseJson(string text, out object? value)
    {
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            value = FromJson(doc.RootElement);
            return true;
        }
        catch (JsonException)
        {
            value = null;
            return false;
        }
    }

    /// <summary>Serialises a value (primitives, lists, dictionaries) as JSON.</summary>
    public static string ToJson(object? value)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
            WriteJson(w, value, 0);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    internal static bool TryParseCanonicalNumber(string s, out object number)
    {
        number = 0L;
        if (s.Length == 0 || s.Length > 20) return false;
        if (long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l)
            && l.ToString(CultureInfo.InvariantCulture) == s)
        {
            number = l;
            return true;
        }
        if (double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)
            && FormatNumber(d) == s)
        {
            number = d;
            return true;
        }
        return false;
    }

    internal static bool IsInteger(object? v) => v is int or long or short or byte or sbyte or uint or ulong or ushort;

    private static bool IsStructured(object? v) => v is not null && v is not string && (AsDictionary(v) is not null || AsList(v) is not null);

    internal static IReadOnlyDictionary<string, object?>? AsDictionary(object? value) => value switch
    {
        IReadOnlyDictionary<string, object?> d => d,
        IDictionary<string, object?> d => d.ToDictionary(kv => kv.Key, kv => kv.Value),
        IDictionary d => d.Keys.Cast<object>().ToDictionary(k => Convert.ToString(k, CultureInfo.InvariantCulture) ?? "", k => d[k]),
        _ => null,
    };

    internal static IReadOnlyList<object?>? AsList(object? value) => value switch
    {
        string => null,
        IReadOnlyList<object?> l => l,
        IEnumerable e when AsDictionary(value) is null => e.Cast<object?>().ToList(),
        _ => null,
    };

    private static object? FromJson(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => e.EnumerateObject().Aggregate(new Dictionary<string, object?>(), (d, p) => { d[p.Name] = FromJson(p.Value); return d; }),
        JsonValueKind.Array => e.EnumerateArray().Select(FromJson).ToList(),
        JsonValueKind.String => e.GetString(),
        JsonValueKind.Number => e.TryGetInt64(out var l) ? (object)l : e.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    private static void WriteJson(Utf8JsonWriter w, object? value, int depth)
    {
        if (depth > 100) throw new InvalidOperationException("value is nested too deeply to convert to JSON");
        switch (value)
        {
            case null: w.WriteNullValue(); return;
            case string s: w.WriteStringValue(s); return;
            case bool b: w.WriteBooleanValue(b); return;
            case double d when double.IsFinite(d): w.WriteNumberValue(d); return;
            case double: w.WriteNullValue(); return;
            case float f: w.WriteNumberValue(f); return;
            case decimal m: w.WriteNumberValue(m); return;
            case SettingItem item: w.WriteStringValue(item.Name); return;
        }
        if (IsInteger(value)) { w.WriteNumberValue(Convert.ToInt64(value, CultureInfo.InvariantCulture)); return; }
        if (AsDictionary(value) is { } dict)
        {
            w.WriteStartObject();
            foreach (var kv in dict)
            {
                w.WritePropertyName(kv.Key);
                WriteJson(w, kv.Value, depth + 1);
            }
            w.WriteEndObject();
            return;
        }
        if (AsList(value) is { } list)
        {
            w.WriteStartArray();
            foreach (var item in list) WriteJson(w, item, depth + 1);
            w.WriteEndArray();
            return;
        }
        w.WriteStringValue(Convert.ToString(value, CultureInfo.InvariantCulture));
    }
}
