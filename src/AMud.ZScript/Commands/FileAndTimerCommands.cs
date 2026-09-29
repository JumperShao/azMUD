using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.ZScript.Runtime;
using AMud.ZScript.Syntax;

namespace AMud.ZScript.Commands;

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
                foreach (var (slot, path) in c.Engine.Files.OpenFiles()) c.Echo($"{slot}: {path}");
                return Flow.Normal;
            }
            if (!c.Engine.Files.Open((int)c.Expr(0).AsInteger(), c.Text(1))) c.Warn($"cannot open \"{c.Text(1)}\" (files must be inside the data directory)");
            return Flow.Normal;
        }, "files are confined to ZScriptOptions.DataDirectory");
        Reg("WRITE", c =>
        {
            c.Engine.Files.Write((int)c.Expr(0).AsInteger(), c.Text(1), c.HasValue(2) ? (int)c.Expr(2).AsInteger() : 0);
            return Flow.Normal;
        });
        Reg("CLOSE", c =>
        {
            if (c.Expr(0).IsInteger) c.Engine.Files.Close((int)c.Expr(0).AsInteger());
            return Flow.Normal;
        }, "window names are ignored (one window per session)");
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
            var ticks = c.Engine.Ticks;
            if (c.HasValue(0)) ticks.SetInterval(TimeSpan.FromSeconds(Math.Max(1, c.Expr(0).AsDouble())));
            else if (ticks.Running) ticks.Zero();
            else ticks.Start();
            return Flow.Normal;
        }, "without a value the countdown restarts (the interval is not re-measured)");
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
            c.Echo("aMUD zScript engine - a cross-platform successor to zMUD/cMUD by Zugg Software.");
            return Flow.Normal;
        });
        Reg("SHOWARR", c =>
        {
            var list = c.Engine.GetVariable(c.Raw(0).Trim().TrimStart('@')).AsList();
            c.Echo($"{c.Raw(0).Trim()}: <Array: {string.Join(", ", list.Strings)}>");
            return Flow.Normal;
        }, "arrays are string lists (0-based in the %arr functions)");
        Reg("MAPQUERY", c =>
        {
            if (c.Host.Map is not { } map)
            {
                c.Warn("no map is loaded");
                return Flow.Normal;
            }
            foreach (var id in Functions.MapQuery.Run(map, c.Text(0)))
                c.Echo($"{id}: {map.GetRoom(id)?.Name}");
            return Flow.Normal;
        }, "results are listed in the output (see %mapquery for the supported SQL)");
        Reg("UPDATE", c =>
        {
            var id = c.Text(0);
            foreach (var item in c.Profile.Root.Descendants().Where(i => string.Equals(i.Name, id, StringComparison.OrdinalIgnoreCase) ||
                                                                          i is ClassFolder cf && string.Equals(cf.Name, id, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                if (item is StatusBarItem status) ShowStatus(c, status.Name, c.RenderText(status.Expression));
                c.Engine.OnSettingsChanged(item);
            }
            return Flow.Normal;
        });
        Reg("STWIN", c =>
        {
            if (c.Count == 0) return Flow.Normal;
            var raw = c.Raw(0);
            var cls = TargetClass(c, c.HasValue(1) ? c.Text(1) : null);
            var item = Upsert<StatusBarItem>(cls, c.Profile, s => s.Name == "stwin");
            item.Name = "stwin";
            item.Expression = raw.StartsWith('+') ? item.Expression + "\r" + raw[1..].TrimStart() : raw;
            c.Engine.OnSettingsChanged(item);
            ShowStatus(c, item.Name, c.RenderText(item.Expression));
            return Flow.Normal;
        }, "stored as the status bar item \"stwin\"; shown with IClientHost.SetStatus and IClientUi.SetStatusItem");
        Reg("MODULE", c =>
        {
            var name = c.Text(0).Trim();
            if (name is "" or "0")
            {
                c.Engine.DefaultClass = null;
                return Flow.Normal;
            }
            var module = c.Profile.Root.FindClass(name) ?? c.Profile.Root.Add(new ClassFolder { Name = name });
            module.ObjectType = ClassObjectType.Module;
            if (c.HasValue(1)) module.Enabled = c.Expr(1).AsBool();
            else c.Engine.DefaultClass = module;
            c.Engine.OnSettingsChanged(module);
            return Flow.Normal;
        }, "modules are top-level classes of object type Module; without a name the default class is reset (modules are not listed)");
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
            if (c.Ui is { } ui) ui.SaveSettings();
            else c.Host.RaiseEvent(ZScriptEvents.Save);
            return Flow.Normal;
        });
        Reg("DEBUG", c =>
        {
            c.Host.RaiseEvent(ZScriptEvents.Debug, c.Text(0));
            return Flow.Normal;
        }, $"raises the {ZScriptEvents.Debug} event (there is no script debugger)");
        RestFrom("DEBUG", 0);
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
