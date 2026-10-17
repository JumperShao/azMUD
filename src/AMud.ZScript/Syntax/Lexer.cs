namespace AMud.ZScript.Syntax;

/// <summary>
/// Splits script text into statements and command arguments into tokens.
/// </summary>
/// <remarks>
/// <para><b>Statements</b> are separated by the separator character (<c>;</c>) and by newlines, except inside
/// <c>{...}</c> (which may span lines), <c>"..."</c> and parentheses. In a <c>#command</c> statement any matched
/// parentheses group; elsewhere only function-call parentheses (<c>%f(...)</c>, <c>@f(...)</c>) do, so that MUD
/// text such as <c>say (hi;there)</c> still splits.</para>
/// <para><b>Continuation</b> (cMUD multi-line syntax): a newline does not end a <c>#command</c> statement when
/// the next line starts with <c>{</c>, or is indented further than the command's line and starts with
/// <c>(</c> or <c>"</c>. This supports <c>#IF (x) {...}</c> followed by <c>{else}</c> on the next line and the
/// indented <c>#SWITCH</c> form.</para>
/// <para><b>Comments</b>: <c>//</c> at the start of a statement (to the end of the line), <c>/* ... */</c> at
/// the start of a statement, and <c> // </c> after code when preceded and followed by whitespace (so that
/// <c>#VAR //Pkg/var</c> paths and URLs are not comments).</para>
/// </remarks>
internal static class Lexer
{
    /// <summary>
    /// In text sent to the MUD, a separator followed by punctuation is part of a smiley (<c>;)</c>, <c>;-)</c>, <c>;P</c>
    /// is not), as in cMUD ("putting some punctuation after the ; might cause CMUD to think you are sending a 'smiley'"):
    /// <c>say hi ;)</c> sends <c>say hi ;)</c>. Punctuation that starts a statement of its own (the command, speedwalk,
    /// escape, variable and direct characters, quotes, braces, %, $, !, /) still separates.
    /// </summary>
    internal static bool IsSmiley(string s, int pos, int end, SyntaxChars chars)
    {
        if (pos + 1 >= end) return false;
        var next = s[pos + 1];
        // `_` is connector punctuation but starts a name, so `k = 1;_k = 3` splits (cMUD 3.34 does).
        if (!(char.IsPunctuation(next) || char.IsSymbol(next)) || next == '_') return false;
        if (next == chars.Command || next == chars.Speedwalk || next == chars.Escape || next == chars.Variable || next == chars.Direct
            || next == chars.Quote || next == chars.Param || next == chars.Separator) return false;
        return next is not ('{' or '}' or '"' or '$' or '!' or '/' or '&' or '[' or '<');
    }

    public static List<(int Start, int End)> SplitStatements(string s, int start, int end, SyntaxChars chars, DiagnosticBag diags)
    {
        var result = new List<(int, int)>();
        var esc = chars.Escape;
        var pos = start;
        while (pos < end)
        {
            // Skip whitespace, empty statements and comments.
            var c = s[pos];
            if (Scan.IsSpace(c) || c == chars.Separator)
            {
                pos++;
                continue;
            }
            if (c == '/' && pos + 1 < end && s[pos + 1] == '/' && !IsPathAssignment(s, pos, end))
            {
                pos = LineEnd(s, pos, end);
                continue;
            }
            if (c == '/' && pos + 1 < end && s[pos + 1] == '*')
            {
                var close = s.IndexOf("*/", pos + 2, end - pos - 2, StringComparison.Ordinal);
                pos = close < 0 ? end : close + 2;
                continue;
            }

            var stmtStart = pos;
            var isCommand = c == chars.Command;
            var groupsParens = isCommand || c == chars.Speedwalk;
            var indent = Scan.LineIndent(s, pos);
            var stmtEnd = -1;
            while (pos < end)
            {
                c = s[pos];
                if (c == esc)
                {
                    pos += 2;
                    continue;
                }
                if (c == '{')
                {
                    var close = Scan.BraceClose(s, pos, end, esc);
                    if (close < 0)
                    {
                        diags.Error(pos, 1, "Missing closing brace '}'");
                        pos = end;
                        break;
                    }
                    pos = close + 1;
                    continue;
                }
                if (c == '"')
                {
                    var q = Scan.QuoteClose(s, pos, end, esc);
                    pos = q > 0 ? q + 1 : pos + 1;
                    continue;
                }
                if (c == '(' && (groupsParens || IsFunctionParen(s, stmtStart, pos, chars)))
                {
                    var p = Scan.ParenClose(s, pos, end, esc);
                    pos = p > 0 ? p + 1 : pos + 1;
                    continue;
                }
                if (c == chars.Separator && !(isCommand is false && IsSmiley(s, pos, end, chars)))
                {
                    stmtEnd = pos;
                    break;
                }
                if (c == '\n')
                {
                    if (isCommand && IsContinuation(s, pos + 1, end, indent))
                    {
                        pos++;
                        continue;
                    }
                    stmtEnd = pos;
                    break;
                }
                if (c == '/' && pos + 1 < end && s[pos + 1] == '/' && pos > stmtStart && Scan.IsSpace(s[pos - 1]) &&
                    (pos + 2 >= end || Scan.IsSpace(s[pos + 2])))
                {
                    stmtEnd = pos;
                    pos = LineEnd(s, pos, end);
                    break;
                }
                pos++;
            }
            if (stmtEnd < 0) stmtEnd = Math.Min(pos, end);
            var (ts, te) = Scan.Trim(s, stmtStart, stmtEnd);
            if (te > ts) result.Add((ts, te));
            if (pos < end && (s[pos] == chars.Separator || s[pos] == '\n')) pos++;
        }
        return result;
    }

