using System.Text;
using System.Text.RegularExpressions;

namespace AzMud.App.Controls;

/// <summary>A piece of a Markdown line: text, <c>code</c>, <b>bold</b>, <i>italic</i>, struck out, a link or a line break.</summary>
public abstract record MdInline;

public sealed record MdText(string Text) : MdInline;

public sealed record MdCode(string Code) : MdInline;

public sealed record MdStrong(IReadOnlyList<MdInline> Children) : MdInline;

public sealed record MdEmphasis(IReadOnlyList<MdInline> Children) : MdInline;

public sealed record MdStrike(IReadOnlyList<MdInline> Children) : MdInline;

public sealed record MdLink(IReadOnlyList<MdInline> Children, string Url) : MdInline;

public sealed record MdLineBreak : MdInline;

/// <summary>A Markdown block: a paragraph, heading, list, quote, code block, table or rule.</summary>
public abstract record MdBlock;

public sealed record MdParagraph(IReadOnlyList<MdInline> Inlines) : MdBlock;

public sealed record MdHeading(int Level, IReadOnlyList<MdInline> Inlines) : MdBlock;

/// <param name="Start">The first number of an ordered list; null for a bullet list.</param>
public sealed record MdList(int? Start, IReadOnlyList<MdListItem> Items) : MdBlock;

/// <summary>An item: its text and what is nested under it (lists, code blocks).</summary>
public sealed record MdListItem(IReadOnlyList<MdInline> Inlines, IReadOnlyList<MdBlock> Children);

public sealed record MdQuote(IReadOnlyList<MdBlock> Blocks) : MdBlock;

/// <param name="Language">The fence's info string (<c>zscript</c>, <c>lua</c>), or "".</param>
public sealed record MdCodeBlock(string Language, string Code) : MdBlock;

public sealed record MdTable(IReadOnlyList<IReadOnlyList<MdInline>> Header, IReadOnlyList<IReadOnlyList<IReadOnlyList<MdInline>>> Rows) : MdBlock;

public sealed record MdRule : MdBlock;

/// <summary>
/// The Markdown Claude writes, parsed into blocks for <see cref="MarkdownView"/>: CommonMark's common parts (ATX headings,
/// paragraphs, bullet and numbered lists with nesting, block quotes, fenced code blocks with a language, rules) and GFM's
/// tables and <c>~~strike~~</c>; inline <c>`code`</c>, <c>**bold**</c>, <c>*italic*</c> (and the underscore forms),
/// <c>[links](url)</c>, <c>&lt;autolinks&gt;</c>, backslash escapes and hard line breaks. Not the whole of CommonMark:
/// enough for a chat, and never an error (what is not Markdown stays text).
/// </summary>
public static partial class MarkdownParser
{
    public static IReadOnlyList<MdBlock> Parse(string? markdown)
    {
        var lines = (markdown ?? "").Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        return ParseBlocks(lines);
    }

