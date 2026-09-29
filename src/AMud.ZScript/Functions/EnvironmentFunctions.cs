using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.ZScript.Commands;
using AMud.ZScript.Runtime;

namespace AMud.ZScript.Functions;

/// <summary>Functions about settings, parameters, threads and the session.</summary>
internal static partial class FunctionRegistrations
{
    private static readonly Dictionary<string, string> Globals = new(StringComparer.OrdinalIgnoreCase);

    private static void RegisterEnvironment()
    {
        F("class", c => SettingState(c));
        F("trigger", c => SettingState(c));
        F("defined", c => B(IsDefined(c, c.Text(0), c.Has(1) ? c.Text(1).ToLowerInvariant() : "")));
        FunctionTable.AddAlias("isdefined", "defined");
        F("alias", c =>
        {
            var alias = c.Engine.FindAlias(c.Text(0));
            if (alias is null) return ZValue.Empty;
            var values = c.ValuesFrom(1).Select(v => v.AsString()).ToList();
            var args = new List<string> { string.Join(' ', values) };
            args.AddRange(values);
            return System.Text.RegularExpressions.Regex.Replace(alias.Script, @"%(\d{1,2})", m =>
            {
                var n = int.Parse(m.Groups[1].Value);
                return n < args.Count ? args[n] : "";
            });
        });
        F("alarm", c =>
        {
            var id = c.Text(0);
            var alarm = c.Engine.Profile.All<Alarm>().FirstOrDefault(a => string.Equals(a.Name, id, StringComparison.OrdinalIgnoreCase) || a.TimeSpec == id);
            if (alarm is null || c.Engine.Host?.AlarmControl is not { } control) return -1;
            if (c.Has(1)) control.SetRemaining(alarm, TimeSpan.FromMilliseconds(c.Int(1)));
            return control.GetRemaining(alarm) is { } left ? (long)left.TotalMilliseconds : -1;
        });
        F("state", c =>
        {
            var id = c.Text(0);
            var trigger = c.Engine.Profile.All<Trigger>().FirstOrDefault(t => string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase) || t.Pattern == id);
            return trigger is null || c.Engine.Host?.TriggerControl is not { } control ? 0 : control.GetState(trigger);
        });
        F("priority", c =>
        {
            var item = CommandRegistrations.FindSettingById(c.Engine.Profile, c.Text(0), c.Has(1) ? c.Text(1).ToLowerInvariant() : "");
            if (item is null) return ZValue.Null;
            var previous = item.Priority;
            if (c.Has(2))
            {
                item.Priority = (int)c.Int(2);
                c.Engine.OnSettingsChanged(item);
            }
            return previous;
        });
        F("vartype", VarType);
        F("line", c =>
        {
            var n = c.Int(0);
            if (n == 0 && c.Frame.Line is { } line) return line.Line.Text;
            var history = c.Engine.LastLines;
            var index = c.Frame.Line is null ? n : n;
            return index >= 0 && index < history.Count ? history[(int)index] : "";
        }, "only lines seen by triggers are remembered");
        F("window", c => B(c.Engine.Profile.Name.StartsWith(c.Text(0), StringComparison.OrdinalIgnoreCase)), "aMUD has one window per session");
        F("numparam", c => Math.Max(0, c.Frame.Args.Count - 1));
        F("param", c =>
        {
            var raw = c.Raw(0).Trim();
            if (raw.StartsWith('$')) return c.Evaluator.ReadLocal(raw[1..], c.Frame);
            var n = c.Int(0);
            return n >= 0 && n < c.Frame.Args.Count ? c.Frame.Args[(int)n] : "";
        });
        F("params", c =>
        {
            if (c.Count == 0) return Evaluator.ReadParam(1, true, c.Frame);
            var raw = c.Raw(0).Trim();
            if (raw.StartsWith('$'))
            {
                var parameters = Interpreter.ParameterNames(c.Frame.Source);
                var index = parameters.FindIndex(p => string.Equals(p, raw[1..], StringComparison.OrdinalIgnoreCase));
                return Evaluator.ReadParam(index < 0 ? 1 : index + 1, true, c.Frame);
            }
            return Evaluator.ReadParam((int)Math.Max(1, c.Int(0)), true, c.Frame);
        });
        F("pat", c =>
        {
            var n = c.Int(0);
            var captures = c.Frame.PatCaptures;
            return n >= 0 && n < captures.Count ? captures[(int)n] : "";
        });
        F("exec", Exec);
        F("threadid", c => c.Has(0) ? (c.Engine.FindThread(c.Text(0)) is { } t ? t.Id : ZValue.Null) : c.Frame.Thread?.Id ?? 0);
        F("threadname", c =>
        {
            var thread = c.Has(0) ? c.Engine.FindThread(c.Text(0)) : c.Frame.Thread;
            var previous = thread?.Name ?? "";
            if (thread is not null && c.Has(1)) thread.Name = c.Text(1);
            return previous;
        });
        F("section", c => c.Engine.Sections.GetValueOrDefault(c.Text(0)));
        F("ref", c => c.Engine.GetVariable(c.Raw(0).TrimStart('@')), "returns a copy of the value, not a live reference");
        F("pref", c =>
        {
            var key = "pref." + c.Text(0);
            var options = c.Engine.Profile.Options;
            var previous = options.GetValueOrDefault(key) ?? "";
            if (c.Has(1)) options[key] = c.Text(1);
            return previous;
        }, "preferences are stored in the profile options and have no effect");
        F("getglobal", c => Globals.GetValueOrDefault(c.Text(0)) ?? "", "kept in memory for the application's lifetime (no INI file)");
        F("setglobal", c =>
        {
            Globals[c.Text(0)] = c.Text(1);
            return c.Text(1);
        }, "kept in memory for the application's lifetime (no INI file)");
        F("charnotes", c =>
        {
            var options = c.Engine.Profile.Options;
            if (c.Has(0)) options["Notes"] = c.Text(0);
            return options.GetValueOrDefault("Notes") ?? "";
        }, "stored in the profile options");
        F("charcomment", c =>
        {
            var options = c.Engine.Profile.Options;
            if (c.Count > 0)
            {
                var text = c.Text(0);
                var notes = options.GetValueOrDefault("Notes") ?? "";
                options["Notes"] = text.Length == 0 ? "" : notes.Length == 0 ? text : notes + "\n" + text;
            }
            return options.GetValueOrDefault("Notes") ?? "";
        }, "stored in the profile options");
        F("numbuttons", c => c.Engine.Profile.All<Button>().Count());
        F("btnenable", c =>
        {
            var button = FindButton(c, c.Text(0));
            if (button is null) return 0;
            if (c.Has(1))
            {
                button.Enabled = c.Bool(1);
                c.Engine.OnSettingsChanged(button);
            }
            return B(button.Enabled);
        });
        F("read", c => c.Engine.Files.Read((int)c.Int(0), (int)c.Int(1)) ?? "");
        F("write", c =>
        {
            c.Engine.Files.Write((int)c.Int(0), c.Text(1), (int)c.Int(2));
            return c.Text(1);
        });
        F("filesize", c => c.Engine.Files.Size((int)c.Int(0)));
        F("grep", c =>
        {
            var regex = c.Engine.Patterns.CompileZMud(c.Text(1), caseSensitive: false);
            return ZValue.FromList(new ZList(c.Engine.Files.AllLines((int)c.Int(0)).Where(l => regex.IsMatch(l)).Select(ZValue.FromString)));
        });
        F("array", c => ZValue.FromList(new ZList(c.ValuesFrom(0).ToList())), "arrays are string lists");
        F("arrget", c =>
        {
            var list = c.Engine.GetVariable(c.Raw(0).Trim().TrimStart('@')).AsList();
            var i = c.Int(1);
            return i >= 0 && i < list.Count ? list[(int)i] : ZValue.Empty;
        }, "arrays are string lists");
        F("arrhigh", c => c.Engine.GetVariable(c.Raw(0).Trim().TrimStart('@')).AsList().Count - 1, "arrays are string lists");
        F("arrset", c =>
        {
            var name = c.Raw(0).Trim().TrimStart('@');
            var list = c.Engine.GetVariable(name).AsList().Clone();
            var i = (int)Math.Clamp(c.Int(1), 0, 100_000);
            while (list.Count <= i) list.Add(ZValue.Empty);
            list[i] = c.Value(2);
            c.Engine.Interpreter.AssignTarget(name, ZValue.FromList(list), c.Frame);
            return c.Value(2);
        }, "arrays are string lists");
        Ext("connected", "", c => B(c.Engine.Host?.IsConnected == true), "aMUD extension: 1 if the session is connected");

