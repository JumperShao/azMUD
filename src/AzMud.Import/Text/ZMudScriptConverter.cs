using System.Text;
using System.Text.RegularExpressions;

namespace AzMud.Import.Text;

/// <summary>
/// Converts zMUD script text to cMUD syntax for a zMUD-source import, following the manual's "Changes for zMUD users"
/// (KB 2622): <c>|</c>/<c>&amp;</c> operators to <c>||</c>/<c>&amp;&amp;</c> (KB 2625), <c>[expr]</c> to <c>(expr)</c>
/// and <c>&lt;@var&gt;</c> to a <c>$local</c> (KB 2623), zMUD class specifiers <c>./x</c> ↔ <c>/x</c> (KB 2626),
/// <c>#FUNC</c> to <c>#VARFUNC</c> (KB 2994), <c>@var = value</c> to <c>var = value</c> (KB 3003) and <c>#GAG</c> in a
/// command input trigger to <c>#NOINPUT</c> (KB 2739). Constructs that cannot be converted mechanically (<c>%%1</c>,
/// <c>@@var</c>, <c>#GALIAS</c>, <c>#MENU path</c>, <c>[expr]</c> in text...) are reported instead.
/// </summary>
/// <remarks>
/// This is a text rewriter, not a parser: statements and arguments are split with the same nesting rules as
/// <see cref="ScriptTokenizer"/>, and only the constructs listed are changed. Everything else is kept byte for byte.
/// </remarks>
internal sealed partial class ZMudScriptConverter(Action<CompatibilityIssueKind, string> report)
{
    private const char Esc = '~';

    private enum Cmd
    {
        Other, If, While, Until, Case, Switch, Repeat, Loop, LoopDb, ForAll, Section, Thread, WaitFor, Priority,
        Alias, Trigger, Temp, OnInput, Regex, Event, Key, Alarm, Button, Menu,
        Variable, Add, Math, NewVar, TempVar, UnVar, AddItem, DelItem, Function, VarFunc, Gag, GAlias, GVar, TogglePlus, ToggleMinus,
    }

    // (full name, minimum abbreviation): cMUD's command table, plus zMUD's #GALIAS/#GVAR.
    private static readonly (string Full, string Min, Cmd Cmd)[] Commands =
    [
        ("IF", "I", Cmd.If), ("WHILE", "WH", Cmd.While), ("UNTIL", "UN", Cmd.Until), ("CASE", "CA", Cmd.Case),
        ("SWITCH", "SW", Cmd.Switch), ("REPEAT", "REP", Cmd.Repeat), ("LOOP", "LOO", Cmd.Loop), ("LOOPDB", "LOOPDB", Cmd.LoopDb),
        ("FORALL", "FO", Cmd.ForAll), ("SECTION", "SECT", Cmd.Section), ("THREAD", "TH", Cmd.Thread),
        ("WAITFOR", "WAITFOR", Cmd.WaitFor), ("PRIORITY", "PRI", Cmd.Priority),
        ("ALIAS", "AL", Cmd.Alias), ("ACTION", "AC", Cmd.Trigger), ("TRIGGER", "TR", Cmd.Trigger), ("TEMP", "TEMP", Cmd.Temp),
        ("ONINPUT", "ONIN", Cmd.OnInput), ("REGEX", "REG", Cmd.Regex), ("EVENT", "EV", Cmd.Event), ("KEY", "KE", Cmd.Key),
        ("ALARM", "ALA", Cmd.Alarm), ("BUTTON", "BU", Cmd.Button), ("MENU", "MEN", Cmd.Menu),
        ("VARIABLE", "VA", Cmd.Variable), ("ADD", "AD", Cmd.Add), ("MATH", "MAT", Cmd.Math), ("NEWVAR", "NEWV", Cmd.NewVar),
        ("TEMPVAR", "TEMPV", Cmd.TempVar), ("UNVAR", "UNV", Cmd.UnVar), ("ADDITEM", "ADDI", Cmd.AddItem),
        ("DELITEM", "DELI", Cmd.DelItem), ("FUNCTION", "FU", Cmd.Function), ("VARFUNC", "VARF", Cmd.VarFunc), ("GAG", "GA", Cmd.Gag),
        ("GALIAS", "GAL", Cmd.GAlias), ("GVAR", "GV", Cmd.GVar), ("T+", "T+", Cmd.TogglePlus), ("T-", "T-", Cmd.ToggleMinus),
    ];

    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    /// <summary>Class names that scripts enable or disable with #T+/#T- (zMUD created missing classes; cMUD does not).</summary>
    public HashSet<string> ToggledNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    private static Cmd Lookup(string word)
    {
        var u = word.ToUpperInvariant();
        foreach (var (full, _, cmd) in Commands)
            if (u == full) return cmd;
        foreach (var (full, min, cmd) in Commands)
            if (u.StartsWith(min, StringComparison.Ordinal) && full.StartsWith(u, StringComparison.Ordinal)) return cmd;
        return Cmd.Other;
    }

