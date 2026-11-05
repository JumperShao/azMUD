using System.Text;
using AzMud.App.Services;

namespace AzMud.App.Claude;

/// <summary>
/// The documentation Claude reads through <c>get_reference</c>: the command reference of #HELP (<see cref="HelpLibrary"/>:
/// the zScript commands, functions and language, the mapper and the user guide) and the Lua API (AzMud.Lua's README,
/// embedded for this), split into topics at their headings, plus an overview written for writing settings
/// (<see cref="Overview"/>). Claude looks up one topic or searches, so it never has to take all of it (the reference is
/// about half a megabyte).
/// </summary>
public sealed class ClaudeReference
{
    /// <summary>The most text one topic returns.</summary>
    public const int MaxTopicLength = 16_000;

    /// <summary>The most topics a search lists.</summary>
    public const int MaxResults = 40;

    private static readonly Lazy<ClaudeReference> Shared = new(() => new ClaudeReference(HelpLibrary.Default.Topics.Concat(LuaTopics()).ToList()));

    public ClaudeReference(IReadOnlyList<HelpTopic> topics)
    {
        Topics = topics;
        Library = new HelpLibrary(topics);
    }

    public static ClaudeReference Default => Shared.Value;

    public IReadOnlyList<HelpTopic> Topics { get; }

    private HelpLibrary Library { get; }

    private static IEnumerable<HelpTopic> LuaTopics()
    {
        using var stream = typeof(ClaudeReference).Assembly.GetManifestResourceStream("Claude.lua-api.md");
        if (stream is null) return [];
        using var reader = new StreamReader(stream);
        return HelpLibrary.Parse(reader.ReadToEnd(), "Lua").ToList();
    }

    /// <summary>
    /// <c>get_reference</c>: with <paramref name="topic"/>, that topic (a command such as <c>#TRIGGER</c>, a function such
    /// as <c>%left</c>, or a title); with <paramref name="search"/>, the topics containing the words; with neither, the
    /// overview and the books' contents.
    /// </summary>
    public string Lookup(string? topic, string? search)
    {
        if (!string.IsNullOrWhiteSpace(topic))
        {
            if (string.Equals(topic.Trim(), "overview", StringComparison.OrdinalIgnoreCase)) return Overview;
            if (Library.FindExact(topic) is { } found) return Format(found);
            var near = Library.Search(topic.Trim()).Take(MaxResults).ToList();
            if (near.Count == 1) return Format(near[0]);
            return near.Count == 0
                ? $"No topic \"{topic}\". Try get_reference with search=… (words), or without arguments for the contents."
                : $"No topic is called \"{topic}\". Topics that mention it:\n" + List(near);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var results = Library.Search(search.Trim()).ToList();
            if (results.Count == 0) return $"Nothing in the reference mentions \"{search}\".";
            return $"{results.Count} topic{(results.Count == 1 ? "" : "s")} mention \"{search}\"" +
                   (results.Count > MaxResults ? $" (the first {MaxResults})" : "") + ". Read one with get_reference topic=<title>:\n" +
                   List(results.Take(MaxResults));
        }
        return Overview + "\n\n" + Contents();
    }

    private static string Format(HelpTopic topic)
    {
        var body = topic.Body.Length > MaxTopicLength ? topic.Body[..MaxTopicLength] + "\n… (cut: the topic is longer)" : topic.Body;
        return $"# {topic.Title}  ({topic.Book})\n\n{body}";
    }

    private static string List(IEnumerable<HelpTopic> topics) =>
        string.Join('\n', topics.Select(t => $"- {t.Title}  ({t.Book}){Snippet(t)}"));

