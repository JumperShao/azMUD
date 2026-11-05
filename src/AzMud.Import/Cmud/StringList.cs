using System.Text;

namespace AzMud.Import.Cmud;

/// <summary>
/// cMUD string-list encoding: items joined with <c>|</c>; an item that contains <c>|</c> or a double quote is wrapped in
/// <c>"..."</c>. Nested lists in parentheses/braces are kept as a single item.
/// </summary>
public static class StringList
{
    /// <summary>Splits a cMUD string list into items.</summary>
    public static List<string> Parse(string? text)
    {
        var items = new List<string>();
        if (string.IsNullOrEmpty(text)) return items;
        var sb = new StringBuilder();
        var depth = 0;
        var inQuote = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuote)
            {
                if (c == '"') inQuote = false;
                else sb.Append(c);
                continue;
            }
            switch (c)
            {
                case '"' when sb.Length == 0 || IsQuoteStart(text, i):
                    inQuote = true;
                    break;
                case '(' or '{':
                    depth++;
                    sb.Append(c);
                    break;
                case ')' or '}':
                    depth = Math.Max(0, depth - 1);
                    sb.Append(c);
                    break;
                case '|' when depth == 0:
                    items.Add(sb.ToString());
                    sb.Clear();
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }
        items.Add(sb.ToString());
        return items;
    }

    // A quote after "key=" in a record also starts a quoted value (e.g. clantalk="Personal|Clan").
    private static bool IsQuoteStart(string text, int i) => i > 0 && text[i - 1] == '=';

    /// <summary>Joins items into a cMUD string list, quoting items that need it.</summary>
    public static string Format(IEnumerable<string> items) =>
        string.Join('|', items.Select(i => i.Contains('|') || i.Contains('"') ? "\"" + i.Replace("\"", "") + "\"" : i));
}
