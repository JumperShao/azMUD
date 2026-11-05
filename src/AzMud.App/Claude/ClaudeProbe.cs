using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AzMud.Client;
using AzMud.Core.Text;
using AzMud.ZScript.Patterns;

namespace AzMud.App.Claude;

/// <summary>What a probe's watcher keeps of the lines it matches.</summary>
public enum ProbeCapture
{
    /// <summary>Every matching line, with its captures.</summary>
    Lines,
    /// <summary>Only the first matching line, with its captures.</summary>
    First,
    /// <summary>Only the captures (<c>%1..%n</c>, named groups) of every matching line.</summary>
    Values,
}

/// <summary>
/// A probe's watcher: a pattern the MUD's output is read with for the length of one probe. It is not a trigger (nothing
/// runs, nothing is gagged or changed, nothing is saved) and exists only inside the probe.
/// </summary>
/// <param name="Regex">The compiled pattern: azMUD's trigger pattern compiler (<see cref="PatternCompiler"/>), as
/// <c>check_pattern</c> compiles it, so a pattern checked there behaves the same here.</param>
public sealed record ProbeWatcher(string Name, string Pattern, bool IsRegex, ProbeCapture Capture, Regex Regex)
{
    public string CaptureName => Capture.ToString().ToLowerInvariant();
}

/// <summary>When a probe stops collecting.</summary>
public enum ProbeStopKind
{
    /// <summary>After as many prompts (IAC GA / EOR, or the prompt timeout) as commands were sent.</summary>
    Prompt,
    /// <summary>When a line matches a pattern.</summary>
    Pattern,
    /// <summary>When the MUD has sent nothing for a while.</summary>
    Quiet,
}

/// <summary>A probe's stop condition (<c>until</c>): <c>prompt</c>, <c>quiet:&lt;ms&gt;</c>, or a pattern.</summary>
public sealed record ProbeUntil(ProbeStopKind Kind, string Text, Regex? Pattern = null, TimeSpan Quiet = default)
{
    public static readonly ProbeUntil Prompt = new(ProbeStopKind.Prompt, "prompt");

    /// <summary>For the confirmation card.</summary>
    public string Describe(int commands) => Kind switch
    {
        ProbeStopKind.Prompt => commands == 1 ? "the MUD's prompt after the command" : $"the MUD's prompt after the last of the {commands} commands",
        ProbeStopKind.Quiet => $"{Quiet.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture)} ms without output",
        _ => $"a line matching {Text}",
    };
}

/// <summary>A probe as Claude asked for it (<c>probe</c>), checked: what to send, what to watch, when to stop.</summary>
/// <param name="Typed">Send the commands as typed lines (aliases, #commands, speedwalks run) instead of as they are.</param>
public sealed record ProbeSpec(IReadOnlyList<string> Commands, bool Typed, IReadOnlyList<ProbeWatcher> Watchers, ProbeUntil Until,
    TimeSpan Timeout, int MaxLines, string? Reason);

/// <summary>A line a probe saw (masked as <c>get_scrollback</c> masks), numbered from 1.</summary>
public sealed record ProbeLine(int Number, string Text, string Colored, bool IsPrompt);

/// <summary>A line a watcher matched and what it captured (<c>%1</c>…, named groups by name).</summary>
public sealed record ProbeMatch(int LineNumber, string Line, IReadOnlyList<KeyValuePair<string, string>> Captures);

public sealed record ProbeWatcherResult(ProbeWatcher Watcher, int Count, IReadOnlyList<ProbeMatch> Matches);

/// <summary>Why a probe stopped.</summary>
public enum ProbeOutcome
{
    Prompt,
    Pattern,
    Quiet,
    Timeout,
    MaxLines,
    Cancelled,
    Disconnected,
}

