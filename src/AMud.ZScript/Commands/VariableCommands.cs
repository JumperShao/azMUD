using AMud.Core.Model;
using AMud.ZScript.Runtime;
using AMud.ZScript.Syntax;

namespace AMud.ZScript.Commands;

/// <summary>Variables, string lists, records and user functions.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterVariables()
    {
        Reg("VARIABLE", Variable).Shape = (tokens, _) => tokens.Select((_, i) => i switch
        {
            0 => ParamKind.VarName,
            1 or 2 => ParamKind.Expression,
            _ => ParamKind.ClassName,
        }).ToArray();
        Reg("UNVAR", c =>
        {
            if (!c.Engine.Variables.Remove(c.Text(0).Trim(), c.Frame, c.HasValue(1) ? c.Text(1) : null))
                c.Warn($"variable \"{c.Text(0)}\" not found");
            return Flow.Normal;
        });
        Reg("ADD", Add);
        Reg("MATH", c =>
        {
            var target = VarTarget(c, 0);
            ZValue value;
            if (c.Count > 1 && c.Args[1].Form == ArgForm.Brace && c.Engine.GetExpression(c.Text(1)) is { } braced) value = c.Ev.Eval(braced, c.Frame);
            else value = c.Expr(1);
            c.Interp.AssignTarget(target, value, c.Frame, null, c.HasValue(2) ? c.Text(2) : null);
            return Flow.Normal;
        });
        Reg("ADDITEM", AddItem);
        Reg("DELITEM", c =>
        {
            var target = VarTarget(c, 0);
            var item = c.Text(1);
            var list = ReadTarget(c, target).AsList();
            var result = new ZList(list.Where(i => !string.Equals(i.AsString(), item, StringComparison.OrdinalIgnoreCase)));
            c.Interp.AssignTarget(target, ZValue.FromList(result), c.Frame);
            return Flow.Normal;
        });
        Reg("DELNITEM", c =>
        {
            var target = VarTarget(c, 0);
            var n = c.Expr(1).AsInteger();
            var list = ReadTarget(c, target).AsList().Clone();
            if (n >= 1 && n <= list.Count) list.RemoveAt((int)n - 1);
            c.Interp.AssignTarget(target, ZValue.FromList(list), c.Frame);
            return Flow.Normal;
        });
        Reg("ADDKEY", AddKey);
        Reg("DELKEY", c =>
        {
            var target = VarTarget(c, 0);
            var rec = ReadTarget(c, target).AsRecord().Clone();
            foreach (var key in c.TextValue(1).AsList()) rec.Remove(key.AsString());
            c.Interp.AssignTarget(target, ZValue.FromRecord(rec), c.Frame);
            return Flow.Normal;
        });
        Reg("SORT", c =>
        {
            var target = VarTarget(c, 0);
            var keep = !c.HasValue(1) || c.Expr(1).AsBool();
            if (!keep)
            {
                c.Engine.SortedLists.Remove(target);
                return Flow.Normal;
            }
            c.Engine.SortedLists.Add(target);
            var sorted = new ZList(ReadTarget(c, target).AsList().OrderBy(i => i.AsString(), StringComparer.OrdinalIgnoreCase));
            c.Interp.AssignTarget(target, ZValue.FromList(sorted), c.Frame);
            return Flow.Normal;
        }, "the sorted flag is kept for the session only");
        Reg("NEWVAR", c =>
        {
            var target = VarTarget(c, 0);
            var v = c.Engine.Variables.Set(target, ValueWithType(c, 1, out var type), c.Frame, type, forceCurrentClass: true);
            if (c.HasValue(2)) v.DefaultValue = c.Expr(2).AsString();
            return Flow.Normal;
        });
        Reg("TEMPVAR", c =>
        {
            var target = VarTarget(c, 0);
            var v = c.Engine.Variables.Set(target, ValueWithType(c, 1, out var type), c.Frame, type, c.HasValue(2) ? c.Text(2) : null);
            v.UseDefault = true;
            return Flow.Normal;
        }, "marked UseDefault (not saved); the value is also reset to the default when the profile is reloaded");
        Reg("VARFUNC", c => DefineFunction(c, inline: true));
        Reg("FUNCTION", c => DefineFunction(c, inline: false));
        Reg("RESET", Reset);
        Reg("SHOWDB", c =>
        {
            var rec = c.TextValue(0).AsRecord();
            foreach (var (k, v) in rec) c.Echo($"{k}: {v.AsString()}");
            return Flow.Normal;
        });
        Reg("SHOWTABLE", c =>
        {
            c.Echo(ZFormat.ToIndentedJson(c.TextValue(0)));
            return Flow.Normal;
        });
        Reg("NOSAVE", c =>
        {
            var v = c.Engine.Variables.Find(c.Raw(0).TrimStart('@'), c.Frame);
            if (v is not null) v.UseDefault = !(c.HasValue(1) && c.Expr(1).AsBool());
            return Flow.Normal;
        }, "variables only (sets UseDefault)");
    }

    /// <summary>
    /// The variable named by a VarName argument: <c>name</c>, <c>$local</c>, a class path, or an indirect
    /// <c>@var</c>/<c>%eval(...)</c> reference whose value is the name.
    /// </summary>
    private static string VarTarget(CommandContext c, int i)
    {
        var raw = c.Raw(i).Trim();
        if (raw.Length == 0) return raw;
        if (raw[0] == '$' && raw[1..].All(ch => Scan.IsNameChar(ch) || ch is '.' or '$')) return raw;
        if (raw.Contains('@') || raw.Contains('%')) return c.Text(i).Trim();
        return raw;
    }

    private static ZValue ReadTarget(CommandContext c, string target)
    {
        if (target.StartsWith('$'))
        {
            c.Frame.TryGetLocal(target[1..], out var local);
            return local;
        }
        var (baseName, keys) = c.Interp.SplitKeys(target, c.Frame);
        var v = c.Engine.Variables.Find(baseName, c.Frame);
        var value = v is null ? ZValue.Null : c.Engine.Variables.Read(v);
        foreach (var k in keys) Evaluator.TryGetMember(value, k, out value);
        return value;
    }

    /// <summary>Evaluates a #VAR-style value argument and the variable type its syntax implies.</summary>
    private static ZValue ValueWithType(CommandContext c, int i, out VariableType? type)
    {
        type = null;
        if (!c.Has(i)) return ZValue.Empty;
        var value = c.Expr(i);
        switch (c.Args[i].Form)
        {
            case ArgForm.Quoted:
                type = VariableType.String;
                break;
            case ArgForm.Brace:
                type = Interpreter.InferBraceType(value);
                if (type == VariableType.StringList && value.Kind == ZValueKind.String) value = ZValue.FromList(ZFormat.ParseList(value.AsString()));
                else if (type == VariableType.Record && value.Kind == ZValueKind.String) value = ZValue.FromRecord(ZFormat.ParseRecord(value.AsString()));
                break;
        }
        return value;
    }

    private static Flow Variable(CommandContext c)
    {
        if (c.Count == 0)
        {
            foreach (var v in c.Profile.All<Variable>()) c.Echo($"{v.Name} = {v.Value}");
            return Flow.Normal;
        }
        var target = VarTarget(c, 0);
        if (c.Count == 1)
        {
            var value = ReadTarget(c, target);
            c.Echo(value.Kind is ZValueKind.List or ZValueKind.Record ? $"{target} = {ZFormat.ToJson(value)}" : $"{target} = {value.AsString()}");
            return Flow.Normal;
        }
        var val = ValueWithType(c, 1, out var type);
        var className = c.HasValue(3) ? c.Text(3) : null;
        c.Interp.AssignTarget(target, val, c.Frame, type, className);
        if (c.Count > 2 && !target.StartsWith('$'))
        {
            var def = c.Expr(2).AsString();
            var v = c.Engine.Variables.Find(c.Interp.SplitKeys(target, c.Frame).Base, c.Frame);
            if (v is not null) v.DefaultValue = def == "_nodef" || def.Length == 0 ? null : def;
        }
        return Flow.Normal;
    }

    private static Flow Add(CommandContext c)
    {
        var target = VarTarget(c, 0);
        var current = ReadTarget(c, target);
        var amount = c.Expr(1);
        ZValue result;
        if ((current.IsNumeric || current.IsEmpty) && amount.IsNumeric)
            result = Evaluator.Apply(BinaryOp.Add, current.IsEmpty ? ZValue.FromInteger(0) : current, amount);
        else result = ZValue.FromString(current.AsString() + amount.AsString());
        c.Interp.AssignTarget(target, result, c.Frame);
        return Flow.Normal;
    }

    private static Flow AddItem(CommandContext c)
    {
        var target = VarTarget(c, 0);
        var list = ReadTarget(c, target).AsList().Clone();
        foreach (var item in c.Count > 1 ? [c.TextValue(1)] : Array.Empty<ZValue>())
        {
            var s = item.AsString();
            if (list.IndexOfExact(s) > 0) continue;
            if (c.Engine.SortedLists.Contains(target))
            {
                var pos = 0;
                while (pos < list.Count && string.Compare(list[pos].AsString(), s, StringComparison.OrdinalIgnoreCase) < 0) pos++;
                list.Insert(pos, item);
            }
            else list.Add(item);
        }
        c.Interp.AssignTarget(target, ZValue.FromList(list), c.Frame);
        return Flow.Normal;
    }

    private static Flow AddKey(CommandContext c)
    {
        var target = VarTarget(c, 0);
        var rec = ReadTarget(c, target);
        var record = rec.IsEmpty ? new ZRecord() : rec.AsRecord().Clone();
        if (c.Count == 2)
        {
            // #ADDKEY var {k=v|k2=v2}
            foreach (var (k, v) in c.TextValue(1).AsRecord()) record[k] = v;
        }
        else if (c.Count >= 3)
        {
            var keys = c.TextValue(1);
            var value = c.Count == 3 ? c.TextValue(2) : ZValue.FromString(c.TextFrom(2));
            if (keys.LooksLikeList && c.Args[1].Form == ArgForm.Brace)
                foreach (var k in keys.AsList()) record[k.AsString()] = value;
            else record[keys.AsString()] = value;
        }
        c.Interp.AssignTarget(target, ZValue.FromRecord(record), c.Frame);
        return Flow.Normal;
    }

    private static Flow DefineFunction(CommandContext c, bool inline)
    {
        if (c.Count == 0)
        {
            foreach (var v in c.Profile.All<Variable>().Where(v => v.Type == VariableType.Expression)) c.Echo($"{v.Name} = {v.Value}");
            return Flow.Normal;
        }
        var name = SettingName(c, 0);
        var body = c.Count > 1 ? c.Stored(1) : "";
        var cls = TargetClass(c, c.HasValue(2) ? c.Text(2) : null);
        var baseName = VariableStore.BaseName(name);
        var existing = cls.Children.OfType<Variable>().FirstOrDefault(v => string.Equals(VariableStore.BaseName(v.Name), baseName, StringComparison.OrdinalIgnoreCase))
                       ?? c.Profile.All<Variable>().FirstOrDefault(v => v.Type == VariableType.Expression && string.Equals(VariableStore.BaseName(v.Name), baseName, StringComparison.OrdinalIgnoreCase));
        var variable = existing ?? cls.Add(new Variable());
        variable.Name = name;
        variable.Type = VariableType.Expression;
        variable.Value = body;
        c.Engine.OnSettingsChanged(variable);
        return Flow.Normal;
    }

    private static Flow Reset(CommandContext c)
    {
        if (c.HasValue(0) && c.Expr(0).IsInteger)
        {
            c.Engine.Files.Rewind((int)c.Expr(0).AsInteger());
            return Flow.Normal;
        }
        var profile = c.Profile;
        IEnumerable<SettingItem> scope = profile.Root.Descendants();
        if (c.HasValue(0))
        {
            var cls = profile.FindClassByName(c.Text(0));
            if (cls is null)
            {
                c.Warn($"class \"{c.Text(0)}\" not found");
                return Flow.Normal;
            }
            scope = cls.Descendants();
        }
        foreach (var item in scope.ToList())
        {
            switch (item)
            {
                case Variable { DefaultValue: not null } v:
                    v.Value = v.DefaultValue;
                    c.Engine.OnVariableChanged(v);
                    break;
                case ClassFolder cf when cf.Flags.HasFlag(ClassFlags.EnableOnConnect):
                    cf.Enabled = true;
                    break;
                case ClassFolder cf when cf.Flags.HasFlag(ClassFlags.DisableOnConnect):
                    cf.Enabled = false;
                    break;
                case Trigger t when c.Host.TriggerControl is { } tc:
                    tc.Reset(t);
                    break;
            }
        }
        c.Engine.OnSettingsChanged(null);
        return Flow.Normal;
    }
}
