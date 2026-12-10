using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AzMud.Core.Text;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Functions;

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
        // Case-sensitive (cMUD 3.34); an empty prefix does not match, an empty suffix does (%begins(x,"") is 0, %ends(x,"") 1).
        // cMUD 3.34: %begins(x,"") is 0 (while %ends(x,"") is 1); without that switch an empty prefix matches.
        F("begins", c => B((c.Text(1).Length > 0 || !Quirks(c)) && c.Text(0).StartsWith(c.Text(1), StringComparison.Ordinal)));
        F("ends", c => B(c.Text(0).EndsWith(c.Text(1), StringComparison.Ordinal)));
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
        // cMUD 3.34 gives a number when the result reads as an integer: %concat("00",5678) is 5678.
        // cMUD 3.34 makes a result of digits a number (%concat("00",5678) is 5678); without that switch it is the text.
        F("concat", c => string.Concat(c.ValuesFrom(0).Select(v => v.AsString())) is var s && Quirks(c) && ZNumber.TryParse(s, out var n) && !n.IsFloat ? n.Integer : s);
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
        }, "azMUD extension: reverses a string");
        F("word", c => Word(c.Text(0), c.Int(1, 1), c.Has(2) ? c.Text(2) : null, Quirks(c)));
        F("numwords", c => Words(c.Text(0), c.Has(1) ? c.Text(1) : null, c.Has(2) && c.Bool(2), emptyWords: Quirks(c)).Count);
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
        F("subregex", SubRegex);
        F("regex", c => MatchInto(c, c.Engine.Patterns.CompileRegex(c.Raw(1), caseSensitive: false)));
        F("match", c => MatchInto(c, c.Engine.Patterns.CompileZMud(c.Raw(1), caseSensitive: false)));
        F("format", Format);
        F("char", c =>
        {
            // cMUD: a number gives that character; otherwise the first character, translated if it is one of the ten
            // special characters (#;:@%!.>&/).
            var raw = c.Raw(0).Trim();
            if (raw.Length == 1 && "#;:@%!.>&/".Contains(raw[0])) return SpecialChar(c, raw[0]);
            var value = c.Value(0);
            if (value.IsNumeric)
            {
                var code = value.AsInteger();
                return code is > 0 and <= char.MaxValue ? ((char)code).ToString() : "";
            }
            var text = value.AsString().Trim();
            return text.Length == 0 ? "" : SpecialChar(c, text[0]);
        });
        F("ascii", c =>
        {
            var s = c.Text(0);
            return s.Length == 0 ? ZValue.Empty : s[0];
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
        // Removes surrounding quotes and undoubles quotes inside them; a quote that is part of the text stays (cMUD 3.34:
        // %stripq("a""b") is a"b).
        F("stripq", c => c.Text(0) is ['"', .., '"'] q && q.Length >= 2 ? q[1..^1].Replace("\"\"", "\"") : c.Text(0));
        F("quote", c => Quote(c.Text(0), "~#;@%$&{}()[]*?^|" + c.Text(1), c.Text(2), '~'));
        F("quoteregex", c => Quote(c.Text(0), @"\.^$*+?()[]{}" + c.Text(1), c.Text(2), '\\'));
        // In text and conditions the arguments are kept as written; in an assignment cMUD 3.34 expands them
        // (zr = %literal(@v) stores @v's value).
        F("literal", c => c.Count == 0 ? "" : c.Evaluator.InText || c.Evaluator.InCondition ? string.Join(",", c.Args.Select(a => a.Raw))
            : c.Evaluator.Render(c.Engine.GetTemplate(string.Join(",", c.Args.Select(a => a.Raw))), c.Frame));
        F("eval", c =>
        {
            if (c.Count == 0) return ZValue.Null;
            var v = c.Value(0);
            // cMUD: "its argument is treated as a string and only compiled at runtime". A quoted argument, or the text
            // a variable or function gives (%eval(@formula) with formula "50*2"), is evaluated as an expression now.
            if (v.Kind == ZValueKind.String && !v.IsNumeric && v.AsString() is { Length: > 0 } text
                && c.Engine.GetExpression(text) is { } e)
                return c.Evaluator.Eval(e, c.Frame);
            return v;
        });
        // Whole numbers only: %isnumber(1.5) is 0 (cMUD 3.34); an exponent form such as 1e3 counts.
        F("isnumber", c => B(c.Value(0) is var v && v.IsNumeric && !v.AsString().Contains('.')));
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
        F("hexnum", c => Quirks(c) ? HexNum(c.Text(0)) : HexDigits(c.Text(0)));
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
        Ext("u2g", "String", c => EncodingBridge.Utf8ToGbkString(c.Text(0)),
            "azMUD extension: encodes UTF-8/Unicode text to GBK bytes as a byte-preserving string");
        Ext("g2u", "String", c => EncodingBridge.GbkStringToUtf8(c.Text(0)),
            "azMUD extension: decodes a GBK byte-preserving string back to UTF-8/Unicode text");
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
    /// <summary>
    /// %hexnum as cMUD 3.34 computes it: each character is a hex digit, and one that is not counts as -1; the result is
    /// the low 32 bits, unsigned (%hexnum(ff) is 255, %hexnum(g) 4294967295, %hexnum(12g) 287).
    /// </summary>
    internal static long HexNum(string text)
    {
        long value = 0;
        foreach (var ch in text)
            value = unchecked(value * 16 + "0123456789ABCDEF".IndexOf(char.ToUpperInvariant(ch)));
        return (uint)value;
    }

    /// <summary>cMUD 3.34's string function edge cases apply (its cMUD Compatibility switch, or a package that runs as cMUD).</summary>
    private static bool Quirks(FunctionContext c) => c.Engine.CmudBug(ZScriptEngine.CmudBugs.StringQuirks, c.Frame);

    /// <summary>
    /// %hexnum without cMUD's quirk: the value of the hex digits (an optional <c>0x</c>, <c>$</c> or <c>#</c> first); 0 when
    /// the text is not hex.
    /// </summary>
    internal static long HexDigits(string text)
    {
        var s = text.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        else if (s.StartsWith('$') || s.StartsWith('#')) s = s[1..];
        long value = 0;
        foreach (var ch in s)
        {
            var digit = "0123456789ABCDEF".IndexOf(char.ToUpperInvariant(ch));
            if (digit < 0) return 0;
            value = unchecked(value * 16 + digit);
        }
        return value;
    }

    internal static List<string> Words(string s, string? delimiter, bool compress = false, bool emptyWords = true)
    {
        if (s.Length == 0) return [];
        // Spaces: the text is trimmed, then every single space separates (cMUD 3.34: %numwords("a b  c") is 4); without
        // cMUD's quirk a run of spaces is one separator.
        if (string.IsNullOrEmpty(delimiter) || delimiter == " ")
        {
            s = s.Trim(' ');
            return s.Length == 0 ? [] : s.Split(' ', emptyWords ? StringSplitOptions.None : StringSplitOptions.RemoveEmptyEntries).ToList();
        }
        return s.Split(delimiter, compress ? StringSplitOptions.RemoveEmptyEntries : StringSplitOptions.None).ToList();
    }

    private static string Word(string s, long n, string? delimiter, bool emptyWords = true)
    {
        var words = Words(s, delimiter, emptyWords: emptyWords);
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
            // cMUD's %char maps these ten and nothing else (~ and ` come back unchanged).
            '!' => c.Engine.HistoryChar.ToString(),
            ':' => c.Engine.FocusChar.ToString(),
            '>' => c.Engine.MapDirChar.ToString(),
            '&' => c.Engine.DbChar.ToString(),
            '/' => c.Engine.ClassChar.ToString(),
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
            // A colour number is the whole colour, as cMUD shows it: what an earlier code turned on (the bold of a bright
            // colour) is reset first, so %ansi(12)Hello%ansi(4)World shows World in plain red, not bright.
            var code = Colors.ToAnsi(Colors.FromAttribute(attr));
            return code.StartsWith("\u001b[0", StringComparison.Ordinal) || code.Length == 0 ? code : "\u001b[0;" + code[2..];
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
        var replacementArg = c.Count > 2 ? c.Args[2] : null;
        var quoted = replacementArg?.IsQuoted == true;
        var replacement = c.Text(2);
        System.Text.RegularExpressions.Regex regex;
        try
        {
            regex = c.Engine.Patterns.CompileRegex(c.Raw(1), caseSensitive: false);
        }
        catch (ArgumentException ex) when (replacement.Contains("(?ERROR)", StringComparison.Ordinal))
        {
            // (?ERROR): the pattern error is put at the start of the (unchanged) string.
            return $"(?ERROR: {ex.Message}){input}";
        }
        return Functions.SubRegex.Replace(input, regex, replacement, text =>
            quoted && (text.Contains('%') || text.Contains('@') || text.Contains('$'))
                ? c.Evaluator.Render(c.Engine.GetTemplate(text), c.Frame)
                : text);
    }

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
            if (ch == '&' && i + 1 >= fmt.Length) continue; // cMUD 3.34 drops a & that ends the format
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
            if (j >= fmt.Length || "defgmnsx".IndexOf(char.ToLowerInvariant(fmt[j])) < 0)
            {
                // "Any error in the format parameters will cause format to return null": a & that does not start a field
                // (cMUD 3.34: %format("&d & more",7) and %format("a & b") are ""). Anything after % is kept as it is.
                if (ch == '&') return ZValue.Empty;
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
                'x' => arg.AsInteger().ToString("X" + (precision ?? 0), CultureInfo.InvariantCulture), // %format("&5x",42) is "   2A"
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
        if (!m.Success) return mode == DiceMode.Deviation ? 0 : 1; // cMUD 3.34: %dice(junk) is 1
        var count = m.Groups[1].Value.Length == 0 ? 1 : int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var sides = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var bonus = m.Groups[3].Success ? int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
        count = Math.Clamp(count, 0, 10_000);
        switch (mode)
        {
            case DiceMode.Min: return count + bonus;
            case DiceMode.Max: return (long)count * sides + bonus;
            case DiceMode.Average: return count * (sides + 1) / 2.0 + bonus;
            // cMUD's formula, from its example (%dicedev(2d6+2) = 2.04): sqrt(x*(y-1)^2/12), not the exact sqrt(x*(y^2-1)/12).
            // cMUD 3.34 computes it in single precision: %dicedev(2d6) is 2.04124140739441.
            case DiceMode.Deviation: return (double)(float)Math.Sqrt(count * (sides - 1.0) * (sides - 1.0) / 12.0);
        }
        long total = bonus;
        for (var i = 0; i < count; i++) total += random!.Next(1, sides + 1);
        return total;
    }
}
