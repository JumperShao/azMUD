using AzMud.Core.Model;

namespace AzMud.App.Scripting;

/// <summary>A foldable block of a script: from its opening character to just after its closing one.</summary>
/// <param name="Start">The offset of the opening brace (or Lua keyword).</param>
/// <param name="End">The offset just after the closing brace (or <c>end</c>).</param>
public readonly record struct ScriptBlock(int Start, int End);

/// <summary>
/// Plain-text analysis of scripts for the editor: which characters are code (not in a string or comment), the
/// foldable <c>{}</c> blocks (and Lua's <c>function … end</c> blocks), and the brace that matches the one at the caret.
/// </summary>
public static class ScriptText
{
    /// <summary>
    /// For each character: true when it is code, false inside a string or comment. zScript: <c>"…"</c> strings (a doubled
    /// <c>""</c> stays inside), <c>~x</c> escapes (the escaped character is not code), <c>//</c> comments at the start of
    /// a line or after a space, and <c>/* … */</c>. Lua: <c>'…'</c>, <c>"…"</c> (with backslash escapes), <c>[[…]]</c> and
    /// <c>--</c> / <c>--[[ … ]]</c> comments.
    /// </summary>
    public static bool[] CodeMask(string text, ScriptLanguage language) =>
        language == ScriptLanguage.Lua ? LuaMask(text, out _) : ZScriptMask(text, out _);

    /// <summary>True when the caret (between two characters) is inside a string or a comment.</summary>
    public static bool IsInCommentOrString(string text, int caret, ScriptLanguage language)
    {
        var prefix = text[..Math.Clamp(caret, 0, text.Length)];
        bool open;
        if (language == ScriptLanguage.Lua) LuaMask(prefix, out open);
        else ZScriptMask(prefix, out open);
        return open;
    }

    private static bool[] ZScriptMask(string text, out bool open)
    {
        open = false;
        var mask = new bool[text.Length];
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '~' && i + 1 < text.Length)
            {
                mask[i] = true; // the escape itself is code; the escaped character is literal
                i += 2;
                continue;
            }
            if (c == '"')
            {
                var j = i + 1;
                while (j < text.Length)
                {
                    if (text[j] == '"')
                    {
                        if (j + 1 < text.Length && text[j + 1] == '"') { j += 2; continue; }
                        break;
                    }
                    if (text[j] == '\n') break; // an unterminated string ends with the line
                    j++;
                }
                if (j >= text.Length) open = true;
                i = Math.Min(j + 1, text.Length);
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/' && (i == 0 || char.IsWhiteSpace(text[i - 1]) || text[i - 1] is ';' or '{'))
            {
                while (i < text.Length && text[i] != '\n') i++;
                if (i >= text.Length) open = true;
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                var close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (close < 0) open = true;
                i = close < 0 ? text.Length : close + 2;
                continue;
            }
            mask[i] = true;
            i++;
        }
        return mask;
    }

