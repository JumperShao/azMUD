using System.Globalization;
using System.Text;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.Core.Text;
using AMud.ZScript.Commands;
using AMud.ZScript.Runtime;

namespace AMud.ZScript.Functions;

/// <summary>
/// Functions about the user interface and the session: windows, buttons, the clipboard, the application icon,
/// packages, preferences, globals, screen lines, colour syntax and MCP.
/// </summary>
internal static partial class FunctionRegistrations
{
    private static void RegisterUi()
    {
        F("window", c => B(c.Engine.IsOpenWindow(c.Text(0).Trim(), exact: false)));
        F("line", c => ScreenLine(c, (int)c.Int(0)));
        F("autohide", c =>
        {
            var window = c.Text(0).Trim();
            int? newState = c.Has(1) ? (int)c.Int(1) : null;
            var state = c.Engine.State;
            if (c.Engine.Host?.Ui is { } ui && ui.AutoHide(window, newState) is { } reported)
            {
                if (newState is { } n && n >= 0) state.AutoHide[window] = n;
                return reported;
            }
            if (newState is { } set && set >= 0) state.AutoHide[window] = set;
            return state.AutoHide.GetValueOrDefault(window, 1);
        });
        F("iconstate", c =>
        {
            var state = c.Engine.State;
            if (c.Has(0))
            {
                state.IconState = (int)c.Int(0);
                if (c.Engine.Host?.Ui is { } ui) ui.SetIconState(state.IconState);
                else c.Engine.Host?.RaiseEvent(ZScriptEvents.Ui, "SetIconState", state.IconState.ToString(CultureInfo.InvariantCulture));
            }
            return state.IconState;
        });
        F("clip", c =>
        {
            if (c.Engine.Host?.Ui is not { } ui)
            {
                c.Engine.WarnOnce("func:clip:ui", "%clip needs a user interface (the host has no IClientUi)");
                return c.Has(0) ? c.Text(0) : "";
            }
            if (c.Count > 0)
            {
                ui.ClipboardText = c.Text(0);
                return c.Text(0);
            }
            return ui.ClipboardText ?? "";
        });
        F("btncol", ButtonColor);
        F("btnimage", c =>
        {
            if (FindButton(c, c.Text(0)) is not { } button) return ZValue.Empty;
            var previous = button.GetExtension("button.image") ?? "";
            if (c.Count > 1)
            {
                var file = c.Text(1);
                button.SetExtension("button.image", file.Length == 0 ? null : file);
                c.Engine.OnSettingsChanged(button);
                return file;
            }
            return previous;
        });
        F("packages", c =>
        {
            string? window = c.Has(0) ? c.Text(0).Trim() : null;
            var ui = c.Engine.Host?.Ui;
            if (c.Count > 1)
            {
                var list = c.Value(1).AsList().Strings.Where(p => p.Length > 0).ToList();
                if (ui?.SetPackages(window, list) != true) c.Engine.WarnOnce("func:packages", "%packages: the user interface cannot change the enabled packages");
            }
            var packages = ui?.GetPackages(window);
            if (packages is null)
            {
                // Without a UI: the modules of this profile stand for its packages.
                packages = c.Engine.Profile.Root.Children.OfType<ClassFolder>()
                    .Where(m => m.ObjectType == ClassObjectType.Module && m.Enabled).Select(m => m.Name).ToList();
            }
            return ZValue.FromList(new ZList(packages));
        });
        F("colorsyntax", ColorSyntax);
        F("mcp", c =>
        {
            var data = c.Engine.Host?.McpData;
            if (data is null || !data.TryGetValue(c.Text(0).Trim(), out var message)) return ZValue.FromRecord(new ZRecord());
            var record = new ZRecord();
            foreach (var (key, value) in message) record[key] = value;
            return ZValue.FromRecord(record);
        });
        F("expand", Expand);
        F("pref", Preference);
        F("getglobal", c => GlobalStore.For(c.Engine.Options.GlobalsFile).Get(c.Text(0)) ?? "");
        F("setglobal", c =>
        {
            GlobalStore.For(c.Engine.Options.GlobalsFile).Set(c.Text(0), c.Text(1));
            return c.Text(1);
        });

        NotApplicable("handle", "native window handles (HWND) only exist on Windows; zMUD plugins used them and aMUD has no plugin API");
        NotApplicable("mss", "the Microsoft Script Control (VBScript, JScript) is a Windows-only ActiveX component; use #LUA or zScript");
        NotApplicable("gsl", "GSL is Simutronics' retired proprietary protocol (current Simutronics games use their XML protocol); it is not documented, so no client can decode it");
    }

