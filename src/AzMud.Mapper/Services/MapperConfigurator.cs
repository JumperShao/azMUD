using System.Text;
using System.Text.RegularExpressions;
using AzMud.Core.Text;
using AzMud.Mapper.Directions;
using AzMud.Mapper.Model;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Services;

/// <summary>What a line of the configuration wizard's room text is (cMUD's wizard highlights the three room parts).</summary>
public enum ConfigLineRole
{
    /// <summary>Not part of the room (the command's echo, a message, the objects and people in the room).</summary>
    None,

    /// <summary>The room name.</summary>
    Name,

    /// <summary>A line of the room description.</summary>
    Description,

    /// <summary>The exit line.</summary>
    Exits,

    /// <summary>The MUD prompt that ends the room.</summary>
    Prompt,
}

/// <summary>
/// A line of the text the configuration wizard reads: its text, the colour of its first visible character (as the room
/// name colour is matched, <see cref="ParagraphRoomCapture.FirstColor"/>) and whether it arrived as a prompt (a partial
/// line ended by telnet GA or EOR).
/// </summary>
public sealed record ConfigLine(string Text, RgbColor? Color = null, bool IsPrompt = false)
{
    /// <summary>A line from the MUD (or a log) with its colours.</summary>
    public static ConfigLine From(StyledLine line, bool isPrompt = false) =>
        new(line.Text.TrimEnd('\r', '\n'), ParagraphRoomCapture.FirstColor(line), isPrompt);

    public bool IsBlank => Text.Trim().Length == 0;
}

/// <summary>What the derived settings find in the wizard's text: the room (null: none), and how it differs from the marking.</summary>
public sealed record ConfigurationCheck(RoomObservation? Room, IReadOnlyList<string> Problems)
{
    /// <summary>The room was found and matches the marked name, description and exits.</summary>
    public bool IsOk => Room is not null && Problems.Count == 0;
}