    private static string Snippet(HelpTopic t)
    {
        var first = t.Body.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0 && !l.StartsWith('|') && !l.StartsWith("Min.", StringComparison.Ordinal));
        if (first is null) return "";
        return ": " + (first.Length > 100 ? first[..100] + "…" : first);
    }

    /// <summary>The books and their topics' titles (commands and functions as one line each, the rest as lists).</summary>
    public string Contents()
    {
        var sb = new StringBuilder("Contents (get_reference topic=<title> reads one):\n");
        foreach (var group in Topics.GroupBy(t => t.Book))
        {
            sb.Append("\n## ").Append(group.Key).Append(" (").Append(group.Count()).AppendLine(" topics)");
            if (group.Key is "Commands" or "Functions") sb.AppendLine(string.Join(' ', group.Select(t => t.Title.Split(' ')[0])));
            else foreach (var t in group) sb.Append("- ").AppendLine(t.Title);
        }
        return sb.ToString();
    }

    /// <summary>What Claude needs first: the kinds of setting, how <c>propose_settings</c> describes them, and where to read more.</summary>
    public const string Overview = """
        # Writing azMUD settings (overview)

        azMUD is a MUD client compatible with zMUD and cMUD. Its settings are cMUD's: aliases, triggers, macros (keys),
        variables, event handlers, functions, buttons and alarms, in class folders. Scripts are zScript (cMUD's language,
        the default) or Lua. Write cMUD-style zScript unless the user's own settings use Lua.

        ## zScript in a nutshell
        - Commands start with # (#SEND, #ECHO, #SHOW, #IF, #VAR, #ADD, #WAIT, #T+/#T- ...); anything else is sent to the MUD.
        - ; separates commands on one line. {braces} make blocks: #IF (@hp < 100) {cast heal} {say fine}
        - @name reads a variable, %1..%99 are trigger captures or alias arguments, %function(...) calls a function,
          $name is a local or named parameter. Expressions go in (parentheses).
        - #VAR name value sets a variable; name = value works too in cMUD syntax.
        - Look up any command or function with get_reference topic=#TRIGGER or topic=%left.

        ## Trigger patterns (topic "9.1 Pattern syntax")
        - Matched anywhere in the line unless anchored with ^ (start) or $ (end).
        - * any text (even none), ? one character, %w a word (letters), %d digits, %n a number, %s whitespace,
          %x a run of non-space, [abc] one or more of the characters, {a|b|c} one of the strings, ~ escapes (~( ~* ~@).
        - (...) captures into %1, %2 ...; ($name:...) into the local $name; &name or &{name} into the variable @name.
        - Matching ignores case unless options.case_sensitive.
        - @var in a pattern matches the variable's value (a string list matches any item).
        - With options.regex the pattern is a .NET regular expression instead.
        - Check every pattern with check_pattern, against real lines from get_scrollback.

        ## propose_settings: the fields of a setting
        - action: add (the default) | update (change setting "id": give only the fields that change) | delete (remove "id")
        - id: for update and delete, the setting's id from list_settings or get_setting
        - kind: alias | trigger | macro | variable | event | function | button | alarm (for update, it may be left out)
        - explanation: one or two sentences for the user (required): what it does, or what the change does and why.
        - class: the class path (Combat/Healing). Choose it: the class the user names, an existing one that fits, or a new
          one (created). For update, giving a class moves the setting there.
        - language: zscript (default) | lua
        - alias: name (the command typed), script; options.regex; parameters [$target, ...] (named arguments)
        - trigger: pattern, script; name (an optional ID); options: regex, case_sensitive, prompt (also fire on prompts),
          newline (false: only prompts), repeat (every match in the line), stop (no further triggers), verbatim, input
          (match commands the user sends instead of MUD output), priority (number)
        - macro: name = the key in zMUD notation (F1, CTRL-A, ALT-F2, SHIFT-F5, KEY_PAD8), script
        - variable: name, value; options.type: auto | string | integer | float | stringlist | record
        - event: name = the event (onConnect, onRoomEnter, gmcp.Char.Vitals, or one #RAISEEVENT raises), script;
          parameters [$a, ...]
        - function: name, script (#RETURN gives the result in zScript, return in Lua); parameters [$a, ...]
        - button: caption (or name), script; options: toggle, off_caption, off_script
        - alarm: pattern = the time: *5 (every 5 seconds), 30 (at :30 each minute), 10:30, +10 (once in 10 s); script
        - options.enabled: false adds it switched off.

        ## Working method
        1. get_session_info, then list_settings (the user's conventions, the classes, settings to fix) and get_variables.
        2. get_scrollback for the exact text the MUD sends (match it, colours too if it matters).
        3. Write the settings; check_script each script and check_pattern each pattern (test_lines from the scrollback).
        4. Call propose_settings once with all of them. If it reports errors, fix them and call it again.
        Nothing you propose is saved or sent to the MUD: the user reviews it in the package editor first.
        """;
}