    private void Report(CompatibilityIssueKind kind, string message)
    {
        if (_reported.Add(message)) report(kind, message);
    }

    /// <summary>Starts a new setting: each message is reported once per setting.</summary>
    public void Reset() => _reported.Clear();

    // ================================================================== scripts

    /// <summary>Converts a script (statements separated by <c>;</c> or new lines). <paramref name="inputTrigger"/>: the script of an #ONINPUT trigger.</summary>
    public string ConvertScript(string text, bool inputTrigger = false)
    {
        var sb = new StringBuilder(text.Length + 16);
        var i = 0;
        while (i < text.Length)
        {
            var end = StatementEnd(text, i);
            sb.Append(ConvertStatement(text[i..end], inputTrigger));
            if (end < text.Length) sb.Append(text[end]);
            i = end + 1;
        }
        return sb.ToString();
    }

    private static int StatementEnd(string s, int i)
    {
        int braces = 0, parens = 0;
        var quote = false;
        for (; i < s.Length; i++)
        {
            var c = s[i];
            if (c == Esc && i + 1 < s.Length) { i++; continue; }
            if (c == '"' && braces == 0) quote = !quote;
            if (quote) continue;
            switch (c)
            {
                case '{': braces++; break;
                case '}': braces = Math.Max(0, braces - 1); break;
                case '(' when braces == 0: parens++; break;
                case ')' when braces == 0: parens = Math.Max(0, parens - 1); break;
                case ';' or '\n' when braces == 0 && parens == 0: return i;
            }
        }
        return s.Length;
    }

    [GeneratedRegex(@"<@([A-Za-z_][A-Za-z0-9_]*)>")]
    private static partial Regex ImmediateVariable();

    [GeneratedRegex(@"<%(\d{1,2})>")]
    private static partial Regex ImmediateParameter();

    [GeneratedRegex(@"<[@%][^<>\s]*[^<>]*>")]
    private static partial Regex ImmediateOther();

    [GeneratedRegex(@"^@([A-Za-z_][A-Za-z0-9_./]*)(\s*)=(?!=)")]
    private static partial Regex AtAssignment();

    [GeneratedRegex(@"@(\./|/(?![/]))(?=[A-Za-z_])")]
    private static partial Regex ClassReference();

    [GeneratedRegex(@"%%\d|@@[A-Za-z_]")]
    private static partial Regex DelayedExpansion();

    [GeneratedRegex(@"\[[^\[\]]*[@%][^\[\]]*\]")]
    private static partial Regex BracketExpression();

    [GeneratedRegex(@"^\{?\s*%[A-Za-z0-9]{1,2}\s*\}?$")]
    private static partial Regex BareParameterLine();