    private static bool[] LuaMask(string text, out bool open)
    {
        open = false;
        var mask = new bool[text.Length];
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '-' && i + 1 < text.Length && text[i + 1] == '-')
            {
                if (LongBracket(text, i + 2) is { } level)
                {
                    var close = text.IndexOf("]" + new string('=', level) + "]", Math.Min(i + 4 + level, text.Length), StringComparison.Ordinal);
                    if (close < 0) open = true;
                    i = close < 0 ? text.Length : close + level + 2;
                }
                else
                {
                    while (i < text.Length && text[i] != '\n') i++;
                    if (i >= text.Length) open = true;
                }
                continue;
            }
            if (c == '[' && LongBracket(text, i) is { } strLevel)
            {
                var close = text.IndexOf("]" + new string('=', strLevel) + "]", Math.Min(i + 2 + strLevel, text.Length), StringComparison.Ordinal);
                if (close < 0) open = true;
                i = close < 0 ? text.Length : close + strLevel + 2;
                continue;
            }
            if (c is '"' or '\'')
            {
                var j = i + 1;
                while (j < text.Length && text[j] != c && text[j] != '\n')
                    j += text[j] == '\\' ? 2 : 1;
                if (j >= text.Length) open = true;
                i = Math.Min(j + 1, text.Length);
                continue;
            }
            mask[i] = true;
            i++;
        }
        return mask;
    }

    /// <summary>The level of a Lua long bracket <c>[==[</c> at <paramref name="i"/>, or null.</summary>
    private static int? LongBracket(string text, int i)
    {
        if (i >= text.Length || text[i] != '[') return null;
        var j = i + 1;
        while (j < text.Length && text[j] == '=') j++;
        return j < text.Length && text[j] == '[' ? j - i - 1 : null;
    }

    // ------------------------------------------------------------------ folding

    /// <summary>
    /// The blocks that span more than one line, outermost first by start: <c>{…}</c> in both languages, and in Lua also
    /// <c>function</c>, <c>if</c>, <c>do</c> (<c>for</c>/<c>while</c>) and <c>repeat</c> blocks.
    /// </summary>
    public static IReadOnlyList<ScriptBlock> Blocks(string text, ScriptLanguage language)
    {
        var mask = CodeMask(text, language);
        var blocks = new List<ScriptBlock>();
        var braces = new Stack<int>();
        var keywords = new Stack<(int Start, string Word)>();
        for (var i = 0; i < text.Length; i++)
        {
            if (!mask[i]) continue;
            var c = text[i];
            if (c == '{') braces.Push(i);
            else if (c == '}' && braces.Count > 0) Add(braces.Pop(), i + 1);
            else if (language == ScriptLanguage.Lua && char.IsLetter(c) && (i == 0 || !IsIdent(text[i - 1])))
            {
                var j = i;
                while (j < text.Length && IsIdent(text[j])) j++;
                var word = text[i..j];
                switch (word)
                {
                    case "function" or "if" or "do" or "repeat":
                        keywords.Push((i, word));
                        break;
                    case "end" when keywords.Count > 0:
                        while (keywords.Count > 0 && keywords.Peek().Word == "repeat") keywords.Pop(); // unbalanced
                        if (keywords.Count > 0) Add(keywords.Pop().Start, j);
                        break;
                    case "until" when keywords.Count > 0 && keywords.Peek().Word == "repeat":
                        Add(keywords.Pop().Start, j);
                        break;
                }
                i = j - 1;
            }
        }
        blocks.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : b.End.CompareTo(a.End));
        return blocks;

        void Add(int start, int end)
        {
            if (text.IndexOf('\n', start, end - start) >= 0) blocks.Add(new ScriptBlock(start, end));
        }
    }

    private static bool IsIdent(char c) => char.IsLetterOrDigit(c) || c == '_';

    // ------------------------------------------------------------------ brace matching

    /// <summary>
    /// The bracket (<c>{}</c>, <c>()</c>, <c>[]</c>) at the caret, the one just before the caret or else the one just after
    /// it, and its partner (null when it has none: an unbalanced bracket). Brackets in strings and comments are left out.
    /// </summary>
    public static (int Brace, int? Partner)? MatchBrace(string text, int caret, ScriptLanguage language)
    {
        if (text.Length == 0) return null;
        var mask = CodeMask(text, language);
        foreach (var at in new[] { caret - 1, caret })
        {
            if (at < 0 || at >= text.Length || !mask[at]) continue;
            var c = text[at];
            var (open, close, forward) = c switch
            {
                '{' => ('{', '}', true), '(' => ('(', ')', true), '[' => ('[', ']', true),
                '}' => ('{', '}', false), ')' => ('(', ')', false), ']' => ('[', ']', false),
                _ => ('\0', '\0', true),
            };
            if (open == '\0') continue;
            return (at, Partner(text, mask, at, open, close, forward));
        }
        return null;
    }

    private static int? Partner(string text, bool[] mask, int at, char open, char close, bool forward)
    {
        var depth = 0;
        if (forward)
        {
            for (var i = at; i < text.Length; i++)
            {
                if (!mask[i]) continue;
                if (text[i] == open) depth++;
                else if (text[i] == close && --depth == 0) return i;
            }
        }
        else
        {
            for (var i = at; i >= 0; i--)
            {
                if (!mask[i]) continue;
                if (text[i] == close) depth++;
                else if (text[i] == open && --depth == 0) return i;
            }
        }
        return null;
    }

    /// <summary>
    /// The indentation guides of each line (cMUD's editor draws them with its folding): the columns of the lines that
    /// enclose it, that is of each earlier line less indented than it that no line at that indent or less has closed
    /// since. A guide runs down from under the start of <c>#IF (…) {</c> beside the block's statements and stops at the
    /// line that closes it. A blank line takes the guides of the next line that is not blank. Tabs count
    /// <paramref name="tabSize"/> columns.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>> IndentGuides(string text, int tabSize = 2)
    {
        var lines = text.Split('\n');
        var result = new IReadOnlyList<int>[lines.Length];
        var open = new List<int>(); // the indents of the enclosing lines, innermost last
        int? Indent(string line)
        {
            var column = 0;
            foreach (var c in line)
            {
                if (c == ' ') column++;
                else if (c == '\t') column += tabSize - column % Math.Max(1, tabSize);
                else if (c != '\r') return column;
            }
            return null; // blank
        }
        for (var i = 0; i < lines.Length; i++)
        {
            if (Indent(lines[i]) is not { } indent) continue;
            while (open.Count > 0 && open[^1] >= indent) open.RemoveAt(open.Count - 1);
            result[i] = open.ToArray();
            open.Add(indent);
        }
        IReadOnlyList<int> next = [];
        for (var i = lines.Length - 1; i >= 0; i--)
        {
            if (result[i] is null) result[i] = next;
            else next = result[i];
        }
        return result;
    }
}
