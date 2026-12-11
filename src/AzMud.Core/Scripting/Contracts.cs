using System.Text.RegularExpressions;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;

namespace AzMud.Core.Scripting;

/// <summary>What a <see cref="LineContext"/> holds.</summary>
public enum LineKind
{
    /// <summary>A complete line received from the MUD (or shown with #SHOW).</summary>
    Line,
    /// <summary>A prompt: a partial line not terminated by a newline (IAC GA/EOR or a timeout).</summary>
    Prompt,
    /// <summary>A command about to be sent to the MUD (#ONINPUT / command-input triggers). Gagging it cancels sending.</summary>
    Input,
}

/// <summary>Position of a capture group within <see cref="LineContext.Line"/>. <see cref="Start"/> is -1 when the group did not match.</summary>
public readonly record struct MatchSpan(int Start, int Length)
{
    public static MatchSpan None => new(-1, 0);

    public bool IsMatched => Start >= 0;

    /// <summary>Index after the last character.</summary>
    public int End => Start + Length;
}

/// <summary>
/// The line currently being processed by triggers. Scripts can gag, substitute or recolour it.
/// </summary>
public sealed class LineContext
{
    public LineContext(StyledLine line, bool isPrompt = false)
        : this(line, isPrompt ? LineKind.Prompt : LineKind.Line)
    {
    }

    public LineContext(StyledLine line, LineKind kind)
    {
        Line = line;
        Kind = kind;
    }

    /// <summary>
    /// A line whose triggers match <paramref name="matchLine"/> while their scripts act on <paramref name="line"/>: #FIRE,
    /// whose text is not shown, so that #COLOR, #SUB, #CW... in the triggers it fires "effect the current text on the
    /// screen rather than the text processed by the trigger" (cMUD's help).
    /// </summary>
    public LineContext(StyledLine line, StyledLine matchLine, LineKind kind = LineKind.Line)
        : this(line, kind) => _matchLine = matchLine;

    public StyledLine Line { get; }

    /// <summary>
    /// The text triggers match: <see cref="Line"/>, except once #SUB or #PSUB changed it, when it is the line as it was
    /// before (cMUD: "substituted strings are not processed by further triggers"), and for #FIRE (the fired text).
    /// </summary>
    public StyledLine MatchLine => _matchLine ?? Line;

    private StyledLine? _matchLine;
    private List<(int Start, int Length, int NewLength)>? _substitutions;

    /// <summary>
    /// Called by #SUB/#PSUB before they replace <paramref name="length"/> characters of <see cref="Line"/> at
    /// <paramref name="start"/> with <paramref name="newLength"/> characters: later triggers go on matching the line as it
    /// was (<see cref="MatchLine"/>), and their match positions are moved onto the changed line (<see cref="ToLinePosition"/>).
    /// </summary>
    public void RecordSubstitution(int start, int length, int newLength)
    {
        _matchLine ??= Line.Clone();
        (_substitutions ??= []).Add((start, length, newLength));
    }

    /// <summary>A position in <see cref="MatchLine"/> as a position in <see cref="Line"/>, through the substitutions made since.</summary>
    public int ToLinePosition(int position)
    {
        if (_substitutions is null) return position;
        foreach (var (start, length, newLength) in _substitutions)
        {
            if (position >= start + length) position += newLength - length;
            else if (position > start) position = start + Math.Min(position - start, newLength);
        }
        return position;
    }

    public LineKind Kind { get; }

    public bool IsPrompt => Kind == LineKind.Prompt;

    /// <summary>The context is a command being sent (input triggers), not text from the MUD.</summary>
    public bool IsInput => Kind == LineKind.Input;

    /// <summary>
    /// Set by #GAG: the line is not displayed (still logged if configured). For a command being sent (an #ONINPUT
    /// trigger) only its echo is hidden and the command is still sent, as in cMUD ("#GAG in #ONINPUT", KB 2739);
    /// <see cref="NoInput"/> stops the send.
    /// </summary>
    public bool Gagged { get; set; }

    /// <summary>Set by #NOINPUT in an #ONINPUT trigger: the command being sent is cleared (neither sent nor echoed).</summary>
    public bool NoInput { get; set; }