    private static List<MdBlock> ParseBlocks(IReadOnlyList<string> lines)
    {
        var blocks = new List<MdBlock>();
        var paragraph = new List<string>();
        void FlushParagraph()
        {
            if (paragraph.Count == 0) return;
            blocks.Add(new MdParagraph(ParseInlines(JoinLines(paragraph))));
            paragraph.Clear();
        }
        var i = 0;
        while (i < lines.Count)
        {
            var line = lines[i];
            var trimmed = line.TrimStart();
            if (trimmed.Length == 0)
            {
                FlushParagraph();
                i++;
                continue;
            }
            if (Fence().Match(line) is { Success: true } fence)
            {
                FlushParagraph();
                var marker = fence.Groups["fence"].Value;
                var indent = fence.Groups["indent"].Value.Length;
                var code = new List<string>();
                i++;
                while (i < lines.Count && !(lines[i].TrimStart().StartsWith(marker, StringComparison.Ordinal) && lines[i].Trim().TrimStart(marker[0]).Length == 0))
                {
                    code.Add(Unindent(lines[i], indent));
                    i++;
                }
                i++; // the closing fence (or the end)
                blocks.Add(new MdCodeBlock(fence.Groups["info"].Value.Trim().Split(' ')[0], string.Join('\n', code)));
                continue;
            }
            if (Heading().Match(line) is { Success: true } heading)
            {
                FlushParagraph();
                blocks.Add(new MdHeading(heading.Groups["hashes"].Length, ParseInlines(heading.Groups["text"].Value.Trim().TrimEnd('#').TrimEnd())));
                i++;
                continue;
            }
            if (Rule().IsMatch(line))
            {
                FlushParagraph();
                blocks.Add(new MdRule());
                i++;
                continue;
            }
            if (trimmed.StartsWith('>'))
            {
                FlushParagraph();
                var quoted = new List<string>();
                while (i < lines.Count && lines[i].TrimStart().StartsWith('>'))
                {
                    var q = lines[i].TrimStart()[1..];
                    quoted.Add(q.StartsWith(' ') ? q[1..] : q);
                    i++;
                }
                blocks.Add(new MdQuote(ParseBlocks(quoted)));
                continue;
            }
            if (ListMarker().IsMatch(line) && (paragraph.Count == 0 || ListMarker().Match(line).Groups["indent"].Length == 0))
            {
                FlushParagraph();
                blocks.Add(ParseList(lines, ref i));
                continue;
            }
            if (line.Contains('|') && i + 1 < lines.Count && TableSeparator().IsMatch(lines[i + 1]) && paragraph.Count == 0)
            {
                var header = Cells(line);
                var rows = new List<IReadOnlyList<IReadOnlyList<MdInline>>>();
                i += 2;
                while (i < lines.Count && lines[i].Contains('|') && lines[i].Trim().Length > 0)
                {
                    rows.Add(Cells(lines[i]).Select(c => (IReadOnlyList<MdInline>)ParseInlines(c)).ToList());
                    i++;
                }
                blocks.Add(new MdTable(header.Select(c => (IReadOnlyList<MdInline>)ParseInlines(c)).ToList(), rows));
                continue;
            }
            paragraph.Add(line);
            i++;
        }
        FlushParagraph();
        return blocks;
    }

    /// <summary>A list from line <paramref name="i"/>: its items (with what is indented under each), until the list ends.</summary>
    private static MdList ParseList(IReadOnlyList<string> lines, ref int i)
    {
        var first = ListMarker().Match(lines[i]);
        var indent = first.Groups["indent"].Length;
        var ordered = first.Groups["number"].Success;
        int? start = ordered && int.TryParse(first.Groups["number"].Value, out var n) ? n : ordered ? 1 : null;
        var items = new List<MdListItem>();
        while (i < lines.Count)
        {
            var m = ListMarker().Match(lines[i]);
            if (!m.Success || m.Groups["indent"].Length != indent || m.Groups["number"].Success != ordered) break;
            var contentIndent = m.Length - m.Groups["text"].Length;
            var text = new List<string> { m.Groups["text"].Value };
            var nested = new List<string>();
            i++;
            var blank = false;
            while (i < lines.Count)
            {
                var line = lines[i];
                if (line.Trim().Length == 0)
                {
                    // A blank line: the item goes on only if what follows is indented under it.
                    if (i + 1 < lines.Count && LeadingSpaces(lines[i + 1]) > indent && lines[i + 1].Trim().Length > 0)
                    {
                        blank = true;
                        nested.Add("");
                        i++;
                        continue;
                    }
                    break;
                }
                var spaces = LeadingSpaces(line);
                if (spaces <= indent && (ListMarker().IsMatch(line) || !IsLazyContinuation(line, nested, blank))) break;
                if (spaces > indent && (ListMarker().IsMatch(line) || Fence().IsMatch(line) || nested.Count > 0 || blank))
                    nested.Add(Unindent(line, Math.Min(spaces, contentIndent)));
                else text.Add(line.Trim());
                i++;
            }
            items.Add(new MdListItem(ParseInlines(JoinLines(text)), nested.Count > 0 ? ParseBlocks(nested) : []));
        }
        return new MdList(start, items);
    }

    /// <summary>A line right under an item's text that is not indented: still the item's text (CommonMark's lazy lines).</summary>
    private static bool IsLazyContinuation(string line, List<string> nested, bool blank) =>
        nested.Count == 0 && !blank && !Heading().IsMatch(line) && !Fence().IsMatch(line) && !Rule().IsMatch(line) && !line.TrimStart().StartsWith('>');

    private static int LeadingSpaces(string line)
    {
        var n = 0;
        foreach (var c in line)
        {
            if (c == ' ') n++;
            else if (c == '\t') n += 4;
            else break;
        }
        return n;
    }