        foreach (var (name, why) in new[]
                 {
                     ("clip", "needs clipboard access"), ("packages", "packages are managed by the application"),
                     ("comactive", "COM is Windows-only"), ("comcreate", "COM is Windows-only"), ("comget", "COM is Windows-only"),
                     ("comset", "COM is Windows-only"), ("dde", "DDE is Windows-only"), ("ddeclose", "DDE is Windows-only"),
                     ("ddemacro", "DDE is Windows-only"), ("ddeopen", "DDE is Windows-only"), ("ddepoke", "DDE is Windows-only"),
                     ("mss", "Windows Script Host is not available"), ("handle", "no window handles"), ("autohide", "needs the UI"),
                     ("iconstate", "needs the UI"), ("btncol", "button colours are drawn by the UI"), ("btnimage", "needs the UI"),
                     ("colorsyntax", "no colour syntax preference"), ("sql", "SQL connections are not implemented"),
                     ("sqldb", "SQL connections are not implemented"), ("url", "HTTP objects are not implemented"),
                     ("exp", "sub-expression history is not kept"), ("gsl", "GSL is not supported"), ("mcp", "MCP is not supported"),
                 })
            if (!FunctionTable.Get(name).IsImplemented) Unsupported(name, why);
        foreach (var db in new[] { "average", "count", "dbget", "dblist", "dbmax", "dbmin", "find", "numrec", "query", "stdev", "viewrec" })
            Unsupported(db, "the cMUD database module is not implemented");
    }

    private static Button? FindButton(FunctionContext c, string id)
    {
        var buttons = c.Engine.Profile.All<Button>().ToList();
        return int.TryParse(id, out var n) && n >= 1 && n <= buttons.Count
            ? buttons[n - 1]
            : buttons.FirstOrDefault(b => string.Equals(b.Name, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>%class / %trigger: 1 enabled, 0 disabled, -1 not found.</summary>
    private static ZValue SettingState(FunctionContext c)
    {
        var item = CommandRegistrations.FindSettingById(c.Engine.Profile, c.Text(0), c.Has(1) ? c.Text(1).ToLowerInvariant() : "");
        return item is null ? -1 : item.IsEffectivelyEnabled ? 1 : 0;
    }

    private static bool IsDefined(FunctionContext c, string name, string type)
    {
        if (name.Length == 0) return false;
        if (name.StartsWith('$')) return c.Frame.IsLocalDefined(name[1..]);
        if ((type.Length == 0 || type is "variable" or "var") && c.Engine.Variables.Find(name.TrimStart('@'), c.Frame) is not null) return true;
        return CommandRegistrations.FindSettingById(c.Engine.Profile, name, type) is not null;
    }

    /// <summary>
    /// %vartype(name[,type]): cMUD's type codes: 0 auto, 1 integer, 2 expanded string, 3 literal string, 4 string
    /// list, 5 record, 6 array, 7 float, 8 COM object. aMUD's JSON and expression variables report 5 and 2.
    /// </summary>
    private static ZValue VarType(FunctionContext c)
    {
        var v = c.Engine.Variables.Find(c.Text(0).TrimStart('@'), c.Frame);
        if (v is null) return ZValue.Null;
        var current = VarTypeCode(v.Type);
        if (c.Has(1))
        {
            v.Type = c.Int(1) switch
            {
                1 => VariableType.Integer,
                2 => VariableType.ExpandedString,
                3 => VariableType.String,
                4 => VariableType.StringList,
                5 => VariableType.Record,
                6 => VariableType.Array,
                7 => VariableType.Float,
                8 => VariableType.ComObject,
                _ => VariableType.Auto,
            };
            c.Engine.OnVariableChanged(v);
        }
        return current;
    }

    /// <summary>The cMUD <c>%vartype</c> code of a variable type.</summary>
    internal static int VarTypeCode(VariableType type) => type switch
    {
        VariableType.Integer => 1,
        VariableType.ExpandedString or VariableType.Expression => 2,
        VariableType.String => 3,
        VariableType.StringList => 4,
        VariableType.Record or VariableType.Json => 5,
        VariableType.Array => 6,
        VariableType.Float => 7,
        VariableType.ComObject => 8,
        _ => 0,
    };

    /// <summary>%exec: runs commands, returning the text they would have sent to the MUD, separated by <c>|</c>.</summary>
    private static ZValue Exec(FunctionContext c)
    {
        var captured = new List<string>();
        foreach (var command in c.ValuesFrom(0))
        {
            var script = c.Engine.GetScript(command.AsString());
            var frame = new ExecutionFrame(c.Frame.Context, c.Frame) { Capture = captured };
            var run = c.Engine.Interpreter.RunBlockAsync(script.Root, frame);
            if (run.IsCompleted) run.GetAwaiter().GetResult();
            else c.Engine.Track(run.AsTask());
        }
        return ZValue.FromList(new ZList(captured.Select(ZValue.FromString)));
    }
}
