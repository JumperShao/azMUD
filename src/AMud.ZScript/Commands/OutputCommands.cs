using System.Globalization;
using AMud.Core.Model;
using AMud.Core.Text;
using AMud.ZScript.Runtime;
using AMud.ZScript.Syntax;

namespace AMud.ZScript.Commands;

/// <summary>Displaying, colouring, substituting and gagging text; sending text to the MUD.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterOutput()
    {
        foreach (var name in new[] { "ECHO", "SAY", "PRINT" })
        {
            Reg(name, c => Echo(c));
            RestFrom(name, 0);
        }
        Reg("ECHOPROMPT", c => Echo(c), "shown as a complete line (no partial-line output in IClientHost)");
        Reg("SAYPROMPT", c => Echo(c), "shown as a complete line (no partial-line output in IClientHost)");
        RestFrom("ECHOPROMPT", 0);
        RestFrom("SAYPROMPT", 0);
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
        Reg("FIRE", Fire, "single-state pattern triggers are matched by the engine; multi-state triggers are not advanced");
        RestFrom("FIRE", 0);
        Reg("SHOW", c =>
        {
            c.Host.Show(c.Text(0));
            return Flow.Normal;
        });
        Reg("SHOWPROMPT", c =>
        {
            c.Host.Show(c.Text(0));
            return Flow.Normal;
        }, "processed as a complete line");
        RestFrom("SHOW", 0);
        RestFrom("SHOWPROMPT", 0);
        Reg("MXP", c =>
        {
            var raw = c.Args.Count > 0 ? c.Args[0].Raw : "";
            if (raw.Length > 1 && raw[0] is '0' or '1' && char.IsWhiteSpace(raw[1])) c.Host.ShowMxp(c.RenderText(raw[2..].TrimStart()));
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
        Reg("PCOL", PartialColor, "only the current line (YStart/YEnd are ignored)");
        Reg("SUBSTITUTE", Substitute).Shape = OptionalPatternShape(ParamKind.StringStore);
        Reg("PSUB", PartialSubstitute, "only the current line (YStart/YEnd are ignored)");
        Reg("GAG", Gag, "a line count gags only the current line");
        Reg("UNGAG", c =>
        {
            if (c.Line is { } line) line.Gagged = false;
            return Flow.Normal;
        });
        Reg("GAGSPACE", c =>
        {
            if (c.Line is { } line && !(c.HasValue(0) && !c.Expr(0).AsBool())) line.Gagged = true;
            return Flow.Normal;
        }, "the following blank lines are not gagged");
        Reg("NOINPUT", c =>
        {
            if (c.Line is { } line) line.Gagged = true;
            return Flow.Normal;
        });

        Reg("BEEP", c =>
        {
            c.Host.PlaySound(null);
            return Flow.Normal;
        });
        Reg("PLAY", c =>
        {
            c.Host.PlaySound(c.Text(0));
            return Flow.Normal;
        });
        Reg("CLR", c =>
        {
            c.Host.ClearScreen();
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
            if (c.Ui is { } ui) ui.WindowText(window, c.Has(1) ? DisplayText.ToLine(c.Text(1)) : null);
            else c.Host.RaiseEvent(ZScriptEvents.WindowText, window, c.Text(1));
            return Flow.Normal;
        });
        RestFrom("WINDOW", 1);
        Reg("CAPTURE", c =>
        {
            // #CAPTURE [number] [window]: a non-numeric first argument is the window.
            var window = c.HasValue(1) ? c.Text(1) : c.HasValue(0) && !c.Expr(0).IsNumeric ? c.Text(0) : "";
            if (c.Ui is { } ui) ui.WindowText(window, c.Line?.Line.Clone() ?? DisplayText.ToLine(c.Engine.LastLines.FirstOrDefault() ?? ""));
            else c.Host.RaiseEvent(ZScriptEvents.WindowText, window, c.Line?.Line.Text ?? c.Engine.LastLines.FirstOrDefault() ?? "");
            return Flow.Normal;
        }, "captures the current line only");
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
            var name = c.Text(0);
            var spec = ParseStyle(c.Text(1));
            c.Engine.Styles[name] = spec;
            return Flow.Normal;
        }, "fore/back/bold/italic/underline; fonts and sizes are ignored; numbered system styles are not supported");
        Reg("UNSTYLE", c =>
        {
            c.Engine.Styles.Remove(c.Text(0));
            return Flow.Normal;
        });

        Reg("VERSION", c =>
        {
            var v = c.Engine.Options.CompatibleVersion;
            c.Echo($"aMUD zScript engine, compatible with cMUD {v / 100}.{v % 100:D2}");
            return Flow.Normal;
        });
        Reg("HELP", Help, "shows the command syntax from the command table");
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
        var name = c.Statement.Command.Name;
        if (c.Count >= 2)
        {
            CreateTrigger(c, c.Raw(0), $"#CW {Braced(c.Raw(1))}");
            return Flow.Normal;
        }
        if (c.Line is not { } line) return Flow.Normal;
        if (ParseColor(c, c.Text(0)) is not { } spec)
        {
            c.Warn($"unknown color \"{c.Text(0)}\"");
            return Flow.Normal;
        }
        if (whole) line.Line.Restyle(0, line.Line.Length, spec.Apply);
        else line.Line.Restyle(line.MatchStart, line.MatchLength, spec.Apply);
        _ = name;
        return Flow.Normal;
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
        if (c.Line is not { } line) return Flow.Normal;
        if (ParseColor(c, c.Text(0)) is not { } spec) return Flow.Normal;
        var (start, length) = Span(Positions(c, 1), line.Line.Length);
        line.Line.Restyle(start, length, spec.Apply);
        return Flow.Normal;
    }

    private static Flow Substitute(CommandContext c)
    {
        if (c.Count >= 2)
        {
            CreateTrigger(c, c.Raw(0), $"#SUB {Braced(c.Raw(1))}");
            return Flow.Normal;
        }
        if (c.Line is not { } line) return Flow.Normal;
        ReplaceRange(line.Line, line.MatchStart, line.MatchLength, c.Text(0));
        line.MatchLength = DisplayText.StripAnsi(c.Text(0)).Length;
        return Flow.Normal;
    }

    private static Flow PartialSubstitute(CommandContext c)
    {
        if (c.Line is not { } line) return Flow.Normal;
        var (start, length) = Span(Positions(c, 1), line.Line.Length);
        ReplaceRange(line.Line, start, length, c.Text(0));
        return Flow.Normal;
    }

    /// <summary>Replaces part of a line with text that may contain ANSI codes and MXP tags.</summary>
    internal static void ReplaceRange(StyledLine line, int start, int length, string text)
    {
        var baseStyle = line.StyleAt(start);
        var replacement = DisplayText.ToLine(text, baseStyle);
        line.Replace(start, length, replacement.Text, baseStyle);
        var pos = start;
        foreach (var run in replacement.Runs)
        {
            var style = run.Style;
            line.Restyle(pos, run.Text.Length, _ => style);
            pos += run.Text.Length;
        }
    }

    private static Flow Gag(CommandContext c)
    {
        if (c.Count >= 1)
        {
            var raw = c.Raw(0);
            if (!int.TryParse(raw.Trim(), out _) && !raw.StartsWith('@') && !raw.StartsWith('%'))
            {
                CreateTrigger(c, raw, "#GAG");
                return Flow.Normal;
            }
        }
        if (c.Line is { } line) line.Gagged = true;
        return Flow.Normal;
    }

    private static Flow Send(CommandContext c)
    {
        var text = c.Text(0);
        if (c.Frame.Capture is null && text.Length > 0 && text.IndexOfAny(System.IO.Path.GetInvalidPathChars()) < 0)
        {
            var file = text.Trim();
            try
            {
                if (file.Length > 0 && !file.Contains(' ') && c.Engine.Files.ResolvePath(file) is { } path && File.Exists(path))
                {
                    foreach (var line in File.ReadLines(path)) c.Engine.SendCommand(line, c.Frame);
                    return Flow.Normal;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                c.Error(ex.Message);
                return Flow.Normal;
            }
        }
        c.Engine.SendCommand(text, c.Frame);
        return Flow.Normal;
    }

    /// <summary>
    /// #FIRE text: runs the text through the enabled line triggers without displaying it. Changes that the
    /// triggers make to the line (colour, substitution) are discarded. As the host does, <c>&amp;var</c> captures are
    /// assigned before a trigger's script runs.
    /// </summary>
    private static Flow Fire(CommandContext c)
    {
        var text = c.Text(0);
        var line = new Core.Scripting.LineContext(new StyledLine(text));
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
        return Flow.Normal;
    }

    /// <summary>Parses a #STYLE definition: <c>fore:white,back:blue,italic,bold,underlined</c>.</summary>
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
            }
        }
        return new ColorSpec(fg, bg, attrs, false);
    }

    private static Flow Help(CommandContext c)
    {
        if (c.Count == 0)
        {
            c.Echo("zScript help: type #HELP <command> for its syntax. The full reference is in docs/reference/zscript-commands.md.");
            return Flow.Normal;
        }
        var word = c.Raw(0).TrimStart('#');
        if (CommandTable.Resolve(word) is { } cmd)
        {
            var parameters = string.Join(' ', cmd.Parameters.Select(p => p.Optional ? $"[{p.Kind}]" : p.Kind.ToString()));
            c.Echo($"#{cmd.Name} (#{cmd.MinAbbrev}) {parameters}{(cmd.IsImplemented ? "" : " - not implemented yet")}");
        }
        else if (Functions.FunctionTable.Find(word.TrimStart('%')) is { } f)
            c.Echo($"%{f.Name}({string.Join(", ", f.Parameters.Select(p => p.Optional ? $"[{p.Kind}]" : p.Kind.ToString()))})");
        else c.Echo($"No help for \"{word}\".");
        return Flow.Normal;
    }
}