    private string ConvertStatement(string statement, bool inputTrigger)
    {
        var lead = 0;
        while (lead < statement.Length && char.IsWhiteSpace(statement[lead])) lead++;
        if (lead == statement.Length) return statement;
        var body = statement[lead..];
        var prefix = new StringBuilder();

        // zMUD <@var> / <%1> immediate expansion (KB 2623): a local of the running script, which cMUD substitutes into
        // settings the script creates (#ALIAS $spell {cast $spell}).
        var locals = new List<string>();
        body = ImmediateVariable().Replace(body, m =>
        {
            var name = m.Groups[1].Value;
            if (!locals.Contains(name, StringComparer.OrdinalIgnoreCase)) locals.Add(name);
            return "$" + name;
        });
        foreach (var name in locals) prefix.Append('$').Append(name).Append(" = @").Append(name).Append(';');
        if (locals.Count > 0) Report(CompatibilityIssueKind.Converted, "zMUD's <@var> immediate expansion changed to a local variable ($var = @var), which cMUD substitutes into the settings a script creates.");
        if (ImmediateParameter().IsMatch(body))
        {
            body = ImmediateParameter().Replace(body, "%$1");
            Report(CompatibilityIssueKind.Converted, "zMUD's <%1> immediate expansion changed to %1 (cMUD substitutes the parameters into the settings a script creates).");
        }
        if (ImmediateOther().IsMatch(body))
            Report(CompatibilityIssueKind.Warning, "zMUD's <...> immediate expansion of an expression is not supported in cMUD; assign the value to a $local first and use the local.");
        if (DelayedExpansion().IsMatch(body))
            Report(CompatibilityIssueKind.Warning, "zMUD's delayed expansion (%%1, @@var): cMUD reverses %1 and %%1 in settings made by scripts and has no @@var. Turn on Preferences › Scripting › \"zMUD compatibility: %1 and %%1 in settings made by scripts\", or use named arguments, e.g. #ALIAS make($spell) {#ALIAS $spell($target) {cast $spell $target}}.");
        if (body.Contains("%lastcom", StringComparison.OrdinalIgnoreCase))
            Report(CompatibilityIssueKind.Info, "%lastcom is only set when text is sent to the MUD in cMUD; %lastinput is the last command line.");

        string converted;
        if (body[0] == '#') converted = ConvertCommand(body, inputTrigger);
        else
        {
            var assignment = AtAssignment().Match(body);
            if (assignment.Success)
            {
                body = body[1..];
                Report(CompatibilityIssueKind.Converted, "@var = value changed to var = value (the @ form does not compile in cMUD).");
            }
            if (BracketExpression().IsMatch(body))
                Report(CompatibilityIssueKind.Warning, "zMUD's [expr] immediate evaluation is not supported in cMUD; use (expr) as an argument or %eval(expr) in text.");
            if (BareParameterLine().IsMatch(body.Trim()))
                Report(CompatibilityIssueKind.Info, "a line that is only a parameter ({%i}) is sent to the MUD; cMUD's help asks for a command: {#EXEC %i} or {#SEND %i}.");
            converted = SwapClassReferences(body);
        }
        return statement[..lead] + prefix + converted;
    }

    private sealed record ArgText(string Gap, string Raw)
    {
        public char First => Raw.Length > 0 ? Raw[0] : '\0';
        public bool IsBrace => First == '{' && Raw.EndsWith('}');
        public bool IsParen => First == '(' && Raw.EndsWith(')');
        public bool IsBracket => First == '[' && Raw.EndsWith(']');
        public bool IsBare => !IsBrace && !IsParen && First != '"';
        public string Inner => Raw[1..^1];
    }

    private string ConvertCommand(string body, bool inputTrigger)
    {
        var i = 1;
        while (i < body.Length && (char.IsLetterOrDigit(body[i]) || body[i] is '+' or '-' or '_')) i++;
        var word = body[1..i];
        var cmd = Lookup(word);
        var args = new List<ArgText>();
        while (true)
        {
            var gapStart = i;
            while (i < body.Length && body[i] is ' ' or '\t') i++;
            if (i >= body.Length) { if (i > gapStart) args.Add(new ArgText(body[gapStart..i], "")); break; }
            var start = i;
            i = ArgEnd(body, i);
            args.Add(new ArgText(body[gapStart..start], body[start..i]));
        }
        var real = args.Where(a => a.Raw.Length > 0).ToList();

        switch (cmd)
        {
            case Cmd.Function:
                word = "VARFUNC";
                Report(CompatibilityIssueKind.Converted, "zMUD's #FUNC (an inline function) changed to #VARFUNC; cMUD's #FUNCTION defines a script function.");
                break;
            case Cmd.Gag when inputTrigger && real.Count == 0:
                word = "NOINPUT";
                Report(CompatibilityIssueKind.Converted, "#GAG in a command input trigger changed to #NOINPUT: in cMUD #GAG only hides the echo, and #NOINPUT stops the command being sent.");
                break;
            case Cmd.GAlias or Cmd.GVar:
                Report(CompatibilityIssueKind.Warning, $"#{word.ToUpperInvariant()} was removed in cMUD (global settings are packages now); the command reports an error and does nothing.");
                break;
            case Cmd.Menu when real.Count == 1 && real[0].Raw.Contains('|'):
                Report(CompatibilityIssueKind.Warning, "#MENU with a menu path ran a menu item in zMUD; cMUD's menus were renamed: use #CMD with the command name.");
                break;
            case Cmd.Priority:
                Report(CompatibilityIssueKind.Info, "#PRIORITY is not needed in cMUD: MUD text is never processed while a script runs.");
                break;
            case Cmd.TogglePlus or Cmd.ToggleMinus when real.Count > 0:
                ToggledNames.Add(Unwrap(real[0].Raw).Trim());
                break;
        }

        var sb = new StringBuilder();
        sb.Append('#').Append(word);
        var k = -1;
        foreach (var a in args)
        {
            sb.Append(a.Gap);
            if (a.Raw.Length == 0) continue;
            k++;
            sb.Append(ConvertArg(cmd, k, a, real, inputTrigger));
        }
        return sb.ToString();
    }

