using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AMud.ZScript.Runtime;
using AMud.ZScript.Syntax;

namespace AMud.ZScript.Functions;

/// <summary>String, conversion, colour and pattern functions.</summary>
internal static partial class FunctionRegistrations
{
    private static void RegisterStrings()
    {
        F("len", c => c.Text(0).Length);
        F("left", c => Left(c.Text(0), c.Int(1)));
        F("right", c =>
        {
            var s = c.Text(0);
            var n = (int)Math.Clamp(c.Int(1), 0, s.Length);
            return s[n..];
        });
        F("leftback", c =>
        {
            var s = c.Text(0);
            return s[..(s.Length - (int)Math.Clamp(c.Int(1), 0, s.Length))];
        });
        F("rightback", c =>
        {
            var s = c.Text(0);
            return s[(s.Length - (int)Math.Clamp(c.Int(1), 0, s.Length))..];
        });
        F("copy", c => Copy(c.Text(0), c.Int(1, 1), c.Has(2) ? c.Int(2) : null));
        F("pos", c =>
        {
            var p = c.Text(0);
            return p.Length == 0 ? 0 : c.Text(1).IndexOf(p, StringComparison.OrdinalIgnoreCase) + 1;
        });
        F("begins", c => B(c.Text(0).StartsWith(c.Text(1), StringComparison.OrdinalIgnoreCase)));
        F("ends", c => B(c.Text(0).EndsWith(c.Text(1), StringComparison.OrdinalIgnoreCase)));
        F("trim", c => c.Text(0).Trim(' ', '\t'));
        F("trimleft", c => c.Text(0).TrimStart(' ', '\t'));
        F("trimright", c => c.Text(0).TrimEnd(' ', '\t'));
        F("upper", c => c.Text(0).ToUpperInvariant());
        F("lower", c => c.Text(0).ToLowerInvariant());
        F("proper", c =>
        {
            var s = c.Text(0).ToLowerInvariant();
            return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
        });
        F("replace", c =>
        {
            var old = c.Text(1);
            return old.Length == 0 ? c.Text(0) : c.Text(0).Replace(old, c.Text(2), StringComparison.Ordinal);
        });
        F("remove", c =>
        {
            var item = c.Text(0);
            var s = c.Text(1);
            var i = item.Length == 0 ? -1 : s.IndexOf(item, StringComparison.Ordinal);
            return i < 0 ? s : s.Remove(i, item.Length);
        });
        F("delete", c =>
        {
            var s = c.Text(0);
            var start = (int)Math.Clamp(c.Int(1, 1) - 1, 0, s.Length);
            var n = (int)Math.Clamp(c.Int(2), 0, s.Length - start);
            return s.Remove(start, n);
        });
        F("insert", c =>
        {
            var s = c.Text(1);
            var at = (int)Math.Clamp(c.Int(2, 1) - 1, 0, s.Length);
            return s.Insert(at, c.Text(0));
        });
        F("concat", c => string.Concat(c.ValuesFrom(0).Select(v => v.AsString())));
        F("repeat", c =>
        {
            var n = (int)Math.Clamp(c.Int(1), 0, 100_000);
            return string.Concat(Enumerable.Repeat(c.Text(0), n));
        });
        Ext("reverse", "String", c =>
        {
            var chars = c.Text(0).ToCharArray();
            Array.Reverse(chars);
            return new string(chars);
        }, "aMUD extension: reverses a string");
        F("word", c => Word(c.Text(0), c.Int(1, 1), c.Has(2) ? c.Text(2) : null));
        F("numwords", c => Words(c.Text(0), c.Has(1) ? c.Text(1) : null, c.Has(2) && c.Bool(2)).Count);
        F("subchar", c =>
        {
            var s = c.Text(0);
            var from = c.Text(1);
            var to = c.Text(2);
            var sb = new StringBuilder(s.Length);
            foreach (var ch in s)
            {
                var i = from.IndexOf(ch);
                if (i < 0) sb.Append(ch);
                else if (i < to.Length) sb.Append(to[i]);
            }
            return sb.ToString();
        });
        F("subregex", SubRegex, "the advanced (?MEMBER)/(?LIST)/(?INSTANCE) substitutions are not supported");
        F("regex", c => MatchInto(c, c.Engine.Patterns.CompileRegex(c.Raw(1), caseSensitive: false)));
        F("match", c => MatchInto(c, c.Engine.Patterns.CompileZMud(c.Raw(1), caseSensitive: false)));
        F("format", Format);
        F("char", c =>
        {
            var raw = c.Raw(0).Trim();
            if (raw.Length == 1 && "#;:@%!.>&/~`".Contains(raw[0])) return SpecialChar(c, raw[0]);
            var code = c.Int(0);
            return code is > 0 and <= char.MaxValue ? ((char)code).ToString() : "";
        });
        F("ascii", c =>
        {
            var s = c.Text(0);
            return s.Length == 0 ? 0 : s[0];
        });
        F("ansi", c => Ansi(c));
        F("color", c => Colors.ToAttribute(c.Text(0), c.Has(1) ? c.Text(1) : null));
        F("colorname", c =>
        {
            var s = c.Text(0);
            if (Colors.TryParseHex(s, out var hex) || Colors.TryGetHtml(s, out hex)) return Colors.ToBgr(hex);
            return 536870911;
        });
        F("hexcolor", c =>
        {
            var col = Colors.FromBgr(c.Int(0));
            return $"#{col.R:X2}{col.G:X2}{col.B:X2}";
        });
        F("rgb", c => (c.Int(0) & 255) | ((c.Int(1) & 255) << 8) | ((c.Int(2) & 255) << 16));
        F("stripansi", c => DisplayText.StripAnsi(c.Text(0)));
        F("stripq", c => c.Text(0).Replace("\"", ""));
        F("quote", c => Quote(c.Text(0), "~#;@%$&{}()[]*?^|" + c.Text(1), c.Text(2), '~'));
        F("quoteregex", c => Quote(c.Text(0), @"\.^$*+?()[]{}" + c.Text(1), c.Text(2), '\\'));
        F("literal", c => c.Count == 0 ? "" : string.Join(",", c.Args.Select(a => a.Raw)));
        F("eval", c =>
        {
            if (c.Count == 0) return ZValue.Null;
            var v = c.Value(0);
            // A quoted argument or a string produced by expansion is evaluated as an expression now.
            if (c.Args[0].IsQuoted && c.Engine.GetExpression(v.AsString()) is { } e) return c.Evaluator.Eval(e, c.Frame);
            return v;
        });
        F("expand", c => c.Evaluator.Render(c.Engine.GetTemplate(c.Raw(0)), c.Frame), "the level argument is ignored (always one full expansion)");
        F("isnumber", c => B(c.Value(0).IsNumeric));
        F("isfloat", c => B(c.Value(0).IsFloat));
        F("number", c => ZNumber.TryParse(c.Text(0).Trim(), out var n) ? n.ToValue() : 0);
        F("int", c => c.Value(0).AsInteger());
        F("float", c => c.Value(0).AsDouble());
        F("string", c => c.Value(0).AsString());
        F("null", c => c.Count == 0 ? ZValue.Empty : B(c.Value(0).IsEmpty));
        F("crtonl", c => Regex.Replace(c.Text(0), "\r(?!\n)", "\r\n"));
        F("nltocr", c => c.Text(0).Replace("\r\n", "\r").Replace('\n', '\r'));
        F("htmlencode", c => c.Text(0).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"));
        F("htmldecode", c => WebUtility.HtmlDecode(c.Text(0)));
        F("hexnum", c => long.TryParse(c.Text(0).Trim().TrimStart('$', '#').Replace("0x", ""), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v) ? v : 0);
        F("hexstr", c =>
        {
            var s = c.Int(0).ToString("X", CultureInfo.InvariantCulture);
            var digits = (int)c.Int(1);
            return digits > s.Length ? s.PadLeft(digits, '0') : s;
        });
        F("parsenumbers", c => ZValue.FromList(new ZList(Regex.Matches(c.Text(0), @"-?\d+(?:\.\d+)?").Select(m => ZValue.FromString(m.Value)))));
        F("json", Json);
        F("list", c =>
        {
            var s = c.Text(0);
            var delim = c.Has(1) ? c.Text(1) : null;
            var strip = c.Has(2) && c.Bool(2);
            if (c.Value(0).Kind == ZValueKind.List) return c.Value(0);
            if (delim is null && !strip) return ZValue.FromList(ZFormat.ParseList(s));
            var parts = s.Split(delim ?? "|", strip ? StringSplitOptions.RemoveEmptyEntries : StringSplitOptions.None);
            return ZValue.FromList(new ZList(parts.Select(ZValue.FromString)));
        });
        F("dice", c => Dice(c.Text(0), c.Engine.Options.Random, DiceMode.Roll));
        F("diceavg", c => Dice(c.Text(0), null, DiceMode.Average));
        F("dicemin", c => Dice(c.Text(0), null, DiceMode.Min));
        F("dicemax", c => Dice(c.Text(0), null, DiceMode.Max));
        F("dicedev", c => Dice(c.Text(0), null, DiceMode.Deviation));
    }

    internal static string Left(string s, long n) => s[..(int)Math.Clamp(n, 0, s.Length)];

    /// <summary>%copy: 1-based start (negative counts from the end), optional length.</summary>
    internal static string Copy(string s, long start, long? length)
    {
        int from;
        if (start < 0) from = (int)Math.Max(0, s.Length + start);
        else from = (int)Math.Clamp(start - 1, 0, s.Length);
        if (from >= s.Length) return "";
        var len = length is { } l ? (int)Math.Clamp(l, 0, s.Length - from) : s.Length - from;
        return s.Substring(from, len);
    }

    /// <summary>Splits into words: by a delimiter string, or by spaces (runs of spaces count once).</summary>
    internal static List<string> Words(string s, string? delimiter, bool compress = false)
    {
        if (s.Length == 0) return [];
        if (string.IsNullOrEmpty(delimiter) || delimiter == " ")
            return s.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries).ToList();
        return s.Split(delimiter, compress ? StringSplitOptions.RemoveEmptyEntries : StringSplitOptions.None).ToList();
    }

