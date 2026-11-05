using System.Reflection;
using System.Text.RegularExpressions;

namespace AzMud.App.Services;

/// <summary>A topic of the command reference: a heading of <c>docs/reference</c> and the text under it.</summary>
/// <param name="Title">The heading (<c>#ALIAS</c>, <c>%len</c>, <c>9.1 Pattern syntax</c>).</param>
/// <param name="Book">Which document it is from ("Commands", "Functions", "Language", "Mapper").</param>
/// <param name="Body">The Markdown under the heading.</param>
/// <param name="Abbreviation">For a command: its minimum abbreviation (<c>#AL</c>).</param>
public sealed record HelpTopic(string Title, string Book, string Body, string? Abbreviation = null)
{
    public override string ToString() => Title;
}

/// <summary>
/// azMUD's help: the user guide (<c>docs/guide/azmud-user-guide.md</c>: getting started, importing, the mapper, the
/// differences from cMUD) and the cMUD-compatible command reference (the documents of <c>docs/reference</c>: commands,
/// functions, the language and the mapper), embedded in the app and split into topics at their headings, for #HELP and the
/// Help menu. Topics are found as cMUD finds commands: by name or any abbreviation at least as long as the minimum one. A
/// topic links to others with Markdown links, <c>[text](topic title)</c>, and with a <c>#command</c> or <c>%function</c>
/// in backticks (<see cref="FindExact"/>).
/// </summary>
public sealed partial class HelpLibrary
{
    /// <summary>cMUD's online knowledge base, for topics the reference does not have.</summary>
    public const string OnlineUrl = "https://www.zuggsoft.com/kb/cmud";

    /// <summary>The user guide's book name.</summary>
    public const string GuideBook = "Guide";

    /// <summary>The guide's first topic (Help › Contents).</summary>
    public const string WelcomeTopic = "Welcome to azMUD";

    private static readonly (string Resource, string Book)[] Books =
    [
        ("Help.azmud-user-guide.md", GuideBook),
        ("Help.zscript-commands.md", "Commands"),
        ("Help.zscript-functions.md", "Functions"),
        ("Help.zscript-language.md", "Language"),
        ("Help.zmud-mapper.md", "Mapper"),
    ];

    private static readonly Lazy<HelpLibrary> Shared = new(() => Load(typeof(HelpLibrary).Assembly));

    /// <summary>The embedded reference.</summary>
    public static HelpLibrary Default => Shared.Value;

    public HelpLibrary(IReadOnlyList<HelpTopic> topics) => Topics = topics;

    public IReadOnlyList<HelpTopic> Topics { get; }

    /// <summary>A page of cMUD's knowledge base by its topic id (the <c>[k]</c> of the help's headings: 2791 is Preferences).</summary>
    public static Uri KnowledgeBaseUri(int topic) =>
        new($"https://forums.zuggsoft.com/modules/mx_kb/kb.php?page=3&mode=doc&k={topic}");

    /// <summary>The URL of the online help for <paramref name="topic"/> (the knowledge base's cMUD pages).</summary>
    public static Uri OnlineUri(string? topic) =>
        new(string.IsNullOrWhiteSpace(topic) ? OnlineUrl : OnlineUrl + "?search=" + Uri.EscapeDataString(topic.Trim()));

    /// <summary>
    /// The topic for <paramref name="query"/>: a command (<c>#al</c>, <c>alias</c>, <c>#ALIAS</c>) or function
    /// (<c>%len</c>, <c>len</c>), else the first topic whose title contains the words, else null.
    /// </summary>
    public HelpTopic? Find(string query) => FindExact(query) ?? Search(query.Trim()).FirstOrDefault();

    /// <summary>
    /// The topic <paramref name="query"/> names: a title (any case), a command by any abbreviation from the minimum one, or
    /// a function; null when none does (no text search). Topic links are resolved this way.
    /// </summary>
    public HelpTopic? FindExact(string query)
    {
        var q = query.Trim();
        if (q.Length == 0) return null;
        var exact = Topics.FirstOrDefault(t => string.Equals(t.Title, q, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact;
        if (!q.StartsWith('%'))
        {
            var command = q.StartsWith('#') ? q : "#" + q;
            var match = Topics.Where(t => t.Abbreviation is { } min && command.Length >= min.Length
                                          && command.StartsWith(min, StringComparison.OrdinalIgnoreCase)
                                          && t.Title.StartsWith(command, StringComparison.OrdinalIgnoreCase))
                .OrderBy(t => t.Title.Length).FirstOrDefault();
            if (match is not null) return match;
            match = Topics.FirstOrDefault(t => string.Equals(t.Title, command, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }
        var function = q.StartsWith('%') ? q : "%" + q;
        return Topics.FirstOrDefault(t => t.Book == "Functions" && string.Equals(t.Title, function, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Topics whose title (first) or text contains every word of <paramref name="text"/>.</summary>
    public IEnumerable<HelpTopic> Search(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0) return Topics;
        bool All(string s) => words.All(w => s.Contains(w, StringComparison.OrdinalIgnoreCase));
        return Topics.Where(t => All(t.Title)).Concat(Topics.Where(t => !All(t.Title) && All(t.Body)));
    }

    /// <summary>Reads the reference documents embedded in <paramref name="assembly"/>.</summary>
    public static HelpLibrary Load(Assembly assembly)
    {
        var topics = new List<HelpTopic>();
        foreach (var (resource, book) in Books)
        {
            using var stream = assembly.GetManifestResourceStream(resource);
            if (stream is null) continue;
            using var reader = new StreamReader(stream);
            topics.AddRange(Parse(reader.ReadToEnd(), book));
        }
        return new HelpLibrary(topics);
    }

    /// <summary>Splits a Markdown document into topics at its level-2 and level-3 headings.</summary>
    public static IEnumerable<HelpTopic> Parse(string markdown, string book)
    {
        string? title = null;
        var body = new System.Text.StringBuilder();
        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("## ", StringComparison.Ordinal) || line.StartsWith("### ", StringComparison.Ordinal))
            {
                if (title is not null) yield return Topic(title, book, body.ToString());
                title = line.TrimStart('#').Trim();
                body.Clear();
                continue;
            }
            if (title is not null) body.AppendLine(line);
        }
        if (title is not null) yield return Topic(title, book, body.ToString());
    }

    private static HelpTopic Topic(string title, string book, string body)
    {
        var abbreviation = title.StartsWith('#') && AbbreviationLine().Match(body) is { Success: true } m ? m.Groups[1].Value : null;
        return new HelpTopic(title, book, body.Trim('\n', '\r', ' '), abbreviation);
    }

    [GeneratedRegex(@"Min\. abbreviation[^`]*`(#[^`]+)`")]
    private static partial Regex AbbreviationLine();
}
