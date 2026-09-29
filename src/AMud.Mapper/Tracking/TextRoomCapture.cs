using System.Text.RegularExpressions;

namespace AMud.Mapper.Tracking;

/// <summary>
/// Pluggable detection of rooms in plain MUD text (for MUDs without GMCP/MXP room data). The session feeds every
/// displayed line (after triggers, skipping lines marked with <c>#NOMAP</c>); the capture raises
/// <see cref="RoomDetected"/> when it recognises a room. Attach it with <see cref="RoomTrackerExtensions.Attach"/>.
/// </summary>
public interface IRoomTextCapture
{
    /// <summary>Processes one received line. <paramref name="isPrompt"/> is true for prompts / partial lines (GA/EOR).</summary>
    void ProcessLine(string text, bool isPrompt = false);

    /// <summary>Discards any partially captured room.</summary>
    void Reset();

    /// <summary>Raised when a complete room was recognised.</summary>
    event EventHandler<RoomObservation>? RoomDetected;
}

/// <summary>Configuration for <see cref="ParagraphRoomCapture"/> (the equivalent of cMUD's mapper configuration).</summary>
public sealed class TextCaptureOptions
{
    /// <summary>
    /// Regex for the exit line; group 1 (if present) is the exit list. Default matches <c>[Exits: n e]</c>,
    /// <c>Obvious exits: north, south</c>, <c>Exits: none</c> and similar.
    /// </summary>
    public Regex ExitLine { get; set; } = new(@"^\s*[\[(<{]?\s*(?:obvious\s+)?exits?\s*[:\-]\s*(.*?)\s*[\])>}]?\s*\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Optional regex identifying the room-name line (group 1 = name). If null, the name is the first line of the paragraph.</summary>
    public Regex? NameLine { get; set; }

    /// <summary>Optional regex extracting a vnum from the name line (group 1), cMUD's "Parse vNUM".</summary>
    public Regex? VnumInName { get; set; }

    /// <summary>Capture the description (lines between the name and the exits).</summary>
    public bool CaptureDescription { get; set; } = true;

    /// <summary>Exits come before the description (some MUDs show exits right after the name).</summary>
    public bool ExitsBeforeDescription { get; set; }

    /// <summary>Optional explicit prompt regex. If null, <c>isPrompt</c> and cMUD's prompt heuristic are used.</summary>
    public Regex? Prompt { get; set; }

    /// <summary>Use cMUD's default prompt heuristic (punctuation-heavy, more digits than letters, or <c>[text]</c>/<c>text&gt;</c>).</summary>
    public bool AutoPromptDetect { get; set; } = true;

    /// <summary>Treat a blank line as a paragraph end (cMUD <c>BlankPrompt</c>).</summary>
    public bool BlankLineEndsParagraph { get; set; } = true;

    /// <summary>
    /// Only report rooms while the tracker expects one (a move is queued). Set by <see cref="RoomTrackerExtensions.Attach"/>.
    /// </summary>
    public Func<bool>? IsExpectingRoom { get; set; }
}

/// <summary>
/// cMUD-style text capture: lines are grouped into paragraphs (ended by a prompt or blank line); a paragraph containing
/// an exit line is a room. The room name is the first line (or the line matching <see cref="TextCaptureOptions.NameLine"/>),
/// the description is the lines between name and exits.
/// </summary>
public sealed class ParagraphRoomCapture(TextCaptureOptions? options = null) : IRoomTextCapture
{
    private readonly List<string> _paragraph = new();

    public TextCaptureOptions Options { get; } = options ?? new TextCaptureOptions();

    public event EventHandler<RoomObservation>? RoomDetected;

    public void ProcessLine(string text, bool isPrompt = false)
    {
        var line = text.TrimEnd('\r', '\n');
        if (!isPrompt && Options.ExitLine.IsMatch(line))
        {
            _paragraph.Add(line);
            if (!Options.ExitsBeforeDescription) EndParagraph();
            return;
        }
        var prompt = isPrompt || IsPrompt(line);
        if (prompt || (Options.BlankLineEndsParagraph && line.Trim().Length == 0))
        {
            // A prompt line may carry text before the prompt; the paragraph ends here either way.
            EndParagraph();
            return;
        }
        _paragraph.Add(line);
    }

    public void Reset() => _paragraph.Clear();

