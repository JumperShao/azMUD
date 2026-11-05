using System.Text;

namespace AzMud.Import.Text;

/// <summary>How an argument was written.</summary>
internal enum ArgKind
{
    /// <summary>A bare word.</summary>
    Bare,
    /// <summary>A <c>{...}</c> group (text is the inner content).</summary>
    Brace,
    /// <summary>A <c>"..."</c> string (text is the inner content).</summary>
    Quoted,
    /// <summary>A <c>(...)</c> expression (text is the inner content).</summary>
    Paren,
}

internal readonly record struct ScriptArg(string Text, ArgKind Kind)
{
    public bool IsBlock => Kind is ArgKind.Brace or ArgKind.Paren;
    public bool IsWord => Kind is ArgKind.Bare or ArgKind.Quoted;
    public override string ToString() => Kind switch
    {
        ArgKind.Brace => "{" + Text + "}",
        ArgKind.Quoted => "\"" + Text + "\"",
        ArgKind.Paren => "(" + Text + ")",
        _ => Text,
    };
}

/// <summary>One top-level statement: <c>#COMMAND arg arg ...</c>.</summary>
internal sealed record ScriptStatement(string Command, IReadOnlyList<ScriptArg> Args, int Line, string Source);

/// <summary>
/// Splits zScript text into top-level statements, honouring brace/parenthesis nesting, double quotes and the <c>~</c>
/// escape character. Statements end at a newline or <c>;</c> outside any nesting. This is not an interpreter: statements
/// are only split into command name and arguments.
/// </summary>
internal sealed class ScriptTokenizer
{
    private readonly string _s;
    private int _i;
    private int _line = 1;
    private readonly char _cmd;
    private readonly char _sep;
    private readonly char _esc;

    public ScriptTokenizer(string text, char commandChar = '#', char separatorChar = ';', char escapeChar = '~')
    {
        _s = text.Replace("\r\n", "\n").Replace('\r', '\n');
        _cmd = commandChar;
        _sep = separatorChar;
        _esc = escapeChar;
    }

    /// <summary>Syntax problems found (unbalanced braces etc.).</summary>
    public List<(int Line, string Message)> Problems { get; } = new();

    public IEnumerable<ScriptStatement> Statements()
    {
        while (true)
        {
            SkipSpaceAndSeparators();
            if (_i >= _s.Length) yield break;
            var start = _i;
            var line = _line;
            if (_s[_i] == '<' && TryKeyAssignment(out var keyStmt))
            {
                yield return keyStmt;
                continue;
            }
            if (_s[_i] != _cmd)
            {
                SkipStatement();
                yield return new ScriptStatement("", Array.Empty<ScriptArg>(), line, _s[start.._i].Trim());
                continue;
            }
            _i++;
            var nameStart = _i;
            while (_i < _s.Length && (char.IsLetterOrDigit(_s[_i]) || _s[_i] is '+' or '-' or '_')) _i++;
            var name = _s[nameStart.._i];
            var args = new List<ScriptArg>();
            while (true)
            {
                SkipInlineSpace();
                if (_i >= _s.Length || _s[_i] == '\n' || _s[_i] == _sep) break;
                if (_s[_i] == '/' && _i + 1 < _s.Length && _s[_i + 1] == '/' && (_i == 0 || char.IsWhiteSpace(_s[_i - 1])))
                {
                    while (_i < _s.Length && _s[_i] != '\n') _i++; // trailing // comment
                    break;
                }
                args.Add(ReadArg());
            }
            yield return new ScriptStatement(name, args, line, _s[start.._i].Trim());
        }
    }

    // <ALT-D>={drink water}
    private bool TryKeyAssignment(out ScriptStatement stmt)
    {
        stmt = null!;
        var close = _s.IndexOf('>', _i);
        if (close < 0 || close + 1 >= _s.Length || _s[close + 1] != '=' || _s[_i..close].Contains('\n')) return false;
        var line = _line;
        var start = _i;
        var key = _s[(_i + 1)..close];
        _i = close + 2;
        var value = ReadArg();
        stmt = new ScriptStatement("KEY", new[] { new ScriptArg(key, ArgKind.Bare), value }, line, _s[start.._i].Trim());
        return true;
    }

    private void SkipSpaceAndSeparators()
    {
        while (_i < _s.Length && (char.IsWhiteSpace(_s[_i]) || _s[_i] == _sep))
        {
            if (_s[_i] == '\n') _line++;
            _i++;
        }
    }

    private void SkipInlineSpace()
    {
        while (_i < _s.Length && _s[_i] is ' ' or '\t') _i++;
    }

    private void SkipStatement()
    {
        while (_i < _s.Length && _s[_i] != '\n' && _s[_i] != _sep)
        {
            if (_s[_i] is '{' or '(' or '"') ReadArg();
            else if (_s[_i] == _esc) _i += 2;
            else _i++;
        }
        _i = Math.Min(_i, _s.Length);
    }

    private ScriptArg ReadArg()
    {
        var c = _s[_i];
        switch (c)
        {
            case '{': return new ScriptArg(ReadGroup('{', '}'), ArgKind.Brace);
            case '(': return new ScriptArg(ReadGroup('(', ')'), ArgKind.Paren);
            case '"': return new ScriptArg(ReadQuoted(), ArgKind.Quoted);
        }
        var sb = new StringBuilder();
        var depth = 0;
        while (_i < _s.Length)
        {
            c = _s[_i];
            if (depth == 0 && (c is ' ' or '\t' or '\n' || c == _sep)) break;
            if (c == _esc && _i + 1 < _s.Length)
            {
                sb.Append(c).Append(_s[_i + 1]);
                _i += 2;
                continue;
            }
            if (c is '(' or '{') depth++;
            else if (c is ')' or '}') depth = Math.Max(0, depth - 1);
            else if (c == '\n') _line++;
            sb.Append(c);
            _i++;
        }
        return new ScriptArg(sb.ToString(), ArgKind.Bare);
    }

    private string ReadGroup(char open, char close)
    {
        var startLine = _line;
        _i++; // open
        var sb = new StringBuilder();
        var depth = 1;
        var inQuote = false;
        while (_i < _s.Length)
        {
            var c = _s[_i];
            if (c == '\n') _line++;
            if (c == _esc && _i + 1 < _s.Length)
            {
                sb.Append(c).Append(_s[_i + 1]);
                if (_s[_i + 1] == '\n') _line++;
                _i += 2;
                continue;
            }
            // Quotes only protect brackets inside parenthesised expressions; inside braces they are ordinary text.
            if (c == '"' && open == '(') inQuote = !inQuote;
            if (!inQuote)
            {
                if (c == open) depth++;
                else if (c == close && --depth == 0)
                {
                    _i++;
                    return sb.ToString();
                }
            }
            sb.Append(c);
            _i++;
        }
        Problems.Add((startLine, $"unbalanced '{open}' (no matching '{close}')"));
        return sb.ToString();
    }

    private string ReadQuoted()
    {
        var startLine = _line;
        _i++;
        var sb = new StringBuilder();
        while (_i < _s.Length)
        {
            var c = _s[_i];
            if (c == _esc && _i + 1 < _s.Length && _s[_i + 1] == '"')
            {
                sb.Append('"');
                _i += 2;
                continue;
            }
            if (c == '"')
            {
                if (_i + 1 < _s.Length && _s[_i + 1] == '"') { sb.Append('"'); _i += 2; continue; }
                _i++;
                return sb.ToString();
            }
            if (c == '\n') _line++;
            sb.Append(c);
            _i++;
        }
        Problems.Add((startLine, "unterminated string"));
        return sb.ToString();
    }
}
