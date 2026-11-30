using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Commands;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Functions;

/// <summary>Functions about settings, parameters, threads and the session.</summary>
internal static partial class FunctionRegistrations
{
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
            // cMUD expands the alias's text with the extra arguments as %1.. (missing ones empty), variables and functions
            // included: with #ALIAS hw2 {say %1 and %2}, %alias(hw2) is "say  and " (checked in cMUD 3.34).
            var values = c.ValuesFrom(1).Select(v => v.AsString()).ToList();
            var args = new List<string> { string.Join(' ', values) };
            args.AddRange(values);
            return c.Engine.Expand(alias.Script, new ScriptContext { Args = args });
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
            // cMUD: "If blank, all setting types are searched, starting with triggers."
            var type = c.Has(1) ? c.Text(1).Trim().ToLowerInvariant() : "";
            var item = (type.Length == 0 ? CommandRegistrations.FindSettingById(c.Engine.Profile, c.Text(0), "trigger") : null)
                       ?? CommandRegistrations.FindSettingById(c.Engine.Profile, c.Text(0), type);
            if (item is null) return -1; // cMUD 3.34
            var previous = item.Priority;
            if (c.Has(2))
            {
                item.Priority = (int)c.Int(2);
                c.Engine.OnSettingsChanged(item);
            }
            return previous;
        });
        F("vartype", VarType);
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
        F("exp", c =>
        {
            // %exp(n, level): sub-expression n (0 = the whole expression) of the last expression evaluated.
            var record = c.Frame.RecordedExpression((int)Math.Max(0, c.Int(1)));
            var n = (int)c.Int(0);
            return record is not null && n >= 0 && n < record.Length ? record[n] ?? ZValue.Null : ZValue.Null;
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
        F("section", c => c.Engine.State.Sections.TryGetValue(c.Text(0), out var s) ? s.Count : 0);
        F("ref", c =>
        {
            // A live reference: assigning it to a variable makes that variable another name for this one.
            var v = c.Engine.Variables.Find(c.Raw(0).Trim().TrimStart('@'), c.Frame);
            if (v is null) return ZValue.Null;
            return ZValue.FromObject(new VariableReference(c.Engine.Variables.ReferenceTarget(v) ?? v));
        });
        F("charnotes", c =>
        {
            var options = c.Engine.Profile.Options;
            if (c.Has(0)) options["Notes"] = c.Text(0);
            return options.GetValueOrDefault("Notes") ?? "";
        });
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
        });
        F("numbuttons", c => c.Engine.Profile.All<Button>().Count());
        F("btnenable", c =>
        {
            var button = FindButton(c, c.Text(0));
            if (button is null) return ZValue.Empty; // cMUD 3.34
            if (c.Has(1))
            {
                button.Enabled = c.Bool(1);
                c.Engine.OnSettingsChanged(button);
            }
            return B(button.Enabled);
        });
        // cMUD expands what %read and %grep return with the call's own arguments as %1.. (file, record or pattern, then
        // the extras), so a stored "Passed: %3 %4" fills in.
        F("read", c => ExpandWithArgs(c, c.Engine.Files.Read((int)c.Int(0), (int)c.Int(1)) ?? ""));
        F("write", c =>
        {
            c.Engine.Files.Write((int)c.Int(0), c.Text(1), (int)c.Int(2));
            return c.Text(1);
        });
        F("filesize", c => c.Engine.Files.PathOf((int)c.Int(0)) is null ? ZValue.Empty : c.Engine.Files.Size((int)c.Int(0))); // "" for a closed slot (cMUD 3.34)
        F("grep", c =>
        {
            var regex = c.Engine.Patterns.CompileZMud(c.Text(1), caseSensitive: false);
            var hits = c.Engine.Files.Grep((int)c.Int(0), l => regex.IsMatch(l));
            if (hits.Count == 0) return ZValue.Empty;
            var joined = string.Join("|", hits);
            var expanded = ExpandWithArgs(c, joined);
            return expanded.AsString() == joined ? ZValue.FromList(new ZList(hits.Select(ZValue.FromString))) : expanded;
        });
        F("array", c => ZValue.FromList(new ZList(c.ValuesFrom(0).ToList()) { IsArray = true }));
        // The %arr* functions take the variable's name; one that does not exist gives "" (cMUD 3.34), and %arrset does not
        // create it.
        F("arrget", c =>
        {
            if (ArrayVariable(c) is not { } list) return ZValue.Empty;
            var i = c.Int(1);
            return i >= 0 && i < list.Count ? list[(int)i] : ZValue.Empty;
        });
        F("arrhigh", c => ArrayVariable(c) is { } list ? list.Count - 1 : ZValue.Empty);
        F("arrset", c =>
        {
            var name = c.Raw(0).Trim().TrimStart('@');
            if (ArrayVariable(c) is not { } current) return ZValue.Empty;
            var list = new ZList(current) { IsArray = true };
            var i = (int)Math.Clamp(c.Int(1), 0, 100_000);
            while (list.Count <= i) list.Add(ZValue.Empty);
            list[i] = c.Value(2);
            c.Engine.Interpreter.AssignTarget(name, ZValue.FromList(list), c.Frame);
            return c.Value(2);
        });
        Ext("connected", "", c => B(c.Engine.Host?.IsConnected == true), "azMUD extension: 1 if the session is connected");

        foreach (var dde in new[] { "dde", "ddeclose", "ddemacro", "ddeopen", "ddepoke" })
            NotApplicable(dde, "DDE (Dynamic Data Exchange) is a Windows-only inter-process protocol");
    }

    /// <summary>The items of the array variable named by argument 0 (a string list counts as one), or null when there is no such variable.</summary>
    private static ZList? ArrayVariable(FunctionContext c)
    {
        // %arrget(@za,1) names the variable whose name @za holds (an array reads "<Array>"), so it is "" (cMUD 3.34).
        var raw = c.Raw(0).Trim();
        var name = raw.StartsWith('@') ? c.Text(0).Trim() : raw;
        if (c.Engine.Variables.Find(name, c.Frame) is null) return null;
        var value = c.Engine.GetVariable(name);
        return value.ArrayItems ?? value.AsList();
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
        // Not found: -1, but "" when a type was given (cMUD 3.34: %class(nosuch) is -1, %class(nosuch,window) is "").
        if (item is null) return c.Has(1) ? ZValue.Empty : -1;
        return item.IsEffectivelyEnabled ? 1 : 0;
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
    /// list, 5 record, 6 array, 7 float, 8 COM object. azMUD's JSON and expression variables report 5 and 2.
    /// </summary>
    private static ZValue VarType(FunctionContext c)
    {
        var v = c.Engine.Variables.Find(c.Text(0).TrimStart('@'), c.Frame);
        if (v is null) return ZValue.Null;
        var current = VarTypeName(v.Type);
        if (c.Has(1))
        {
            var requested = c.Text(1).Trim().ToLowerInvariant();
            v.Type = (long.TryParse(requested, out var code) ? code : Array.IndexOf(VarTypeNames, requested)) switch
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

    /// <summary>
    /// The names cMUD 3.34's %vartype returns, by type code (its XML <c>type</c> names in lower case: "auto", "literal",
    /// "record"...). Setting a type takes a name or a code.
    /// </summary>
    private static readonly string[] VarTypeNames = ["auto", "integer", "string", "literal", "stringlist", "record", "array", "float", "com"];

    internal static string VarTypeName(VariableType type) => VarTypeNames[VarTypeCode(type)];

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
            var run = c.Engine.Interpreter.RunBlockAsync(c.Engine.Runnable(script, null), frame);
            if (run.IsCompleted) run.GetAwaiter().GetResult();
            else c.Engine.Track(run.AsTask());
        }
        return ZValue.FromList(new ZList(captured.Select(ZValue.FromString)));
    }

    /// <summary>Expands <paramref name="text"/> with the function's arguments bound to %1..%n (cMUD's ExpandStr).</summary>
    private static ZValue ExpandWithArgs(FunctionContext c, string text)
    {
        if (text.Length == 0 || !text.Contains(c.Engine.Profile.Syntax.ParamChar) && !text.Contains(c.Engine.Profile.Syntax.VariableChar)) return text;
        var values = Enumerable.Range(0, c.Count).Select(c.Text).ToList();
        var args = new List<string> { string.Join(' ', values) };
        args.AddRange(values);
        return c.Engine.Expand(text, new ScriptContext { Args = args });
    }
}
