using System.Globalization;
using System.Text;
using System.Text.Json;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// Conversions between <see cref="ZValue"/> collections and their cMUD string formats
/// (<c>a|"b|c"|d</c> lists, <c>key=value|key2="x|y"</c> records) and JSON (cMUD v3 <c>%json</c>).
/// </summary>
public static class ZFormat
{
    /// <summary>Splits a list/record string at top-level <c>|</c> separators (outside quoted items and braces).</summary>
    public static List<string> SplitItems(string s)
    {
        var items = new List<string>();
        if (s.Length == 0) return items;
        var start = 0;
        var i = 0;
        var depth = 0;
        var itemStart = true;
        while (i < s.Length)
        {
            var c = s[i];
            if (itemStart && c == '"')
            {
                // Quoted item (or quoted record value, see below): skip to the closing quote.
                var close = FindQuotedEnd(s, i);
                if (close > 0)
                {
                    i = close + 1;
                    itemStart = false;
                    continue;
                }
            }
            itemStart = false;
            if (c == '{') depth++;
            else if (c == '}' && depth > 0) depth--;
            else if (c == '|' && depth == 0)
            {
                items.Add(s[start..i]);
                start = i + 1;
                itemStart = true;
            }
            else if (c == '=' && depth == 0 && i + 1 < s.Length && s[i + 1] == '"')
            {
                // key="quoted value"
                itemStart = true;
            }
            i++;
        }
        items.Add(s[start..]);
        return items;
    }

    private static int FindQuotedEnd(string s, int open)
    {
        for (var j = open + 1; j < s.Length; j++)
        {
            if (s[j] != '"') continue;
            if (j + 1 < s.Length && s[j + 1] == '"')
            {
                j++;
                continue;
            }
            // A closing quote must end the item.
            if (j + 1 == s.Length || s[j + 1] == '|') return j;
        }
        return -1;
    }

    /// <summary>True if <paramref name="s"/> contains a <c>|</c> outside quotes and braces.</summary>
    public static bool HasTopLevelSeparator(string s) => s.Contains('|') && SplitItems(s).Count > 1;

    /// <summary>Removes the quoting of a list item or record value: <c>"a|b"</c> → <c>a|b</c>, <c>{a|b}</c> → <c>a|b</c>.</summary>
    public static string UnquoteItem(string item)
    {
        if (item.Length >= 2 && item[0] == '"' && item[^1] == '"') return item[1..^1].Replace("\"\"", "\"");
        if (item.Length >= 2 && item[0] == '{' && item[^1] == '}' && MatchingBrace(item, 0) == item.Length - 1) return item[1..^1];
        return item;
    }

