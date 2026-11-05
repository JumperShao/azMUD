using AzMud.App.Session;
using AzMud.Client;
using AzMud.Client.Ansi;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.ZScript;

namespace AzMud.App.ViewModels;

/// <summary>
/// The script debugger's sources (cMUD's categories): the zScript engine's thread and compile messages, the client's raw
/// data, telnet negotiation, sent commands and changed lines, the lines' ANSI codes and the settings that change. The
/// session listens to a source only while the debugger records its category, so a closed debugger costs nothing.
/// </summary>
public sealed partial class SessionViewModel
{
    private ClientSession? _debugClient;
    private ZScriptEngine? _debugEngine;
    private AnsiEncoder? _debugAnsi;
    private bool _debugHooked;
    private readonly Dictionary<Variable, string> _debugValues = new(ReferenceEqualityComparer.Instance);

    // Which sources are subscribed.
    private bool _hookThreads, _hookRaw, _hookSent, _hookLines, _hookAnsi, _hookVariables;

    private void AttachDebugger(ClientMudSession client)
    {
        DetachDebugger();
        _debugClient = client.Client;
        _debugEngine = client.Scripting?.ZScript;
        _debugAnsi = new AnsiEncoder(client.Client.Options.Ansi.Palette, client.Client.Options.Ansi.BoldAsBright) { ResetAtEnd = false };
        if (!_debugHooked)
        {
            Debugger.RecordingChanged += SyncDebuggerSources;
            _debugHooked = true;
        }
        SyncDebuggerSources();
        Debugger.RefreshClasses();
    }

    private void DetachDebugger()
    {
        SetSources(threads: false, raw: false, sent: false, lines: false, ansi: false, variables: false);
        _debugClient = null;
        _debugEngine = null;
        _debugAnsi = null;
        _debugValues.Clear();
    }

    /// <summary>Subscribes to the sources of the categories the debugger records now, and unsubscribes from the others.</summary>
    private void SyncDebuggerSources()
    {
        var d = Debugger;
        SetSources(
            threads: d.Records(DebugKind.ThreadStart) || d.Records(DebugKind.ThreadEnd) || d.Records(DebugKind.ThreadResume) || d.Records(DebugKind.Compile),
            raw: d.Records(DebugKind.Raw),
            sent: d.Records(DebugKind.Sent),
            lines: d.Records(DebugKind.LineChange),
            ansi: d.Records(DebugKind.Ansi),
            variables: d.Records(DebugKind.Variable));
    }

    private void SetSources(bool threads, bool raw, bool sent, bool lines, bool ansi, bool variables)
    {
        var c = _debugClient;
        var engine = _debugEngine;
        if (engine is not null && threads != _hookThreads)
        {
            if (threads) engine.Trace += OnScriptTrace;
            else engine.Trace -= OnScriptTrace;
        }
        _hookThreads = threads && engine is not null;
        if (c is null)
        {
            _hookRaw = _hookSent = _hookLines = _hookAnsi = _hookVariables = false;
            return;
        }
        if (raw != _hookRaw)
        {
            if (raw)
            {
                c.RawData += OnDebugRawData;
                c.TelnetNegotiation += OnDebugTelnet;
            }
            else
            {
                c.RawData -= OnDebugRawData;
                c.TelnetNegotiation -= OnDebugTelnet;
            }
            _hookRaw = raw;
        }
        if (sent != _hookSent)
        {
            if (sent) c.CommandSent += OnDebugSent;
            else c.CommandSent -= OnDebugSent;
            _hookSent = sent;
        }
        if (lines != _hookLines)
        {
            if (lines) c.LineChanged += OnDebugLineChanged;
            else c.LineChanged -= OnDebugLineChanged;
            _hookLines = lines;
        }
        if (ansi != _hookAnsi)
        {
            if (ansi) c.LineAdded += OnDebugAnsiLine;
            else c.LineAdded -= OnDebugAnsiLine;
            _hookAnsi = ansi;
        }
        if (variables != _hookVariables)
        {
            if (variables)
            {
                _debugValues.Clear();
                foreach (var v in c.Profile.All<Variable>()) _debugValues[v] = v.Value;
                c.SettingsChanged += OnDebugSettingChanged;
            }
            else c.SettingsChanged -= OnDebugSettingChanged;
            _hookVariables = variables;
        }
    }

    private void OnScriptTrace(ScriptTrace trace)
    {
        // A line typed while the MUD's echo is off is a password: its compile message would show it.
        if (trace.Kind == ScriptTraceKind.Compile && _debugClient is { IsPasswordMode: true }) return;
        var kind = trace.Kind switch
        {
            ScriptTraceKind.ThreadStart => DebugKind.ThreadStart,
            ScriptTraceKind.ThreadEnd => DebugKind.ThreadEnd,
            ScriptTraceKind.ThreadResume => DebugKind.ThreadResume,
            _ => DebugKind.Compile,
        };
        Debugger.Add(kind, trace.Text, ClassOf(trace.Source));
    }

    private void OnDebugRawData(object? sender, RawDataEventArgs e) =>
        Debugger.Add(DebugKind.Raw, (e.Incoming ? "<- " : "-> ") + e.Text);

    private void OnDebugTelnet(object? sender, TelnetNegotiationEventArgs e) => Debugger.Add(DebugKind.Raw, "telnet: " + e);

    private void OnDebugSent(object? sender, string text) => Debugger.Add(DebugKind.Sent, text);

    private void OnDebugLineChanged(object? sender, LineChangedEventArgs e)
    {
        var text = e.Gagged && e.Line.Text == e.Original
            ? $"gagged: \"{e.Original}\""
            : $"\"{e.Original}\" → \"{e.Line.Text}\"{(e.Gagged ? " (gagged)" : "")}";
        Debugger.Add(DebugKind.LineChange, text);
    }

    private void OnDebugAnsiLine(object? sender, StyledLine line)
    {
        if (line.IsLocal || _debugAnsi is not { } encoder) return;
        Debugger.Add(DebugKind.Ansi, encoder.Encode(line).Replace("\e", "<ESC>", StringComparison.Ordinal));
    }

    private void OnDebugSettingChanged(object? sender, SettingItem? item)
    {
        switch (item)
        {
            case Variable v:
                var had = _debugValues.TryGetValue(v, out var old);
                if (had && old == v.Value) return;
                _debugValues[v] = v.Value;
                Debugger.Add(DebugKind.Variable, had ? $"@{v.Name}: {Short(old!)} → {Short(v.Value)}" : $"@{v.Name} = {Short(v.Value)}", ClassOf(v));
                break;
            case null or ClassFolder:
                break; // structural changes: the class tree is refreshed on request, as in cMUD
            case { Transient: true }:
                break; // #WAITFOR's temporary triggers and the like
            default:
                Debugger.Add(DebugKind.Variable, $"{item.Kind} \"{(item.Name.Length > 0 ? item.Name : item is Trigger t ? t.Pattern : "")}\" changed", ClassOf(item));
                break;
        }
    }

    private static ClassFolder? ClassOf(SettingItem? item) => item?.Parent is { IsRoot: false } parent ? parent : null;

    private static string Short(string value)
    {
        var v = value.ReplaceLineEndings(" ");
        return v.Length > 120 ? v[..117] + "..." : v;
    }
}