/// <summary>
/// What a probe found: every line it saw, each watcher's matches, and why it stopped. Kept in the conversation
/// (<see cref="ClaudeProbeStore"/>) so <c>get_probe_results</c> can read it again without sending anything.
/// </summary>
public sealed record ProbeResult(string Id, ProbeSpec Spec, ProbeOutcome Outcome, IReadOnlyList<ProbeLine> Lines,
    IReadOnlyList<ProbeWatcherResult> Watchers, TimeSpan Elapsed, int Prompts)
{
    /// <summary>Matches and lines listed per call unless Claude asks for another page.</summary>
    public const int DefaultPage = 200;

    public string OutcomeText => Outcome switch
    {
        ProbeOutcome.Prompt => "the MUD's prompt after the last command",
        ProbeOutcome.Pattern => "a line matched the stop pattern",
        ProbeOutcome.Quiet => "the MUD went quiet",
        ProbeOutcome.Timeout => $"timed out after {Spec.Timeout.TotalSeconds:0.#} s" + (Spec.Until.Kind == ProbeStopKind.Prompt
            ? " (no prompt came after the last command: this MUD may send no GA/EOR prompt; use until \"quiet:800\" or a pattern)"
            : ""),
        ProbeOutcome.MaxLines => $"max_lines ({Spec.MaxLines}) reached",
        ProbeOutcome.Cancelled => "the run was cancelled",
        _ => "the session disconnected",
    };

    /// <summary>
    /// The result as Claude reads it: the outcome, then each watcher's matches (or only <paramref name="watcher"/>'s), then,
    /// with <paramref name="includeLines"/>, the lines seen. Long lists come a page at a time (<paramref name="offset"/>,
    /// <paramref name="limit"/>), each saying how to get the rest.
    /// </summary>
    public string ToText(bool includeLines = false, bool colors = false, string? watcher = null, int offset = 0, int limit = DefaultPage)
    {
        offset = Math.Max(0, offset);
        limit = limit <= 0 ? DefaultPage : limit;
        var sb = new StringBuilder();
        sb.AppendLine($"Probe {Id}: {Spec.Commands.Count} command{(Spec.Commands.Count == 1 ? "" : "s")} sent ({string.Join("; ", Spec.Commands)}).");
        sb.AppendLine($"Stopped: {OutcomeText}. Lines seen: {Lines.Count} ({Prompts} prompt{(Prompts == 1 ? "" : "s")}) in {Elapsed.TotalSeconds:0.0} s.");
        sb.AppendLine("The watchers were removed; no setting or variable was made or changed.");
        foreach (var w in Watchers)
        {
            if (watcher is not null && !string.Equals(w.Watcher.Name, watcher, StringComparison.OrdinalIgnoreCase)) continue;
            sb.AppendLine();
            sb.AppendLine($"Watcher \"{w.Watcher.Name}\" ({w.Watcher.CaptureName}, {(w.Watcher.IsRegex ? "regex" : "pattern")} {w.Watcher.Pattern}): " +
                          $"{w.Count} match{(w.Count == 1 ? "" : "es")}");
            var page = w.Matches.Skip(offset).Take(limit).ToList();
            foreach (var m in page)
            {
                var captures = string.Join(" ", m.Captures.Select(c => $"{c.Key}=\"{c.Value}\""));
                sb.AppendLine(w.Watcher.Capture == ProbeCapture.Values
                    ? $"  #{m.LineNumber}: {(captures.Length > 0 ? captures : "(no captures)")}"
                    : $"  #{m.LineNumber}: {m.Line}" + (captures.Length > 0 ? "  → " + captures : ""));
            }
            if (offset + page.Count < w.Matches.Count)
                sb.AppendLine($"  … {w.Matches.Count - offset - page.Count} more: get_probe_results id \"{Id}\" watcher \"{w.Watcher.Name}\" offset {offset + page.Count}.");
        }
        if (watcher is not null && !Watchers.Any(w => string.Equals(w.Watcher.Name, watcher, StringComparison.OrdinalIgnoreCase)))
            sb.AppendLine($"\nNo watcher \"{watcher}\" in this probe (it has: {string.Join(", ", Watchers.Select(w => w.Watcher.Name))}).");
        if (includeLines)
        {
            sb.AppendLine();
            var page = Lines.Skip(offset).Take(limit).ToList();
            sb.AppendLine(Lines.Count == 0 ? "Lines: (none)" : $"Lines {offset + 1}-{offset + page.Count} of {Lines.Count} (> marks a prompt):");
            foreach (var l in page) sb.AppendLine($"{l.Number,4}{(l.IsPrompt ? '>' : ' ')} {(colors ? l.Colored : l.Text)}");
            if (offset + page.Count < Lines.Count)
                sb.AppendLine($"… {Lines.Count - offset - page.Count} more lines: get_probe_results id \"{Id}\" include_lines true offset {offset + page.Count}.");
        }
        else if (Lines.Count > 0) sb.AppendLine($"\n(get_probe_results id \"{Id}\" include_lines true lists every line seen.)");
        return sb.ToString();
    }
}

