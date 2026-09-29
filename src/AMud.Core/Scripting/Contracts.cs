using System.Text.RegularExpressions;
using AMud.Core.Mapping;
using AMud.Core.Model;
using AMud.Core.Text;

namespace AMud.Core.Scripting;

/// <summary>
/// The line currently being processed by triggers. Scripts can gag, substitute or recolour it.
/// </summary>
public sealed class LineContext
{
    public LineContext(StyledLine line, bool isPrompt = false)
    {
        Line = line;
        IsPrompt = isPrompt;
    }

    public StyledLine Line { get; }
    public bool IsPrompt { get; }

    /// <summary>Set by #GAG: line will not be displayed (still logged if configured).</summary>
    public bool Gagged { get; set; }

    /// <summary>Set by StopFurther triggers / #STOP-like commands.</summary>
    public bool StopProcessing { get; set; }

    /// <summary>Lines to display immediately after this one (e.g. #SAY inside a trigger).</summary>
    public List<StyledLine> InsertAfter { get; } = new();

    /// <summary>Start index and length of the most recent trigger match within <see cref="Line"/> (for #SUB / #CW / %begin %end).</summary>
    public int MatchStart { get; set; }
    public int MatchLength { get; set; }
}

/// <summary>Context passed to every script execution.</summary>
public sealed class ScriptContext
{
    public static ScriptContext Empty => new();

    /// <summary>%0 .. %99. Index 0 is the whole match (for triggers) or the full argument string (for aliases).</summary>
    public IReadOnlyList<string> Args { get; init; } = Array.Empty<string>();

    /// <summary>Named captures (cMUD &amp;name / regex (?&lt;name&gt;) / $param for events and aliases).</summary>
    public IReadOnlyDictionary<string, string> Named { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public LineContext? Line { get; init; }

    /// <summary>The setting (alias/trigger/alarm/...) that caused this execution, if any.</summary>
    public SettingItem? Source { get; init; }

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

    /// <summary>Evaluates an expression and returns its string value (used for gauges, status bars, #IF-like host needs).</summary>
    string Evaluate(string expression, ScriptContext context);
}

/// <summary>
/// Processes text the user typed on the command line (or a script sent via #EXEC).
/// The zScript engine implements this: command separators, aliases, #commands, speedwalks and variable expansion.
/// </summary>
public interface ICommandProcessor
{
    void ProcessInput(string input, ScriptContext? context = null);
}

/// <summary>Compiles a trigger pattern of a given type to a .NET regex.</summary>
public interface IPatternCompiler
{
    /// <summary>
    /// Returns a regex for <paramref name="pattern"/>. For zMUD patterns, numbered capture groups
    /// correspond to %1..%n and named groups (e.g. &amp;name / &amp;{name}) to <see cref="ScriptContext.Named"/>.
    /// </summary>
    Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive);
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

    /// <summary>Processes text as though the user typed it (aliases, commands, speedwalk).</summary>
    void ExecuteInput(string input, ScriptContext? context = null);

    /// <summary>Runs a script body in a specific language.</summary>
    void RunScript(string code, ScriptLanguage language, ScriptContext context);

    IScriptEngine? GetEngine(ScriptLanguage language);

    /// <summary>Raises a named event: invokes matching <see cref="EventHandler"/> settings and host listeners.</summary>
    void RaiseEvent(string name, params string[] args);

    /// <summary>Sends an out-of-band GMCP message ("Package.Message", JSON payload).</summary>
    void SendGmcp(string package, string? json = null);

    /// <summary>Latest GMCP data received, by package name (e.g. "Char.Vitals" → JSON).</summary>
    IReadOnlyDictionary<string, string> GmcpData { get; }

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
