using AMud.Core.Model;

namespace AMud.ZScript.Runtime;

/// <summary>Values of the predefined <c>%variables</c> (docs/reference/zscript-functions.md §2).</summary>
internal sealed class PredefinedVariables
{
    private readonly ZScriptEngine _e;

    public PredefinedVariables(ZScriptEngine engine) => _e = engine;

    public ZValue Get(string name, ExecutionFrame f)
    {
        switch (name)
        {
            case "cr": return "\r";
            case "lf": return "\n";
            case "crlf": return "\r\n";
            case "null": return ZValue.Empty;
            case "char": return _e.Profile.Character ?? "";
            case "pass": return _e.Profile.Password ?? "";
            case "host": return _e.Profile.Host;
            case "port": return _e.Profile.Port;
            case "title" or "window" or "curwin" or "names": return _e.Profile.Name;
            case "windowid" or "curwinid" or "sessionnum": return 1;
            case "class": return _e.DefaultClass?.FullPath ?? "";
            case "context": return f.Source?.Parent?.Name ?? "";
            case "module": return ModuleOf(f.Source);
            case "version": return _e.Options.CompatibleVersion;
            case "i" or "repeatnum": return f.CurrentLoop()?.Value ?? ZValue.Null;
            case "j": return f.CurrentLoop(1)?.Value ?? ZValue.Null;
            case "key": return f.CurrentDbLoop()?.Key ?? ZValue.Null;
            case "val": return f.CurrentDbLoop()?.Val ?? ZValue.Null;
            case "line" or "trigger": return f.Line?.Line.Text ?? History(_e.LastLines, 0);
            case "line2": return History(_e.LastLines, f.Line is null ? 1 : 1);
            case "line3": return History(_e.LastLines, 2);
            case "lastcom": return History(_e.LastCommands, 0);
            case "lastcom2": return History(_e.LastCommands, 1);
            case "lastcom3": return History(_e.LastCommands, 2);
            case "lastinput": return History(_e.LastInputs, 0);
            case "lastin2": return History(_e.LastInputs, 1);
            case "secs": return (long)_e.Options.Time.GetElapsedTime(StartTimestamp).TotalMilliseconds;
            case "ctime": return ConnectedSeconds();
            case "def": return DefString();
            case "ioresult": return _e.Files.IoResult;
            case "tick": return _e.Ticks.SecondsLeft;
            case "zmap" or "selpos": return 0;
            case "linecol": return LineColor(f);
            case "gmcp": return Gmcp();
            case "action" or "caption" or "selected" or "selline" or "selword" or "ip" or "cmud" or "zmud" or "session":
                return ZValue.Empty;
            case "mxp" or "mud" or "rec" or "gmcp_errors":
                return ZValue.FromRecord(new ZRecord());
        }
        if (Predefined.IsIndexed(name, "param", out var p)) return p < f.Args.Count ? f.Args[p] : "";
        if (Predefined.IsIndexed(name, "t", out var t)) return StateCapture(f, t);
        if (Predefined.IsIndexed(name, "x", out var x)) return CapturePosition(f, x);
        return ZValue.Null;
    }

    private long StartTimestamp => _start ??= _e.Options.Time.GetTimestamp();
    private long? _start;

    private static string History(List<string> list, int index) => index < list.Count ? list[index] : "";

    private static string ModuleOf(SettingItem? s)
    {
        ClassFolder? top = null;
        for (var c = s?.Parent; c is not null && !c.IsRoot; c = c.Parent) top = c;
        return top?.Name ?? "";
    }

    private long ConnectedSeconds()
    {
        var host = _e.Host;
        if (host is null || !host.IsConnected)
        {
            _e.ConnectedSince = null;
            return 0;
        }
        var now = _e.Options.Time.GetUtcNow();
        _e.ConnectedSince ??= now;
        return (long)(now - _e.ConnectedSince.Value).TotalSeconds;
    }