    /// <summary>
    /// %line(n): a line of the screen: 0 the current line (the triggering line, else the last line shown), 1 the one
    /// before, and so on (<see cref="IClientHost.RecentLines"/>; the engine's own line history when the host keeps none).
    /// </summary>
    private static ZValue ScreenLine(FunctionContext c, int n)
    {
        if (n < 0) return "";
        if (n == 0 && c.Frame.Line is { } line) return line.Line.Text;
        var recent = c.Engine.Host?.RecentLines ?? [];
        if (recent.Count > 0)
        {
            var back = c.Frame.Line is null ? n + 1 : n;
            return back >= 1 && back <= recent.Count ? recent[^back].Text : "";
        }
        var history = c.Engine.LastLines;
        return n < history.Count ? history[n] : "";
    }

    /// <summary>
    /// %btncol(button[, color1[, color2]]): with one colour the background is set, with two the text and background.
    /// Returns the button's colour attribute (text + 16 × background, as %color). The colours are the
    /// <c>button.textColor</c> and <c>button.color</c> extensions the button bar draws.
    /// </summary>
    private static ZValue ButtonColor(FunctionContext c)
    {
        if (FindButton(c, c.Text(0)) is not { } button) return ZValue.Null;
        if (c.Count == 2)
        {
            var value = c.Value(1);
            if (value.IsNumeric && value.AsInteger() > 15)
            {
                // A full attribute (%color(green)+%color(hi)+%color(0,blue)): text and background.
                var attribute = value.AsInteger();
                button.SetExtension("button.textColor", (attribute & 15).ToString(CultureInfo.InvariantCulture));
                button.SetExtension("button.color", ((attribute >> 4) & 15).ToString(CultureInfo.InvariantCulture));
            }
            else button.SetExtension("button.color", value.AsString());
            c.Engine.OnSettingsChanged(button);
        }
        else if (c.Count >= 3)
        {
            button.SetExtension("button.textColor", c.Text(1));
            button.SetExtension("button.color", c.Text(2));
            c.Engine.OnSettingsChanged(button);
        }
        var text = ColorIndex(button.GetExtension("button.textColor"), 0);
        var back = ColorIndex(button.GetExtension("button.color"), 7);
        return text + 16 * back;
    }

    private static int ColorIndex(string? spec, int fallback)
    {
        if (string.IsNullOrWhiteSpace(spec)) return fallback;
        if (int.TryParse(spec.Trim(), out var n)) return Math.Clamp(n, 0, 15);
        return Colors.TryGetDosIndex(spec, out var index) ? index : fallback;
    }

    /// <summary>
    /// %expand(s[, level]): 0 or omitted expands until nothing is left to expand; N expands N times; -1 and -3 expand
    /// only zMUD's <c>&lt;...&gt;</c> (and for -1 also <c>[...]</c>) syntax; -2 expands as a trigger pattern (once).
    /// </summary>
    private static ZValue Expand(FunctionContext c)
    {
        var text = c.Raw(0);
        var level = c.Has(1) ? (int)c.Int(1) : 0;
        string Once(string s) => c.Evaluator.Render(c.Engine.GetTemplate(s), c.Frame);
        switch (level)
        {
            case -1:
                return ExpandBrackets(c, text, angle: true, square: true);
            case -3:
                return ExpandBrackets(c, text, angle: true, square: false);
            case -2:
                return Once(text);
            case > 0:
                for (var i = 0; i < level; i++) text = Once(text);
                return text;
            default:
                for (var i = 0; i < 32; i++)
                {
                    var next = Once(text);
                    if (next == text) break;
                    text = next;
                }
                return text;
        }
    }

    /// <summary>The matching close bracket (nesting counted), or -1.</summary>
    private static int FindClose(string s, int open, char openChar, char closeChar)
    {
        var depth = 0;
        for (var i = open; i < s.Length; i++)
        {
            if (s[i] == '~') { i++; continue; }
            if (s[i] == openChar) depth++;
            else if (s[i] == closeChar && --depth == 0) return i;
        }
        return -1;
    }

