using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Commands;

/// <summary>
/// User-interface and host commands: the command history, windows and sessions (#EXECWIN, #ALL, #MAKEWINDOW, #NAME...),
/// display state (#FREEZE, #WRAP, #IMAGE), the debugger (#DEBUG, #WATCH), packages, telnet (#SENDSB, #DEBUGFILE,
/// #PUEBLO) and the commands that cannot exist on this platform.
/// </summary>
internal static partial class CommandRegistrations
{
    private static void RegisterUi()
    {
        RegisterHistory();

        RegAsync("AFK", Afk);
        Reg("EDITOR", c =>
        {
            var item = FindSettingById(c, c.Text(0).Trim(), c.HasValue(1) ? c.Text(1).Trim().ToLowerInvariant() : "");
            if (item is null) return NotFound(c, "setting");
            if (c.Ui is { } ui)
            {
                if (!ui.EditSetting(item)) c.Warn("the user interface has no settings editor");
            }
            else UiEvent(c, "EditSetting", item.Name);
            return Flow.Normal;
        });
        Reg("FREEZE", c =>
        {
            var state = c.Engine.State;
            state.Frozen = c.HasValue(0) ? c.Expr(0).AsBool() : !state.Frozen;
            if (c.Ui is { } ui) ui.SetFrozen(state.Frozen);
            else UiEvent(c, "SetFrozen", state.Frozen ? "1" : "0");
            return Flow.Normal;
        });
        Reg("WRAP", c =>
        {
            var state = c.Engine.State;
            if (c.HasValue(0))
            {
                state.WrapColumn = (int)Math.Max(0, c.Expr(0).AsInteger());
                state.WordWrap = true;
            }
            else state.WordWrap = !state.WordWrap;
            if (c.Ui is { } ui) ui.SetWordWrap(state.WordWrap, state.WrapColumn);
            else UiEvent(c, "SetWordWrap", state.WordWrap ? "1" : "0", state.WrapColumn.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return Flow.Normal;
        });
        Reg("IMAGE", c =>
        {
            string? path = null;
            if (c.HasValue(0) && (path = DataFile(c, c.Text(0), anyExtension: true)) is null) return Flow.Normal;
            if (c.Ui is { } ui) ui.ShowImage(path);
            else UiEvent(c, "ShowImage", path ?? "");
            return Flow.Normal;
        });
        Reg("SHOWPIC", c =>
        {
            // No argument closes the picture window; a file argument shows it. The UI resolves the name against both
            // the session's images folder (as MXP <IMAGE> does) and zScript's data directory, so keep the raw name and
            // let the UI decide. Still reject names that escape the data directory for safety.
            var name = c.HasValue(0) ? c.Text(0).Trim() : "";
            if (name.Length > 0 && DataFile(c, name, anyExtension: true) is null) return Flow.Normal;
            if (c.Ui is { } ui) ui.ShowPicture(name);
            else UiEvent(c, "ShowPicture", name);
            return Flow.Normal;
        });
        Reg("INSERTPIC", c =>
        {
            var source = c.Text(0).Trim().Trim('"');
            if (source.Length == 0) return Flow.Normal;
            // An http(s) URL is downloaded by the client's MXP image loader; a local file must stay inside the
            // data directory (as with #SHOWPIC/#IMAGE). The UI decides URL vs. local when it injects the tag.
            if (!IsHttpUrl(source) && DataFile(c, source, anyExtension: true) is null) return Flow.Normal;
            if (c.Ui is { } ui) ui.InsertPicture(source);
            else UiEvent(c, "InsertPicture", source);
            return Flow.Normal;
        });
        Reg("PKU_FULLME", c =>
        {
            var filename = c.Text(0).Trim();
            if (filename.Length == 0) return Flow.Normal;
            if (c.Ui is { } ui) ui.PkuFullme(filename);
            else UiEvent(c, "PkuFullme", filename);
            return Flow.Normal;
        });
        Reg("LAUNCH", c =>
        {
            var commandLine = c.Text(0).Trim();
            if (commandLine.Length == 0) return Flow.Normal;
            if (c.Ui is { } ui)
            {
                if (!ui.LaunchProgram(commandLine)) c.Error($"cannot launch \"{commandLine}\" (not allowed by the user interface)");
            }
            else UiEvent(c, "LaunchProgram", commandLine);
            return Flow.Normal;
        });
        RestFrom("LAUNCH", 0);
        Reg("LOAD", c =>
        {
            if (DataFile(c, c.Text(0), anyExtension: true) is not { } path) return Flow.Normal;
            if (c.Ui is { } ui)
            {
                if (!ui.LoadPackage(path)) c.Error($"cannot load the package \"{c.Text(0).Trim()}\"");
            }
            else UiEvent(c, "LoadPackage", path);
            return Flow.Normal;
        });
        Reg("UNLOAD", c =>
        {
            var name = c.Text(0).Trim();
            if (c.Ui is { } ui)
            {
                if (!ui.UnloadPackage(name)) c.Warn($"the package \"{name}\" is not loaded");
            }
            else UiEvent(c, "UnloadPackage", name);
            return Flow.Normal;
        });
        Reg("MEDIA", c =>
        {
            c.Host.ControlMedia(c.Text(0).Trim().ToLowerInvariant());
            return Flow.Normal;
        });

        // ------------------------------------------------------------------ windows and sessions
        Reg("MAKEWINDOW", MakeWindow);
        Reg("NAME", c =>
        {
            var name = c.Text(0).Trim();
            if (name.Length == 0) return Flow.Normal;
            c.Engine.State.WindowName = name;
            if (c.Ui is { } ui) ui.RenameWindow(name);
            else UiEvent(c, "RenameWindow", name);
            return Flow.Normal;
        });
        RegAsync("EXECWIN", ExecWin);
        RegAsync("ALL", async c =>
        {
            var commands = c.Raw(0);
            if (c.Ui?.ExecuteInAllSessions(commands) == true) return Flow.Normal;
            return await c.RunBlockAsync(0);
        });
        Reg("SESSION", c =>
        {
            var target = c.Text(0).Trim();
            int? port = c.HasValue(1) ? c.Expr(1).AsInt32() : null;
            // A third argument: "If present, use current window for new session". A host and port then connect this
            // window; a session ID still opens its own window (its settings are loaded with it).
            var currentWindow = c.HasValue(2) && port is not null;
            if (!currentWindow && c.Ui is { } ui && ui.OpenSession(target, port)) return Flow.Normal;
            if (port is { } p)
            {
                // No UI to open another window: connect this session instead.
                if (c.Host.IsConnected) c.Host.Disconnect();
                c.Host.Connect(target, p);
            }
            else c.Error($"cannot open the session \"{target}\"");
            return Flow.Normal;
        });
        Reg("CAPTURE", Capture);
        Reg("SCROLL", Scroll);

        // ------------------------------------------------------------------ prompts (partial lines)
        foreach (var name in new[] { "ECHOPROMPT", "SAYPROMPT" })
        {
            Reg(name, c =>
            {
                var line = DisplayText.ToLine(c.Text(0));
                if (c.Frame.OutputWindow is { } window) c.Engine.WindowLine(window, line);
                else c.Host.EchoPrompt(line);
                return Flow.Normal;
            });
            RestFrom(name, 0);
        }
        Reg("SHOWPROMPT", c =>
        {
            c.Host.ShowPrompt(c.Text(0));
            return Flow.Normal;
        });
        RestFrom("SHOWPROMPT", 0);

        // ------------------------------------------------------------------ debugger
        Reg("DEBUG", Debug);
        RestFrom("DEBUG", 0);
        Reg("WATCH", c =>
        {
            var expression = c.Raw(0).Trim();
            var watches = c.Engine.State.Watches;
            if (expression.Length == 0)
            {
                c.Echo(watches.Count == 0 ? "No watch expressions." : string.Join("\n", watches.Keys));
                return Flow.Normal;
            }
            watches[expression] = null;
            c.Engine.RefreshWatches();
            return Flow.Normal;
        });
        RestFrom("WATCH", 0);
        Reg("UNWATCH", c =>
        {
            var expression = c.Raw(0).Trim();
            if (!c.Engine.State.Watches.Remove(expression)) c.Warn($"\"{expression}\" is not being watched");
            return Flow.Normal;
        });
        RestFrom("UNWATCH", 0);
        Reg("DEBUGFILE", c =>
        {
            string? raw = null, readable = null;
            if (c.HasValue(0) && (raw = DataFile(c, c.Text(0), anyExtension: false)) is null) return Flow.Normal;
            if (c.HasValue(1) && (readable = DataFile(c, c.Text(1), anyExtension: false)) is null) return Flow.Normal;
            if (!c.Host.SetDebugFiles(raw, readable) && raw is not null) c.Error("debug files are not supported by this host");
            return Flow.Normal;
        });

        // ------------------------------------------------------------------ telnet
        Reg("SENDSB", c =>
        {
            var option = c.Expr(0);
            if (!option.IsNumeric || option.AsInteger() is < 0 or > 255)
            {
                c.Error($"\"{option.AsString()}\" is not a telnet option number (0-255)");
                return Flow.Normal;
            }
            if (!c.Host.SendSubnegotiation((int)option.AsInteger(), c.TextFrom(1))) c.Warn("telnet subnegotiation is not supported by this host");
            return Flow.Normal;
        });
        Reg("PUEBLO", c =>
        {
            // The Pueblo client acknowledgement ("PUEBLOCLIENT 2.01 md5=checksum"); a client session also turns Pueblo
            // emulation on, as cMUD's detection trigger does.
            c.Host.StartPueblo();
            return Flow.Normal;
        });

        // ------------------------------------------------------------------ help and styles
        Reg("HELP", Help);
        Reg("CLAUDE", c =>
        {
            // azMUD's: the Claude assistant's pane (and a message for Claude). It cannot approve anything Claude asks to run.
            var text = c.Count == 0 ? null : string.Join(' ', Enumerable.Range(0, c.Count).Select(c.Text)).Trim();
            if (c.Ui?.AskClaude(string.IsNullOrEmpty(text) ? null : text) != true)
                c.Echo("Claude is not available: install Claude Code (the claude command) to use #CLAUDE and the Claude assistant.");
            return Flow.Normal;
        });

        // ------------------------------------------------------------------ cannot exist here
        const string wsh = "the Microsoft Script Control (Windows Script Host: VBScript, JScript) is a Windows-only ActiveX component; use #LUA or zScript";
        NotApplicable("SS", wsh);
        NotApplicable("MSS", wsh);
        NotApplicable("SCRIPT", wsh);
        NotApplicable("FTP", "not implemented in cMUD 3.34 either (its help says \"Not currently implemented in CMUD\")");
        NotApplicable("PLUGIN", "not implemented in cMUD 3.34 either (its help says \"Not currently implemented in CMUD\"); zMUD plugins were Windows DLL/COM objects");
        NotApplicable("TEST", "an undocumented internal cMUD developer command (no help article, no documented behaviour)");
    }

    /// <summary>Raises the <see cref="ZScriptEvents.Ui"/> fallback event (no user interface).</summary>
    private static void UiEvent(CommandContext c, string member, params string[] args) =>
        c.Host.RaiseEvent(ZScriptEvents.Ui, [member, .. args]);

    /// <summary>True for an absolute http(s) URL, which is fetched by the client rather than read from disk.</summary>
    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    /// <summary>Resolves a file in the data directory, or reports an error.</summary>
    private static string? DataFile(CommandContext c, string name, bool anyExtension)
    {
        var path = c.Engine.Files.ResolvePath(name, anyExtension);
        if (path is null) c.Error($"\"{name.Trim()}\" must be a file inside the data directory");
        return path;
    }

    // ================================================================== history

    private static void RegisterHistory()
    {
        Reg("HISTORY", c =>
        {
            if (c.HasValue(0) && c.Expr(0).AsBool())
            {
                RunUiCommand(c, "History");
                return Flow.Normal;
            }
            var items = c.Engine.History.Items;
            var first = Math.Max(0, items.Count - 20);
            for (var i = first; i < items.Count; i++) c.Echo($"{i + 1}: {items[i]}");
            return Flow.Normal;
        });
        Reg("H-", c =>
        {
            if (c.Engine.History.Previous() is { } text) SetCommandLine(c, text);
            return Flow.Normal;
        });
        Reg("H+", c =>
        {
            if (c.Engine.History.Next() is { } text) SetCommandLine(c, text);
            return Flow.Normal;
        });
        Reg("HISTLOAD", c =>
        {
            if (DataFile(c, c.Text(0), anyExtension: false) is not { } path) return Flow.Normal;
            try
            {
                var lines = File.ReadAllLines(path);
                if (!(c.HasValue(1) && c.Expr(1).AsBool())) c.Engine.History.Clear();
                foreach (var line in lines)
                    if (line.Length > 0) c.Engine.History.Add(line);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                c.Error($"cannot read \"{c.Text(0).Trim()}\": {ex.Message}");
            }
            return Flow.Normal;
        });
        Reg("HISTSAVE", c =>
        {
            if (DataFile(c, c.Text(0), anyExtension: false) is not { } path) return Flow.Normal;
            try
            {
                File.WriteAllLines(path, c.Engine.History.Items);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                c.Error($"cannot write \"{c.Text(0).Trim()}\": {ex.Message}");
            }
            return Flow.Normal;
        });
    }

    private static void SetCommandLine(CommandContext c, string text)
    {
        if (c.Ui is { } ui) ui.SetCommandLine(text, false);
        else c.Host.RaiseEvent(ZScriptEvents.CommandLine, text, "0");
    }

    // ================================================================== #AFK

    /// <summary>#AFK [password]: locks the user interface until the password is entered (asked for first when omitted).</summary>
    private static async ValueTask<Flow> Afk(CommandContext c)
    {
        if (RequireUi(c) is not { } ui) return Flow.Normal;
        var password = c.HasValue(0) ? c.Text(0) : null;
        if (password is null)
        {
            var (answered, entered) = await c.Engine.WaitForDialogAsync(ui.PromptAsync("Enter the password that will unlock azMUD", null, password: true));
            if (!answered) return Flow.AbortAll;
            if (string.IsNullOrEmpty(entered)) return Flow.Normal;
            password = entered;
        }
        var (unlocked, _) = await c.Engine.WaitForDialogAsync(Lock(ui, password));
        return unlocked ? Flow.Normal : Flow.AbortAll;
    }

    private static async Task<bool> Lock(IClientUi ui, string password)
    {
        await ui.LockAsync(password);
        return true;
    }

    // ================================================================== windows

    /// <summary>
    /// #MAKEWINDOW name action [options]: OPEN (with <c>key=value|flag</c> options), CLOSE, or REDIRECT (opens the window
    /// if needed; <c>_top</c> / <c>_previous</c> send the output back to the session window).
    /// </summary>
    private static Flow MakeWindow(CommandContext c)
    {
        var name = c.Text(0).Trim();
        var action = c.HasValue(1) ? c.Text(1).Trim().ToLowerInvariant() : "open";
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var optionValue = c.TextValue(2);
        if (optionValue.Kind == ZValueKind.Record)
            foreach (var (key, value) in optionValue.AsRecord()) options[key.ToLowerInvariant()] = value.AsString();
        else
            foreach (var item in ZFormat.ParseList(optionValue.AsString()).Strings)
            {
                var eq = item.IndexOf('=');
                if (item.Trim().Length == 0) continue;
                if (eq < 0) options[item.Trim().ToLowerInvariant()] = "";
                else options[item[..eq].Trim().ToLowerInvariant()] = item[(eq + 1)..].Trim();
            }
        var main = name.Equals("_top", StringComparison.OrdinalIgnoreCase) || name.Equals("_previous", StringComparison.OrdinalIgnoreCase);
        var ui = c.Ui;
        switch (action)
        {
            case "close":
                if (main) break;
                c.Engine.State.Windows.Remove(name);
                if (ui is not null) ui.CloseWindow(name);
                else UiEvent(c, "CloseWindow", name);
                break;
            case "redirect":
                if (!main && !c.Engine.State.Windows.Contains(name)) OpenWindow(c, name, options);
                if (ui is not null) ui.RedirectOutput(main ? null : name);
                else UiEvent(c, "RedirectOutput", main ? "" : name);
                break;
            case "open":
                if (!main) OpenWindow(c, name, options);
                break;
            default:
                c.Error($"unknown action \"{action}\" (use open, close or redirect)");
                break;
        }
        return Flow.Normal;
    }

    private static void OpenWindow(CommandContext c, string name, IReadOnlyDictionary<string, string> options)
    {
        c.Engine.State.Windows.Add(name);
        if (c.Ui is { } ui) ui.OpenWindow(name, options);
        else UiEvent(c, "OpenWindow", [name, .. options.Select(o => o.Value.Length == 0 ? o.Key : $"{o.Key}={o.Value}")]);
    }

    /// <summary>
    /// #EXECWIN name {commands}: another session's window runs the commands as though typed there
    /// (<see cref="IClientUi.ExecuteInWindow"/>); for this session's own named windows the commands run here, with
    /// #ECHO/#SAY/#SHOW/#CLR acting on that window.
    /// </summary>
    private static async ValueTask<Flow> ExecWin(CommandContext c)
    {
        var window = c.Text(0).Trim();
        if (window.Length == 0 || string.Equals(window, c.Engine.State.CurrentWindow(c.Profile), StringComparison.OrdinalIgnoreCase))
            return await c.RunBlockAsync(1);
        if (c.Ui?.ExecuteInWindow(window, c.Stored(1), focus: false) == true) return Flow.Normal;
        var previous = c.Frame.OutputWindow;
        c.Frame.OutputWindow = window;
        try
        {
            return await c.RunBlockAsync(1);
        }
        finally
        {
            c.Frame.OutputWindow = previous;
        }
    }

    /// <summary>
    /// #CAPTURE [number] [window]: copies the last line (inside a trigger: the triggering line) or the last
    /// <c>number</c> lines (-1 = all the lines the host keeps) to a named window, or to the command line when no window
    /// is given (cMUD's command editor).
    /// </summary>
    private static Flow Capture(CommandContext c)
    {
        string window;
        var count = 1;
        if (c.HasValue(1))
        {
            window = c.Text(1).Trim();
            count = (int)c.Expr(0).AsInteger();
        }
        else if (c.HasValue(0) && c.Expr(0) is { IsNumeric: true } n)
        {
            window = "";
            count = (int)n.AsInteger();
        }
        else window = c.HasValue(0) ? c.Text(0).Trim() : "";
        if (count == 0) count = 1;

        var lines = new List<StyledLine>();
        var recent = c.Host.RecentLines;
        var fromHistory = count < 0 ? recent.Count : count - (c.Line is null ? 0 : 1);
        for (var i = Math.Max(0, recent.Count - fromHistory); i < recent.Count; i++) lines.Add(recent[i].Clone());
        if (c.Line is { } current) lines.Add(current.Line.Clone());
        else if (recent.Count == 0 && c.Engine.LastLines.FirstOrDefault() is { } last) lines.Add(DisplayText.ToLine(last));

        if (window.Length == 0)
        {
            SetCommandLine(c, string.Join("\n", lines.Select(l => l.Text)));
            return Flow.Normal;
        }
        foreach (var line in lines) c.Engine.WindowLine(window, line);
        return Flow.Normal;
    }

    /// <summary>#SCROLL pattern [lines] [direction]: shows the lines kept by the host that match the pattern.</summary>
    private static Flow Scroll(CommandContext c)
    {
        var regex = c.Engine.Patterns.CompileZMud(c.Raw(0), caseSensitive: false);
        var limit = c.HasValue(1) ? (int)c.Expr(1).AsInteger() : int.MaxValue;
        if (limit <= 0) limit = int.MaxValue;
        var backwards = c.HasValue(2) && c.Expr(2).AsBool();
        var matches = c.Host.RecentLines.Where(l => regex.IsMatch(l.Text)).ToList();
        if (backwards) matches.Reverse();
        foreach (var line in matches.Take(limit))
        {
            if (c.Frame.OutputWindow is { } w) c.Engine.WindowLine(w, line.Clone());
            else c.Host.Echo(line.Clone());
        }
        return Flow.Normal;
    }

    // ================================================================== debugger

    /// <summary>
    /// #DEBUG [message]: no message toggles the debugger window; 1/0 enable/disable debugger messages; "-" writes a
    /// separator bar; anything else is written to the debugger while it is enabled.
    /// </summary>
    private static Flow Debug(CommandContext c)
    {
        var state = c.Engine.State;
        if (!c.HasValue(0))
        {
            state.DebuggerShown = !state.DebuggerShown;
            if (c.Ui is { } ui) ui.ShowDebugger(null);
            else UiEvent(c, "ShowDebugger", state.DebuggerShown ? "1" : "0");
            return Flow.Normal;
        }
        var text = c.Text(0);
        switch (text.Trim())
        {
            case "1":
                state.DebugEnabled = true;
                return Flow.Normal;
            case "0":
                state.DebugEnabled = false;
                return Flow.Normal;
        }
        c.Engine.DebugMessage(text.Trim() == "-" ? "-" : text);
        return Flow.Normal;
    }
}
