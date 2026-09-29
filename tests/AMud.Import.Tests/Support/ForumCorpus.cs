using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AMud.Import.Tests.Support;

/// <summary>Extracts code blocks (XML exports and zScript) from the saved Zuggsoft forum / wiki pages in references/extracted/forum-xml.</summary>
internal static partial class ForumCorpus
{
    public sealed record Block(string File, int Index, string Text)
    {
        public string Name => $"{File}#{Index}";
    }

    [GeneratedRegex(@"<td class=""code"">(.*?)</td>|<pre[^>]*>(.*?)</pre>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex Br();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex Tag();

    public static IEnumerable<Block> Blocks()
    {
        var dir = Samples.ForumXmlDir;
        if (dir is null) yield break;
        foreach (var f in Directory.GetFiles(dir, "*.html").OrderBy(f => f, StringComparer.Ordinal))
        {
            var html = File.ReadAllText(f, Encoding.Latin1);
            var i = 0;
            foreach (Match m in CodeBlock().Matches(html))
            {
                var inner = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                // Forum markup: literal newlines are layout, <br /> are the real line breaks.
                var text = m.Groups[1].Success ? inner.Replace("\r", "").Replace("\n", "") : inner;
                text = Br().Replace(text, "\n");
                text = Tag().Replace(text, "");
                text = WebUtility.HtmlDecode(text).Replace(' ', ' ').Trim();
                if (text.Length > 0) yield return new Block(Path.GetFileName(f), i++, text);
            }
        }
    }

    public static bool IsXml(Block b)
    {
        var t = b.Text.TrimStart();
        if (t.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)) return true;
        return Regex.IsMatch(t, @"^<(cmud|class|alias|var|trigger|macro|event|func|button|stat|module|window|path|menu)\b", RegexOptions.IgnoreCase);
    }

    public static bool IsScript(Block b) => !IsXml(b) && Import.Text.ZScriptTextReader.LooksLikeScript(b.Text);
}
