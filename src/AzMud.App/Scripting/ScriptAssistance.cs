using System.Text.RegularExpressions;
using AzMud.App.Services;
using AzMud.Core.Model;
using AzMud.ZScript;
using AzMud.ZScript.Syntax;

namespace AzMud.App.Scripting;

/// <summary>What a completion item is.</summary>
public enum CompletionKind
{
    /// <summary>A <c>#command</c> (or a Lua <c>zs.cmd</c> member).</summary>
    Command,
    /// <summary>A <c>%function</c> (or a Lua <c>zs.func</c> member).</summary>
    Function,
    /// <summary>A predefined <c>%variable</c> (<c>%char</c>, <c>%selword</c>; Lua's <c>zs.sys</c>).</summary>
    Predefined,
    /// <summary>An <c>@variable</c> of the session.</summary>
    Variable,
    /// <summary>A <c>$local</c> variable or named parameter of the script.</summary>
    Local,
    /// <summary>A Lua keyword, library or API name.</summary>
    Keyword,
}

/// <summary>One entry of the completion list.</summary>
/// <param name="Text">What replaces the typed word (with its <c>#</c>, <c>%</c>, <c>@</c> or <c>$</c>).</param>
/// <param name="Label">What the list shows.</param>
/// <param name="Signature">The syntax (<c>#AL [aliasname {commands} classname]</c>), when known.</param>
/// <param name="Description">A one-line summary, when known.</param>
public sealed record ScriptCompletionItem(string Text, string Label, CompletionKind Kind, string? Signature = null, string? Description = null)
{
    public override string ToString() => Label;
}

/// <summary>The completions for the word at the caret: the word's range and the items that fit it.</summary>
/// <param name="Start">Where the typed word (with its sigil) starts.</param>
/// <param name="Length">Its length up to the caret.</param>
public sealed record ScriptCompletion(int Start, int Length, string Prefix, IReadOnlyList<ScriptCompletionItem> Items);

/// <summary>The signature of the command or function the caret is in (the parameter hint).</summary>
/// <param name="Name">The command or function (<c>#ALIAS</c>, <c>%left</c>).</param>
/// <param name="Syntax">Its syntax from the reference.</param>
/// <param name="Summary">What it does, when the reference says.</param>
/// <param name="Argument">The argument the caret is in (0 = the first).</param>
/// <param name="Parameters">The documented parameter kinds (<c>Name</c>, <c>CommandStore</c>...), each marked when optional.</param>
public sealed record SignatureHint(string Name, string Syntax, string? Summary, int Argument, IReadOnlyList<string> Parameters)
{
    /// <summary>The hint as one or two lines: the syntax, then the parameter the caret is in and the summary.</summary>
    public string Text
    {
        get
        {
            var current = Argument >= 0 && Argument < Parameters.Count ? $"argument {Argument + 1}: {Parameters[Argument]}" : null;
            var second = string.Join(" — ", new[] { current, Summary }.Where(s => !string.IsNullOrEmpty(s)));
            return second.Length > 0 ? Syntax + "\n" + second : Syntax;
        }
    }
}

/// <summary>
/// The package editor's help while typing a script (cMUD's code completion and code hints): completion of
/// <c>#commands</c>, <c>%functions</c> and predefined <c>%variables</c> from AzMud.ZScript's tables, the session's
/// <c>@variables</c> and the script's <c>$locals</c>, and of the <c>zs</c> API in Lua; the syntax of the command or
/// function the caret is in, from the command reference; and the help topic under the caret (F1).
/// </summary>
public sealed partial class ScriptAssistance
{
    private readonly Func<Profile?> _profile;
    private readonly HelpLibrary _help;
    private readonly Action<string?>? _showHelp;
    private readonly Dictionary<string, (string? Syntax, string? Summary)> _docs = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="profile">The session whose variables complete <c>@</c> (and whose special characters apply); may return null.</param>
    /// <param name="help">The command reference for signatures (the embedded one by default).</param>
    /// <param name="showHelp">Opens the command reference at a topic (F1).</param>
    public ScriptAssistance(Func<Profile?> profile, HelpLibrary? help = null, Action<string?>? showHelp = null)
    {
        _profile = profile;
        _help = help ?? HelpLibrary.Default;
        _showHelp = showHelp;
    }