    /// <summary>True for <c>//Pkg/Class/var = value</c>, which starts like a comment but is an assignment.</summary>
    private static bool IsPathAssignment(string s, int pos, int end)
    {
        var i = pos + 2;
        if (i >= end || !Scan.IsNameStart(s[i])) return false;
        while (i < end && (Scan.IsNameChar(s[i]) || s[i] is '/' or '.' or '$')) i++;
        while (i < end && s[i] is ' ' or '\t') i++;
        return i < end && (s[i] == '=' && (i + 1 >= end || s[i + 1] != '=') || s[i] == ':' && i + 1 < end && s[i + 1] == '=');
    }

    private static int LineEnd(string s, int pos, int end)
    {
        var nl = s.IndexOf('\n', pos, end - pos);
        return nl < 0 ? end : nl;
    }

    /// <summary>True if the <c>(</c> at <paramref name="pos"/> follows a <c>%name</c> or <c>@name</c> (a function call).</summary>
    private static bool IsFunctionParen(string s, int stmtStart, int pos, SyntaxChars chars)
    {
        var i = pos - 1;
        while (i >= stmtStart && Scan.IsNameChar(s[i])) i--;
        if (i == pos - 1 || i < stmtStart) return false;
        return s[i] == chars.Param || s[i] == chars.Variable;
    }

    private static bool IsContinuation(string s, int lineStart, int end, int indent)
    {
        var i = lineStart;
        while (i < end && s[i] is ' ' or '\t') i++;
        if (i >= end) return false;
        var c = s[i];
        if (c == '{') return true;
        return i - lineStart > indent && c is '(' or '"';
    }

    /// <summary>Splits command arguments at top-level whitespace into tokens.</summary>
    public static List<ArgToken> TokenizeArgs(string s, int start, int end, SyntaxChars chars, DiagnosticBag diags)
    {
        var tokens = new List<ArgToken>();
        var esc = chars.Escape;
        var i = start;
        while (i < end)
        {
            if (Scan.IsSpace(s[i]))
            {
                i++;
                continue;
            }
            var tokStart = i;
            var pieces = 0;
            while (i < end && !Scan.IsSpace(s[i]))
            {
                var c = s[i];
                pieces++;
                if (c == esc)
                {
                    i = Math.Min(end, i + 2);
                    continue;
                }
                if (c == '{')
                {
                    var close = Scan.BraceClose(s, i, end, esc);
                    if (close < 0)
                    {
                        diags.Error(i, 1, "Missing closing brace '}'");
                        close = end - 1;
                    }
                    i = close + 1;
                    if (i < end && s[i] is '{' or '(') break;
                    continue;
                }
                if (c == '"')
                {
                    var q = Scan.QuoteClose(s, i, end, esc);
                    i = q > 0 ? q + 1 : i + 1;
                    continue;
                }
                if (c == '(')
                {
                    var p = Scan.ParenClose(s, i, end, esc);
                    if (p > 0)
                    {
                        var single = i == tokStart;
                        i = p + 1;
                        if (single && i < end && s[i] is '{' or '(') break;
                        continue;
                    }
                }
                i++;
            }
            tokens.Add(MakeToken(s, tokStart, i, esc));
        }
        return tokens;
    }

    public static ArgToken MakeToken(string s, int start, int end, char esc)
    {
        if (end - start >= 2)
        {
            switch (s[start])
            {
                case '{' when Scan.BraceClose(s, start, end, esc) == end - 1:
                    return new ArgToken(start, end, ArgForm.Brace, start + 1, end - 1);
                case '"' when Scan.QuoteClose(s, start, end, esc) == end - 1:
                    return new ArgToken(start, end, ArgForm.Quoted, start + 1, end - 1);
                case '(' when Scan.ParenClose(s, start, end, esc) == end - 1:
                    return new ArgToken(start, end, ArgForm.Paren, start + 1, end - 1);
            }
        }
        return new ArgToken(start, end, ArgForm.Bare, start, end);
    }
}