    /// <summary>Set by #GAGLOG: the line is displayed but not written to the session log.</summary>
    public bool ExcludeFromLog { get; set; }

    /// <summary>Set by StopFurther triggers / #STOP-like commands.</summary>
    public bool StopProcessing { get; set; }

    /// <summary>Lines to display immediately after this one (e.g. #SAY inside a trigger).</summary>
    public List<StyledLine> InsertAfter { get; } = new();

    /// <summary>Start index and length of the most recent trigger match within <see cref="Line"/> (for #SUB / #CW / %begin %end).</summary>
    public int MatchStart { get; set; }
    public int MatchLength { get; set; }

    /// <summary>
    /// Positions of the capture groups of the most recent trigger match within <see cref="Line"/> (plain-text
    /// positions, also for colour triggers). Index = group number (0 = the whole match), as zScript's <c>%x1..%x99</c>.
    /// </summary>
    public IReadOnlyList<MatchSpan> GroupSpans { get; set; } = Array.Empty<MatchSpan>();
}

/// <summary>Context passed to every script execution.</summary>
public sealed class ScriptContext
{
    public static ScriptContext Empty => new();

    /// <summary>%0 .. %99. Index 0 is the whole match (for triggers) or the full argument string (for aliases).</summary>
    public IReadOnlyList<string> Args { get; init; } = Array.Empty<string>();

    /// <summary>Named captures (cMUD &amp;name / regex (?&lt;name&gt;) / $param for events and aliases).</summary>
    /// <remarks>Empty by default: one shared read-only instance, as most executions have none (and a context is created
    /// for every trigger, alias and event that runs).</remarks>
    public IReadOnlyDictionary<string, string> Named { get; init; } = NoNamed;

    private static readonly IReadOnlyDictionary<string, string> NoNamed =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    public LineContext? Line { get; init; }

    /// <summary>The setting (alias/trigger/alarm/...) that caused this execution, if any.</summary>
    public SettingItem? Source { get; init; }

    /// <summary>
    /// For multi-state triggers: the captures of every state that has fired in the current cycle, including the one
    /// running now. Index = state number (0 = the trigger's own pattern); each entry is that state's <see cref="Args"/>
    /// (entry 0 is the whole match). States that have not fired are empty. zScript's <c>%t1..%t99</c> number the
    /// groups of all states consecutively. Empty for other executions.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<string>> StateCaptures { get; init; } = Array.Empty<IReadOnlyList<string>>();