    /// <summary>zMUD's <c>&lt;text&gt;</c> (expanded) and <c>[expression]</c> (evaluated) syntax.</summary>
    private static string ExpandBrackets(FunctionContext c, string text, bool angle, bool square)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            var close = ch == '<' && angle ? '>' : ch == '[' && square ? ']' : '\0';
            if (close != '\0')
            {
                var end = FindClose(text, i, ch, close);
                if (end > i)
                {
                    var inner = text[(i + 1)..end];
                    sb.Append(ch == '<'
                        ? c.Evaluator.Render(c.Engine.GetTemplate(inner), c.Frame)
                        : c.Engine.GetExpression(inner) is { } e ? c.Evaluator.Eval(e, c.Frame).AsString() : inner);
                    i = end;
                    continue;
                }
            }
            sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>
    /// %colorsyntax(s): converts ANSI colours in <paramref name="c"/>'s text to the MUD's colour-code syntax. The codes
    /// are the <c>colstxFore0..15</c>/<c>colstxBack0..7</c> preferences, else the profile's MUD colour codes
    /// (<see cref="Profile.ColorCodes"/>); the commands are the <c>colsyxFore</c> (F = the code), <c>colsyxBack</c>
    /// (B = the code) and <c>colsyxReset</c> preferences, else the colour-code escape character followed by the code.
    /// </summary>
    private static ZValue ColorSyntax(FunctionContext c)
    {
        var profile = c.Engine.Profile;
        string? Pref(string id) => profile.Options.GetValueOrDefault("pref." + id) is { Length: > 0 } v ? v : null;
        var codes = profile.ColorCodes;
        var escape = codes.EscapeChar?.ToString() ?? "@";
        var foreCommand = Pref("colsyxFore") ?? escape + "F";
        var backCommand = Pref("colsyxBack");
        var reset = Pref("colsyxReset");
        string? ForeCode(int dos) => Pref("colstxFore" + dos) ?? (dos >= 1 && dos <= codes.EffectiveCodes.Count ? codes.EffectiveCodes[dos - 1] : null);
        string? BackCode(int dos) => Pref("colstxBack" + dos);

        var line = DisplayText.ToLine(c.Text(0));
        var sb = new StringBuilder();
        TextStyle? previous = null;
        foreach (var run in line.Runs)
        {
            var style = run.Style;
            if (previous is null || style.Foreground != previous.Value.Foreground || style.Background != previous.Value.Background)
            {
                if (style.Foreground.IsDefault && style.Background.IsDefault)
                {
                    if (previous is not null && reset is not null) sb.Append(reset);
                }
                else
                {
                    var fg = Array.IndexOf(Colors.Dos, style.Foreground);
                    if (fg >= 0 && (style.Attributes & TextAttributes.Bold) != 0 && fg < 8) fg += 8;
                    if (fg >= 0 && ForeCode(fg) is { } fc) sb.Append(Substitute(foreCommand, 'F', fc));
                    var bg = Array.IndexOf(Colors.Dos, style.Background);
                    if (bg >= 0 && backCommand is not null && BackCode(bg) is { } bc) sb.Append(Substitute(backCommand, 'B', bc));
                }
            }
            sb.Append(run.Text);
            previous = style;
        }
        return sb.ToString();
    }

    /// <summary>Replaces the last <paramref name="placeholder"/> of a colour command with the code.</summary>
    private static string Substitute(string command, char placeholder, string code)
    {
        var at = command.LastIndexOf(placeholder);
        return at < 0 ? command + code : command[..at] + code + command[(at + 1)..];
    }

    /// <summary>
    /// %pref(id[, value]): the UI's preferences come first (<see cref="IClientUi.Preference"/>: the application's
    /// preferences registry, which stores, applies and re-applies them). An id the UI does not know is one the engine
    /// may own (special characters, tick timer, history size, word wrap, parsing), else it is only kept in the profile
    /// options as <c>pref.id</c>, so it reads back. Returns the previous value.
    /// </summary>
    private static ZValue Preference(FunctionContext c)
    {
        var id = c.Text(0).Trim();
        var e = c.Engine;
        var options = e.Profile.Options;
        var key = "pref." + id;
        string? newValue = c.Count > 1 ? c.Text(1) : null;
        if (e.Host?.Ui?.Preference(id, newValue) is { } uiPrevious) return uiPrevious;
        var previous = EnginePreference(e, id, newValue) ?? options.GetValueOrDefault(key) ?? "";
        if (newValue is not null) options[key] = newValue;
        return previous;
    }