    /// <summary>Opens the command reference at <paramref name="topic"/> (F1); false when there is nowhere to show it.</summary>
    public bool ShowHelp(string? topic)
    {
        if (_showHelp is null) return false;
        _showHelp(topic);
        return true;
    }

    private ScriptSyntaxOptions Syntax => _profile()?.Syntax ?? new ScriptSyntaxOptions();

    // ================================================================== completion

    /// <summary>
    /// The completions for the word ending at <paramref name="caret"/>, or null when the caret is not after something
    /// that completes. Typing (<paramref name="explicitRequest"/> false) needs the sigil and at least one letter
    /// (<c>#a</c>, <c>%le</c>, <c>@h</c>, <c>$t</c>, <c>zs.cmd.s</c>); Ctrl+Space also lists everything after a bare sigil.
    /// </summary>
    public ScriptCompletion? Complete(string text, int caret, ScriptLanguage language, bool explicitRequest = false)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        return language == ScriptLanguage.Lua ? CompleteLua(text, caret, explicitRequest) : CompleteZScript(text, caret, explicitRequest);
    }

    private ScriptCompletion? CompleteZScript(string text, int caret, bool explicitRequest)
    {
        if (ScriptText.IsInCommentOrString(text, caret, ScriptLanguage.ZScript)) return null;
        var start = caret;
        while (start > 0 && IsWordChar(text[start - 1])) start--;
        var word = text[start..caret];
        if (start == 0) return null;
        var sigil = text[start - 1];
        if (!explicitRequest && word.Length == 0) return null;
        if (word.Length > 0 && char.IsDigit(word[0])) return null; // %1, @2...
        var syntax = Syntax;
        IEnumerable<ScriptCompletionItem> items;
        if (sigil == syntax.CommandChar && (start < 2 || !IsWordChar(text[start - 2])))
            items = Commands(word, syntax.CommandChar);
        else if (sigil == syntax.FunctionChar || sigil == syntax.ParamChar)
            items = Functions(word, syntax.FunctionChar);
        else if (sigil == syntax.VariableChar)
            items = Variables(word, syntax.VariableChar);
        else if (sigil == '$')
            items = Locals(text, start - 1, word);
        else return null;
        var list = items.ToList();
        if (list.Count == 0) return null;
        // One exact match that is already typed out: nothing to offer while typing.
        if (!explicitRequest && list.Count == 1 && string.Equals(list[0].Text, sigil + word, StringComparison.OrdinalIgnoreCase)) return null;
        return new ScriptCompletion(start - 1, caret - start + 1, sigil + word, list);
    }

    /// <summary>The commands whose name starts with <paramref name="prefix"/>, in the case typed.</summary>
    public IEnumerable<ScriptCompletionItem> Commands(string prefix, char commandChar = '#')
    {
        var lower = prefix.Length > 0 && prefix.All(c => !char.IsLetter(c) || char.IsLower(c));
        foreach (var command in ZScriptEngine.AllCommands.OrderBy(c => c.Name, StringComparer.Ordinal))
        {
            if (!command.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var (syntax, summary) = CommandDoc(command.Name);
            var name = lower ? command.Name.ToLowerInvariant() : command.Name;
            var abbreviation = command.MinAbbrev.Length < command.Name.Length ? $"  ({commandChar}{command.MinAbbrev})" : "";
            yield return new ScriptCompletionItem(commandChar + name, $"{commandChar}{command.Name}{abbreviation}", CompletionKind.Command,
                syntax ?? BuildSyntax(commandChar + command.Name, command.Parameters, parentheses: false), summary);
        }
    }

    /// <summary>The functions and predefined variables whose name starts with <paramref name="prefix"/>.</summary>
    public IEnumerable<ScriptCompletionItem> Functions(string prefix, char functionChar = '%')
    {
        var items = new List<ScriptCompletionItem>();
        foreach (var function in ZScriptEngine.AllFunctions)
        {
            if (!function.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var (syntax, summary) = FunctionDoc(function.Name);
            items.Add(new ScriptCompletionItem(functionChar + function.Name, functionChar + function.Name, CompletionKind.Function,
                syntax ?? BuildSyntax(functionChar + function.Name, function.Parameters, parentheses: true), summary));
        }
        foreach (var name in ZScriptEngine.PredefinedVariableNames)
        {
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || items.Any(i => i.Text.Length == name.Length + 1 && i.Text.EndsWith(name, StringComparison.OrdinalIgnoreCase))) continue;
            items.Add(new ScriptCompletionItem(functionChar + name, $"{functionChar}{name}  (variable)", CompletionKind.Predefined, null, "A predefined variable."));
        }
        return items.OrderBy(i => i.Text, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The session's variables whose name starts with <paramref name="prefix"/>, with their values.</summary>
    public IEnumerable<ScriptCompletionItem> Variables(string prefix, char variableChar = '@')
    {
        if (_profile() is not { } profile) return [];
        return profile.All<Variable>()
            .Where(v => v.Name.Length > 0 && v.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .GroupBy(v => v.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Select(v => new ScriptCompletionItem(variableChar + v.Name, variableChar + v.Name, CompletionKind.Variable, null,
                v.Value.Length == 0 ? "(empty)" : "= " + Shorten(v.Value)));
    }

    /// <summary>The <c>$locals</c> the script declares or uses elsewhere (#LOCAL, named parameters, assignments).</summary>
    public static IEnumerable<ScriptCompletionItem> Locals(string text, int exclude, string prefix)
    {
        var seen = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in LocalName().Matches(text))
        {
            if (m.Index == exclude) continue;
            var name = m.Groups[1].Value;
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !string.Equals(name, prefix, StringComparison.OrdinalIgnoreCase)) seen.Add(name);
        }
        return seen.Select(n => new ScriptCompletionItem("$" + n, "$" + n, CompletionKind.Local, null, "A local variable of this script."));
    }

    // ------------------------------------------------------------------ Lua

    private static readonly string[] LuaKeywords =
    [
        "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "goto", "if", "in", "local", "nil", "not",
        "or", "repeat", "return", "then", "true", "until", "while",
        "print", "pairs", "ipairs", "tostring", "tonumber", "type", "string", "table", "math", "os", "require", "select",
        "send", "echo", "sendraw", "color", "zs", "azmud", "gmcp",
    ];

    private static readonly string[] ZsMembers = ["cmd", "func", "sys", "execfunc", "eval", "var", "print", "send", "sendraw"];

    private ScriptCompletion? CompleteLua(string text, int caret, bool explicitRequest)
    {
        if (ScriptText.IsInCommentOrString(text, caret, ScriptLanguage.Lua)) return null;
        var start = caret;
        while (start > 0 && IsWordChar(text[start - 1])) start--;
        var word = text[start..caret];
        var qualifier = start > 0 && text[start - 1] == '.' ? Qualifier(text, start - 1) : null;
        IEnumerable<ScriptCompletionItem> items;
        switch (qualifier?.ToLowerInvariant())
        {
            case "zs.cmd":
                items = ZScriptEngine.AllCommands.Where(c => c.Name.All(char.IsLetter) && c.Name.StartsWith(word, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(c => c.Name, StringComparer.Ordinal)
                    .Select(c => new ScriptCompletionItem(c.Name.ToLowerInvariant(), c.Name.ToLowerInvariant(), CompletionKind.Command,
                        CommandDoc(c.Name).Syntax, CommandDoc(c.Name).Summary));
                break;
            case "zs.func":
                items = ZScriptEngine.AllFunctions.Where(f => f.Name.StartsWith(word, StringComparison.OrdinalIgnoreCase))
                    .Select(f => new ScriptCompletionItem(f.Name, f.Name, CompletionKind.Function, FunctionDoc(f.Name).Syntax, FunctionDoc(f.Name).Summary));
                break;
            case "zs.sys":
                items = ZScriptEngine.PredefinedVariableNames.Where(n => n.StartsWith(word, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal)
                    .Select(n => new ScriptCompletionItem(n, n, CompletionKind.Predefined, null, "A predefined variable."));
                break;
            case "zs.var":
                items = Variables(word).Select(v => v with { Text = v.Text[1..], Label = v.Label[1..] });
                break;
            case "zs":
                items = ZsMembers.Where(m => m.StartsWith(word, StringComparison.OrdinalIgnoreCase))
                    .Select(m => new ScriptCompletionItem(m, "zs." + m, CompletionKind.Keyword));
                break;
            case null:
                if (!explicitRequest && word.Length < 2) return null;
                items = LuaKeywords.Where(k => k.StartsWith(word, StringComparison.Ordinal) && k != word)
                    .Select(k => new ScriptCompletionItem(k, k, CompletionKind.Keyword));
                break;
            default:
                return null;
        }
        if (!explicitRequest && word.Length == 0 && qualifier is null) return null;
        var list = items.ToList();
        return list.Count == 0 ? null : new ScriptCompletion(start, caret - start, word, list);
    }

    /// <summary>The dotted name before a <c>.</c> at <paramref name="dot"/> (<c>zs.cmd</c> for <c>zs.cmd.</c>).</summary>
    private static string Qualifier(string text, int dot)
    {
        var start = dot;
        while (start > 0 && (IsWordChar(text[start - 1]) || text[start - 1] == '.')) start--;
        return text[start..dot];
    }

    // ================================================================== signature hints

    /// <summary>
    /// The command or function the caret is in: the innermost <c>%function(</c> whose parentheses contain it, else the
    /// <c>#command</c> that starts the statement; null elsewhere. In Lua, <c>zs.cmd.name(</c> and <c>zs.func.name(</c>.
    /// </summary>
    public SignatureHint? SignatureAt(string text, int caret, ScriptLanguage language)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        if (ScriptText.IsInCommentOrString(text, caret, language) && language == ScriptLanguage.Lua) return null;
        return language == ScriptLanguage.Lua ? LuaSignature(text, caret) : ZScriptSignature(text, caret);
    }

    private SignatureHint? ZScriptSignature(string text, int caret)
    {
        var syntax = Syntax;
        var mask = ScriptText.CodeMask(text, ScriptLanguage.ZScript);
        // The caret on (or just after) a %function's name, with or without its parentheses ({%roomkey}, %left|(…)):
        // that function, no argument highlighted.
        if (FunctionNameAt(text, caret, mask) is { } named) return named;
        // The innermost open parenthesis before the caret (within the statement) and the braces we are inside.
        var depth = 0;
        var braceDepth = 0;
        var commas = 0;
        for (var i = caret - 1; i >= 0; i--)
        {
            if (!mask[i]) continue;
            var c = text[i];
            if (c == ')') depth++;
            else if (c == '(')
            {
                if (depth > 0)
                {
                    depth--;
                    continue;
                }
                var nameEnd = i;
                var nameStart = nameEnd;
                while (nameStart > 0 && IsWordChar(text[nameStart - 1])) nameStart--;
                if (nameStart > 0 && nameStart < nameEnd && text[nameStart - 1] == syntax.FunctionChar
                    && ZScriptEngine.FindFunction(text[nameStart..nameEnd]) is { } function)
                    return FunctionHint(function, commas);
                if (nameStart > 0 && nameStart < nameEnd && text[nameStart - 1] == syntax.VariableChar
                    && UserFunction(text[nameStart..nameEnd]) is { } user)
                    return UserFunctionHint(user, commas);
                break; // a parenthesised expression: fall back to the command
            }
            else if (c == ',' && depth == 0) commas++;
            else if (c == '}' ) braceDepth++;
            else if (c == '{')
            {
                if (braceDepth == 0) break;
                braceDepth--;
            }
            else if ((c == syntax.SeparatorChar || c == '\n') && depth == 0 && braceDepth == 0) break;
        }
        return CommandSignature(text, caret, mask);
    }

    /// <summary>A function's hint: its documented syntax (else one built from its parameters) and the argument the caret is in (-1: none).</summary>
    private SignatureHint FunctionHint(AzMud.ZScript.Functions.FunctionInfo function, int argument)
    {
        var syntax = Syntax;
        var (doc, summary) = FunctionDoc(function.Name);
        var parameters = function.Parameters.Select(p => p.Optional ? p.Kind + " (optional)" : p.Kind.ToString()).ToList();
        return new SignatureHint(syntax.FunctionChar + function.Name,
            doc ?? BuildSyntax(syntax.FunctionChar + function.Name, function.Parameters, parentheses: true), summary, argument, parameters);
    }

    /// <summary>
    /// The hint of the function whose name the caret is in or right after (code only, not in strings or comments): a
    /// built-in <c>%function</c>, or one of the user's <c>@functions</c> (a Function setting).
    /// </summary>
    private SignatureHint? FunctionNameAt(string text, int caret, bool[] mask)
    {
        var start = caret;
        while (start > 0 && IsWordChar(text[start - 1])) start--;
        var end = caret;
        while (end < text.Length && IsWordChar(text[end])) end++;
        if (start == end || start == 0 || !mask[start - 1]) return null;
        var name = text[start..end];
        if (text[start - 1] == Syntax.FunctionChar && ZScriptEngine.FindFunction(name) is { } builtIn) return FunctionHint(builtIn, -1);
        if (text[start - 1] == Syntax.VariableChar && UserFunction(name) is { } user) return UserFunctionHint(user, -1);
        return null;
    }

    /// <summary>The user's Function setting (<c>#FUNCTION name($a,$b) {…}</c>) named <paramref name="name"/>, if any.</summary>
    private FunctionSetting? UserFunction(string name) =>
        _profile()?.All<FunctionSetting>().FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A user function's hint: <c>@name($a, $b)</c> from its declared parameters (or none), the argument the caret is in,
    /// and as the summary its Notes (the package editor's Notes field), else a comment on its script's first line, else
    /// its class.
    /// </summary>
    private SignatureHint UserFunctionHint(FunctionSetting function, int argument)
    {
        var syntax = Syntax;
        var parameters = function.Parameters.Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        var first = function.Script.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        var notes = function.Comment?.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);
        var summary = notes is { Length: > 0 } ? notes
            : first.StartsWith("//", StringComparison.Ordinal) ? first[2..].Trim()
            : first.StartsWith("--", StringComparison.Ordinal) && function.Language == ScriptLanguage.Lua ? first[2..].Trim()
            : function.Parent is { Name.Length: > 0 } cls ? $"your function, in {cls.Name}" : "your function";
        var name = syntax.VariableChar + function.Name;
        return new SignatureHint(name, $"{name}({string.Join(", ", parameters)})", summary, argument, parameters);
    }

    /// <summary>The #command that starts the statement the caret is in, with the argument the caret is in.</summary>
    private SignatureHint? CommandSignature(string text, int caret, bool[] mask)
    {
        var syntax = Syntax;
        // The statement start: after the last ; or new line (or an opening brace) at our nesting level.
        var level = 0;
        var start = 0;
        for (var i = caret - 1; i >= 0; i--)
        {
            if (!mask[i]) continue;
            var c = text[i];
            if (c is '}' or ')') level++;
            else if (c is '{' or '(')
            {
                if (level == 0)
                {
                    start = i + 1;
                    break;
                }
                level--;
            }
            else if (level == 0 && (c == syntax.SeparatorChar || c == '\n'))
            {
                start = i + 1;
                break;
            }
        }
        while (start < caret && char.IsWhiteSpace(text[start])) start++;
        if (start >= text.Length || text[start] != syntax.CommandChar) return null;
        var end = start + 1;
        while (end < text.Length && (IsWordChar(text[end]) || text[end] is '+' or '-')) end++;
        if (end == start + 1 || ZScriptEngine.ResolveCommand(text[(start + 1)..end]) is not { } command) return null;
        if (caret <= end) return Hint(command, -1); // on the command word itself
        // Count the top-level arguments between the command word and the caret: spaces outside braces, parentheses and
        // quotes separate them.
        var argument = -1;
        var inArg = false;
        var nest = 0;
        for (var i = end; i < caret; i++)
        {
            var c = text[i];
            if (mask[i] && c is '{' or '(') nest++;
            else if (mask[i] && c is '}' or ')') nest = Math.Max(0, nest - 1);
            if (nest == 0 && mask[i] && char.IsWhiteSpace(c))
            {
                inArg = false;
                continue;
            }
            if (!inArg)
            {
                inArg = true;
                argument++;
            }
        }
        if (!inArg) argument++; // after a space: the next argument
        return Hint(command, argument);

        SignatureHint Hint(AzMud.ZScript.Commands.CommandInfo info, int arg)
        {
            var (doc, summary) = CommandDoc(info.Name);
            var parameters = info.Parameters.Select(p => p.Optional ? p.Kind + " (optional)" : p.Kind.ToString()).ToList();
            return new SignatureHint(syntax.CommandChar + info.Name, doc ?? BuildSyntax(syntax.CommandChar + info.Name, info.Parameters, parentheses: false),
                summary, arg, parameters);
        }
    }

    private SignatureHint? LuaSignature(string text, int caret)
    {
        var depth = 0;
        var commas = 0;
        for (var i = caret - 1; i >= 0; i--)
        {
            var c = text[i];
            if (c == ')') depth++;
            else if (c == ',' && depth == 0) commas++;
            else if (c == '\n' && depth == 0) return null;
            else if (c == '(')
            {
                if (depth-- > 0) continue;
                var nameStart = i;
                while (nameStart > 0 && (IsWordChar(text[nameStart - 1]) || text[nameStart - 1] == '.')) nameStart--;
                var name = text[nameStart..i];
                var dot = name.LastIndexOf('.');
                if (dot < 0) return null;
                var member = name[(dot + 1)..];
                switch (name[..dot].ToLowerInvariant())
                {
                    case "zs.cmd" when ZScriptEngine.ResolveCommand(member) is { } command:
                        var (cs, csum) = CommandDoc(command.Name);
                        return new SignatureHint("zs.cmd." + member, cs ?? BuildSyntax("#" + command.Name, command.Parameters, false), csum, commas,
                            command.Parameters.Select(p => p.Kind.ToString()).ToList());
                    case "zs.func" when ZScriptEngine.FindFunction(member) is { } function:
                        var (fs, fsum) = FunctionDoc(function.Name);
                        return new SignatureHint("zs.func." + member, fs ?? BuildSyntax("%" + function.Name, function.Parameters, true), fsum, commas,
                            function.Parameters.Select(p => p.Kind.ToString()).ToList());
                }
                return null;
            }
        }
        return null;
    }

    // ================================================================== F1

    /// <summary>
    /// The help topic for the word at the caret (F1, as cMUD's "help on cursor command or function"): a <c>#command</c>
    /// or <c>%function</c> under or just before the caret (<c>#al</c>, <c>%len</c>), else the command of the statement,
    /// else the word itself. In Lua, <c>zs.cmd.name</c> is <c>#name</c> and <c>zs.func.name</c> <c>%name</c>.
    /// </summary>
    public static string? HelpTopicAt(string text, int caret, ScriptLanguage language = ScriptLanguage.ZScript, ScriptSyntaxOptions? syntax = null)
    {
        syntax ??= new ScriptSyntaxOptions();
        caret = Math.Clamp(caret, 0, text.Length);
        var start = caret;
        while (start > 0 && (IsWordChar(text[start - 1]) || text[start - 1] == '.')) start--;
        var end = caret;
        while (end < text.Length && IsWordChar(text[end])) end++;
        if (language == ScriptLanguage.Lua)
        {
            var dotted = text[start..end];
            foreach (var (prefix, sigil) in new[] { ("zs.cmd.", "#"), ("zs.func.", "%"), ("zs.sys.", "%") })
                if (dotted.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && dotted.Length > prefix.Length) return sigil + dotted[prefix.Length..];
            var word = dotted.Split('.').LastOrDefault() ?? "";
            return word.Length == 0 ? null : word;
        }
        // Only the word the caret is in (not a dotted @var.key).
        start = caret;
        while (start > 0 && IsWordChar(text[start - 1])) start--;
        var sigilChar = start > 0 ? text[start - 1] : '\0';
        var name = text[start..end];
        if (name.Length > 0 && !char.IsDigit(name[0]))
        {
            if (sigilChar == syntax.CommandChar) return "#" + name;
            if (sigilChar == syntax.FunctionChar || sigilChar == syntax.ParamChar) return "%" + name;
        }
        // Not on a command or function: the statement's command, else the word.
        var assistance = new ScriptAssistance(() => new Profile { Syntax = syntax });
        if (assistance.ZScriptSignature(text, caret) is { } hint) return hint.Name.StartsWith(syntax.CommandChar) ? "#" + hint.Name[1..] : "%" + hint.Name[1..];
        if (sigilChar == syntax.VariableChar || sigilChar == '$') return null;
        return name.Length == 0 ? null : name;
    }

    // ================================================================== the reference

    /// <summary>The syntax and summary of a command from the command reference (<c>#ALIAS</c> → <c>#AL [aliasname {commands} classname]</c>).</summary>
    public (string? Syntax, string? Summary) CommandDoc(string name) => Doc("#" + name.TrimStart('#'));

    /// <summary>The syntax and summary of a function from the command reference.</summary>
    public (string? Syntax, string? Summary) FunctionDoc(string name) => Doc("%" + name.TrimStart('%'));

    private (string? Syntax, string? Summary) Doc(string title)
    {
        if (_docs.TryGetValue(title, out var cached)) return cached;
        string? syntax = null, summary = null;
        var topic = _help.Topics.FirstOrDefault(t => string.Equals(t.Title, title, StringComparison.OrdinalIgnoreCase));
        if (topic is not null)
        {
            if (SyntaxLine().Match(topic.Body) is { Success: true } s) syntax = s.Groups[1].Value.Trim();
            var m = SummaryLine().Match(topic.Body);
            if (m.Success) summary = Clean(m.Groups[1].Value);
        }
        return _docs[title] = (syntax, summary);
    }

    private static string Clean(string text)
    {
        var t = text.Replace("**", "").Replace("`", "").Trim();
        var dot = t.IndexOf(". ", StringComparison.Ordinal);
        if (dot > 0 && dot < 200) t = t[..(dot + 1)];
        return t.Length > 200 ? t[..197] + "..." : t;
    }

    private static string BuildSyntax(string name, IReadOnlyList<(ParamKind Kind, bool Optional)> parameters, bool parentheses)
    {
        var args = parameters.Select(p => p.Optional ? $"[{Label(p.Kind)}]" : Label(p.Kind));
        return parentheses ? $"{name}({string.Join(", ", args)})" : parameters.Count == 0 ? name : $"{name} {string.Join(" ", args)}";

        static string Label(ParamKind kind) => kind switch
        {
            ParamKind.Command or ParamKind.CommandStore => "{commands}",
            ParamKind.VarName => "variable",
            ParamKind.ClassName => "class",
            ParamKind.WindowName => "window",
            _ => kind.ToString().ToLowerInvariant(),
        };
    }

    private static string Shorten(string value)
    {
        var v = value.ReplaceLineEndings(" ");
        return v.Length > 60 ? v[..57] + "..." : v;
    }

    internal static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    [GeneratedRegex(@"\*\*Syntax:\*\*\s*`([^`]+)`")]
    private static partial Regex SyntaxLine();

    [GeneratedRegex(@"\*\*(?:DB summary|Returns):\*\*\s*(.+)")]
    private static partial Regex SummaryLine();

    [GeneratedRegex(@"\$([A-Za-z_]\w*)")]
    private static partial Regex LocalName();
}