    /// <summary>Arbitrary per-execution state for the engine (e.g. cMUD local $variables).</summary>
    public Dictionary<string, object?> Locals { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public interface IScriptEngine
{
    ScriptLanguage Language { get; }

    /// <summary>Called once when the engine is attached to a host.</summary>
    void Initialize(IClientHost host);

    /// <summary>Executes a script body (alias/trigger/alarm/etc.).</summary>
    void Execute(string code, ScriptContext context);

    /// <summary>
    /// Executes a script body like <see cref="Execute"/>; the task completes when the script ends, including any time it
    /// spends waiting (#WAIT, #WAITFOR...). Engines whose scripts never wait complete it at once.
    /// </summary>
    Task ExecuteAsync(string code, ScriptContext context)
    {
        Execute(code, context);
        return Task.CompletedTask;
    }

    /// <summary>Evaluates an expression and returns its string value (used for gauges, status bars, #IF-like host needs).</summary>
    string Evaluate(string expression, ScriptContext context);

    /// <summary>
    /// Runs a script body and returns its result as a .NET value: the <c>#RETURN</c>/<c>#RESULT</c> value of a zScript
    /// body, the first return value of a Lua chunk. Used for function bodies (<see cref="FunctionSetting"/>) of another
    /// language. Returns null when there is no result, or when the script is still waiting (#WAIT).
    /// </summary>
    object? Run(string code, ScriptContext context)
    {
        Execute(code, context);
        return null;
    }

    /// <summary>Aborts every running and waiting script (the user pressed ESC). Safe to call from any thread.</summary>
    void Abort() { }

    /// <summary>
    /// Replaces the engine's runtime with a fresh one (globals, loaded modules, caches and transient state).
    /// Engines that cannot be reset leave this as a no-op. Called from the script thread only.
    /// </summary>
    void Reset() { }

    /// <summary>
    /// Called by the host after the settings tree changed (through the UI, another engine or the host itself) so the
    /// engine can drop cached lookups; <paramref name="item"/> is null for bulk changes. Must not call
    /// <see cref="IClientHost.NotifySettingsChanged"/>.
    /// </summary>
    void SettingsChanged(SettingItem? item) { }
}

/// <summary>
/// Processes text the user typed on the command line (or a script sent via #EXEC).
/// The zScript engine implements this: command separators, aliases, #commands, speedwalks and variable expansion.
/// </summary>
public interface ICommandProcessor
{
    void ProcessInput(string input, ScriptContext? context = null);
}

/// <summary>A compiled trigger pattern and what it depends on.</summary>
/// <param name="Regex">The regex. Numbered groups are <c>%1..%n</c>, named groups are <see cref="ScriptContext.Named"/>.</param>
public sealed record CompiledPattern(Regex Regex)
{
    /// <summary>
    /// Variables the pattern embeds (<c>@var</c>, <c>@list</c>): the host recompiles the pattern when one of them changes.
    /// Names as written in the pattern (the last path segment is the variable name).
    /// </summary>
    public IReadOnlyList<string> VariableDependencies { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Groups that capture straight into variables (cMUD <c>&amp;var</c>, regex <c>(?var:...)</c>): group name →
    /// variable path (<c>hp</c>, <c>Class/hp</c>, <c>char.Gold</c>). The host assigns them whenever the pattern matches,
    /// before any script runs, and does not pass these groups in <see cref="ScriptContext.Named"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string> VariableCaptures { get; init; } = new Dictionary<string, string>();

    /// <summary>
    /// Text that every match of <see cref="Regex"/> contains (matched as the regex matches it: ignoring case when the
    /// regex does), or null when none is known. With <see cref="RequiredAtStart"/>, the input must start with it.
    /// </summary>
    public string? RequiredText { get; init; }

    /// <summary><see cref="RequiredText"/> must be at the start of the input (a pattern anchored with <c>^</c>).</summary>
    public bool RequiredAtStart { get; init; }

    /// <summary>
    /// False when <paramref name="input"/> cannot match because it lacks <see cref="RequiredText"/>: a quick test that
    /// lets the caller skip <see cref="Regex"/> for most lines. True means only that the regex must decide.
    /// </summary>
    /// <param name="input">The text the regex would be matched against.</param>
    /// <param name="inputIsAscii">Whether <paramref name="input"/> is all ASCII, when the caller knows (null: tested here).</param>
    /// <remarks>Ignoring case, the test is only made on ASCII text: there ordinal case folding is exactly the regex's
    /// invariant one, which elsewhere also equates characters such as the Kelvin sign and <c>k</c>.</remarks>
    public bool MayMatch(string input, bool? inputIsAscii = null)
    {
        if (RequiredText is not { Length: > 0 } text) return true;
        var options = Regex.Options;
        StringComparison comparison;
        if ((options & RegexOptions.IgnoreCase) == 0) comparison = StringComparison.Ordinal;
        else
        {
            if ((options & RegexOptions.CultureInvariant) == 0 || !(inputIsAscii ?? System.Text.Ascii.IsValid(input)) ||
                !System.Text.Ascii.IsValid(text))
                return true;
            comparison = StringComparison.OrdinalIgnoreCase;
        }
        return RequiredAtStart ? input.StartsWith(text, comparison) : input.Contains(text, comparison);
    }
}

/// <summary>Compiles a trigger pattern of a given type to a .NET regex.</summary>
public interface IPatternCompiler
{
    /// <summary>
    /// Returns a regex for <paramref name="pattern"/>. For zMUD patterns, numbered capture groups
    /// correspond to %1..%n and named groups (e.g. &amp;name / &amp;{name}) to <see cref="ScriptContext.Named"/>.
    /// </summary>
    Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive);

    /// <summary>Compiles a pattern and reports its variable dependencies and variable captures.</summary>
    CompiledPattern CompilePattern(string pattern, TriggerPatternType type, bool caseSensitive) =>
        new(Compile(pattern, type, caseSensitive));
}

/// <summary>Output-side services a script can use. Implemented by the client session.</summary>
public interface IClientHost
{
    Profile Profile { get; }

    bool IsConnected { get; }

    /// <summary>Sends a line of text to the MUD (newline appended). Bypasses alias processing.</summary>
    void Send(string text);

    /// <summary>Sends raw text without newline or processing.</summary>
    void SendRaw(string text);

    /// <summary>Displays a local line. <paramref name="text"/> may contain ANSI escape sequences.</summary>
    void Echo(string text);

    void Echo(StyledLine line);

    /// <summary>Displays a line as if it came from the MUD, so triggers fire on it (#SHOW).</summary>
    void Show(string text);

    /// <summary>
    /// Displays local text with #SAY timing: inside a trigger (<paramref name="trigger"/>) it is queued and tested
    /// after the triggering line; outside one it is shown at once. Hosts that parse colour markup override this.
    /// </summary>
    void Say(string text, LineContext? trigger = null) => Say(new StyledLine(text, TextStyle.Default), trigger);

    /// <summary>
    /// Displays a local line that triggers see (#SAY, #ECHO: cMUD's buffer that "is still triggerable, but only
    /// recognizes display type codes"). In a trigger (<paramref name="trigger"/>) it is shown, and tested, after the
    /// triggering line. The default shows it without triggers.
    /// </summary>
    void Say(StyledLine line, LineContext? trigger = null)
    {
        if (trigger is not null) trigger.InsertAfter.Add(line);
        else Echo(line);
    }

    /// <summary>Processes text as though the user typed it (aliases, commands, speedwalk).</summary>
    void ExecuteInput(string input, ScriptContext? context = null);

    /// <summary>Runs a script body in a specific language.</summary>
    void RunScript(string code, ScriptLanguage language, ScriptContext context);

    /// <summary>
    /// Runs a script body like <see cref="RunScript"/>; the task completes when the script ends, including any time it
    /// spends waiting (#WAIT, #WAITFOR...).
    /// </summary>
    Task RunScriptAsync(string code, ScriptLanguage language, ScriptContext context)
    {
        RunScript(code, language, context);
        return Task.CompletedTask;
    }

    IScriptEngine? GetEngine(ScriptLanguage language);

    /// <summary>Raises a named event: invokes matching <see cref="EventSetting"/> settings and host listeners.</summary>
    void RaiseEvent(string name, params string[] args);

    /// <summary>Sends an out-of-band GMCP message ("Package.Message", JSON payload).</summary>
    void SendGmcp(string package, string? json = null);

    /// <summary>
    /// GMCP data received, by package name (case-insensitive; e.g. "Char.Vitals" → JSON). The session merges each
    /// message into the package's earlier data, as cMUD does.
    /// </summary>
    IReadOnlyDictionary<string, string> GmcpData { get; }

    /// <summary>The GMCP packages the server was told about on this connection (<c>"Char 1"</c>; Core.Supports).</summary>
    IReadOnlyList<string> GmcpSupports => [];

    /// <summary>The map, if one is loaded.</summary>
    IMapService? Map { get; }

    void Connect(string host, int port);
    void Disconnect();

    /// <summary>Schedules <paramref name="action"/> on the session's script thread after a delay (#WAIT / #ALARM +n).</summary>
    IDisposable Schedule(TimeSpan delay, Action action);

    /// <summary>Called when an item in the settings tree was added/changed/removed so caches (compiled triggers etc.) are refreshed.</summary>
    void NotifySettingsChanged(SettingItem? item = null);

    /// <summary>Status message for the UI status line (#STATUS / errors).</summary>
    void SetStatus(string text);

    /// <summary>Plays a sound / beeps (#BEEP, #PLAY). Path may be null for a system beep.</summary>
    void PlaySound(string? path);

    /// <summary>
    /// #BEEP value: a non-zero <paramref name="sound"/> is the Windows event sound of that number (cMUD: "the
    /// corresponding windows event is played instead"); 0 is the current beep sound. The default beeps.
    /// </summary>
    void Beep(int sound) => PlaySound(null);

    /// <summary>Writes a diagnostic message (script errors, warnings) to the output in a distinctive style.</summary>
    void Error(string message);

    /// <summary>Clears the output window (#CLR).</summary>
    void ClearScreen() { }

    /// <summary>Displays text with MXP tags interpreted in secure mode (#MXP).</summary>
    void ShowMxp(string text) => Show(text);

    /// <summary>Multi-state trigger control (#STATE, #SET, #RESET, #SUSPEND/#RESUME of triggers), if supported.</summary>
    ITriggerControl? TriggerControl => null;

    /// <summary>Alarm control (%alarm, #SUSPEND/#RESUME of alarms), if supported.</summary>
    IAlarmControl? AlarmControl => null;

    /// <summary>
    /// The user interface (named windows, dialogs, status bar, gauges, logging), or null when there is none (tests,
    /// headless sessions). Scripts fall back to <see cref="RaiseEvent"/> notifications when it is null.
    /// </summary>
    IClientUi? Ui => null;

    // ------------------------------------------------------------------ added for zScript (#ECHOPROMPT, #SENDSB, ...)

    /// <summary>
    /// Displays a local line as a prompt (#ECHOPROMPT, #SAYPROMPT): without a line break, so the next text from the
    /// MUD continues it. The default shows it as a complete line.
    /// </summary>
    void EchoPrompt(StyledLine line) => Echo(line);

    /// <summary>Processes text as a prompt from the MUD (#SHOWPROMPT): prompt triggers fire. The default treats it as a line.</summary>
    void ShowPrompt(string text) => Show(text);

    /// <summary>
    /// Sends <c>IAC SB option data IAC SE</c> (#SENDSB). <paramref name="data"/> is sent as Latin-1 bytes (IAC is
    /// doubled). Returns false if the host has no telnet connection.
    /// </summary>
    bool SendSubnegotiation(int option, string data) => false;

    /// <summary>
    /// #DEBUGFILE: logs all incoming data exactly as received to <paramref name="rawPath"/> and a readable record of
    /// incoming and outgoing packets (control codes as &lt;IAC&gt;, &lt;SB&gt;, &lt;ESC&gt;...) to
    /// <paramref name="readablePath"/>. Both null stops logging. Returns false if not supported or a file cannot be opened.
    /// </summary>
    bool SetDebugFiles(string? rawPath, string? readablePath) => false;

    /// <summary>
    /// Processes raw bytes as though received from the server (#READ file raw: replays a #DEBUGFILE raw file).
    /// Returns false if not supported.
    /// </summary>
    bool ReplayData(byte[] data) => false;

    /// <summary>#MEDIA: a command for the media player (play, pause, resume, stop, close, next, prev, rewind...).</summary>
    void ControlMedia(string command) { }

    /// <summary>
    /// #PUEBLO: sends the Pueblo client acknowledgement (<see cref="PuebloReply.Text"/>) and, in a client session, turns
    /// Pueblo emulation on (cMUD's Pueblo HTML subset in the MXP engine).
    /// </summary>
    void StartPueblo() => SendRaw(PuebloReply.Text());

    /// <summary>
    /// The most recent lines shown in the main output window, oldest first (as many as the host keeps): #CAPTURE n,
    /// #SCROLL, %line(n). Empty when the host keeps none.
    /// </summary>
    IReadOnlyList<StyledLine> RecentLines => Array.Empty<StyledLine>();

    /// <summary>The MXP entities (variables) the MUD defined (%mud.name). Empty when MXP is not active.</summary>
    IReadOnlyDictionary<string, string> MxpEntities => new Dictionary<string, string>();

    /// <summary>When the current connection was opened (%ctime), or null when not connected / unknown.</summary>
    DateTimeOffset? ConnectedAt => null;

    /// <summary>
    /// The data of the last MCP (MUD Client Protocol) message of each name received from the MUD (%mcp): message name
    /// → key/value pairs. <c>mcp-negotiate</c> has a <c>list</c> key with the server's packages. Empty when unsupported.
    /// </summary>
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> McpData =>
        new Dictionary<string, IReadOnlyDictionary<string, string>>();

    /// <summary>
    /// Holds incoming MUD data (lines, prompts and their triggers) until the returned handle is disposed. A script
    /// engine calls it while a running script has only paused to keep the user interface responsive (a time-slice
    /// yield), because cMUD never processes MUD text in the middle of a running script ("#PRIORITY", KB 2627). A real
    /// wait (#WAIT, #WAITFOR, #WAITSIGNAL, a #SECTION another thread holds, a dialog) does not hold anything. Handles
    /// nest; the data is processed, in order, when the last one is released. The default holds nothing.
    /// </summary>
    IDisposable HoldIncomingData() => NoHold.Instance;

    /// <summary>
    /// Queues work on the session's script thread. Safe from any thread. Hosts without a script thread run the
    /// action inline; plugins use this to hand data back from their own background threads.
    /// </summary>
    void Post(Action action) => action();

    /// <summary>The external C# plugin host of this session, if the host supports plugins.</summary>
    IPluginHost? PluginHost => null;
}

/// <summary>The handle of a host that does not hold incoming data (<see cref="IClientHost.HoldIncomingData"/>).</summary>
internal sealed class NoHold : IDisposable
{
    public static readonly NoHold Instance = new();

    public void Dispose() { }
}

/// <summary>Runtime state of triggers, exposed to scripts.</summary>
public interface ITriggerControl
{
    /// <summary>Current state index (0 = the trigger's own pattern).</summary>
    int GetState(Trigger trigger);

    void SetState(Trigger trigger, int state);

    /// <summary>Marks a state's condition as met (or not) for manual states (#SET).</summary>
    void SetCondition(Trigger trigger, int state, bool value = true);

    void Reset(Trigger trigger);

    void ResetAll();

    /// <summary>Fires the trigger's current state as though it had matched.</summary>
    void Fire(Trigger trigger, LineContext? line = null);

    void Suspend(Trigger trigger);

    void Resume(Trigger trigger);

    /// <summary>Re-tests expression triggers/states (call after variables change).</summary>
    void CheckExpressions();

    /// <summary>#IGNORE: while true no trigger fires (line, prompt, input, MXP, GMCP). Alarms keep running.</summary>
    bool IgnoreTriggers { get => false; set { } }

    /// <summary>
    /// #GAGON/#GAGOFF counter: while it is above zero every line and prompt from the MUD is gagged. Triggers still run.
    /// </summary>
    int GagLevel { get => 0; set { } }

    /// <summary>#GAGBLOCK: gag the following lines from the MUD until a blank line (which is shown) arrives.</summary>
    bool GagBlock { get => false; set { } }

    /// <summary>#GAG n: the number of lines from the MUD after the current one that are still to be gagged.</summary>
    int GagNextLines { get => 0; set { } }

    /// <summary>#GAGSPACE: gag the blank lines from the MUD that follow, until a line with text arrives.</summary>
    bool GagBlankLines { get => false; set { } }

    /// <summary>
    /// #FIRE: runs a line through the triggers as though it had been received (multi-state triggers advance), without
    /// displaying it. Returns false if the host cannot (the engine then matches single-state triggers itself).
    /// </summary>
    bool ProcessLine(LineContext line) => false;
}

/// <summary>Runtime state of alarms, exposed to scripts.</summary>
public interface IAlarmControl
{
    /// <summary>Time until the alarm next fires, or null if it is not scheduled.</summary>
    TimeSpan? GetRemaining(Alarm alarm);

    bool SetRemaining(Alarm alarm, TimeSpan remaining);

    bool Suspend(Alarm alarm);

    bool Resume(Alarm alarm);
}

/// <summary>The Pueblo client acknowledgement a client sends when the MUD says it is Pueblo-enhanced.</summary>
public static class PuebloReply
{
    /// <summary>The Pueblo version cMUD reports (help, "Pueblo Emulation": <c>PUEBLOCLIENT 2.01</c>).</summary>
    public const string Version = "2.01";

    /// <summary>
    /// <c>PUEBLOCLIENT 2.01 md5="checksum"</c> and a line ending: the Pueblo protocol's reply, with the checksum a Pueblo
    /// client adds (random here; servers use it only to tell clients apart).
    /// </summary>
    public static string Text() =>
        $"PUEBLOCLIENT {Version} md5=\"{Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(Guid.NewGuid().ToByteArray()))}\"\r\n";
}