    private static int MatchingBrace(string s, int open)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] == '{') depth++;
            else if (s[i] == '}' && --depth == 0) return i;
        }
        return -1;
    }

    /// <summary>Parses a string list. The empty string is an empty list; surrounding braces are removed.</summary>
    public static ZList ParseList(string s)
    {
        var list = new ZList();
        if (s.Length == 0) return list;
        s = StripOuterBraces(s);
        if (s.Length == 0) return list;
        foreach (var item in SplitItems(s)) list.Add(UnquoteItem(item));
        return list;
    }

    /// <summary>Parses a record (<c>k=v|k2=v2</c>). Items without <c>=</c> become keys with empty values.</summary>
    public static ZRecord ParseRecord(string s)
    {
        var rec = new ZRecord();
        if (s.Length == 0) return rec;
        s = StripOuterBraces(s);
        foreach (var item in SplitItems(s))
        {
            if (item.Length == 0) continue;
            var eq = item.IndexOf('=');
            if (eq <= 0)
            {
                rec[UnquoteItem(item)] = ZValue.Empty;
                continue;
            }
            rec[item[..eq].Trim()] = UnquoteItem(item[(eq + 1)..]);
        }
        return rec;
    }

    /// <summary>Converts a list of <c>key=value</c> strings into a record.</summary>
    public static ZRecord ListToRecord(ZList list)
    {
        var rec = new ZRecord();
        foreach (var item in list)
        {
            if (item.Kind == ZValueKind.Record)
            {
                foreach (var (k, v) in (ZRecord)item.AsRecord()) rec[k] = v;
                continue;
            }
            var s = item.AsString();
            var eq = s.IndexOf('=');
            if (eq > 0) rec[s[..eq].Trim()] = UnquoteItem(s[(eq + 1)..]);
            else if (s.Length > 0) rec[s] = ZValue.Empty;
        }
        return rec;
    }

    /// <summary>True if every top-level item of <paramref name="s"/> is a <c>key=value</c> pair.</summary>
    public static bool LooksLikeRecord(string s)
    {
        if (s.IndexOf('=') <= 0) return false;
        s = StripOuterBraces(s);
        foreach (var item in SplitItems(s))
        {
            var eq = item.IndexOf('=');
            if (eq <= 0) return false;
            var key = item[..eq];
            if (key.Trim().Length == 0 || key.IndexOfAny(['"', '{', '}']) >= 0) return false;
        }
        return true;
    }

    private static string StripOuterBraces(string s)
    {
        if (s.Length >= 2 && s[0] == '{' && s[^1] == '}' && MatchingBrace(s, 0) == s.Length - 1) return s[1..^1];
        return s;
    }

    /// <summary>Formats a list in cMUD string format, quoting items that contain <c>|</c>.</summary>
    public static string FormatList(ZList list)
    {
        if (list.Count == 0) return "";
        var sb = new StringBuilder();
        for (var i = 0; i < list.Count; i++)
        {
            if (i > 0) sb.Append('|');
            AppendItem(sb, list[i]);
        }
        return sb.ToString();
    }

    /// <summary>Formats a record in cMUD string format.</summary>
    public static string FormatRecord(ZRecord rec)
    {
        var sb = new StringBuilder();
        var first = true;
        foreach (var (k, v) in rec)
        {
            if (!first) sb.Append('|');
            first = false;
            sb.Append(k).Append('=');
            AppendItem(sb, v);
        }
        return sb.ToString();
    }

    private static void AppendItem(StringBuilder sb, ZValue item)
    {
        var s = item.AsString();
        if (s.Contains('|') || (s.Length > 0 && s[0] == '"'))
            sb.Append('"').Append(s.Replace("\"", "\"\"")).Append('"');
        else
            sb.Append(s);
    }

    // ------------------------------------------------------------------ JSON

    /// <summary>Converts a value to JSON (records → objects, lists → arrays, numeric strings → numbers).</summary>
    public static string ToJson(ZValue value)
    {
        var sb = new StringBuilder();
        WriteJson(sb, value, asStructure: true);
        return sb.ToString();
    }

    private static void WriteJson(StringBuilder sb, ZValue value, bool asStructure)
    {
        switch (value.Kind)
        {
            case ZValueKind.Record:
                WriteObject(sb, value.AsRecord());
                return;
            case ZValueKind.List:
                WriteArray(sb, value.AsList());
                return;
            case ZValueKind.Integer:
            case ZValueKind.Float:
                sb.Append(value.AsString());
                return;
            case ZValueKind.Null:
                sb.Append("\"\"");
                return;
        }
        var s = value.AsString();
        if (asStructure && LooksLikeRecord(s))
        {
            WriteObject(sb, ParseRecord(s));
            return;
        }
        if (asStructure && HasTopLevelSeparator(s))
        {
            WriteArray(sb, ParseList(s));
            return;
        }
        if (IsJsonNumber(s))
        {
            sb.Append(s);
            return;
        }
        sb.Append(JsonString(s));
    }

    /// <summary>A string as a JSON string literal (quoted and escaped).</summary>
    internal static string JsonString(string s) => JsonSerializer.Serialize(s, ZScriptJsonContext.Default.String);

    private static void WriteObject(StringBuilder sb, ZRecord rec)
    {
        sb.Append('{');
        var first = true;
        foreach (var (k, v) in rec)
        {
            if (!first) sb.Append(',');
            first = false;
            sb.Append(JsonString(k)).Append(':');
            WriteJson(sb, v, asStructure: true);
        }
        sb.Append('}');
    }

    private static void WriteArray(StringBuilder sb, ZList list)
    {
        sb.Append('[');
        for (var i = 0; i < list.Count; i++)
        {
            if (i > 0) sb.Append(',');
            WriteJson(sb, list[i], asStructure: true);
        }
        sb.Append(']');
    }

    private static bool IsJsonNumber(string s)
    {
        if (!ZNumber.TryParse(s, out _)) return false;
        var digits = s.TrimStart('-');
        if (digits.StartsWith('+')) return false;
        return !(digits.Length > 1 && digits[0] == '0' && digits[1] != '.');
    }

    /// <summary>Parses JSON text into a value; returns false if the text is not valid JSON.</summary>
    public static bool TryParseJson(string json, out ZValue value)
    {
        value = ZValue.Null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true });
            value = FromJson(doc.RootElement);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>Converts a JSON element to a value.</summary>
    public static ZValue FromJson(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                var rec = new ZRecord();
                foreach (var p in e.EnumerateObject()) rec[p.Name] = FromJson(p.Value);
                return ZValue.FromRecord(rec);
            case JsonValueKind.Array:
                return ZValue.FromList(new ZList(e.EnumerateArray().Select(FromJson)));
            case JsonValueKind.String:
                return e.GetString();
            case JsonValueKind.Number:
                if (e.TryGetInt64(out var l)) return l;
                return e.GetDouble();
            case JsonValueKind.True:
                return ZValue.True;
            case JsonValueKind.False:
                return ZValue.False;
            default:
                return ZValue.Null;
        }
    }

    /// <summary>Formats a value for display in <c>#SHOWTABLE</c>/<c>#VAR</c> as indented JSON.</summary>
    public static string ToIndentedJson(ZValue value)
    {
        var json = ToJson(value);
        try
        {
            using var doc = JsonDocument.Parse(json);
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true })) doc.RootElement.WriteTo(w);
            return Encoding.UTF8.GetString(ms.ToArray());
        }
        catch (JsonException)
        {
            return json;
        }
    }

    internal static string Invariant(double d) => d.ToString(CultureInfo.InvariantCulture);
}