    private string DefString()
    {
        var s = _e.Profile.Syntax;
        return string.Concat(s.CommandChar, s.SeparatorChar, s.VariableChar, '!', s.ParamChar, s.SpeedwalkChar, ':', s.EscapeChar, '>', '/', s.DirectChar);
    }

    private static ZValue LineColor(ExecutionFrame f)
    {
        if (f.Line?.Line is not { Length: > 0 } line) return 0;
        var style = line.StyleAt(0);
        var fg = Array.IndexOf(Colors.Dos, style.Foreground);
        var bg = Array.IndexOf(Colors.Dos, style.Background);
        return Math.Max(0, fg) + 16 * Math.Max(0, bg & 7);
    }

    /// <summary>
    /// <c>%t1..%t99</c>: the captures of every state of a multi-state trigger that fired in the current cycle
    /// (<see cref="Core.Scripting.ScriptContext.StateCaptures"/>), numbered consecutively: groups 1..n of state 0, then
    /// those of state 1, and so on. Outside multi-state triggers these are the current captures (<c>%1..</c>).
    /// </summary>
    private static ZValue StateCapture(ExecutionFrame f, int index)
    {
        var states = FindStateCaptures(f);
        if (states is null) return index < f.Args.Count ? f.Args[index] : "";
        var n = index;
        foreach (var captures in states)
        {
            var groups = Math.Max(0, captures.Count - 1);
            if (n <= groups) return captures[n];
            n -= groups;
        }
        return "";
    }

    private static IReadOnlyList<IReadOnlyList<string>>? FindStateCaptures(ExecutionFrame f)
    {
        for (var x = f; x is not null; x = x.Caller)
            if (x.Context.StateCaptures.Count > 0) return x.Context.StateCaptures;
        return null;
    }

    /// <summary>
    /// <c>%x1..%x99</c>: "XStart XEnd" (1-based, inclusive) of a capture within the triggering line, from the match
    /// positions the host reports (<see cref="Core.Scripting.LineContext.GroupSpans"/>). When the host reports none,
    /// the capture text is searched for in the line.
    /// </summary>
    private static ZValue CapturePosition(ExecutionFrame f, int index)
    {
        if (f.Line is not { } ctx) return "";
        if (ctx.GroupSpans.Count > 0)
        {
            if (index >= ctx.GroupSpans.Count || !ctx.GroupSpans[index].IsMatched) return "";
            var span = ctx.GroupSpans[index];
            return $"{span.Start + 1} {span.End}";
        }
        if (index >= f.Args.Count) return "";
        var text = ctx.Line.Text;
        var capture = f.Args[index];
        if (capture.Length == 0) return "";
        var from = Math.Clamp(ctx.MatchStart, 0, text.Length);
        var pos = text.IndexOf(capture, from, StringComparison.Ordinal);
        if (pos < 0) pos = text.IndexOf(capture, StringComparison.Ordinal);
        if (pos < 0) return "";
        return $"{pos + 1} {pos + capture.Length}";
    }

    /// <summary><c>%gmcp</c>: all received GMCP data as nested tables (<c>%gmcp.Room.Info.name</c>).</summary>
    private ZValue Gmcp()
    {
        var root = new ZRecord();
        if (_e.Host is null) return ZValue.FromRecord(root);
        foreach (var (package, json) in _e.Host.GmcpData)
        {
            var parts = package.Split('.');
            var node = root;
            for (var i = 0; i < parts.Length - 1; i++)
            {
                var next = node[parts[i]];
                if (next.Kind != ZValueKind.Record)
                {
                    var created = new ZRecord();
                    node[parts[i]] = ZValue.FromRecord(created);
                    node = created;
                }
                else node = next.AsRecord();
            }
            node[parts[^1]] = ZFormat.TryParseJson(json, out var value) ? value : ZValue.FromString(json);
        }
        return ZValue.FromRecord(root);
    }
}
