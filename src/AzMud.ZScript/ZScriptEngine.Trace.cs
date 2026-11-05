using AzMud.Core.Model;
using AzMud.ZScript.Commands;
using AzMud.ZScript.Functions;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript;

/// <summary>What a <see cref="ScriptTrace"/> is about (cMUD's Script Debugger categories).</summary>
public enum ScriptTraceKind
{
    /// <summary>A script started (a trigger, alias, event, the command line...) or a #THREAD was created.</summary>
    ThreadStart,
    /// <summary>A script or thread ended, was stopped, suspended (#SUSPEND) or started waiting (#WAIT, #WAITFOR...).</summary>
    ThreadEnd,
    /// <summary>A waiting or suspended thread goes on (#WAIT's time is up, #WAITFOR matched, #RESUME).</summary>
    ThreadResume,
    /// <summary>A script was compiled (parsed); cached scripts are not compiled again.</summary>
    Compile,
}

/// <summary>A debugger message from the engine: what happened and the setting whose script it was (null when unknown).</summary>
public sealed record ScriptTrace(ScriptTraceKind Kind, string Text, SettingItem? Source);

public sealed partial class ZScriptEngine
{
    /// <summary>
    /// Thread and compile messages for the script debugger (cMUD's "Show thread start/end/resume" and "Show when settings
    /// compile"). Raised on the script thread; nothing is formatted while there is no handler.
    /// </summary>
    public event Action<ScriptTrace>? Trace;

    // ------------------------------------------------------------------ the command and function tables

    /// <summary>Every command the engine knows (cMUD's syntax table plus azMUD's additions), in table order.</summary>
    public static IReadOnlyList<CommandInfo> AllCommands => CommandTable.All;

    /// <summary>Every <c>%function</c> the engine knows, by name.</summary>
    public static IEnumerable<FunctionInfo> AllFunctions => FunctionTable.All;

    /// <summary>The command a typed word (without <c>#</c>, abbreviations allowed) runs, or null.</summary>
    public static CommandInfo? ResolveCommand(string word) => CommandTable.Resolve(word);

    /// <summary>The <c>%function</c> called <paramref name="name"/> (without <c>%</c>), or null.</summary>
    public static FunctionInfo? FindFunction(string name) => FunctionTable.Find(name);

    /// <summary>cMUD's predefined <c>%variables</c> (<c>%char</c>, <c>%selword</c>...), without the <c>%</c>.</summary>
    public static IReadOnlyCollection<string> PredefinedVariableNames => Runtime.Predefined.AllNames;

    // ------------------------------------------------------------------ path recording (#MARK, #PATH)

    /// <summary>A path is being recorded (#MARK, Record Path).</summary>
    public bool IsRecordingPath => Speedwalk.Recording is not null;

    /// <summary>The directions recorded since #MARK, compressed (<c>3n2e</c>); empty when not recording.</summary>
    public string RecordedPath => Speedwalk.RecordedPath;

    /// <summary>Starts recording the movement commands sent (#MARK).</summary>
    public void StartPathRecording() => Speedwalk.StartRecording();

    /// <summary>Stops recording without saving.</summary>
    public void StopPathRecording() => Speedwalk.StopRecording();

    // ------------------------------------------------------------------ alias recording (#RECORD)

    /// <summary>The commands typed are being recorded for an alias (#RECORD, Actions › Record Alias).</summary>
    public bool IsRecordingAlias => RecordedCommands is not null;

    /// <summary>The commands recorded since #RECORD started, in order; empty when not recording.</summary>
    public IReadOnlyList<string> RecordedAliasCommands => RecordedCommands ?? [];

    // ------------------------------------------------------------------ tracing

    private void OnThreadWaiting(int id)
    {
        if (Trace is not null && Threads.TryGetValue(id, out var thread)) TraceThread(ScriptTraceKind.ThreadEnd, thread, "waiting");
    }

    private void OnThreadReleased(int id)
    {
        if (Trace is null || !Threads.TryGetValue(id, out var thread) || thread.Stopped) return;
        TraceThread(ScriptTraceKind.ThreadResume, thread, "resumed");
    }

    internal void TraceThread(ScriptTraceKind kind, ScriptThread thread, string what)
    {
        if (Trace is null) return;
        RaiseTrace(kind, $"{DescribeThread(thread)} {what}", null);
    }

    private void TraceScript(ScriptTraceKind kind, ExecutionFrame frame, string what)
    {
        var name = frame.Thread is { } thread ? DescribeThread(thread) : frame.Label is { } label && frame.Source is null ? label : Origin(frame.Source);
        RaiseTrace(kind, $"{name} {what}", frame.Source);
    }

    private void RaiseTrace(ScriptTraceKind kind, string text, SettingItem? source)
    {
        try
        {
            Trace?.Invoke(new ScriptTrace(kind, text, source));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A debugger handler must never break a script.
            System.Diagnostics.Trace.WriteLine($"azMUD: script trace handler failed: {ex.Message}");
        }
    }

    internal static string DescribeThread(ScriptThread thread)
    {
        var name = thread.Name.Length > 0 ? $"thread {thread.Id} \"{thread.Name}\"" : $"thread {thread.Id}";
        return thread.Origin is { Length: > 0 } origin && origin != "script" ? $"{name} ({origin})" : name;
    }

    /// <summary>What a script belongs to, for the debugger: <c>trigger "x"</c>, <c>alias "y"</c>, else "script".</summary>
    internal static string Origin(SettingItem? source) => source switch
    {
        null => "script",
        Trigger t => $"trigger \"{(t.Name.Length > 0 ? t.Name : t.Pattern)}\"",
        _ => $"{source.Kind.ToString().ToLowerInvariant()} \"{source.Name}\"",
    };

    private static string Excerpt(string code)
    {
        var line = code.ReplaceLineEndings(" ").Trim();
        return line.Length <= 60 ? $"\"{line}\"" : $"\"{line[..57]}...\"";
    }
}