    /// <summary>Reads (and optionally sets) a preference implemented by the engine; null if it is not one of those.</summary>
    private static string? EnginePreference(ZScriptEngine e, string id, string? value)
    {
        var syntax = e.Profile.Syntax;
        char? Char() => string.IsNullOrEmpty(value) ? null : value[0];
        string Bool(bool b) => b ? "1" : "0";
        bool IsTrue() => value is not null && (value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase) || value.Equals("yes", StringComparison.OrdinalIgnoreCase));
        string? previous;
        switch (id.ToLowerInvariant())
        {
            case "icomchar": previous = syntax.CommandChar.ToString(); if (Char() is { } a) syntax.CommandChar = a; return previous;
            case "isepchar": previous = syntax.SeparatorChar.ToString(); if (Char() is { } b) syntax.SeparatorChar = b; return previous;
            case "ivarchar": previous = syntax.VariableChar.ToString(); if (Char() is { } v) syntax.VariableChar = v; return previous;
            case "iparamchar": previous = syntax.ParamChar.ToString(); if (Char() is { } p) syntax.ParamChar = syntax.FunctionChar = p; return previous;
            case "imovechar": previous = syntax.SpeedwalkChar.ToString(); if (Char() is { } m) syntax.SpeedwalkChar = m; return previous;
            case "iquotechar": previous = syntax.EscapeChar.ToString(); if (Char() is { } q) syntax.EscapeChar = syntax.VerbatimChar = q; return previous;
            case "ihistchar": previous = e.HistoryChar.ToString(); if (Char() is { } h) e.HistoryChar = h; return previous;
            case "ifocuschar": previous = e.FocusChar.ToString(); if (Char() is { } f) e.FocusChar = f; return previous;
            case "imapdirchar": previous = e.MapDirChar.ToString(); if (Char() is { } d) e.MapDirChar = d; return previous;
            case "historynum":
                previous = e.History.Capacity.ToString(CultureInfo.InvariantCulture);
                if (int.TryParse(value, out var n) && n > 0) e.History.Capacity = n;
                return previous;
            case "doparse":
                previous = Bool(e.ParsingEnabled);
                if (value is not null) e.ParsingEnabled = IsTrue();
                return previous;
            case "zmudcompat":
                // Per profile (Profile.Options, like every preference); the engine reads it when it parses scripts.
                previous = Bool(ZScriptEngine.IsZMudCompatible(e.Profile));
                if (value is not null) e.Profile.Options[ZScriptEngine.ZMudCompatOption] = IsTrue() || value.Trim() is "-1" ? "1" : "0";
                return previous;
            case "tickon":
                previous = Bool(e.Ticks.Running);
                if (value is not null)
                {
                    if (IsTrue()) e.Ticks.Start();
                    else e.Ticks.Stop();
                }
                return previous;
            case "ticktime":
                previous = ((int)e.Ticks.Interval.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds >= 1)
                {
                    if (e.Ticks.Running) e.Ticks.SetInterval(TimeSpan.FromSeconds(seconds));
                    else e.Ticks.Interval = TimeSpan.FromSeconds(seconds);
                }
                return previous;
            case "tickmargin":
                previous = ((int)e.Ticks.Margin.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                if (int.TryParse(value, out var margin) && margin >= 1) e.Ticks.Margin = TimeSpan.FromSeconds(margin);
                return previous;
            case "tickcommand":
                previous = e.Ticks.WarningCommand ?? "";
                if (value is not null) e.Ticks.WarningCommand = value;
                return previous;
            case "tickmess":
                previous = Bool(e.Ticks.ShowMessage);
                if (value is not null) e.Ticks.ShowMessage = IsTrue();
                return previous;
            case "wordwrap" or "autowrap":
                previous = Bool(e.State.WordWrap);
                if (value is not null)
                {
                    e.State.WordWrap = IsTrue();
                    e.Host?.Ui?.SetWordWrap(e.State.WordWrap, e.State.WrapColumn);
                }
                return previous;
            case "wrapcol":
                previous = e.State.WrapColumn.ToString(CultureInfo.InvariantCulture);
                if (int.TryParse(value, out var col) && col >= 0)
                {
                    e.State.WrapColumn = col;
                    e.Host?.Ui?.SetWordWrap(e.State.WordWrap, col);
                }
                return previous;
        }
        return null;
    }
}