/// <summary>
/// The mapper configuration wizard's logic (cMUD's Auto Configuration, help topics 2772 "Automatic Mapper Configuration"
/// and 2773 "Mapper Wizard Offline"): from the text the MUD sent after a move (or pasted text, or a log), it
/// <see cref="Propose">proposes</see> which line is the room name, which lines are the description, which is the exit
/// line and which the prompt; from that marking it <see cref="Derive">derives</see> the session's text capture settings
/// (<see cref="MapperSettings"/>: the name colour or line, the exit pattern, the description, the blank-line and prompt
/// settings), and <see cref="Check">checks</see> them by running the capture (<see cref="ParagraphRoomCapture"/>) over the
/// same text. Nothing here sends anything or changes the session.
/// </summary>
public static class MapperConfigurator
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex DefaultExit = new(TextCaptureOptions.DefaultExitPattern, Options);
    private static readonly Regex VnumAtEnd = new(@"[\[(]\s*#?(\d+)\s*[\])]\s*$", RegexOptions.CultureInvariant);

    // ------------------------------------------------------------------ proposing

    /// <summary>
    /// Proposes each line's role. With <paramref name="current"/> (Reconfigure) the current settings are tried first: when
    /// they find a room in the text, their name, description and exits are the proposal. Otherwise the proposal is cMUD's:
    /// the exit line is the last line before the prompt with the exit keyword (the current pattern, <c>exits:</c>, the word
    /// "exit", or a line of direction words only); the prompt is the line that arrived as one (GA/EOR), else the first
    /// prompt-like line after the exits; the name is the line in a colour of its own (the room name's colour), else the
    /// first line of the block of text before the exits (a blank line or a prompt starts the block); the description is
    /// the lines between the name and the exits. MUDs that show the exits right after the name (a one-line block, then text
    /// after the exits) get the description after the exits.
    /// </summary>
    public static ConfigLineRole[] Propose(IReadOnlyList<ConfigLine> lines, MapperSettings? current = null, bool detectName = true,
        bool detectDescription = true, DirectionTable? directions = null, Func<string, RgbColor?>? resolveColor = null)
    {
        var roles = (current is not null ? FromSettings(lines, current, resolveColor) : null)
                    ?? Heuristic(lines, current, directions ?? DirectionTable.English);
        for (var i = 0; i < roles.Length; i++)
            if ((roles[i] == ConfigLineRole.Name && !detectName) || (roles[i] == ConfigLineRole.Description && !detectDescription))
                roles[i] = ConfigLineRole.None;
        return roles;
    }

    /// <summary>The roles of the room the settings' capture finds last in the text, or null when it finds none.</summary>
    private static ConfigLineRole[]? FromSettings(IReadOnlyList<ConfigLine> lines, MapperSettings settings, Func<string, RgbColor?>? resolveColor)
    {
        var options = settings.ToTextCaptureOptions(resolveColor);
        var found = Run(lines, options);
        if (found.Count == 0) return null;
        var (at, room) = found[^1];
        var roles = new ConfigLineRole[lines.Count];
        var capture = new ParagraphRoomCapture(options);
        var last = Math.Min(at, lines.Count - 1);
        var exits = -1;
        for (var i = last; i >= 0; i--)
        {
            if (lines[i].IsPrompt || !options.ExitLine.IsMatch(lines[i].Text)) continue;
            exits = i;
            break;
        }
        if (exits < 0) return null;
        roles[exits] = ConfigLineRole.Exits;
        var name = -1;
        if (room.Name is { Length: > 0 } roomName)
            for (var i = exits - 1; i >= 0 && name < 0; i--)
                if (lines[i].Text.Contains(roomName, StringComparison.Ordinal)) name = i;
        if (name >= 0) roles[name] = ConfigLineRole.Name;
        if (room.Description is { Length: > 0 })
        {
            var (from, to) = options.ExitsBeforeDescription ? (exits + 1, last) : (name + 1, exits - 1);
            for (var i = Math.Max(0, from); i <= to && i < lines.Count; i++)
                if (!lines[i].IsBlank && !lines[i].IsPrompt && !capture.IsPromptLine(lines[i].Text)) roles[i] = ConfigLineRole.Description;
        }
        for (var i = exits + 1; i < lines.Count; i++)
        {
            if (!lines[i].IsPrompt && !capture.IsPromptLine(lines[i].Text)) continue;
            roles[i] = ConfigLineRole.Prompt;
            break;
        }
        return roles;
    }

    private static ConfigLineRole[] Heuristic(IReadOnlyList<ConfigLine> lines, MapperSettings? current, DirectionTable dirs)
    {
        var roles = new ConfigLineRole[lines.Count];
        var patterns = new List<Regex>();
        if (current is not null && Compile(current.ExitPattern) is { } own) patterns.Add(own);
        patterns.Add(DefaultExit);
        bool IsExit(int i) => !lines[i].IsPrompt && !lines[i].IsBlank &&
                              (patterns.Any(p => p.IsMatch(lines[i].Text)) || LooksLikeExitLine(lines[i].Text, dirs));
        bool IsPromptLike(int i) => lines[i].IsPrompt || (!lines[i].IsBlank && !IsExit(i) && ParagraphRoomCapture.LooksLikePrompt(lines[i].Text));

        var lastPrompt = -1;
        for (var i = lines.Count - 1; i >= 0 && lastPrompt < 0; i--)
            if (IsPromptLike(i)) lastPrompt = i;
        var exits = -1;
        for (var i = lines.Count - 1; i >= 0 && exits < 0; i--)
            if (IsExit(i) && (lastPrompt < 0 || i < lastPrompt || !Enumerable.Range(0, lastPrompt).Any(IsExit))) exits = i;
        if (exits < 0)
        {
            if (lastPrompt >= 0) roles[lastPrompt] = ConfigLineRole.Prompt;
            return roles;
        }
        roles[exits] = ConfigLineRole.Exits;
        var prompt = -1;
        for (var i = exits + 1; i < lines.Count && prompt < 0; i++)
            if (IsPromptLike(i)) prompt = i;
        if (prompt >= 0) roles[prompt] = ConfigLineRole.Prompt;

        // The room's text before the exits: back to the previous prompt or exit line.
        var start = exits;
        while (start > 0 && !IsPromptLike(start - 1) && !IsExit(start - 1)) start--;
        var blockEnd = exits - 1;
        while (blockEnd >= start && lines[blockEnd].IsBlank) blockEnd--;
        var blockStart = blockEnd;
        while (blockStart > start && !lines[blockStart - 1].IsBlank) blockStart--;

        // After the exits, up to the prompt: text there with a one-line block before the exits means the exits come
        // right after the name (the description follows them).
        var after = Enumerable.Range(exits + 1, Math.Max(0, (prompt >= 0 ? prompt : lines.Count) - exits - 1))
            .Where(i => !lines[i].IsBlank).ToList();
        if (blockEnd >= start && blockStart == blockEnd && after.Count > 0 && UniqueColorLine(lines, start, exits) is var unique &&
            (unique < 0 || unique == blockEnd))
        {
            roles[blockEnd] = ConfigLineRole.Name;
            foreach (var i in after.TakeWhile(i => !IsExit(i))) roles[i] = ConfigLineRole.Description;
            return roles;
        }
        if (blockEnd < start) return roles; // nothing before the exits

        var name = UniqueColorLine(lines, start, exits);
        if (name < 0) name = blockStart;
        roles[name] = ConfigLineRole.Name;
        for (var i = name + 1; i < exits; i++)
            if (!lines[i].IsBlank) roles[i] = ConfigLineRole.Description;
        return roles;
    }

    /// <summary>
    /// The last line of <paramref name="from"/>..<paramref name="exits"/> (not the one right before the exits unless it is
    /// the only line) in a colour no other line there has: the room name's colour. -1 when there is none.
    /// </summary>
    private static int UniqueColorLine(IReadOnlyList<ConfigLine> lines, int from, int exits)
    {
        var text = Enumerable.Range(from, Math.Max(0, exits - from)).Where(i => !lines[i].IsBlank).ToList();
        var candidates = text.Where(i => lines[i].Color is { } c && text.Count(j => j != i && lines[j].Color is { } o && Same(o, c)) == 0).ToList();
        if (candidates.Count == 0) return -1;
        var usable = candidates.Where(i => text.Count == 1 || i != text[^1]).ToList();
        return usable.Count > 0 ? usable[^1] : -1;
    }

    /// <summary>A line with the word "exit" and a direction, or of direction words only (<c>north east (south)</c>).</summary>
    public static bool LooksLikeExitLine(string text, DirectionTable? directions = null)
    {
        var dirs = directions ?? DirectionTable.English;
        var words = Regex.Matches(text, @"[A-Za-z][A-Za-z-]*").Select(m => m.Value).ToList();
        if (words.Count == 0) return false;
        var directionWords = words.Count(w => IsDirectionWord(w, dirs));
        if (directionWords == 0) return false;
        if (words.Any(w => w.StartsWith("exit", StringComparison.OrdinalIgnoreCase))) return true;
        return directionWords == words.Count(w => !w.Equals("and", StringComparison.OrdinalIgnoreCase)) && words.Count <= 12;
    }

    private static bool IsDirectionWord(string word, DirectionTable dirs) =>
        (dirs.ForCommand(word.ToLowerInvariant()) is { } def && def.MapDirection != MapDir.None) ||
        (MapDirs.TryParse(word, out var d) && d.IsStandard());

    // ------------------------------------------------------------------ deriving the settings

    /// <summary>
    /// The settings for the marked room, over <paramref name="baseline"/> (the session's settings: what the marking does
    /// not decide is kept). The name: its colour when no line before it in the room's paragraph has that colour (named with
    /// <paramref name="colorName"/>, else <c>#RRGGBB</c>), otherwise its line in the paragraph; a name pattern or vnum
    /// pattern is kept only if it still fits the name line, and a number in brackets at the end of the name line becomes
    /// the vnum pattern (cMUD's Parse vNum). The exits: the baseline's pattern if it matches the exit line, else the
    /// standard one, else a pattern made from the text before and after the directions. A blank line inside the room turns
    /// off "a blank line ends the room". The prompt: a prompt that arrived as one needs nothing; another one that the
    /// automatic detection misses gets a pattern made from it; a prompt setting that would end the room early (it matches
    /// a room line) is changed.
    /// </summary>
    public static MapperSettings Derive(IReadOnlyList<ConfigLine> lines, IReadOnlyList<ConfigLineRole> roles, MapperSettings baseline,
        Func<RgbColor, string?>? colorName = null, DirectionTable? directions = null, Func<string, RgbColor?>? resolveColor = null)
    {
        var s = baseline.Clone();
        var name = IndexOf(roles, ConfigLineRole.Name);
        var exits = IndexOf(roles, ConfigLineRole.Exits);
        var prompt = IndexOf(roles, ConfigLineRole.Prompt);
        var desc = Enumerable.Range(0, roles.Count).Where(i => roles[i] == ConfigLineRole.Description).ToList();

        s.CaptureName = name >= 0;
        s.CaptureDescription = desc.Count > 0;
        if (exits >= 0)
        {
            s.ExitPattern = ExitPatternFor(lines[exits].Text, baseline.ExitPattern, directions ?? DirectionTable.English);
            s.ExitsBeforeDescription = desc.Count > 0 && desc[0] > exits;
        }

        // The room's lines: a blank line among them must not end the room.
        var parts = desc.Append(name).Append(exits).Where(i => i >= 0).ToList();
        if (parts.Count > 1 && Enumerable.Range(parts.Min(), parts.Max() - parts.Min()).Any(i => lines[i].IsBlank))
            s.BlankLineEndsParagraph = false;

        DerivePrompt(s, lines, prompt, parts.Where(i => i != exits).ToList(), resolveColor);

        if (name >= 0)
        {
            var nameLine = lines[name];
            var start = ParagraphStart(lines, name, s, resolveColor);
            if (Compile(baseline.NamePattern) is not { } pattern || !pattern.IsMatch(nameLine.Text) ||
                Enumerable.Range(start, name - start).Any(i => pattern.IsMatch(lines[i].Text)))
                s.NamePattern = "";
            var colorUsable = nameLine.Color is { } color && !Enumerable.Range(start, name - start)
                .Any(i => lines[i].Color is { } other && Same(other, color));
            s.NameColor = colorUsable ? colorName?.Invoke(nameLine.Color!.Value) ?? Hex(nameLine.Color!.Value) : "";
            s.NameLine = colorUsable ? 0 : name - start;
            var trimmed = nameLine.Text.Trim();
            if (s.NameEndsWithPeriod && !trimmed.EndsWith('.')) s.NameEndsWithPeriod = false;
            if (s.NameProperCase && (trimmed.Length == 0 || !char.IsUpper(trimmed[0]))) s.NameProperCase = false;
            var keepVnum = Compile(baseline.VnumPattern) is { } vnum && vnum.Match(nameLine.Text) is { Success: true, Groups.Count: > 1 };
            if (!keepVnum)
                s.VnumPattern = VnumAtEnd.Match(nameLine.Text) is { Success: true } found
                    ? found.Value.TrimStart()[0] == '(' ? @"\(\s*#?(\d+)\s*\)\s*$" : @"\[\s*#?(\d+)\s*\]\s*$"
                    : "";
        }
        return s;
    }

    private static void DerivePrompt(MapperSettings s, IReadOnlyList<ConfigLine> lines, int prompt, IReadOnlyList<int> roomLines,
        Func<string, RgbColor?>? resolveColor)
    {
        if (s.PromptChar.Trim() is { Length: > 0 } pc && roomLines.Any(i => lines[i].Text.TrimStart().StartsWith(pc[0])))
            s.PromptChar = "";
        if (prompt >= 0 && !lines[prompt].IsPrompt && !Capture(s, resolveColor).IsPromptLine(lines[prompt].Text))
            s.PromptPattern = PromptPatternFor(lines[prompt].Text);
        if (roomLines.Any(i => Capture(s, resolveColor).IsPromptLine(lines[i].Text)))
        {
            if (Compile(s.PromptPattern) is not null)
            {
                // The pattern also matches a room line: the prompt line's own pattern, whole, when there is one.
                s.PromptPattern = prompt >= 0 && !lines[prompt].IsPrompt ? PromptPatternFor(lines[prompt].Text, whole: true) : "";
            }
            if (roomLines.Any(i => Capture(s, resolveColor).IsPromptLine(lines[i].Text))) s.AutoPromptDetect = false;
        }
    }

    private static ParagraphRoomCapture Capture(MapperSettings s, Func<string, RgbColor?>? resolveColor) => new(s.ToTextCaptureOptions(resolveColor));

    /// <summary>
    /// Where the capture's paragraph holding line <paramref name="index"/> starts, with settings <paramref name="s"/>: after
    /// the last prompt, exit line (unless the exits come first) or, when a blank line ends the room, blank line before it.
    /// </summary>
    private static int ParagraphStart(IReadOnlyList<ConfigLine> lines, int index, MapperSettings s, Func<string, RgbColor?>? resolveColor)
    {
        var options = s.ToTextCaptureOptions(resolveColor);
        var capture = new ParagraphRoomCapture(options);
        var start = index;
        while (start > 0)
        {
            var line = lines[start - 1];
            var isExit = !line.IsPrompt && options.ExitLine.IsMatch(line.Text);
            if (isExit && !options.ExitsBeforeDescription) break;
            if (!isExit && (line.IsPrompt || capture.IsPromptLine(line.Text) || (options.BlankLineEndsParagraph && line.IsBlank))) break;
            start--;
        }
        return start;
    }

    /// <summary>
    /// The exit pattern for <paramref name="exitLine"/>: <paramref name="current"/> when it matches, else the standard one
    /// (<see cref="TextCaptureOptions.DefaultExitPattern"/>) when it matches, else one made from the line: the text before
    /// the first direction (the keyword) and after the last, with the directions as group 1; a line of directions only gets
    /// a pattern of direction words.
    /// </summary>
    public static string ExitPatternFor(string exitLine, string current, DirectionTable? directions = null)
    {
        if (Compile(current) is { } own && own.IsMatch(exitLine)) return current;
        if (DefaultExit.IsMatch(exitLine)) return TextCaptureOptions.DefaultExitPattern;
        var dirs = directions ?? DirectionTable.English;
        var words = Regex.Matches(exitLine, @"[A-Za-z][A-Za-z-]*").Where(m => IsDirectionWord(m.Value, dirs)).ToList();
        if (words.Count == 0) return current.Trim().Length > 0 ? current : TextCaptureOptions.DefaultExitPattern;
        var first = words[0].Index;
        var last = words[^1].Index + words[^1].Length;
        // A door is often shown as (north) or [north]: keep its brackets with the directions.
        while (first > 0 && exitLine[first - 1] is '(' or '[' or '<') first--;
        while (last < exitLine.Length && exitLine[last] is ')' or ']' or '>') last++;
        var prefix = exitLine[..first].Trim();
        var suffix = exitLine[last..].Trim();
        if (prefix.Length == 0)
        {
            var names = dirs.Definitions.SelectMany(d => d.Commands).Concat(MapDirs.Standard.SelectMany(d => new[] { d.ShortName(), d.LongName() }))
                .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(n => n.Length).Select(Regex.Escape);
            var alternatives = string.Join("|", names);
            return $@"^\s*((?:[\[(<]?(?:{alternatives})\b[\])>]?[\s,]*(?:and\s+)?)+)" + (suffix.Length > 0 ? Loose(suffix) + @"\s*" : "") + "$";
        }
        return @"^\s*" + Loose(prefix) + @"\s*(.*?)\s*" + (suffix.Length > 0 ? Loose(suffix) + @"\s*" : "") + "$";
    }

    /// <summary>
    /// A regular expression for a prompt line: its text from the start with each number as <c>\d+</c> and each run of
    /// spaces as <c>\s+</c>; only its first 40 characters unless <paramref name="whole"/>.
    /// </summary>
    public static string PromptPatternFor(string prompt, bool whole = false)
    {
        var text = prompt.Trim();
        if (!whole && text.Length > 40)
        {
            var cut = 40;
            while (cut < text.Length && (char.IsDigit(text[cut]) || char.IsDigit(text[cut - 1]))) cut++;
            text = text[..cut];
        }
        var pattern = new StringBuilder("^");
        for (var i = 0; i < text.Length;)
        {
            if (char.IsDigit(text[i]))
            {
                while (i < text.Length && char.IsDigit(text[i])) i++;
                pattern.Append(@"\d+");
            }
            else if (char.IsWhiteSpace(text[i]))
            {
                while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                pattern.Append(@"\s+");
            }
            else pattern.Append(Regex.Escape(text[i++].ToString()));
        }
        if (whole) pattern.Append(@"\s*$");
        return pattern.ToString();
    }

    /// <summary>Escapes text for a regular expression, with each run of spaces as <c>\s+</c>.</summary>
    private static string Loose(string text) =>
        string.Join(@"\s+", text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Regex.Escape));

    // ------------------------------------------------------------------ checking

    /// <summary>
    /// Runs the text capture with <paramref name="settings"/> over the text, as the session would receive it (a line that
    /// arrived as a prompt is a prompt), and compares the room it finds at the marked exit line with the marking: the name,
    /// the description's lines and the exits.
    /// </summary>
    public static ConfigurationCheck Check(IReadOnlyList<ConfigLine> lines, IReadOnlyList<ConfigLineRole> roles, MapperSettings settings,
        Func<string, RgbColor?>? resolveColor = null)
    {
        var problems = new List<string>();
        var exits = IndexOf(roles, ConfigLineRole.Exits);
        if (exits < 0) return new ConfigurationCheck(null, ["No line is marked as the exits: the mapper finds rooms by their exit line."]);
        var found = Run(lines, settings.ToTextCaptureOptions(resolveColor));
        var room = found.Where(f => f.At >= exits).Select(f => f.Room).FirstOrDefault();
        if (room is null) return new ConfigurationCheck(null, ["With these settings the mapper finds no room at the marked exit line."]);

        var name = IndexOf(roles, ConfigLineRole.Name);
        if (name >= 0)
        {
            if (room.Name is not { Length: > 0 } got) problems.Add("The mapper finds no room name.");
            else if (!lines[name].Text.Contains(got, StringComparison.Ordinal))
                problems.Add($"The mapper takes “{got}” as the room name, not the marked line.");
        }
        else if (room.Name is { Length: > 0 } extra) problems.Add($"The mapper takes “{extra}” as the room name, but no line is marked as the name.");

        var expected = Enumerable.Range(0, roles.Count).Where(i => roles[i] == ConfigLineRole.Description).Select(i => Normal(lines[i].Text)).ToList();
        var actual = (room.Description ?? "").Split('\n').Select(Normal).Where(l => l.Length > 0).ToList();
        if (!expected.SequenceEqual(actual))
        {
            var more = actual.Except(expected).ToList();
            var fewer = expected.Except(actual).ToList();
            if (more.Count > 0) problems.Add($"The description also takes “{more[0]}”{(more.Count > 1 ? $" and {more.Count - 1} more lines" : "")}.");
            if (fewer.Count > 0) problems.Add($"The description leaves out “{fewer[0]}”{(fewer.Count > 1 ? $" and {fewer.Count - 1} more lines" : "")}.");
            if (more.Count == 0 && fewer.Count == 0) problems.Add("The description's lines come in another order.");
        }
        if (room.Exits is not { Count: > 0 } && !Regex.IsMatch(lines[exits].Text, @"\bnone\b", RegexOptions.IgnoreCase))
            problems.Add("The mapper reads no exits from the exit line.");
        return new ConfigurationCheck(room, problems);
    }

    /// <summary>The rooms the capture reports over the lines, with the index of the line that completed each.</summary>
    private static List<(int At, RoomObservation Room)> Run(IReadOnlyList<ConfigLine> lines, TextCaptureOptions options)
    {
        options.IsExpectingRoom = () => true;
        var capture = new ParagraphRoomCapture(options);
        var found = new List<(int, RoomObservation)>();
        var at = 0;
        capture.RoomDetected += (_, room) => found.Add((at, room));
        for (; at < lines.Count; at++) capture.ProcessLine(lines[at].Text, lines[at].Color, lines[at].IsPrompt);
        capture.ProcessLine("", null, isPrompt: true); // the end of the text ends the last paragraph
        return found;
    }

    // ------------------------------------------------------------------ helpers

    private static int IndexOf(IReadOnlyList<ConfigLineRole> roles, ConfigLineRole role)
    {
        for (var i = 0; i < roles.Count; i++)
            if (roles[i] == role) return i;
        return -1;
    }

    private static string Normal(string text) => Regex.Replace(text.Trim(), @"\s+", " ");

    private static bool Same(RgbColor a, RgbColor b) => a.R == b.R && a.G == b.G && a.B == b.B;

    private static string Hex(RgbColor c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    private static Regex? Compile(string pattern) =>
        pattern.Trim().Length == 0 || MapperSettings.ValidatePattern(pattern) is not null ? null : new Regex(pattern, Options);
}