    private void EndParagraph()
    {
        if (_paragraph.Count == 0) return;
        var lines = _paragraph.ToList();
        _paragraph.Clear();
        if (Options.IsExpectingRoom is { } expecting && !expecting()) return;
        var obs = Parse(lines);
        if (obs is not null) RoomDetected?.Invoke(this, obs);
    }

    /// <summary>Parses a paragraph into a room, or null when it contains no exit line.</summary>
    public RoomObservation? Parse(IReadOnlyList<string> lines)
    {
        var exitIndex = -1;
        Match? exitMatch = null;
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            var m = Options.ExitLine.Match(lines[i]);
            if (!m.Success) continue;
            exitIndex = i;
            exitMatch = m;
            break;
        }
        if (exitIndex < 0) return null;

        var nameIndex = 0;
        string? name = null;
        if (Options.NameLine is { } nameRegex)
        {
            nameIndex = -1;
            for (var i = 0; i < lines.Count; i++)
            {
                if (i == exitIndex) continue;
                var m = nameRegex.Match(lines[i]);
                if (!m.Success) continue;
                nameIndex = i;
                name = m.Groups.Count > 1 && m.Groups[1].Success ? m.Groups[1].Value.Trim() : lines[i].Trim();
                break;
            }
            if (nameIndex < 0) return null;
        }
        else if (exitIndex == 0) return null;
        else name = lines[0].Trim();

        int? vnum = null;
        if (Options.VnumInName is { } vr && name is not null && vr.Match(lines[nameIndex]) is { Success: true } vm &&
            int.TryParse(vm.Groups[1].Value, out var v))
        {
            vnum = v;
            name = vr.Replace(name, "").Trim();
        }

        string? desc = null;
        if (Options.CaptureDescription)
        {
            var (from, to) = Options.ExitsBeforeDescription ? (exitIndex + 1, lines.Count) : (nameIndex + 1, exitIndex);
            if (to > from) desc = string.Join("\r\n", lines.Skip(from).Take(to - from));
        }
        var exitText = exitMatch!.Groups.Count > 1 && exitMatch.Groups[1].Success ? exitMatch.Groups[1].Value : lines[exitIndex];
        return new RoomObservation
        {
            Name = name, Description = desc, Vnum = vnum, Exits = ExitParser.Parse(exitText), Source = "Text",
        };
    }

    private bool IsPrompt(string line)
    {
        if (Options.Prompt is { } p) return p.IsMatch(line);
        return Options.AutoPromptDetect && LooksLikePrompt(line);
    }

    /// <summary>
    /// cMUD's default prompt heuristic: "a line with several punctuation characters, more numbers than letters, or a
    /// simple text string surrounded by brackets".
    /// </summary>
    public static bool LooksLikePrompt(string line)
    {
        var s = line.Trim();
        if (s.Length == 0) return false;
        int letters = 0, digits = 0, punct = 0;
        foreach (var c in s)
        {
            if (char.IsLetter(c)) letters++;
            else if (char.IsDigit(c)) digits++;
            else if (!char.IsWhiteSpace(c)) punct++;
        }
        if (digits > letters && digits > 0) return true;
        if (s.Length < 40 && (s.EndsWith('>') || (s.StartsWith('<') && s.EndsWith('>'))) && !s.Contains(' ', StringComparison.Ordinal)) return true;
        if (s.Length < 60 && ((s.StartsWith('<') && s.EndsWith('>')) || (s.StartsWith('[') && s.EndsWith(']')))) return true;
        return punct >= 4 && punct > letters / 2;
    }
}

/// <summary>Wiring helpers.</summary>
public static class RoomTrackerExtensions
{
    /// <summary>Connects a text capture to a tracker: detected rooms are fed to <see cref="RoomTracker.OnRoomInfo"/>.</summary>
    public static IDisposable Attach(this RoomTracker tracker, IRoomTextCapture capture)
    {
        void Handler(object? s, RoomObservation o) => tracker.OnRoomInfo(o);
        capture.RoomDetected += Handler;
        if (capture is ParagraphRoomCapture pc && pc.Options.IsExpectingRoom is null)
            pc.Options.IsExpectingRoom = () => tracker.Queue.Count > 0;
        return new Detach(() => capture.RoomDetected -= Handler);
    }

    private sealed class Detach(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}
