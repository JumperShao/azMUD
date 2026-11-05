using System.Text.RegularExpressions;
using AzMud.Core.Text;

namespace AzMud.App.Output;

/// <summary>A web address found in a line: its characters [<see cref="Start"/>, <see cref="End"/>) and the link it opens.</summary>
public readonly record struct UrlSpan(int Start, int End, string Link);

/// <summary>
/// Web addresses in plain MUD text (cMUD underlines them in the URL style, #STYLE 4, and opens them in the browser):
/// <c>http://</c>, <c>https://</c> and <c>www.</c> addresses. Text that is already a link (MXP, OSC 8) is left alone,
/// and trailing punctuation (a full stop, a closing bracket without its opening one) is not part of the address.
/// </summary>
public static partial class OutputUrls
{
    [GeneratedRegex(@"(?<![\w@/.])(?:https?://|www\.)[^\s<>""'`\x00-\x1f]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrlPattern();

    /// <summary>The addresses in <paramref name="line"/>, in order (null when there is none: the common case costs a scan).</summary>
    public static List<UrlSpan>? Find(StyledLine line)
    {
        var text = line.Text;
        if (text.IndexOf("://", StringComparison.Ordinal) < 0 && text.IndexOf("www.", StringComparison.OrdinalIgnoreCase) < 0) return null;
        List<UrlSpan>? found = null;
        foreach (Match m in UrlPattern().Matches(text))
        {
            var end = m.Index + m.Length;
            while (end > m.Index && ShouldTrim(text, m.Index, end)) end--;
            var url = text[m.Index..end];
            if (url.Length < 8 || InLink(line, m.Index, end)) continue;
            var link = url.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "http://" + url : url;
            if (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.Host.Length == 0) continue;
            (found ??= []).Add(new UrlSpan(m.Index, end, link));
        }
        return found;
    }

    /// <summary>The last character is punctuation that ends the sentence rather than the address.</summary>
    private static bool ShouldTrim(string text, int start, int end)
    {
        var c = text[end - 1];
        if (c is '.' or ',' or ';' or ':' or '!' or '?') return true;
        if (c is ')' or ']' or '}')
        {
            var open = c switch { ')' => '(', ']' => '[', _ => '{' };
            var span = text.AsSpan(start, end - start);
            return span.Count(open) < span.Count(c);
        }
        return false;
    }

    /// <summary>Some character of [start, end) is in a run that is a link already.</summary>
    private static bool InLink(StyledLine line, int start, int end)
    {
        for (var i = 0; i < line.SpanCount; i++)
        {
            var run = line.SpanAt(i);
            if (run.Style.Link is not null && run.Start + run.Length > start && run.Start < end) return true;
        }
        return false;
    }

    /// <summary>
    /// The line's runs as (text, style) segments; with <paramref name="urls"/>, web addresses in runs that are not links
    /// already become link segments (the URL, with <c>http://</c> before a bare <c>www.</c>).
    /// </summary>
    internal static IEnumerable<(string Text, TextStyle Style)> Segments(StyledLine line, bool urls)
    {
        foreach (var s in SegmentSpans(line, urls)) yield return (line.Text.Substring(s.Start, s.Length), s.Style);
    }

    /// <summary>
    /// <see cref="Segments"/> as spans of the line's text (where each starts, its length and style), without copying the
    /// text: what the output view lays out.
    /// </summary>
    internal static IEnumerable<LineSpan> SegmentSpans(StyledLine line, bool urls)
    {
        var found = urls ? Find(line) : null;
        var next = 0;
        for (var i = 0; i < line.SpanCount; i++)
        {
            var run = line.SpanAt(i);
            if (found is not { Count: > 0 })
            {
                yield return run;
                continue;
            }
            var end = run.Start + run.Length;
            var at = run.Start;
            while (at < end)
            {
                while (next < found.Count && found[next].End <= at) next++;
                if (next < found.Count && found[next].Start < end)
                {
                    var url = found[next];
                    if (url.Start > at)
                    {
                        yield return new LineSpan(at, url.Start - at, run.Style);
                        at = url.Start;
                    }
                    var stop = Math.Min(url.End, end);
                    yield return new LineSpan(at, stop - at, run.Style with { Link = url.Link });
                    at = stop;
                }
                else
                {
                    yield return new LineSpan(at, end - at, run.Style);
                    at = end;
                }
            }
        }
    }

    /// <summary>The mouse-over text of a link: an MXP link's hint (else its first command or URL), a web address itself.</summary>
    internal static string? LinkToolTip(string link)
    {
        if (link.StartsWith("mxp:", StringComparison.OrdinalIgnoreCase)) return AzMud.Client.Mxp.MxpLink.Parse(link).Tooltip;
        return Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto" ? link : null;
    }

}