    private static string Unindent(string line, int count)
    {
        var i = 0;
        while (i < line.Length && i < count && line[i] == ' ') i++;
        return line[i..];
    }

    /// <summary>A paragraph's lines as one text: a line ending in two spaces or a backslash is a hard break.</summary>
    private static string JoinLines(IReadOnlyList<string> lines)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var hard = line.EndsWith("  ", StringComparison.Ordinal) || line.EndsWith('\\');
            sb.Append(line.Trim().TrimEnd('\\'));
            if (i < lines.Count - 1) sb.Append(hard ? '\n' : ' ');
        }
        return sb.ToString();
    }

    private static List<string> Cells(string row)
    {
        var t = row.Trim();
        if (t.StartsWith('|')) t = t[1..];
        if (t.EndsWith('|') && !t.EndsWith("\\|", StringComparison.Ordinal)) t = t[..^1];
        var cells = new List<string>();
        var current = new StringBuilder();
        var inCode = false;
        for (var i = 0; i < t.Length; i++)
        {
            var c = t[i];
            if (c == '\\' && i + 1 < t.Length && t[i + 1] == '|')
            {
                current.Append('|');
                i++;
                continue;
            }
            if (c == '`') inCode = !inCode;
            if (c == '|' && !inCode)
            {
                cells.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }
            current.Append(c);
        }
        cells.Add(current.ToString().Trim());
        return cells;
    }

    // ------------------------------------------------------------------ inlines

    public static IReadOnlyList<MdInline> ParseInlines(string text)
    {
        var pos = 0;
        return ParseInlines(text, ref pos, null);
    }

    /// <summary>Inlines from <paramref name="pos"/> until <paramref name="closer"/> (null: the end).</summary>
    private static List<MdInline> ParseInlines(string s, ref int pos, string? closer)
    {
        var result = new List<MdInline>();
        var text = new StringBuilder();
        void Flush()
        {
            if (text.Length == 0) return;
            if (result.Count > 0 && result[^1] is MdText previous) result[^1] = new MdText(previous.Text + text);
            else result.Add(new MdText(text.ToString()));
            text.Clear();
        }
        while (pos < s.Length)
        {
            if (closer is not null && string.CompareOrdinal(s, pos, closer, 0, closer.Length) == 0 && (closer.Length > 1 || RunLength(s, pos) % 2 == 1))
            {
                Flush();
                return result;
            }
            var c = s[pos];
            switch (c)
            {
                case '\\' when pos + 1 < s.Length && IsEscapable(s[pos + 1]):
                    text.Append(s[pos + 1]);
                    pos += 2;
                    continue;
                case '\n':
                    Flush();
                    result.Add(new MdLineBreak());
                    pos++;
                    continue;
                case '`':
                {
                    var ticks = 0;
                    while (pos + ticks < s.Length && s[pos + ticks] == '`') ticks++;
                    var fence = new string('`', ticks);
                    var end = s.IndexOf(fence, pos + ticks, StringComparison.Ordinal);
                    while (end >= 0 && end + ticks < s.Length && s[end + ticks] == '`') end = s.IndexOf(fence, end + ticks + 1, StringComparison.Ordinal);
                    if (end < 0) break; // no closing run: literal backticks
                    Flush();
                    var code = s[(pos + ticks)..end];
                    if (code.Length >= 2 && code[0] == ' ' && code[^1] == ' ' && code.Trim().Length > 0) code = code[1..^1];
                    result.Add(new MdCode(code));
                    pos = end + ticks;
                    continue;
                }
                case '*' or '_' or '~':
                {
                    var doubled = pos + 1 < s.Length && s[pos + 1] == c;
                    if (c == '~' && !doubled) break;
                    // An underscore inside a word (snake_case) is not emphasis.
                    if (c == '_' && pos > 0 && char.IsLetterOrDigit(s[pos - 1])) break;
                    var marker = doubled ? new string(c, 2) : c.ToString();
                    var after = pos + marker.Length;
                    if (after >= s.Length || char.IsWhiteSpace(s[after])) break; // not a left-flanking delimiter
                    if (!HasCloser(s, after, marker)) break;
                    var inner = after;
                    var children = ParseInlines(s, ref inner, marker);
                    if (inner >= s.Length || children.Count == 0) break;
                    Flush();
                    result.Add(c == '~' ? new MdStrike(children) : doubled ? new MdStrong(children) : new MdEmphasis(children));
                    pos = inner + marker.Length;
                    continue;
                }
                case '[':
                {
                    var close = MatchingBracket(s, pos);
                    if (close < 0 || close + 1 >= s.Length || s[close + 1] != '(') break;
                    var urlEnd = s.IndexOf(')', close + 2);
                    if (urlEnd < 0) break;
                    var url = s[(close + 2)..urlEnd].Trim().Split(' ')[0].Trim('<', '>');
                    var label = s[(pos + 1)..close];
                    Flush();
                    result.Add(new MdLink(ParseInlines(label), url));
                    pos = urlEnd + 1;
                    continue;
                }
                case '<':
                {
                    var end = s.IndexOf('>', pos + 1);
                    if (end < 0) break;
                    var inside = s[(pos + 1)..end];
                    if (!AutoLink().IsMatch(inside)) break;
                    Flush();
                    result.Add(new MdLink([new MdText(inside)], inside));
                    pos = end + 1;
                    continue;
                }
            }
            text.Append(c);
            pos++;
        }
        Flush();
        return result;
    }

    private static bool IsDoubled(string s, int pos) => pos + 1 < s.Length && s[pos + 1] == s[pos];

    /// <summary>How many of the same marker character start at <paramref name="pos"/>.</summary>
    private static int RunLength(string s, int pos)
    {
        var n = 0;
        while (pos + n < s.Length && s[pos + n] == s[pos]) n++;
        return n;
    }

    private static bool IsEscapable(char c) => "\\`*_{}[]()#+-.!|~<>".Contains(c);

    /// <summary>A closing <paramref name="marker"/> later in the text, after something that is not a space.</summary>
    private static bool HasCloser(string s, int from, string marker)
    {
        for (var i = s.IndexOf(marker, from + 1, StringComparison.Ordinal); i >= 0; i = s.IndexOf(marker, i + 1, StringComparison.Ordinal))
        {
            if (char.IsWhiteSpace(s[i - 1])) continue;
            // A single marker closes at a run of one or three (*italic* and the end of ***both***), not of two (**bold**).
            if (marker.Length == 1 && (s[i - 1] == marker[0] || RunLength(s, i) % 2 == 0)) continue;
            if (marker == "_" && i + 1 < s.Length && char.IsLetterOrDigit(s[i + 1])) continue;
            return true;
        }
        return false;
    }

    private static int MatchingBracket(string s, int open)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] == '\\') { i++; continue; }
            if (s[i] == '[') depth++;
            else if (s[i] == ']' && --depth == 0) return i;
        }
        return -1;
    }

    /// <summary>The plain text of inlines (a link's label, a heading's text).</summary>
    public static string PlainText(IEnumerable<MdInline> inlines)
    {
        var sb = new StringBuilder();
        foreach (var inline in inlines)
            sb.Append(inline switch
            {
                MdText t => t.Text,
                MdCode c => c.Code,
                MdStrong b => PlainText(b.Children),
                MdEmphasis e => PlainText(e.Children),
                MdStrike x => PlainText(x.Children),
                MdLink l => PlainText(l.Children),
                MdLineBreak => "\n",
                _ => "",
            });
        return sb.ToString();
    }

    [GeneratedRegex(@"^(?<indent> {0,3})(?<fence>`{3,}|~{3,})(?<info>[^`]*)$")]
    private static partial Regex Fence();

    [GeneratedRegex(@"^ {0,3}(?<hashes>#{1,6})(?:[ \t]+(?<text>.*))?$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^ {0,3}((\*[ \t]*){3,}|(-[ \t]*){3,}|(_[ \t]*){3,})$")]
    private static partial Regex Rule();

    [GeneratedRegex(@"^(?<indent>[ \t]*)(?:(?<bullet>[-*+])|(?<number>\d{1,9})[.)])[ \t]+(?<text>.*)$")]
    private static partial Regex ListMarker();

    [GeneratedRegex(@"^\s*\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$")]
    private static partial Regex TableSeparator();

    [GeneratedRegex(@"^(https?|mailto|ftp):[^\s<>]+$", RegexOptions.IgnoreCase)]
    private static partial Regex AutoLink();
}