    private string ConvertArg(Cmd cmd, int k, ArgText a, List<ArgText> args, bool inputTrigger)
    {
        if (a.IsBrace && ScriptArg(cmd, k, args))
        {
            var input = cmd switch
            {
                Cmd.OnInput => true,
                Cmd.Alias or Cmd.Trigger or Cmd.Temp or Cmd.Regex or Cmd.Event or Cmd.Key or Cmd.Alarm or Cmd.Button or Cmd.Menu => false,
                _ => inputTrigger,
            };
            return "{" + ConvertScript(a.Inner, input) + "}";
        }
        if (a.IsParen) return "(" + ConvertExpression(a.Inner) + ")";
        if (a.IsBrace && k == 0 && cmd is Cmd.If or Cmd.While or Cmd.Until) return "{" + ConvertExpression(a.Inner) + "}";
        if (a.IsBracket && k >= 1 && cmd is Cmd.Variable or Cmd.Add or Cmd.Math or Cmd.NewVar or Cmd.TempVar)
        {
            Report(CompatibilityIssueKind.Converted, "zMUD's [expr] immediate evaluation changed to (expr).");
            return "(" + ConvertExpression(a.Inner) + ")";
        }
        if (a.First == '[' && a.Raw.IndexOfAny(['@', '%']) > 0)
            Report(CompatibilityIssueKind.Warning, "zMUD's [expr] immediate evaluation is not supported in cMUD; use (expr) as an argument or %eval(expr) in text.");
        if (k == 0 && a.IsBare && cmd is Cmd.Variable or Cmd.Add or Cmd.Math or Cmd.NewVar or Cmd.TempVar or Cmd.UnVar or Cmd.AddItem or Cmd.DelItem)
            return SwapClassPrefix(a.Raw);
        if (k == 1 && a.IsBare && cmd == Cmd.Variable && a.Raw.IndexOfAny(['+', '-', '*', '/']) > 0 && a.Raw.Contains('@'))
            Report(CompatibilityIssueKind.Warning, $"#VAR with {a.Raw}: zMUD stored the expanded text, cMUD evaluates it (put it in braces to store the text).");
        return a.IsBrace ? a.Raw : SwapClassReferences(a.Raw);
    }

    /// <summary>Whether a braced argument of a command is a script (command block) rather than a pattern, list or value.</summary>
    private static bool ScriptArg(Cmd cmd, int k, List<ArgText> args)
    {
        var hasId = args.Count >= 3 && !args[0].IsBrace && !args[0].IsParen && (args[1].IsBrace || args[1].IsParen) && args[2].IsBrace;
        return cmd switch
        {
            Cmd.If or Cmd.While or Cmd.Until or Cmd.Case or Cmd.Repeat or Cmd.Loop or Cmd.LoopDb or Cmd.ForAll or Cmd.Section or Cmd.Thread => k >= 1,
            Cmd.Switch or Cmd.Priority => true,
            Cmd.WaitFor => k >= 2 || (k == 1 && !args[1].IsBare),
            Cmd.Alias or Cmd.Event or Cmd.Key => k == 1,
            Cmd.Trigger or Cmd.Temp or Cmd.OnInput or Cmd.Regex or Cmd.Alarm => k == (hasId ? 2 : 1),
            Cmd.Button => k is 2 or 4,
            Cmd.Menu => k == (args.Count >= 3 && !args[0].IsBrace && args[2].IsBrace ? 2 : 1),
            _ => false,
        };
    }

    private static string Unwrap(string raw) =>
        raw.Length >= 2 && (raw[0] == '{' && raw[^1] == '}' || raw[0] == '"' && raw[^1] == '"') ? raw[1..^1] : raw;