    private static string Word(string s, long n, string? delimiter)
    {
        var words = Words(s, delimiter);
        return n >= 1 && n <= words.Count ? words[(int)n - 1] : "";
    }

    private static string SpecialChar(FunctionContext c, char ch)
    {
        var s = c.Engine.Profile.Syntax;
        return ch switch
        {
            '#' => s.CommandChar.ToString(),
            ';' => s.SeparatorChar.ToString(),
            '@' => s.VariableChar.ToString(),
            '%' => s.ParamChar.ToString(),
            '.' => s.SpeedwalkChar.ToString(),
            '~' => s.EscapeChar.ToString(),
            '`' => s.DirectChar.ToString(),
            _ => ch.ToString(),
        };
    }

    private static string Quote(string s, string special, string exclude, char quote)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s)
        {
            if (special.Contains(ch) && !exclude.Contains(ch)) sb.Append(quote);
            sb.Append(ch);
        }
        return sb.ToString();
    }

    private static ZValue Ansi(FunctionContext c)
    {
        var words = c.ValuesFrom(0).Select(v => v.AsString().Trim()).Where(s => s.Length > 0).ToList();
        if (words.Count == 0) return "\u001b[0m";
        if (words.Count <= 2 && words.All(w => long.TryParse(w, out _)))
        {
            var attr = long.Parse(words[0], CultureInfo.InvariantCulture);
            if (words.Count == 2) attr |= (long.Parse(words[1], CultureInfo.InvariantCulture) & 7) << 4;
            return Colors.ToAnsi(Colors.FromAttribute(attr));
        }
        if (words.Any(w => w is "default" or "def" or "reset" or "norm" or "normal") && words.Count == 1) return "\u001b[0m";
        return Colors.TryParse(string.Join(',', words), out var spec) ? Colors.ToAnsi(spec) : "";
    }

    /// <summary>%match/%regex: returns the 1-based position (0 if no match) and stores captures into the named variables.</summary>
    private static ZValue MatchInto(FunctionContext c, Regex regex)
    {
        var m = regex.Match(c.Text(0));
        if (!m.Success) return 0;
        var numbered = m.Groups.Cast<Group>().Where(g => int.TryParse(g.Name, out var n) && n > 0).OrderBy(g => int.Parse(g.Name, CultureInfo.InvariantCulture)).ToList();
        for (var i = 2; i < c.Count; i++)
        {
            var name = c.Raw(i).Trim().TrimStart('@');
            if (name.Length == 0) continue;
            var index = i - 2;
            ZValue value = index < numbered.Count ? numbered[index].Value : index == numbered.Count ? m.Length : ZValue.Empty;
            c.Engine.Interpreter.AssignTarget(name, value, c.Frame);
        }
        c.Engine.AssignPatternCaptures(m, c.Frame);
        return m.Index + 1;
    }

    private static ZValue SubRegex(FunctionContext c)
    {
        var input = c.Text(0);
        var regex = c.Engine.Patterns.CompileRegex(c.Raw(1), caseSensitive: false);
        var replacementArg = c.Count > 2 ? c.Args[2] : null;
        var quoted = replacementArg?.IsQuoted == true;
        var replacement = c.Text(2);
        return regex.Replace(input, m =>
        {
            var text = SubstituteGroups(replacement, m);
            return quoted && (text.Contains('%') || text.Contains('@') || text.Contains('$'))
                ? c.Evaluator.Render(c.Engine.GetTemplate(text), c.Frame)
                : text;
        });
    }

    /// <summary>Replaces <c>\1</c>, <c>\'1'</c>, <c>\{1}</c>, <c>\&lt;1&gt;</c>, <c>\g{1}</c>, <c>\k'name'</c>, <c>(?P=name)</c> with group values.</summary>
    internal static string SubstituteGroups(string replacement, Match m)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < replacement.Length; i++)
        {
            var ch = replacement[i];
            if (ch == '(' && replacement.AsSpan(i).StartsWith("(?P="))
            {
                var close = replacement.IndexOf(')', i);
                if (close > 0)
                {
                    sb.Append(m.Groups[replacement[(i + 4)..close]].Value);
                    i = close;
                    continue;
                }
            }
            if (ch != '\\' || i + 1 >= replacement.Length)
            {
                sb.Append(ch);
                continue;
            }
            var next = replacement[i + 1];
            if (char.IsAsciiDigit(next))
            {
                // \ooo: three octal digits; otherwise \n or \nn is a group reference.
                if (i + 4 <= replacement.Length && next <= '3' && IsOctal(replacement[i + 2]) && IsOctal(replacement[i + 3]))
                {
                    sb.Append((char)Convert.ToInt32(replacement.Substring(i + 1, 3), 8));
                    i += 3;
                    continue;
                }
                var j = i + 1;
                while (j < replacement.Length && j - i <= 2 && char.IsAsciiDigit(replacement[j])) j++;
                sb.Append(m.Groups[replacement[(i + 1)..j]].Value);
                i = j - 1;
                continue;
            }
            if (next is '\'' or '{' or '<')
            {
                var closeChar = next switch { '{' => '}', '<' => '>', _ => '\'' };
                var close = replacement.IndexOf(closeChar, i + 2);
                if (close > 0)
                {
                    sb.Append(m.Groups[replacement[(i + 2)..close]].Value);
                    i = close;
                    continue;
                }
            }
            if (next is 'g' or 'k' && i + 2 < replacement.Length && replacement[i + 2] is '{' or '\'' or '<')
            {
                var open = replacement[i + 2];
                var closeChar = open switch { '{' => '}', '<' => '>', _ => '\'' };
                var close = replacement.IndexOf(closeChar, i + 3);
                if (close > 0)
                {
                    sb.Append(m.Groups[replacement[(i + 3)..close]].Value);
                    i = close;
                    continue;
                }
            }
            if (next == 'x' && i + 3 < replacement.Length && int.TryParse(replacement.AsSpan(i + 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
            {
                sb.Append((char)hex);
                i += 3;
                continue;
            }
            if (next == '\\')
            {
                sb.Append('\\');
                i++;
                continue;
            }
            sb.Append(ch);
        }
        return sb.ToString();
    }

    private static bool IsOctal(char c) => c is >= '0' and <= '7';

    /// <summary>%format with <c>&amp;w.dx</c> specifiers (d, e, f, g, m, n, s), or <c>%format(n,x)</c> = x with n decimals.</summary>
    private static ZValue Format(FunctionContext c)
    {
        var fmt = c.Text(0);
        var args = c.ValuesFrom(1).ToList();
        if (c.Count == 2 && int.TryParse(fmt.Trim(), out var decimals) && args[0].IsNumeric)
            return args[0].AsDouble().ToString("F" + Math.Clamp(decimals, 0, 20), CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        var argIndex = 0;
        for (var i = 0; i < fmt.Length; i++)
        {
            var ch = fmt[i];
            if (ch is not ('&' or '%') || i + 1 >= fmt.Length)
            {
                sb.Append(ch);
                continue;
            }
            var j = i + 1;
            var leftAlign = false;
            if (fmt[j] == '-')
            {
                leftAlign = true;
                j++;
            }
            var ws = j;
            while (j < fmt.Length && char.IsAsciiDigit(fmt[j])) j++;
            var width = j > ws ? int.Parse(fmt.AsSpan(ws, j - ws), CultureInfo.InvariantCulture) : 0;
            int? precision = null;
            if (j < fmt.Length && fmt[j] == '.')
            {
                j++;
                var ps = j;
                while (j < fmt.Length && char.IsAsciiDigit(fmt[j])) j++;
                precision = j > ps ? int.Parse(fmt.AsSpan(ps, j - ps), CultureInfo.InvariantCulture) : 0;
            }
            if (j >= fmt.Length || "defgmns".IndexOf(char.ToLowerInvariant(fmt[j])) < 0)
            {
                sb.Append(ch);
                continue;
            }
            var spec = char.ToLowerInvariant(fmt[j]);
            var arg = argIndex < args.Count ? args[argIndex++] : ZValue.Empty;
            var text = spec switch
            {
                's' => precision is { } p && p < arg.AsString().Length ? arg.AsString()[..p] : arg.AsString(),
                'd' => arg.AsInteger().ToString("D" + (precision ?? 0), CultureInfo.InvariantCulture),
                'f' => arg.AsDouble().ToString("F" + (precision ?? 2), CultureInfo.InvariantCulture),
                'n' => arg.AsDouble().ToString("N" + (precision ?? 2), CultureInfo.InvariantCulture),
                'm' => arg.AsDouble().ToString("N" + (precision ?? 2), CultureInfo.InvariantCulture),
                'e' => arg.AsDouble().ToString("E" + (precision ?? 15), CultureInfo.InvariantCulture),
                _ => arg.AsDouble().ToString("G" + (precision ?? 15), CultureInfo.InvariantCulture),
            };
            if (text.Length < width) text = leftAlign ? text.PadRight(width) : text.PadLeft(width);
            sb.Append(text);
            i = j;
        }
        return sb.ToString();
    }

    private static ZValue Json(FunctionContext c)
    {
        var v = c.Value(0);
        if (v.Kind is ZValueKind.List or ZValueKind.Record) return ZFormat.ToJson(v);
        var s = v.AsString().Trim();
        if (s.Length > 0 && s[0] is '{' or '[' && ZFormat.TryParseJson(s, out var parsed)) return parsed;
        // A variable name: dump that variable.
        if (c.Engine.Variables.Find(c.Raw(0).TrimStart('@'), c.Frame) is { } variable && !c.Raw(0).StartsWith('"'))
            return ZFormat.ToJson(c.Engine.Variables.Read(variable));
        return ZFormat.ToJson(v);
    }

    private enum DiceMode { Roll, Average, Min, Max, Deviation }

    private static ZValue Dice(string spec, Random? random, DiceMode mode)
    {
        var m = Regex.Match(spec.Replace(" ", ""), @"^(\d*)[dD](\d+)([+-]\d+)?$");
        if (!m.Success) return 0;
        var count = m.Groups[1].Value.Length == 0 ? 1 : int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var sides = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var bonus = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        count = Math.Clamp(count, 0, 10_000);
        switch (mode)
        {
            case DiceMode.Min: return count + bonus;
            case DiceMode.Max: return (long)count * sides + bonus;
            case DiceMode.Average: return count * (sides + 1) / 2.0 + bonus;
            case DiceMode.Deviation: return Math.Round(Math.Sqrt(count * (sides * (double)sides - 1) / 12.0), 2);
        }
        long total = bonus;
        for (var i = 0; i < count; i++) total += random!.Next(1, sides + 1);
        return total;
    }
}
