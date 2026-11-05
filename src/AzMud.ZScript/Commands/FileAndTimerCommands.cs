using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

/// <summary>
/// File slots (#FILE, #READ n, #WRITE, #CLOSE, #ERASE, #TYPE), the tick timer (#TIMER, #TSET, #TZERO, #T?),
/// gagging (#GAGON/#GAGOFF/#GAGBLOCK through <see cref="ITriggerControl"/>), logging, and commands built on internal
/// (transient) triggers (#C+/#C-, #SETPROMPT).
/// </summary>
internal static partial class CommandRegistrations
{
    private const string CaptureTrigger = "__capture";
    private const string SetPromptTrigger = "__setprompt";

    private static void RegisterFilesAndTimers()
    {
        Reg("FILE", c =>
        {
            if (c.Count == 0)
            {
                foreach (var (open, path) in c.Engine.Files.OpenFiles()) c.Echo($"{open}: {path}");
                return Flow.Normal;
            }
            var slot = (int)c.Expr(0).AsInteger();
            if (!c.Engine.Files.Open(slot, c.Text(1))) c.Warn($"cannot open \"{c.Text(1)}\" (files must be inside the data directory)");
            // cMUD 3.34 shows "Opened <file> as file 1" (and #CLOSE "Closed <file> on file 1"), which %line then reads.
            else if (c.Engine.Files.PathOf(slot) is { } path) c.Echo($"Opened {path} as file {slot}");
            return Flow.Normal;
        });
        Reg("WRITE", c =>
        {
            c.Engine.Files.Write((int)c.Expr(0).AsInteger(), c.Text(1), c.HasValue(2) ? (int)c.Expr(2).AsInteger() : 0);
            return Flow.Normal;
        });
        Reg("CLOSE", c =>
        {
            // #CLOSE filenum closes a #FILE slot; #CLOSE name closes a window.
            var target = c.Expr(0);
            if (target.IsInteger)
            {
                var slot = (int)target.AsInteger();
                var path = c.Engine.Files.PathOf(slot);
                c.Engine.Files.Close(slot);
                if (path is not null) c.Echo($"Closed {path} on file {slot}");
                return Flow.Normal;
            }
            var window = c.Text(0).Trim();
            if (window.Length == 0) return Flow.Normal;
            c.Engine.State.Windows.Remove(window);
            if (c.Ui is { } ui) ui.CloseWindow(window);
            else UiEvent(c, "CloseWindow", window);
            return Flow.Normal;
        });
        Reg("ERASE", c =>
        {
            c.Engine.Files.Erase((int)c.Expr(0).AsInteger());
            return Flow.Normal;
        });
        Reg("TYPE", c =>
        {
            var lines = c.Engine.Files.AllLines((int)c.Expr(0).AsInteger());
            var regex = c.HasValue(1) ? c.Engine.Patterns.CompileZMud(c.Raw(1), caseSensitive: false) : null;
            foreach (var line in lines)
                if (regex is null || regex.IsMatch(line)) c.Echo(line);
            return Flow.Normal;
        });

        Reg("TIMER", c =>
        {
            var ticks = c.Engine.Ticks;
            var on = c.HasValue(0) ? c.Expr(0).AsBool() : !ticks.Running;
            if (c.HasValue(1)) ticks.WarningCommand = c.Raw(1);
            if (c.HasValue(2)) ticks.ShowMessage = c.Expr(2).AsBool();
            if (c.HasValue(3)) ticks.Margin = TimeSpan.FromSeconds(Math.Max(1, c.Expr(3).AsInteger()));
            if (on && !ticks.Running) ticks.Start();
            else if (!on) ticks.Stop();
            return Flow.Normal;
        });
        Reg("TSET", c =>
        {
            // #TS value sets the interval; #TS alone marks a tick that really arrived: the interval is re-measured from
            // the previous mark and the countdown restarts now.
            var ticks = c.Engine.Ticks;
            var state = c.Engine.State;
            var now = c.Engine.Options.Time.GetUtcNow();
            if (c.HasValue(0))
            {
                ticks.SetInterval(TimeSpan.FromSeconds(Math.Max(1, c.Expr(0).AsDouble())));
                state.LastTickMark = now;
                return Flow.Normal;
            }
            if (state.LastTickMark is { } mark && now - mark >= TimeSpan.FromSeconds(1) && now - mark <= TimeSpan.FromHours(1))
                ticks.SetInterval(now - mark);
            else if (ticks.Running) ticks.Zero();
            else ticks.Start();
            state.LastTickMark = now;
            return Flow.Normal;
        });
        Reg("TZERO", c =>
        {
            c.Engine.Ticks.Zero();
            return Flow.Normal;
        });
        Reg("T?", c =>
        {
            c.Echo($"{c.Engine.Ticks.SecondsLeft} secs");
            return Flow.Normal;
        });

        Reg("GAGON", c =>
        {
            if (TriggerControl(c) is { } tc) tc.GagLevel++;
            return Flow.Normal;
        });
        Reg("GAGOFF", c =>
        {
            if (TriggerControl(c) is not { } tc) return Flow.Normal;
            tc.GagLevel = c.HasValue(0) && c.Expr(0).AsBool() ? 0 : Math.Max(0, tc.GagLevel - 1);
            tc.GagBlock = false;
            return Flow.Normal;
        });
        Reg("GAGBLOCK", c =>
        {
            if (TriggerControl(c) is { } tc) tc.GagBlock = true;
            return Flow.Normal;
        });
        Reg("C+", c =>
        {
            var window = c.HasValue(0) ? c.Text(0) : "";
            AddInternalTrigger(c, CaptureTrigger, "*", $"#capture 1 {{{window}}}", TriggerPatternType.ZMud);
            return Flow.Normal;
        });
        Reg("C-", c =>
        {
            RemoveInternalTrigger(c, CaptureTrigger);
            return Flow.Normal;
        });
        Reg("SETPROMPT", SetPrompt);

        Reg("RECORD", c =>
        {
            var engine = c.Engine;
            var name = c.HasValue(0) ? c.Text(0).Trim() : "";
            if (engine.RecordedCommands is null)
            {
                engine.RecordedCommands = new List<string>();
                return Flow.Normal;
            }
            if (name.Length == 0)
            {
                c.Echo("Current alias: " + string.Join(';', engine.RecordedCommands));
                return Flow.Normal;
            }
            var recorded = engine.RecordedCommands;
            engine.RecordedCommands = null;
            if (name.Equals("off", StringComparison.OrdinalIgnoreCase)) return Flow.Normal;
            var alias = Upsert<Alias>(TargetClass(c, null), c.Profile, a => NameIs(a.Name, name));
            alias.Name = name;
            alias.Script = string.Join(';', recorded);
            c.Engine.OnSettingsChanged(alias);
            return Flow.Normal;
        });
        Reg("WIZLIST", c =>
        {
            c.Echo("azMUD zScript engine - a cross-platform successor to zMUD/cMUD by Zugg Software.");
            return Flow.Normal;
        });
        Reg("SHOWARR", c =>
        {
            var value = c.Engine.GetVariable(c.Raw(0).Trim().TrimStart('@'));
            var list = value.ArrayItems ?? value.AsList();
            c.Echo($"{c.Raw(0).Trim()}: {list.ArrayText()}");
            return Flow.Normal;
        });
        Reg("UPDATE", c =>
        {
            // #UPDATE id [type]: the button or status item with that id, or the items in the class of that name; the
            // optional type (DB: "Optional type of item (button, status, etc)") limits it to items of that kind.
            var id = c.Text(0).Trim();
            var type = c.HasValue(1) ? c.Text(1).Trim().ToLowerInvariant() : "";
            bool OfType(SettingItem i) => type switch
            {
                "" => true,
                "button" or "buttons" => i is Button,
                "status" or "statusbar" or "stw" => i is StatusBarItem,
                "gauge" => i is Core.Model.Gauge or Button { Type: ButtonType.Gauge },
                "class" => i is ClassFolder,
                _ => string.Equals(i.Kind.ToString(), type, StringComparison.OrdinalIgnoreCase),
            };
            var items = new List<SettingItem>();
            foreach (var item in c.Profile.Root.Descendants())
            {
                if (!string.Equals(item.Name, id, StringComparison.OrdinalIgnoreCase)) continue;
                if (OfType(item)) items.Add(item);
                else if (item is ClassFolder cls) items.AddRange(cls.Descendants().Where(OfType));
            }
            foreach (var item in items.Distinct()) c.Engine.OnSettingsChanged(item);
            c.Engine.RefreshStatus();
            return Flow.Normal;
        });
        Reg("STWIN", StatusWindow);
        Reg("MODULE", c =>
        {
            var name = c.Text(0).Trim();
            if (c.Count == 0)
            {
                var modules = c.Profile.Root.Children.OfType<ClassFolder>().Where(m => m.ObjectType == ClassObjectType.Module).ToList();
                c.Echo(modules.Count == 0 ? "No modules." : string.Join("\n", modules.Select(m => m.Name + (ReferenceEquals(m, c.Engine.DefaultClass) ? " (current)" : ""))));
                return Flow.Normal;
            }
            if (name is "" or "0")
            {
                c.Engine.DefaultClass = null;
                return Flow.Normal;
            }
            var module = c.Profile.Root.Children.OfType<ClassFolder>().FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))
                         ?? c.Profile.Root.Add(new ClassFolder { Name = name });
            module.ObjectType = ClassObjectType.Module;
            if (c.HasValue(1)) module.Enabled = c.Expr(1).AsBool();
            else c.Engine.DefaultClass = module;
            c.Engine.OnSettingsChanged(module);
            return Flow.Normal;
        });
        Reg("WRITELOG", c =>
        {
            if (c.Ui is { } ui) ui.WriteLog(c.Text(0));
            else c.Host.RaiseEvent(ZScriptEvents.WriteLog, c.Text(0));
            return Flow.Normal;
        });
        RestFrom("WRITELOG", 0);
        Reg("LOG", Log);
        Reg("SAVE", c =>
        {
            GlobalStore.For(c.Engine.Options.GlobalsFile).Flush(); // the %setglobal values (cMUD: "#SAVE ... force the INI file contents to be saved")
            if (c.Ui is { } ui) ui.SaveSettings();
            else c.Host.RaiseEvent(ZScriptEvents.Save);
            return Flow.Normal;
        });
    }

    /// <summary>
    /// #STWIN {string} [class id]: the status window definition. "on"/"off" show or hide the status window; a leading
    /// <c>+</c> adds a line to the existing definition. Several definitions (ids) are shown one per line.
    /// </summary>
    private static Flow StatusWindow(CommandContext c)
    {
        if (c.Count == 0)
        {
            foreach (var s in c.Profile.All<StatusBarItem>().Where(ZScriptEngine.IsStatusWindow)) c.Echo($"{s.Name}: {s.Expression}");
            return Flow.Normal;
        }
        var raw = c.Raw(0);
        var items = c.Profile.All<StatusBarItem>().Where(ZScriptEngine.IsStatusWindow).ToList();
        if (raw.Trim() is var word && (word.Equals("on", StringComparison.OrdinalIgnoreCase) || word.Equals("off", StringComparison.OrdinalIgnoreCase)))
        {
            var on = word.Equals("on", StringComparison.OrdinalIgnoreCase);
            foreach (var s in items)
            {
                s.Enabled = on;
                c.Engine.OnSettingsChanged(s);
            }
            c.Engine.RefreshStatus();
            return Flow.Normal;
        }
        // "#STW + Amazing": the + may be an argument of its own.
        var shift = 0;
        if (raw.Trim() == "+" && c.Count > 1)
        {
            raw = "+" + c.Raw(1);
            shift = 1;
        }
        var id = c.HasValue(2 + shift) ? c.Text(2 + shift).Trim() : ZScriptEngine.StatusWindowId;
        var cls = TargetClass(c, c.HasValue(1 + shift) && c.Text(1 + shift).Trim() is not ("" or "./") ? c.Text(1 + shift) : null);
        var item = items.FirstOrDefault(s => string.Equals(s.Name, id, StringComparison.OrdinalIgnoreCase)) ?? cls.Add(new StatusBarItem { Name = id });
        if (id != ZScriptEngine.StatusWindowId) item.SetExtension("status.window", "1");
        item.Expression = raw.StartsWith('+') && item.Expression.Length > 0 ? item.Expression + "%cr" + raw[1..].TrimStart() : raw.TrimStart('+').TrimStart();
        c.Engine.OnSettingsChanged(item);
        c.Engine.RefreshStatus();
        return Flow.Normal;
    }

    /// <summary>#LOG [file [new]]: starts logging to a file (appending unless "new"); without a file, toggles logging.</summary>
    private static Flow Log(CommandContext c)
    {
        var file = c.HasValue(0) ? c.Text(0).Trim() : null;
        var mode = c.HasValue(1) ? c.Text(1).Trim() : "";
        if (c.Ui is not { } ui)
        {
            c.Host.RaiseEvent(ZScriptEvents.Log, file ?? "", mode);
            return Flow.Normal;
        }
        if (file is null && ui.IsLogging)
        {
            ui.StopLog();
            return Flow.Normal;
        }
        if (!ui.StartLog(file, append: !mode.Equals("new", StringComparison.OrdinalIgnoreCase)))
            c.Error(file is null ? "logging could not be started" : $"cannot log to \"{file}\"");
        return Flow.Normal;
    }

    /// <summary>The host's trigger control (#GAGON, #IGNORE...), or null with a warning.</summary>
    private static ITriggerControl? TriggerControl(CommandContext c)
    {
        if (c.Host.TriggerControl is { } tc) return tc;
        c.Warn("trigger control is not supported by this host");
        return null;
    }

    /// <summary>Adds (or updates) an internal root trigger. Internal triggers are transient: they are never saved.</summary>
    private static Trigger AddInternalTrigger(CommandContext c, string name, string pattern, string script, TriggerPatternType type, TriggerFlags flags = TriggerFlags.OnLine)
    {
        var trigger = c.Profile.Root.Children.OfType<Trigger>().FirstOrDefault(t => t.Name == name) ?? c.Profile.Root.Add(new Trigger { Name = name });
        trigger.Transient = true;
        trigger.Pattern = pattern;
        trigger.PatternType = type;
        trigger.Script = script;
        trigger.Flags = flags;
        trigger.Priority = int.MinValue / 2;
        c.Engine.OnSettingsChanged(trigger);
        return trigger;
    }

    private static void RemoveInternalTrigger(CommandContext c, string name)
    {
        foreach (var t in c.Profile.Root.Children.OfType<Trigger>().Where(t => t.Name == name).ToList())
        {
            c.Profile.Root.Remove(t);
            c.Engine.OnSettingsChanged(t);
        }
    }

    /// <summary>#SETPROMPT "string" var1 var2...: an internal trigger stores the numbers of prompts starting with the string.</summary>
    private static Flow SetPrompt(CommandContext c)
    {
        var prefix = c.Text(0);
        if (prefix.Length == 0 || c.Count < 2) return Flow.Normal;
        var script = new System.Text.StringBuilder("$n = %parsenumbers(%line)");
        for (var i = 1; i < c.Count; i++) script.Append($";#var {c.Raw(i).Trim()} %item($n,{i})");
        AddInternalTrigger(c, SetPromptTrigger, "^" + System.Text.RegularExpressions.Regex.Escape(prefix), script.ToString(), TriggerPatternType.Regex,
            TriggerFlags.OnLine | TriggerFlags.OnPrompt);
        return Flow.Normal;
    }
}