    private int ArgEnd(string s, int i)
    {
        var c = s[i];
        if (c is '{' or '(' or '[')
        {
            var close = c == '{' ? '}' : c == '(' ? ')' : ']';
            var depth = 0;
            var quote = false;
            for (; i < s.Length; i++)
            {
                var ch = s[i];
                if (ch == Esc && i + 1 < s.Length) { i++; continue; }
                if (ch == '"' && c == '(') quote = !quote;
                if (quote) continue;
                if (ch == c) depth++;
                else if (ch == close && --depth == 0) return i + 1;
            }
            return s.Length;
        }
        if (c == '"')
        {
            for (i++; i < s.Length; i++)
            {
                if (s[i] == Esc && i + 1 < s.Length) { i++; continue; }
                if (s[i] == '"')
                {
                    if (i + 1 < s.Length && s[i + 1] == '"') { i++; continue; }
                    return i + 1;
                }
            }
            return s.Length;
        }
        var nest = 0;
        for (; i < s.Length; i++)
        {
            var ch = s[i];
            if (ch == Esc && i + 1 < s.Length) { i++; continue; }
            if (nest == 0 && ch is ' ' or '\t') return i;
            if (ch is '(' or '{') nest++;
            else if (ch is ')' or '}') nest = Math.Max(0, nest - 1);
        }
        return s.Length;
    }

    // ================================================================== expressions

    /// <summary>
    /// Converts an expression: zMUD's single <c>|</c> and <c>&amp;</c> become <c>||</c> and <c>&amp;&amp;</c> (outside quotes
    /// and braced string lists; <c>&amp;Field</c> record references stay), and zMUD class references are swapped.
    /// </summary>
    public string ConvertExpression(string expr)
    {
        var sb = new StringBuilder(expr.Length + 4);
        var braces = 0;
        var quote = false;
        var changed = false;
        for (var i = 0; i < expr.Length; i++)
        {
            var c = expr[i];
            if (c == Esc && i + 1 < expr.Length)
            {
                sb.Append(c).Append(expr[++i]);
                continue;
            }
            if (c == '"' && braces == 0) quote = !quote;
            if (!quote)
            {
                if (c == '{') braces++;
                else if (c == '}') braces = Math.Max(0, braces - 1);
            }
            if (!quote && braces == 0 && c is '|' or '&')
            {
                var prev = i > 0 ? expr[i - 1] : '\0';
                var next = i + 1 < expr.Length ? expr[i + 1] : '\0';
                var single = prev != c && next != c;
                if (single && (c == '|' || !(char.IsLetter(next) || next is '_' or '{')))
                {
                    sb.Append(c).Append(c);
                    changed = true;
                    continue;
                }
            }
            sb.Append(c);
        }
        if (changed) Report(CompatibilityIssueKind.Converted, "zMUD's | and & operators changed to || and && (cMUD reads a single | as the string-list separator).");
        return SwapClassReferences(sb.ToString());
    }

    // ================================================================== class specifiers

    /// <summary>zMUD <c>./x</c> (root class) ↔ <c>/x</c> (current class), KB 2626, in a variable-name argument.</summary>
    public string SwapClassPrefix(string name)
    {
        string result;
        if (name.StartsWith("./", StringComparison.Ordinal)) result = "/" + name[2..];
        else if (name.StartsWith('/') && !name.StartsWith("//", StringComparison.Ordinal)) result = "./" + name[1..];
        else return name;
        Report(CompatibilityIssueKind.Converted, "zMUD class specifiers swapped: zMUD's ./name (root class) is cMUD's /name, and zMUD's /name (current class) is cMUD's ./name.");
        return result;
    }

    /// <summary>Swaps zMUD class specifiers in variable references (<c>@./x</c> ↔ <c>@/x</c>).</summary>
    public string SwapClassReferences(string text)
    {
        if (text.IndexOf("@", StringComparison.Ordinal) < 0) return text;
        var swapped = false;
        var result = ClassReference().Replace(text, m =>
        {
            swapped = true;
            return m.Groups[1].Value == "./" ? "@/" : "@./";
        });
        if (swapped)
            Report(CompatibilityIssueKind.Converted, "zMUD class specifiers swapped: zMUD's ./name (root class) is cMUD's /name, and zMUD's /name (current class) is cMUD's ./name.");
        return result;
    }
}
