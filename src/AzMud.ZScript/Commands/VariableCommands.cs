using AzMud.Core.Model;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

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
            if (keep)
            {
                var sorted = new ZList(ReadTarget(c, target).AsList().OrderBy(i => i.AsString(), StringComparer.OrdinalIgnoreCase));
                c.Interp.AssignTarget(target, ZValue.FromList(sorted), c.Frame);
            }
            if (target.StartsWith('$')) return Flow.Normal;
            if (c.Engine.Variables.Find(c.Interp.SplitKeys(target, c.Frame).Base, c.Frame) is { } v && v.Sorted != keep)
            {
                v.Sorted = keep;
                c.Engine.OnVariableChanged(v);
            }
            return Flow.Normal;
        });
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
            v.Transient = true;
            return Flow.Normal;
        });
        Reg("VARFUNC", VarFunc);
        Reg("FUNCTION", Function);
        Reg("RESET", Reset);
        Reg("SHOWDB", c =>
        {
            var shown = c.TextValue(0);
            // #SHOWDB 20eq: a record of the database module.
            if (shown.Kind == ZValueKind.String && ScriptServices.For(c.Engine).Database.TryGetRecord(shown.AsString().Trim(), out var dbRecord)) shown = dbRecord;
            var rec = shown.AsRecord();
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
            // #NOSAVE name [value] [type]: the setting is not saved (Transient) unless value is non-zero.
            var name = c.Raw(0).Trim().TrimStart('@');
            var type = c.HasValue(2) ? c.Text(2).Trim().ToLowerInvariant() : "";
            SettingItem? item = type is "" or "variable" or "var" ? c.Engine.Variables.Find(name, c.Frame) : null;
            item ??= FindSettingById(c, name, type);
            if (item is null)
            {
                c.Warn($"setting \"{name}\" not found");
                return Flow.Normal;
            }
            item.Transient = !(c.HasValue(1) && c.Expr(1).AsBool());
            c.Engine.OnSettingsChanged(item);
            return Flow.Normal;
        });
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
        // A database record number (#ADD 20.Hit 2).
        if (v is null && baseName.Length > 0 && char.IsAsciiDigit(baseName[0]) && ScriptServices.For(c.Engine).Database.TryGetRecord(baseName, out var record))
            value = record;
        foreach (var k in keys)
        {
            if (value.AsObject() is { } obj) value = obj.Get(k, []);
            else Evaluator.TryGetMember(value, k, out value);
        }
        return value;
    }

    /// <summary>Evaluates a #VAR-style value argument and the variable type its syntax implies.</summary>
    private static ZValue ValueWithType(CommandContext c, int i, out VariableType? type)
    {
        type = null;
        if (!c.Has(i)) return ZValue.Empty;
        var value = c.Engine.Evaluator.ReexpandStored(c.Args[i], c.Expr(i), c.Frame);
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
            c.Echo(value.ArrayItems is { } items ? $"{target} = {items.ArrayText()}"
                : value.Kind is ZValueKind.List or ZValueKind.Record ? $"{target} = {ZFormat.ToJson(value)}" : $"{target} = {value.AsString()}");
            return Flow.Normal;
        }
        var val = ValueWithType(c, 1, out var type);
        // Class "0" is no class, as in #CLASS 0 (cMUD 3.34: #VAR zr 1 and 0 sets the existing zr to 1).
        var className = c.HasValue(3) && c.Text(3).Trim() is var cls && cls != "0" ? cls : null;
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
            result = c.Engine.Evaluator.Apply(BinaryOp.Add, current.IsEmpty ? ZValue.FromInteger(0) : current, amount, c.Frame);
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
            if (!target.StartsWith('$') && c.Engine.Variables.Find(c.Interp.SplitKeys(target, c.Frame).Base, c.Frame) is { Sorted: true })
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

    /// <summary>#FUNCTION name($a,$b) {script} [class]: a <see cref="FunctionSetting"/> called as <c>@name(args)</c>.</summary>
    private static Flow Function(CommandContext c)
    {
        if (c.Count == 0)
        {
            List<FunctionSetting>(c, fn => $"{fn.Name}{ParameterSuffix(fn.Parameters)} = {fn.Script}");
            return Flow.Normal;
        }
        var (name, parameters) = Declaration(c, 0);
        if (c.Count == 1)
        {
            var existing = c.Engine.FindFunction(name, c.Frame);
            c.Echo(existing is null ? $"Function \"{name}\" is not defined." : $"{existing.Name}{ParameterSuffix(existing.Parameters)} = {existing.Script}");
            return Flow.Normal;
        }
        var className = c.HasValue(2) ? c.Text(2) : null;
        var cls = TargetClass(c, className);
        var fn = Upsert<FunctionSetting>(cls, c.Profile, f => NameIs(f.Name, name), searchAll: className is null);
        fn.Name = name;
        fn.Parameters.Clear();
        fn.Parameters.AddRange(parameters);
        fn.Script = c.Stored(1);
        fn.Language = ScriptLanguage.ZScript;
        c.Engine.OnSettingsChanged(fn);
        return Flow.Normal;
    }

    /// <summary>
    /// #VARFUNC name($a,$b) {expression} [class]: an inline function, stored as a variable of type
    /// <see cref="VariableType.ExpandedString"/> with <see cref="Variable.Parameters"/>.
    /// </summary>
    private static Flow VarFunc(CommandContext c)
    {
        if (c.Count == 0)
        {
            foreach (var v in c.Profile.All<Variable>().Where(v => v.Type == VariableType.ExpandedString || v.Parameters.Count > 0))
                c.Echo($"{v.Name}{ParameterSuffix(v.Parameters)} = {v.Value}");
            return Flow.Normal;
        }
        var (name, parameters) = Declaration(c, 0);
        var className = c.HasValue(2) ? c.Text(2) : null;
        var cls = TargetClass(c, className);
        var variable = cls.Children.OfType<Variable>().FirstOrDefault(v => NameIs(v.Name, name))
                       ?? (className is null ? c.Engine.Variables.Find(name, c.Frame) : null);
        var created = variable is null;
        variable ??= cls.Add(new Variable());
        variable.Name = name;
        variable.Parameters.Clear();
        variable.Parameters.AddRange(parameters);
        // cMUD types a #VARFUNC by its delimiters: {..} expanded string, ".." literal, (..) number, none Auto (which is
        // evaluated on read when it looks like an expression: #VARFUNC B @A+1 reads as 2).
        var form = c.Count > 1 ? c.Args[1].Form : ArgForm.Brace;
        variable.Type = form switch
        {
            ArgForm.Brace => VariableType.ExpandedString,
            ArgForm.Quoted => VariableType.String,
            ArgForm.Paren => VariableType.Integer,
            _ => VariableType.Auto,
        };
        variable.Value = c.Count <= 1 ? "" : form == ArgForm.Paren ? c.Engine.SubstituteStored(c.Args[1].Content, c.Frame) : c.Stored(1);
        if (created) c.Engine.OnVariableCreated(variable);
        else c.Engine.OnVariableChanged(variable);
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
