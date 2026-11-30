using AzMud.Core.Model;

namespace AzMud.ZScript.Runtime;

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
            case "title": return _e.Profile.Name;
            case "window": return _e.State.CurrentWindow(_e.Profile);
            case "curwin": return _e.Host?.Ui?.ActiveWindow ?? _e.State.CurrentWindow(_e.Profile);
            case "names": return ZValue.FromList(new ZList(_e.OpenWindowNames()));
            case "windowid" or "curwinid": return _e.Host?.Ui?.SessionNumber ?? 1;
            case "sessionnum": return (_e.Host?.Ui?.SessionNumber ?? 1) - 1; // cMUD 3.34: 0 for the first session
            case "class": return _e.DefaultClass?.FullPath ?? "";
            case "context": return f.Source?.Parent?.Name ?? "";
            case "module": return ModuleOf(f.Source);
            case "version": return _e.Options.CompatibleVersion;
            case "i" or "repeatnum": return f.OuterLoop()?.Value ?? ZValue.Null;
            case "j": return f.OuterLoop(1)?.Value ?? ZValue.Null;
            case "key": return f.CurrentDbLoop()?.Key ?? ZValue.Null;
            case "val": return f.CurrentDbLoop()?.Val ?? ZValue.Null;
            // Outside a trigger, the last line in the output, a local echo included (cMUD 3.34: after #SAY text, %line is that text).
            case "line" or "trigger": return f.Line?.Line.Text ?? (_e.Host?.RecentLines is { Count: > 0 } shown ? shown[^1].Text : History(_e.LastLines, 0));
            case "line2": return ReceivedLine(f, 1);
            case "line3": return ReceivedLine(f, 2);
            case "lastcom": return History(_e.LastCommands, 0);
            case "lastcom2": return History(_e.LastCommands, 1);
            case "lastcom3": return History(_e.LastCommands, 2);
            case "lastinput": return History(_e.LastInputs, 0);
            case "lastin2": return History(_e.LastInputs, 1);
            case "secs": return (long)_e.Options.Time.GetElapsedTime(StartTimestamp).TotalMilliseconds;
            case "ctime": return ConnectedSeconds();
            case "def": return DefString();
            case "ioresult": return _e.Files.IoResult;
            case "tick": return _e.Ticks.Running ? _e.Ticks.SecondsLeft : ZValue.Empty; // cMUD 3.34: "" while the tick timer is off
            case "zmap": return 0;
            case "selpos": return _e.Host?.Ui?.ClickedColumn ?? 0;
            case "selected": return _e.Host?.Ui?.SelectedText ?? "";
            case "selline": return _e.Host?.Ui?.ClickedLine ?? "";
            case "selword": return _e.Host?.Ui?.ClickedWord ?? "";
            case "caption": return _e.Host?.Ui?.MenuCaption ?? "";
            case "action": return _e.LastTrigger?.Script ?? "";
            case "ip": return LocalAddress();
            case "linecol": return LineColor(f);
            case "gmcp": return Gmcp(f);
            case "gmcp_errors": return GmcpErrors();
            case "mud": return Table(_e.Host?.MxpEntities);
            case "mxp": return Table(MxpAttributes(f));
            case "cmud" or "zmud" or "session":
                return ZValue.Empty;
            // No database open: "" (cMUD 3.34: %rec.Num is then the text .Num).
            case "rec": return ScriptServices.For(_e).Database is { Open.Count: > 0 } db ? db.CurrentRecordValue : ZValue.Empty;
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
        if (host.ConnectedAt is { } at) return Math.Max(0, (long)(now - at).TotalSeconds);
        _e.ConnectedSince ??= now;
        return (long)(now - _e.ConnectedSince.Value).TotalSeconds;
    }

    private string DefString()
    {
        var s = _e.Profile.Syntax;
        // cMUD's order, the same twelve positions #DEFAULT takes.
        return string.Concat(s.CommandChar, s.SeparatorChar, s.VariableChar, _e.HistoryChar, s.ParamChar, s.SpeedwalkChar, _e.FocusChar,
            s.EscapeChar, _e.MapDirChar, _e.DbChar, _e.ClassChar, s.DirectChar);
    }

    /// <summary>
    /// <c>%linecol</c>: the colour attribute (foreground + 16 × background, DOS numbering) of the line's first
    /// character; true colours are mapped to the nearest of the 16 colours, the terminal default to 7 on 0.
    /// </summary>
    private static ZValue LineColor(ExecutionFrame f)
    {
        if (f.Line?.Line is not { Length: > 0 } line) return 0;
        var style = line.StyleAt(0);
        var fg = style.Foreground.IsDefault ? 7 : Nearest(style.Foreground, 16);
        var bg = style.Background.IsDefault ? 0 : Nearest(style.Background, 8);
        if ((style.Attributes & Core.Text.TextAttributes.Bold) != 0 && fg < 8) fg += 8;
        return fg + 16 * bg;
    }

    private static int Nearest(Core.Text.RgbColor c, int count)
    {
        var best = 0;
        var bestDistance = int.MaxValue;
        for (var i = 0; i < count; i++)
        {
            var d = Colors.Dos[i];
            var distance = (d.R - c.R) * (d.R - c.R) + (d.G - c.G) * (d.G - c.G) + (d.B - c.B) * (d.B - c.B);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// <c>%line2</c>/<c>%line3</c>: the lines shown before the current (triggering or last) line, from the host's
    /// <see cref="Core.Scripting.IClientHost.RecentLines"/>, local echoes included as in cMUD 3.34 (after #FILE, %line2 is
    /// its "Opened ..." message); the engine's own history of triggering lines when the host keeps none.
    /// </summary>
    private ZValue ReceivedLine(ExecutionFrame f, int back)
    {
        var recent = _e.Host?.RecentLines;
        if (recent is null || recent.Count == 0) return History(_e.LastLines, back);
        var skip = f.Line is null ? back : back - 1;
        for (var i = recent.Count - 1; i >= 0; i--)
            if (skip-- == 0) return recent[i].Text;
        return "";
    }

    private static ZValue Table(IReadOnlyDictionary<string, string>? values)
    {
        var record = new ZRecord();
        if (values is not null)
            foreach (var (k, v) in values) record[k] = v;
        return ZValue.FromRecord(record);
    }

    /// <summary><c>%mxp</c>: the attributes of the MXP tag that fired the running MXP trigger (the host passes them as the "%mxp" local).</summary>
    private static IReadOnlyDictionary<string, string>? MxpAttributes(ExecutionFrame f)
    {
        for (var x = f; x is not null; x = x.Caller)
            if (x.Context.Locals.TryGetValue("%mxp", out var o) && o is IReadOnlyDictionary<string, string> attributes) return attributes;
        return null;
    }

    /// <summary>
    /// <c>%mxp.name = value</c>: changes an argument of the MXP tag of the running MXP trigger. Only a tag being opened
    /// (a "Prompt|NoCr" trigger) passes its own, changeable, arguments ("Only arguments of OPEN MXP tags can be
    /// changed"); otherwise nothing changes.
    /// </summary>
    internal static void SetMxpAttribute(ExecutionFrame f, string name, string value)
    {
        if (MxpAttributes(f) is IDictionary<string, string> { IsReadOnly: false } attributes) attributes[name] = value;
    }

    /// <summary><c>%ip</c>: the first IPv4 address of a network interface that is up (not the loopback).</summary>
    private static string LocalAddress()
    {
        try
        {
            foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up ||
                    ni.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                foreach (var address in ni.GetIPProperties().UnicastAddresses)
                    if (address.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) return address.Address.ToString();
            }
        }
        catch (System.Net.NetworkInformation.NetworkInformationException)
        {
            // No interface information on this platform.
        }
        return "127.0.0.1";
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

    /// <summary>
    /// <c>%gmcp</c>: the received GMCP data (merged by the host, as in cMUD) as nested tables: <c>%gmcp.Room.Info.name</c>.
    /// Package names and keys are case-insensitive (<c>%gmcp.char.vitals.hp</c> reads IRE's <c>Char.Vitals</c> too).
    /// Inside a GMCP trigger it also has cMUD's trigger variables: <c>module</c>, <c>package</c> (the sub-package),
    /// <c>message</c>, <c>data</c> (the data received) and <c>olddata</c> (the data stored before it).
    /// </summary>
    /// <param name="f">The frame (for the trigger variables).</param>
    /// <param name="path">The literal keys that follow (<c>char</c>, <c>vitals</c>, <c>hp</c>), when known: only the
    /// packages on that path are decoded.</param>
    public ZValue Gmcp(ExecutionFrame f, IReadOnlyList<string>? path = null)
    {
        var root = GmcpTable(errors: false, path);
        if (GmcpTriggerInfo(f) is { } info)
        {
            // Only the keys the path reads (%gmcp.char.vitals.hp reads none of them): data and olddata are decoded JSON.
            foreach (var key in (string[])["module", "package", "message"])
                if (ReadsKey(key, path) && info.TryGetValue(key, out var text)) root[key] = text;
            foreach (var key in (string[])["data", "olddata"])
                if (ReadsKey(key, path) && info.TryGetValue(key, out var json)) root[key] = Decode(json);
        }
        return ZValue.FromRecord(root);
    }

    /// <summary><c>%gmcp_errors</c>: the raw text of the GMCP messages whose data is not valid JSON, by package path.</summary>
    private ZValue GmcpErrors() => ZValue.FromRecord(GmcpTable(errors: true, null));

    /// <summary>True when a top-level key of <c>%gmcp</c> is read by a path that starts with <paramref name="path"/> (null: any key).</summary>
    private static bool ReadsKey(string key, IReadOnlyList<string>? path) =>
        path is not { Count: > 0 } || key.Equals(path[0], StringComparison.OrdinalIgnoreCase);

    /// <summary>The GMCP trigger variables the host passes as the "%gmcp" local (module, package, message, data, olddata).</summary>
    private static IReadOnlyDictionary<string, string>? GmcpTriggerInfo(ExecutionFrame f)
    {
        for (var x = f; x is not null; x = x.Caller)
            if (x.Context.Locals.TryGetValue("%gmcp", out var o) && o is IReadOnlyDictionary<string, string> info) return info;
        return null;
    }

    private static ZValue Decode(string json) =>
        json.Trim().Length == 0 ? ZValue.Empty : ZFormat.TryParseJson(json, out var value) ? value : ZValue.FromString(json);

    private ZRecord GmcpTable(bool errors, IReadOnlyList<string>? path)
    {
        var root = new ZRecord();
        if (_e.Host is null) return root;
        foreach (var (package, json) in _e.Host.GmcpData)
        {
            // %gmcp.char.vitals.hp: the other packages are skipped before their name is split or their data decoded.
            if (path is not null && !MayBeOnPath(package, path)) continue;
            var parts = package.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0 || path is not null && !OnPath(parts, path)) continue;
            // Decoded once, for the validity test and the value.
            var blank = json.AsSpan().Trim().Length == 0;
            ZValue parsed = default;
            var valid = blank || ZFormat.TryParseJson(json, out parsed);
            if (errors == valid) continue;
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
            var value = !errors && !blank ? parsed : ZValue.FromString(json);
            // A sub-package already stored under this name (Char.Vitals before Char): keep it inside the new table.
            if (node[parts[^1]] is { Kind: ZValueKind.Record } existing && value.Kind == ZValueKind.Record)
                foreach (var (k, v) in existing.AsRecord())
                    if (value.AsRecord()[k].Kind == ZValueKind.Null) value.AsRecord()[k] = v;
            node[parts[^1]] = value;
        }
        return root;
    }

    /// <summary>
    /// A quick test that the package's first segment is the path's first key (a necessary condition of
    /// <see cref="OnPath"/>), without splitting the name.
    /// </summary>
    private static bool MayBeOnPath(string package, IReadOnlyList<string> path)
    {
        if (path.Count == 0) return true;
        var name = package.AsSpan().Trim();
        var dot = name.IndexOf('.');
        var first = (dot < 0 ? name : name[..dot]).Trim();
        return first.Length == 0 || first.Equals(path[0], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when one of the two paths is a prefix of the other (case-insensitive).</summary>
    private static bool OnPath(string[] package, IReadOnlyList<string> path)
    {
        var n = Math.Min(package.Length, path.Count);
        for (var i = 0; i < n; i++)
            if (!package[i].Equals(path[i], StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }
}
