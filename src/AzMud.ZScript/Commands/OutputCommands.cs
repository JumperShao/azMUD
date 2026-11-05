using System.Globalization;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

/// <summary>Displaying, colouring, substituting and gagging text; sending text to the MUD.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterOutput()
    {
        // cMUD's "Display Text Output": #SAY goes to the window that ran the script and #ECHO to the focused window, both
        // into a buffer that "is still triggerable"; #PRINT's text "will not fire triggers".
        Reg("SAY", c =>
        {
            c.Engine.SayText(c.Text(0), c.Frame, focused: false);
            return Flow.Normal;
        });
        RestFrom("SAY", 0);
        Reg("ECHO", c =>
        {
            c.Engine.SayText(c.Text(0), c.Frame, focused: true);
            return Flow.Normal;
        });
        RestFrom("ECHO", 0);
        Reg("PRINT", c => Echo(c));
        RestFrom("PRINT", 0);
        Reg("SAYADD", c =>
        {
            var text = c.Text(0);
            if (c.Line is { } line)
                foreach (var run in DisplayText.ToLine(text, line.Line.Runs.Count > 0 ? line.Line.Runs[^1].Style : null).Runs)
                    line.Line.Append(run.Text, run.Style);
            else c.Echo(text);
            return Flow.Normal;
        });
        RestFrom("SAYADD", 0);
        Reg("FIRE", Fire);
        RestFrom("FIRE", 0);
        Reg("SHOW", c =>
        {
            if (c.Frame.OutputWindow is { } window) c.Engine.WindowLine(window, DisplayText.ToLine(c.Text(0)));
            else c.Host.Show(c.Text(0));
            return Flow.Normal;
        });
        RestFrom("SHOW", 0);
        Reg("MXP", c =>
        {
            var raw = c.Args.Count > 0 ? c.Args[0].Raw : "";
            // cMUD: "The mode is optional - 1 enables secure mode, 0 disables it. If mode isn't specified, secure mode
            // defaults to on." Without secure mode the text is shown as #SHOW shows it (open MXP tags only).
            if (raw.Length > 1 && raw[0] is '0' or '1' && char.IsWhiteSpace(raw[1]))
            {
                var text = c.RenderText(raw[2..].TrimStart());
                if (raw[0] == '0') c.Host.Show(text);
                else c.Host.ShowMxp(text);
            }
            else c.Host.ShowMxp(c.Text(0));
            return Flow.Normal;
        });
        RestFrom("MXP", 0);
        Reg("MESSAGE", c =>
        {
            var raw = c.Args.Count > 0 ? c.Args[0].Raw : "";
            var seconds = "10";
            var text = c.Text(0);
            var space = raw.IndexOf(' ');
            if (space > 0 && int.TryParse(raw[..space], out var s))
            {
                seconds = s.ToString(CultureInfo.InvariantCulture);
                text = c.RenderText(raw[(space + 1)..].TrimStart());
            }
            if (c.Ui is { } ui) ui.ShowMessage(text, TimeSpan.FromSeconds(int.Parse(seconds, CultureInfo.InvariantCulture)));
            else c.Host.RaiseEvent(ZScriptEvents.Message, text, seconds);
            return Flow.Normal;
        });
        RestFrom("MESSAGE", 0);

        Reg("COLOR", c => Colorize(c, whole: true)).Shape = OptionalPatternShape(ParamKind.Color);
        Reg("CW", c => Colorize(c, whole: false)).Shape = OptionalPatternShape(ParamKind.Color);
        Reg("HIGHLIGHT", Highlight);
        Reg("PCOL", PartialColor);
        Reg("SUBSTITUTE", Substitute).Shape = OptionalPatternShape(ParamKind.StringStore);
        Reg("PSUB", PartialSubstitute);
        Reg("GAG", Gag);
        Reg("UNGAG", c =>
        {
            if (c.Line is { } line) line.Gagged = false;
            return Flow.Normal;
        });
        Reg("GAGSPACE", c =>
        {
            // The current line (unless the value is 0), and the blank lines from the MUD that follow it.
            if (c.Line is { } line && !(c.HasValue(0) && !c.Expr(0).AsBool())) line.Gagged = true;
            if (TriggerControl(c) is { } tc) tc.GagBlankLines = true;
            return Flow.Normal;
        });
        // cMUD: #NOINPUT clears the command an #ONINPUT trigger is testing, so nothing is sent; #GAG there only hides
        // the echo (KB 2739).
        Reg("NOINPUT", c =>
        {
            if (c.Line is { } line) line.NoInput = true;
            return Flow.Normal;
        });

        Reg("BEEP", c =>
        {
            var sound = c.HasValue(0) ? (int)c.Expr(0).AsInteger() : 0;
            if (sound == 0) c.Host.PlaySound(null);
            else c.Host.Beep(sound);
            return Flow.Normal;
        });
        Reg("PLAY", c =>
        {
            c.Host.PlaySound(c.Text(0));
            return Flow.Normal;
        });
        Reg("CLR", c =>
        {
            if (c.Frame.OutputWindow is { } window)
            {
                if (c.Ui is { } ui) ui.ClearWindow(window);
                else UiEvent(c, "ClearWindow", window);
            }
            else c.Host.ClearScreen();
            return Flow.Normal;
        });

        Reg("CR", c =>
        {
            c.Engine.SendCommand("", c.Frame);
            return Flow.Normal;
        });
        Reg("SEND", Send);
        RestFrom("SEND", 0);
        foreach (var name in new[] { "SENDRAW", "SENDPROMPT" })
        {
            Reg(name, c =>
            {
                var text = c.Text(0);
                if (c.Frame.Capture is { } capture) capture.Add(text);
                else c.Host.SendRaw(text);
                return Flow.Normal;
            });
            RestFrom(name, 0);
        }

        Reg("WINDOW", c =>
        {
            var window = c.Text(0);
            c.Engine.WindowLine(window, c.Has(1) ? DisplayText.ToLine(c.Text(1)) : null);
            return Flow.Normal;
        });
        RestFrom("WINDOW", 1);
        Reg("INPUT", c =>
        {
            var select = c.HasValue(1) && c.Expr(1).AsBool();
            if (c.Ui is { } ui) ui.SetCommandLine(c.Text(0), select);
            else c.Host.RaiseEvent(ZScriptEvents.CommandLine, c.Text(0), select ? "1" : "0");
            return Flow.Normal;
        });
        Reg("URL", c =>
        {
            if (c.Ui is { } ui) ui.OpenUrl(c.Text(0));
            else c.Host.RaiseEvent(ZScriptEvents.OpenUrl, c.Text(0));
            return Flow.Normal;
        });
        Reg("CMD", c =>
        {
            RunUiCommand(c, c.Text(0));
            return Flow.Normal;
        });

        Reg("STYLE", c =>
        {
            var name = c.Text(0).Trim();
            if (int.TryParse(name, out var system))
            {
                // A system style (0 text, 1 information, 2 command echo, 3 timestamp, 4 URL) is drawn by the UI.
                var definition = StyleDefinition(c.Text(1));
                if (c.Ui is { } ui) ui.SetSystemStyle(system, definition);
                else UiEvent(c, "SetSystemStyle", [name, .. definition.Select(d => d.Value.Length == 0 ? d.Key : $"{d.Key}:{d.Value}")]);
                return Flow.Normal;
            }
            c.Engine.Styles[name] = ParseStyle(c.Text(1));
            return Flow.Normal;
        }, "font:name and size:n are passed to the UI for system styles only; a text run (StyledLine) has no font, so user styles apply colours and attributes");
        Reg("UNSTYLE", c =>
        {
            c.Engine.Styles.Remove(c.Text(0));
            return Flow.Normal;
        });

        Reg("VERSION", c =>
        {
            var v = c.Engine.Options.CompatibleVersion;
            c.Echo($"azMUD zScript engine, compatible with cMUD {v / 100}.{v % 100:D2}");
            return Flow.Normal;
        });
        Reg("GAGLOG", c =>
        {
            if (c.Line is { } line) line.ExcludeFromLog = true;
            return Flow.Normal;
        });
    }

    /// <summary>#CMD name / #MENU command: runs a UI command (<see cref="Core.Scripting.IClientUi.ExecuteCommand"/>).</summary>
    internal static void RunUiCommand(CommandContext c, string command)
    {
        if (c.Ui is { } ui)
        {
            if (!ui.ExecuteCommand(command.Trim())) c.Warn($"unknown command \"{command.Trim()}\"");
        }
        else c.Host.RaiseEvent(ZScriptEvents.UiCommand, command);
    }

    /// <summary>Argument shape for <c>#COLOR [pattern] color</c> style commands.</summary>
    private static ArgShape OptionalPatternShape(ParamKind valueKind) => (tokens, _) =>
        tokens.Count <= 1 ? [.. tokens.Select(_ => valueKind)] : [ParamKind.Pattern, .. tokens.Skip(1).Select(_ => valueKind)];

    private static Flow Echo(CommandContext c)
    {
        c.Echo(c.Text(0));
        return Flow.Normal;
    }

    /// <summary>Creates a trigger for the pattern form of #COLOR/#CW/#GAG/#SUB/#HIGHLIGHT.</summary>
    private static void CreateTrigger(CommandContext c, string pattern, string script)
    {
        var cls = TargetClass(c, null);
        var t = cls.Children.OfType<Trigger>().FirstOrDefault(x => x.Name.Length == 0 && x.Pattern == pattern) ?? cls.Add(new Trigger());
        t.Pattern = pattern;
        t.Script = script;
        c.Engine.LastTrigger = t;
        c.Engine.OnSettingsChanged(t);
    }

    private static string Braced(string s) => "{" + s + "}";

    private static ColorSpec? ParseColor(CommandContext c, string spec) =>
        Colors.TryParse(spec, out var result, name => c.Engine.Styles.TryGetValue(name, out var st) ? st : null) ? result : null;

    private static Flow Colorize(CommandContext c, bool whole)
    {
        if (c.Count >= 2)
        {
            CreateTrigger(c, c.Raw(0), $"#CW {Braced(c.Raw(1))}");
            return Flow.Normal;
        }
        // #CW colours what a trigger matched: outside a trigger there is nothing.
        if (c.Line is null && !whole) return Flow.Normal;
        if (ParseColor(c, c.Text(0)) is not { } spec)
        {
            c.Warn($"unknown color \"{c.Text(0)}\"");
            return Flow.Normal;
        }
        if (c.Line is not { } line)
        {
            // cMUD: without a pattern, #COLOR "changes the color of the last line received from the MUD".
            EditLastReceived(c, l => l.Restyle(0, l.Length, spec.Apply));
            return Flow.Normal;
        }
        if (whole) line.Line.Restyle(0, line.Line.Length, spec.Apply);
        else line.Line.Restyle(line.MatchStart, line.MatchLength, spec.Apply);
        return Flow.Normal;
    }

    /// <summary>
    /// The last line received from the MUD that is on the screen (<see cref="Core.Scripting.IClientHost.RecentLines"/>,
    /// local text skipped), as lines back from the newest (1 = the newest), or null when there is none.
    /// </summary>
    private static (int Back, StyledLine Line)? LastReceived(CommandContext c)
    {
        var recent = c.Host.RecentLines;
        for (var back = 1; back <= recent.Count; back++)
            if (!recent[^back].IsLocal) return (back, recent[^back]);
        return null;
    }

    /// <summary>Edits the last line received from the MUD, already shown (outside a trigger), through <see cref="Core.Scripting.IClientUi.ReplaceLine"/>.</summary>
    private static void EditLastReceived(CommandContext c, Action<StyledLine> edit)
    {
        if (LastReceived(c) is not var (back, shown)) return;
        var copy = shown.Clone();
        edit(copy);
        c.Ui?.ReplaceLine(back, copy);
    }

    private static Flow Highlight(CommandContext c)
    {
        if (c.Count >= 1)
        {
            CreateTrigger(c, c.Raw(0), "#HIGHLIGHT");
            return Flow.Normal;
        }
        c.Line?.Line.Restyle(0, c.Line.Line.Length, s => s with
        {
            Attributes = s.Attributes | TextAttributes.Bold,
            Foreground = Array.IndexOf(Colors.Dos, s.Foreground) is var i and >= 0 and < 8 ? Colors.Dos[i + 8] : s.Foreground,
        });
        return Flow.Normal;
    }

    /// <summary>Numbers from the position arguments (<c>%x1</c> expands to "start end").</summary>
    private static List<int> Positions(CommandContext c, int from)
    {
        var numbers = new List<int>();
        for (var i = from; i < c.Count; i++)
            foreach (var part in c.Text(i).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(part, out var n)) numbers.Add(n);
        return numbers;
    }

    /// <summary>Converts 1-based inclusive X positions to a (start, length) range of the line.</summary>
    private static (int Start, int Length) Span(List<int> pos, int lineLength)
    {
        var start = pos.Count > 0 ? Math.Max(0, pos[0] - 1) : 0;
        var end = pos.Count > 1 ? Math.Min(lineLength, pos[1]) : lineLength;
        return (Math.Min(start, lineLength), Math.Max(0, end - start));
    }

    private static Flow PartialColor(CommandContext c)
    {
        if (ParseColor(c, c.Text(0)) is not { } spec)
        {
            c.Warn($"unknown color \"{c.Text(0)}\"");
            return Flow.Normal;
        }
        var pos = Positions(c, 1);
        EditLines(c, pos, line =>
        {
            var (start, length) = Span(pos, line.Length);
            line.Restyle(start, length, spec.Apply);
        });
        return Flow.Normal;
    }

    /// <summary>
    /// Applies an edit to the lines YStart..YEnd (positions 3 and 4 of <paramref name="pos"/>; relative to the current
    /// line: 0 = the current line, 1 = the previous one...). The triggering line is edited in place; lines already
    /// shown are edited in <see cref="Core.Scripting.IClientHost.RecentLines"/> copies and replaced through
    /// <see cref="Core.Scripting.IClientUi.ReplaceLine"/>. Outside a trigger the current line is the last line shown.
    /// </summary>
    private static void EditLines(CommandContext c, List<int> pos, Action<StyledLine> edit)
    {
        var yStart = pos.Count > 2 ? Math.Max(0, pos[2]) : 0;
        var yEnd = pos.Count > 3 ? Math.Max(0, pos[3]) : yStart;
        if (yEnd < yStart) (yStart, yEnd) = (yEnd, yStart);
        var recent = c.Host.RecentLines;
        for (var y = yStart; y <= yEnd; y++)
        {
            if (y == 0 && c.Line is { } current)
            {
                edit(current.Line);
                continue;
            }
            var back = c.Line is null ? y + 1 : y;
            if (back < 1 || back > recent.Count) continue;
            var copy = recent[^back].Clone();
            edit(copy);
            if (c.Ui is { } ui) ui.ReplaceLine(back, copy);
        }
    }

    private static Flow Substitute(CommandContext c)
    {
        if (c.Count >= 2)
        {
            CreateTrigger(c, c.Raw(0), $"#SUB {Braced(c.Raw(1))}");
            return Flow.Normal;
        }
        if (c.Line is not { } line) return Flow.Normal;
        // cMUD: "Substituted strings are not processed by further triggers" (the line context remembers the line as it was).
        line.MatchLength = ReplaceRange(line.Line, line.MatchStart, line.MatchLength, c.Text(0), line);
        return Flow.Normal;
    }

    private static Flow PartialSubstitute(CommandContext c)
    {
        var pos = Positions(c, 1);
        var text = c.Text(0);
        EditLines(c, pos, line =>
        {
            var (start, length) = Span(pos, line.Length);
            ReplaceRange(line, start, length, text, ReferenceEquals(line, c.Line?.Line) ? c.Line : null);
        });
        return Flow.Normal;
    }

    /// <summary>
    /// Replaces part of a line with text that may contain ANSI codes and MXP tags; returns the length of the new text.
    /// <paramref name="trigger"/>, the line's trigger context, records the substitution (<see cref="Core.Scripting.LineContext.RecordSubstitution"/>).
    /// </summary>
    internal static int ReplaceRange(StyledLine line, int start, int length, string text, Core.Scripting.LineContext? trigger = null)
    {
        var baseStyle = line.StyleAt(start);
        var replacement = DisplayText.ToLine(text, baseStyle);
        start = Math.Clamp(start, 0, line.Length);
        trigger?.RecordSubstitution(start, Math.Clamp(start + Math.Max(0, length), 0, line.Length) - start, replacement.Text.Length);
        line.Replace(start, length, replacement.Text, baseStyle);
        var pos = start;
        foreach (var run in replacement.Runs)
        {
            var style = run.Style;
            line.Restyle(pos, run.Text.Length, _ => style);
            pos += run.Text.Length;
        }
        return replacement.Text.Length;
    }

    /// <summary>
    /// #GAG [pattern|number]: gags the current line (outside a trigger, removes the last line received from the MUD); a
    /// number n &gt; 1 also gags the next n-1 lines from the MUD, and -n removes the n lines shown before the current one
    /// (<see cref="Core.Scripting.IClientUi.RemoveLines"/>).
    /// </summary>
    private static Flow Gag(CommandContext c)
    {
        var count = 1;
        if (c.Count >= 1)
        {
            var raw = c.Raw(0).Trim();
            if (!int.TryParse(raw, out _) && !raw.StartsWith('@') && !raw.StartsWith('%') && !raw.StartsWith('('))
            {
                CreateTrigger(c, c.Raw(0), "#GAG");
                return Flow.Normal;
            }
            count = (int)c.Expr(0).AsInteger();
        }
        if (count < 0)
        {
            if (c.Ui is { } ui) ui.RemoveLines(-count);
            else UiEvent(c, "RemoveLines", (-count).ToString(CultureInfo.InvariantCulture));
            return Flow.Normal;
        }
        if (c.Line is { } line) line.Gagged = true;
        else if (LastReceived(c) is var (back, _))
        {
            // cMUD: "If the pattern is omitted, this command deleted the last line received from the MUD."
            if (c.Ui is { } ui) ui.RemoveLine(back);
            else UiEvent(c, "RemoveLine", back.ToString(CultureInfo.InvariantCulture));
        }
        if (count > 1 && TriggerControl(c) is { } tc) tc.GagNextLines = Math.Max(tc.GagNextLines, count - 1);
        return Flow.Normal;
    }

    private static Flow Send(CommandContext c)
    {
        string? text = null;
        if (c.Frame.Capture is null && c.Count > 0)
        {
            // The parser joins #SEND's arguments into one text; #SEND filename prefix suffix splits them again. A single
            // argument is expanded once (it is sent if it is not a file); with more, the first is expanded to check for a
            // file only when that has no side effects (no function call).
            var raw = c.Args[0].Raw;
            var tokens = Lexer.TokenizeArgs(raw, 0, raw.Length, SyntaxChars.Default, new DiagnosticBag(raw));

            string Part(int i)
            {
                var t = tokens[i];
                var content = raw[t.ContentStart..t.ContentEnd];
                return t.Form == ArgForm.Quoted
                    ? ScriptParser.DecodeQuoted(content, 0, content.Length)
                    : c.Ev.Render(c.Engine.GetTemplate(t.Form == ArgForm.Brace ? content : raw[t.Start..t.End]), c.Frame);
            }

            string? file = tokens.Count <= 1 ? text = c.Text(0)
                : tokens.Count <= 3 && !raw[tokens[0].Start..tokens[0].End].Contains('(') ? Part(0)
                : null;
            file = file?.Trim();
            try
            {
                if (file is { Length: > 0 } && file.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0 && (tokens.Count > 1 || !file.Contains(' '))
                    && c.Engine.Files.ResolvePath(file) is { } path && File.Exists(path))
                {
                    // "Each line of the file is prefixed by the prefix string before being sent and the suffix is appended".
                    var prefix = tokens.Count > 1 ? Part(1) : "";
                    var suffix = tokens.Count > 2 ? Part(2) : "";
                    foreach (var line in File.ReadLines(path)) c.Engine.SendCommand(prefix + line + suffix, c.Frame);
                    return Flow.Normal;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                c.Error(ex.Message);
                return Flow.Normal;
            }
        }
        c.Engine.SendCommand(text ?? c.Text(0), c.Frame);
        return Flow.Normal;
    }

    /// <summary>
    /// #FIRE text: runs the text through the enabled line triggers without displaying it. As cMUD's help says, what the
    /// triggers do to the line (#COLOR, #SUB, #CW, #GAG...) "will effect the current text on the screen rather than the
    /// text processed by the trigger": in a trigger, the line that fired it; otherwise the last line received from the
    /// MUD (replaced through <see cref="Core.Scripting.IClientUi.ReplaceLine"/>). Text the triggers #SAY is shown after
    /// it. As the host does, <c>&amp;var</c> captures are assigned before a trigger's script runs.
    /// </summary>
    private static Flow Fire(CommandContext c)
    {
        var text = c.Text(0);
        var outer = c.Line;
        var shown = outer is null ? LastReceived(c) : null;
        var screen = outer?.Line ?? shown?.Line.Clone() ?? new StyledLine();
        var line = new Core.Scripting.LineContext(screen, new StyledLine(text));
        RunFired(c, line, text);
        if (outer is not null)
        {
            if (line.Gagged) outer.Gagged = true;
            if (line.ExcludeFromLog) outer.ExcludeFromLog = true;
            outer.InsertAfter.AddRange(line.InsertAfter);
            return Flow.Normal;
        }
        if (shown is var (back, original))
        {
            if (line.Gagged)
            {
                if (c.Ui is { } ui) ui.RemoveLine(back);
            }
            else if (!SameLine(original, screen)) c.Ui?.ReplaceLine(back, screen);
        }
        foreach (var extra in line.InsertAfter) c.Host.Say(extra);
        return Flow.Normal;
    }

    private static bool SameLine(StyledLine a, StyledLine b)
    {
        if (a.Text != b.Text || a.Runs.Count != b.Runs.Count) return false;
        for (var i = 0; i < a.Runs.Count; i++)
            if (a.Runs[i].Text != b.Runs[i].Text || a.Runs[i].Style != b.Runs[i].Style) return false;
        return true;
    }

    private static void RunFired(CommandContext c, Core.Scripting.LineContext line, string text)
    {
        // The host's trigger processor also advances multi-state triggers.
        if (c.Host.TriggerControl?.ProcessLine(line) == true) return;
        foreach (var t in c.Profile.Active<Trigger>().ToList())
        {
            if (line.StopProcessing) break;
            var flags = t.Flags;
            if ((flags & (TriggerFlags.OnLine | TriggerFlags.OnPrompt | TriggerFlags.OnInput)) == 0) flags |= TriggerFlags.OnLine;
            if ((flags & TriggerFlags.OnLine) == 0 || t.TriggerType != TriggerConditionType.Pattern || t.Pattern.Length == 0) continue;
            Core.Scripting.CompiledPattern compiled;
            System.Text.RegularExpressions.Match m;
            try
            {
                compiled = t.Has(TriggerFlags.Verbatim)
                    ? new Core.Scripting.CompiledPattern(new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(t.Pattern),
                        t.Has(TriggerFlags.CaseSensitive) ? System.Text.RegularExpressions.RegexOptions.None : System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    : c.Engine.CompilePattern(t.Pattern, t.PatternType, t.Has(TriggerFlags.CaseSensitive));
                m = compiled.Regex.Match(text);
            }
            catch (ArgumentException)
            {
                continue;
            }
            if (!m.Success) continue;
            line.MatchStart = m.Index;
            line.MatchLength = m.Length;
            var args = new List<string>();
            var spans = new List<Core.Scripting.MatchSpan>();
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (System.Text.RegularExpressions.Group g in m.Groups)
            {
                if (int.TryParse(g.Name, out var n))
                {
                    while (args.Count <= n) args.Add("");
                    while (spans.Count <= n) spans.Add(Core.Scripting.MatchSpan.None);
                    args[n] = g.Success ? g.Value : "";
                    if (g.Success) spans[n] = new Core.Scripting.MatchSpan(g.Index, g.Length);
                }
                else if (compiled.VariableCaptures.TryGetValue(g.Name, out var path))
                {
                    if (g.Success) c.Engine.AssignCapture(path, g.Value, t.Parent);
                }
                else named[g.Name] = g.Success ? g.Value : "";
            }
            line.GroupSpans = spans;
            if (t.Script.Length > 0) c.Host.RunScript(t.Script, t.Language, new Core.Scripting.ScriptContext { Args = args, Named = named, Line = line, Source = t });
            if (t.Has(TriggerFlags.StopFurther)) break;
        }
    }

    /// <summary>A #STYLE definition as key/value pairs (flags have the value "1").</summary>
    private static Dictionary<string, string> StyleDefinition(string definition)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in definition.Split(','))
        {
            var part = raw.Trim();
            if (part.Length == 0) continue;
            var colon = part.IndexOf(':');
            var key = (colon > 0 ? part[..colon] : part).Trim().ToLowerInvariant();
            if (key == "underline") key = "underlined";
            result[key] = colon > 0 ? part[(colon + 1)..].Trim() : "1";
        }
        return result;
    }

    /// <summary>Parses a #STYLE definition: <c>fore:white,back:blue,italic,bold,underlined,eolfilled</c> (font and size are for system styles only).</summary>
    private static ColorSpec ParseStyle(string definition)
    {
        RgbColor? fg = null, bg = null;
        var attrs = TextAttributes.None;
        foreach (var raw in definition.Split(','))
        {
            var part = raw.Trim();
            var colon = part.IndexOf(':');
            var key = (colon > 0 ? part[..colon] : part).Trim().ToLowerInvariant();
            var value = colon > 0 ? part[(colon + 1)..].Trim() : "";
            switch (key)
            {
                case "fore" or "back":
                    RgbColor? color = null;
                    if (Colors.TryParseHex(value, out var hex)) color = hex;
                    else if (Colors.TryGetHtml(value, out var html)) color = html;
                    else if (long.TryParse(value, out var bgr)) color = Colors.FromBgr(bgr);
                    if (key == "fore") fg = color ?? fg;
                    else bg = color ?? bg;
                    break;
                case "bold": attrs |= TextAttributes.Bold; break;
                case "italic": attrs |= TextAttributes.Italic; break;
                case "underline" or "underlined": attrs |= TextAttributes.Underline; break;
                case "eolfilled": attrs |= TextAttributes.EolFilled; break;
            }
        }
        return new ColorSpec(fg, bg, attrs, false);
    }

    private static Flow Help(CommandContext c)
    {
        if (c.Ui?.ShowHelp(c.Count == 0 ? null : c.Raw(0).Trim()) == true) return Flow.Normal;
        if (c.Count == 0)
        {
            c.Echo("zScript help: type #HELP <command> for its syntax. The full reference is at https://peter-dolkens.github.io/azMUD/reference/ .");
            return Flow.Normal;
        }
        var word = c.Raw(0).TrimStart('#');
        if (CommandTable.Resolve(word) is { } cmd)
        {
            var parameters = string.Join(' ', cmd.Parameters.Select(p => p.Optional ? $"[{p.Kind}]" : p.Kind.ToString()));
            c.Echo($"#{cmd.Name} (#{cmd.MinAbbrev}) {parameters}{(cmd.IsImplemented ? "" : cmd.Status == ImplementationStatus.NotApplicable ? " - not supported on this platform: " + cmd.Note : " - not implemented yet")}");
        }
        else if (Functions.FunctionTable.Find(word.TrimStart('%')) is { } f)
            c.Echo($"%{f.Name}({string.Join(", ", f.Parameters.Select(p => p.Optional ? $"[{p.Kind}]" : p.Kind.ToString()))})");
        else c.Echo($"No help for \"{word}\".");
        return Flow.Normal;
    }
}