/// <summary>
/// The probe tool's parsing and matching: Claude's arguments become a checked <see cref="ProbeSpec"/>, and lines become
/// each watcher's matches. Pure functions: no session, any thread.
/// </summary>
public static class ClaudeProbe
{
    public const int MaxCommands = 20;
    public const int MaxWatchers = 20;
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan MaxTimeout = TimeSpan.FromSeconds(30);
    public const int DefaultMaxLines = 500;
    public const int MaxMaxLines = 2000;

    /// <summary>The watchers in <paramref name="watch"/> (an array of <c>{name, pattern, pattern_type, capture, case_sensitive}</c>).</summary>
    public static List<ProbeWatcher> ParseWatchers(JsonNode? watch, List<string> errors)
    {
        var list = new List<ProbeWatcher>();
        if (watch is null) return list;
        if (watch is not JsonArray array)
        {
            errors.Add("watch must be an array of {name, pattern, pattern_type, capture}.");
            return list;
        }
        if (array.Count > MaxWatchers) errors.Add($"At most {MaxWatchers} watchers.");
        for (var i = 0; i < Math.Min(array.Count, MaxWatchers); i++)
        {
            if (array[i] is not JsonObject w)
            {
                errors.Add($"watch[{i}] must be an object.");
                continue;
            }
            var name = ClaudeProposals.Text(w["name"])?.Trim() is { Length: > 0 } n ? n : $"w{i + 1}";
            var pattern = ClaudeProposals.Text(w["pattern"]) ?? "";
            if (pattern.Length == 0)
            {
                errors.Add($"watch[{i}] ({name}): pattern is required.");
                continue;
            }
            var type = ClaudeProposals.Text(w["pattern_type"])?.Trim().ToLowerInvariant();
            if (type is not (null or "zscript" or "regex"))
            {
                errors.Add($"watch[{i}] ({name}): pattern_type must be zscript or regex.");
                continue;
            }
            ProbeCapture? capture = ClaudeProposals.Text(w["capture"])?.Trim().ToLowerInvariant() switch
            {
                null or "lines" or "line" => ProbeCapture.Lines,
                "first" => ProbeCapture.First,
                "values" or "value" => ProbeCapture.Values,
                _ => null,
            };
            if (capture is null)
            {
                errors.Add($"watch[{i}] ({name}): capture must be lines, first or values.");
                continue;
            }
            var regex = type == "regex";
            var caseSensitive = ClaudeProposals.Text(w["case_sensitive"]) is "true" or "1";
            if (Compile(pattern, regex, caseSensitive, out var error) is not { } compiled)
            {
                errors.Add($"watch[{i}] ({name}): the pattern does not compile: {error}");
                continue;
            }
            if (list.Any(x => string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add($"watch[{i}]: two watchers are named \"{name}\".");
                continue;
            }
            list.Add(new ProbeWatcher(name, pattern, regex, capture.Value, compiled));
        }
        return list;
    }

    /// <summary>Compiles a pattern as a trigger's (zScript pattern syntax, or a regex), or says why it does not.</summary>
    public static Regex? Compile(string pattern, bool isRegex, bool caseSensitive, out string? error)
    {
        try
        {
            error = null;
            return new PatternCompiler().Compile(pattern, isRegex, caseSensitive);
        }
        catch (ArgumentException ex)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>Claude's <c>probe</c> arguments, checked; null with the reasons in <paramref name="errors"/>.</summary>
    public static ProbeSpec? Parse(JsonObject args, List<string> errors)
    {
        List<string> commands = args["commands"] switch
        {
            JsonArray a => a.Select(ClaudeProposals.Text).OfType<string>().SelectMany(c => c.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')).ToList(),
            JsonValue v when ClaudeProposals.Text(v) is { } one => [.. one.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')],
            _ => [],
        };
        if (commands.Count == 0) errors.Add("commands: give at least one command to send.");
        if (commands.Count > MaxCommands) errors.Add($"commands: at most {MaxCommands}.");
        var watchers = ParseWatchers(args["watch"], errors);

        var timeout = DefaultTimeout;
        if (Int(args, "timeout_ms") is { } t) timeout = TimeSpan.FromMilliseconds(Math.Clamp(t, 200, (int)MaxTimeout.TotalMilliseconds));
        var maxLines = Int(args, "max_lines") is { } m ? Math.Clamp(m, 1, MaxMaxLines) : DefaultMaxLines;

        var untilText = ClaudeProposals.Text(args["until"])?.Trim();
        ProbeUntil? until = ProbeUntil.Prompt;
        if (untilText is { Length: > 0 } && !string.Equals(untilText, "prompt", StringComparison.OrdinalIgnoreCase))
        {
            if (untilText.StartsWith("quiet:", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(untilText[6..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var quiet) && quiet > 0)
                    until = new ProbeUntil(ProbeStopKind.Quiet, untilText, Quiet: TimeSpan.FromMilliseconds(Math.Clamp(quiet, 100, (int)timeout.TotalMilliseconds)));
                else errors.Add("until: quiet:<ms>, such as quiet:800.");
            }
            else
            {
                var regex = untilText.StartsWith("regex:", StringComparison.OrdinalIgnoreCase);
                var pattern = regex ? untilText[6..] : untilText;
                if (Compile(pattern, regex, caseSensitive: false, out var error) is { } compiled)
                    until = new ProbeUntil(ProbeStopKind.Pattern, untilText, compiled);
                else
                {
                    errors.Add($"until: the pattern does not compile: {error}");
                    until = null;
                }
            }
        }
        if (errors.Count > 0 || until is null) return null;
        var typed = ClaudeProposals.Text(args["typed"]) is "true" or "1";
        var reason = ClaudeProposals.Text(args["reason"])?.Trim();
        return new ProbeSpec(commands, typed, watchers, until, timeout, maxLines, string.IsNullOrEmpty(reason) ? null : reason);
    }

    private static int? Int(JsonObject args, string key) =>
        int.TryParse(ClaudeProposals.Text(args[key]), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>Each watcher's matches in <paramref name="lines"/> (in order; a <c>first</c> watcher keeps one).</summary>
    public static List<ProbeWatcherResult> Match(IReadOnlyList<ProbeWatcher> watchers, IReadOnlyList<ProbeLine> lines)
    {
        var results = new List<ProbeWatcherResult>();
        foreach (var w in watchers)
        {
            var matches = new List<ProbeMatch>();
            foreach (var line in lines)
            {
                if (line.Text == ScrollbackMasker.HiddenLine) continue;
                Match m;
                try
                {
                    m = w.Regex.Match(line.Text);
                }
                catch (RegexMatchTimeoutException)
                {
                    continue;
                }
                if (!m.Success) continue;
                matches.Add(new ProbeMatch(line.Number, line.Text, Captures(m)));
                if (w.Capture == ProbeCapture.First) break;
            }
            results.Add(new ProbeWatcherResult(w, matches.Count, matches));
        }
        return results;
    }

    /// <summary>A match's groups: <c>%1</c>… by number, named groups by name (<c>&amp;var</c> captures by the variable's name).</summary>
    public static List<KeyValuePair<string, string>> Captures(Match m)
    {
        var list = new List<KeyValuePair<string, string>>();
        foreach (Group g in m.Groups)
        {
            if (g.Name == "0" || !g.Success) continue;
            var key = int.TryParse(g.Name, out _) ? "%" + g.Name : PatternCompiler.DecodeCaptureVariable(g.Name) ?? g.Name;
            if (list.Any(k => k.Key == key)) continue;
            list.Add(new(key, g.Value));
        }
        return list;
    }
}

/// <summary>
/// The hand-off between the session and the probe tool: the session's thread adds each line it sees
/// (<see cref="Add"/>), the tool's thread waits for <see cref="Stopped"/> (or its own timeout, or quiet) and then takes the
/// lines. Everything shared is behind one lock; the stop is a <see cref="TaskCompletionSource{TResult}"/> the first
/// reason completes. After the stop (or <see cref="Close"/>) later lines are ignored.
/// </summary>
public sealed class ProbeCollector(ProbeSpec spec)
{
    private readonly object _lock = new();
    private readonly List<ObservedLine> _lines = [];
    private readonly TaskCompletionSource<ProbeOutcome> _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long _lastLine = Stopwatch.GetTimestamp();
    private int _prompts;
    private bool _closed;

    /// <summary>Completes with the reason when a stop condition is met on the session's side.</summary>
    public Task<ProbeOutcome> Stopped => _stopped.Task;

    /// <summary>A line from the session (its thread).</summary>
    public void Add(ObservedLine line)
    {
        ProbeOutcome? stop = null;
        lock (_lock)
        {
            if (_closed) return;
            _lines.Add(line);
            _lastLine = Stopwatch.GetTimestamp();
            if (line.IsPrompt) _prompts++;
            if (spec.Until.Kind == ProbeStopKind.Prompt && _prompts >= spec.Commands.Count) stop = ProbeOutcome.Prompt;
            else if (spec.Until is { Kind: ProbeStopKind.Pattern, Pattern: { } pattern } && !line.PasswordMode && Matches(pattern, line.Line.Text))
                stop = ProbeOutcome.Pattern;
            else if (_lines.Count >= spec.MaxLines) stop = ProbeOutcome.MaxLines;
            if (stop is not null) _closed = true;
        }
        if (stop is { } outcome) _stopped.TrySetResult(outcome);
    }

    /// <summary>The session disconnected (its thread).</summary>
    public void Disconnected() => Stop(ProbeOutcome.Disconnected);

    /// <summary>Stops with <paramref name="outcome"/> unless already stopped; later lines are ignored.</summary>
    public void Stop(ProbeOutcome outcome)
    {
        lock (_lock) _closed = true;
        _stopped.TrySetResult(outcome);
    }

    /// <summary>No more lines are taken (the probe ended).</summary>
    public void Close()
    {
        lock (_lock) _closed = true;
    }

    /// <summary>How long since the last line (or since the start).</summary>
    public TimeSpan SinceLastLine
    {
        get
        {
            lock (_lock) return Stopwatch.GetElapsedTime(_lastLine);
        }
    }

    /// <summary>Restarts the quiet clock (the commands were just sent).</summary>
    public void Started()
    {
        lock (_lock) _lastLine = Stopwatch.GetTimestamp();
    }

    public int Prompts
    {
        get
        {
            lock (_lock) return _prompts;
        }
    }

    /// <summary>A copy of the lines taken so far.</summary>
    public List<ObservedLine> Lines()
    {
        lock (_lock) return [.. _lines];
    }

    private static bool Matches(Regex regex, string text)
    {
        try
        {
            return regex.IsMatch(text);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}

/// <summary>
/// One conversation's probe results, in memory only (never saved): <c>get_probe_results</c> reads them again by id.
/// A new conversation has its own, empty store; a deleted conversation's goes with it.
/// </summary>
/// <remarks>Thread-safe (one lock): the tool adds and reads on the bridge's thread, the pane clears on the UI thread.</remarks>
public sealed class ClaudeProbeStore
{
    /// <summary>The most results kept per conversation (the oldest go first).</summary>
    public const int MaxKept = 50;

    private readonly object _lock = new();
    private readonly List<ProbeResult> _results = [];
    private int _next;

    /// <summary>A new id (<c>p1</c>, <c>p2</c>…).</summary>
    public string NewId()
    {
        lock (_lock) return "p" + (++_next).ToString(CultureInfo.InvariantCulture);
    }

    public void Add(ProbeResult result)
    {
        lock (_lock)
        {
            _results.Add(result);
            if (_results.Count > MaxKept) _results.RemoveAt(0);
        }
    }

    public ProbeResult? Get(string id)
    {
        lock (_lock) return _results.FirstOrDefault(r => string.Equals(r.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<string> Ids
    {
        get
        {
            lock (_lock) return _results.Select(r => r.Id).ToList();
        }
    }

    public void Clear()
    {
        lock (_lock) _results.Clear();
    }
}
