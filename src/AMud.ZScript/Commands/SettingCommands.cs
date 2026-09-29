using AMud.Core.Model;
using AMud.ZScript.Runtime;
using AMud.ZScript.Syntax;
using ModelEventHandler = AMud.Core.Model.EventHandler;

namespace AMud.ZScript.Commands;

/// <summary>Creating, changing and removing settings: aliases, triggers, classes, keys, alarms, events, buttons, paths.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterSettings()
    {
        Reg("ALIAS", Alias);
        Reg("UNALIAS", c => RemoveSetting<Alias>(c, a => NameIs(a.Name, c.Text(0))));

        foreach (var name in new[] { "TRIGGER", "ACTION", "TEMP", "REGEX", "ONINPUT", "MXPTRIG" })
            Reg(name, DefineTrigger).Shape = TriggerShape;
        CommandTable.Get("REGEX").Shape = TriggerShape;
        Reg("CONDITION", Condition).Shape = TriggerShape;
        Reg("UNTRIGGER", c => RemoveSetting<Trigger>(c, t => string.Equals(t.Name, c.Raw(0), StringComparison.OrdinalIgnoreCase) || t.Pattern == c.Raw(0)));

        Reg("CLASS", Class, "the 'remove', 'hidden' and 'menu' class options are not modelled");
        Reg("T+", c => Toggle(c, true));
        Reg("T-", c => Toggle(c, false));
        Reg("UNCLASS", c =>
        {
            if (c.Profile.FindClassByName(c.Text(0)) is not { Parent: { } parent } cls) return NotFound(c, "class");
            foreach (var child in cls.Children.ToList()) parent.Add(child);
            parent.Remove(cls);
            if (ReferenceEquals(c.Engine.DefaultClass, cls)) c.Engine.DefaultClass = null;
            c.Engine.OnSettingsChanged(null);
            return Flow.Normal;
        });
        Reg("DELCLASS", c =>
        {
            if (c.Profile.FindClassByName(c.Text(0)) is not { Parent: { } parent } cls) return NotFound(c, "class");
            parent.Remove(cls);
            if (ReferenceEquals(c.Engine.DefaultClass, cls)) c.Engine.DefaultClass = null;
            c.Engine.OnSettingsChanged(null);
            return Flow.Normal;
        });

        Reg("KEY", Key, "the append/nosend/chain options are not modelled by macros");
        Reg("UNKEY", c => RemoveSetting<Macro>(c, m => string.Equals(m.Key, KeyName(c.Text(0)), StringComparison.OrdinalIgnoreCase)));

        Reg("ALARM", Alarm).Shape = (tokens, _) =>
        {
            var hasId = tokens.Count >= 2 && !IsBlockLike(tokens[0]) && tokens[1].Form == ArgForm.Brace;
            return tokens.Select((_, i) => (hasId ? i - 1 : i) switch
            {
                -1 => ParamKind.Name,
                0 => ParamKind.Alarm,
                1 => ParamKind.CommandStore,
                _ => ParamKind.ClassName,
            }).ToArray();
        };

        Reg("EVENT", Event);
        Reg("UNEVENT", c => RemoveSetting<ModelEventHandler>(c, e => string.Equals(e.EventName, c.Text(0), StringComparison.OrdinalIgnoreCase), all: true));
        Reg("RAISEEVENT", c =>
        {
            var args = Enumerable.Range(1, Math.Max(0, c.Count - 1)).Select(c.Text).ToArray();
            c.Host.RaiseEvent(c.Text(0), args);
            return Flow.Normal;
        });

        Reg("BUTTON", Button, "defines push/toggle buttons (id, caption, commands) or clicks one; the full export form is not supported");
        Reg("UNBUTTON", c =>
        {
            var id = c.Text(0);
            var buttons = c.Profile.All<Button>().ToList();
            var target = int.TryParse(id, out var n) && n >= 1 && n <= buttons.Count
                ? buttons[n - 1]
                : buttons.FirstOrDefault(b => string.Equals(b.Name, id, StringComparison.OrdinalIgnoreCase) || b.Caption == id);
            return Remove(c, target, "button");
        });

        Reg("PATH", Path);
        Reg("UNPATH", c => RemoveSetting<PathSetting>(c, p => string.Equals(p.Name, c.Text(0), StringComparison.OrdinalIgnoreCase)));
        Reg("GAUGE", Gauge);
        Reg("STATUS", Status, "stored as a status bar item and shown with IClientHost.SetStatus");

        Reg("STATE", State);
        Reg("SET", Set);
        Reg("KILLALL", c =>
        {
            foreach (var child in c.Profile.Root.Children.ToList()) c.Profile.Root.Remove(child);
            c.Engine.DefaultClass = null;
            c.Engine.OnSettingsChanged(null);
            return Flow.Normal;
        }, "removes every setting in the profile");
        Reg("RENAME", Rename);
        Reg("DIRECTION", Direction, "directions are stored in the profile options, not as settings");
        Reg("UNDIR", c =>
        {
            var text = c.Text(0);
            if (text.Length > 0 && c.Engine.Directions.Remove(text[0])) c.Engine.Directions.Save(c.Profile);
            return Flow.Normal;
        });

        Unsupported("MENU", "aMUD has no speed-menu settings yet");
        Unsupported("UNMENU", "aMUD has no speed-menu settings yet");
        Unsupported("TAB", "tab-completion words are handled by the UI");
        Unsupported("UNTAB", "tab-completion words are handled by the UI");
    }

    // ------------------------------------------------------------------ helpers

    private static bool NameIs(string settingName, string name) =>
        string.Equals(VariableStore.BaseName(settingName), VariableStore.BaseName(name), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The name argument of a setting command. A named-parameter list (<c>kk($target)</c>) is kept literally while
    /// the name part is expanded (so <c>$spell($target)</c> gives <c>heal($target)</c>).
    /// </summary>
    private static string SettingName(CommandContext c, int i)
    {
        var raw = c.Raw(i);
        var paren = raw.IndexOf('(');
        if (paren > 0 && raw.EndsWith(')'))
        {
            var basePart = raw[..paren];
            var expanded = basePart.Contains('$') || basePart.Contains('@') || basePart.Contains('%')
                ? c.RenderText(c.Engine.SubstituteStored(basePart, c.Frame))
                : basePart;
            return expanded.Trim() + raw[paren..];
        }
        return c.Engine.SubstituteStored(c.Text(i), c.Frame).Trim();
    }

    /// <summary>The class for a new setting: the named class (created if needed), else the default class, else the root.</summary>
    internal static ClassFolder TargetClass(CommandContext c, string? className)
    {
        if (string.IsNullOrWhiteSpace(className)) return c.Engine.DefaultClass is { Parent: not null } d ? d : c.Profile.Root;
        return c.Engine.Variables.ResolveClassForCreatePublic(className.Trim(), c.Frame);
    }

    private static Flow NotFound(CommandContext c, string what)
    {
        c.Warn($"{what} \"{c.Text(0)}\" not found");
        return Flow.Normal;
    }

    private static Flow Remove(CommandContext c, SettingItem? item, string what)
    {
        if (item?.Parent is null) return NotFound(c, what);
        item.Parent.Remove(item);
        c.Engine.OnSettingsChanged(item);
        return Flow.Normal;
    }

    private static Flow RemoveSetting<T>(CommandContext c, Func<T, bool> match, bool all = false) where T : SettingItem
    {
        IEnumerable<T> candidates = c.Profile.All<T>();
        if (c.HasValue(1) && c.Profile.FindClassByName(c.Text(1)) is { } cls) candidates = cls.Descendants().OfType<T>();
        var found = candidates.Where(match).ToList();
        if (found.Count == 0) return NotFound(c, typeof(T).Name.ToLowerInvariant());
        foreach (var item in all ? found : found.Take(1))
        {
            item.Parent?.Remove(item);
            c.Engine.OnSettingsChanged(item);
        }
        return Flow.Normal;
    }

    private static T Upsert<T>(ClassFolder cls, Profile profile, Func<T, bool> match, bool searchAll = true) where T : SettingItem, new()
    {
        var existing = cls.Children.OfType<T>().FirstOrDefault(match) ?? (searchAll ? profile.All<T>().FirstOrDefault(match) : null);
        return existing ?? cls.Add(new T());
    }

    private static void List<T>(CommandContext c, Func<T, string> describe) where T : SettingItem
    {
        var items = c.Profile.All<T>().ToList();
        if (items.Count == 0) c.Echo($"No {typeof(T).Name.ToLowerInvariant()}s defined.");
        foreach (var item in items) c.Echo(describe(item));
    }

    // ------------------------------------------------------------------ aliases

    private static Flow Alias(CommandContext c)
    {
        if (c.Count == 0)
        {
            List<Alias>(c, a => $"{a.Name} = {a.Script}");
            return Flow.Normal;
        }
        var name = SettingName(c, 0);
        if (c.Count == 1)
        {
            var a = c.Engine.FindAlias(VariableStore.BaseName(name));
            c.Echo(a is null ? $"Alias \"{name}\" is not defined." : $"{a.Name} = {a.Script}");
            return Flow.Normal;
        }
        var cls = TargetClass(c, c.HasValue(2) ? c.Text(2) : null);
        var alias = Upsert<Alias>(cls, c.Profile, a => NameIs(a.Name, name), searchAll: !c.HasValue(2));
        alias.Name = name;
        alias.Script = c.Stored(1);
        c.Engine.OnSettingsChanged(alias);
        return Flow.Normal;
    }

    // ------------------------------------------------------------------ triggers

    /// <summary>
    /// Argument shape of trigger commands: <c>[id] {pattern} {commands} [class] [options]</c>. The first argument is
    /// an id when it is not braced and is followed by a braced pattern and a braced command block.
    /// </summary>
    private static ParamKind[] TriggerShape(IReadOnlyList<ArgToken> tokens, string text)
    {
        var hasId = HasTriggerId(tokens.Select(t => t.Form).ToList());
        return tokens.Select((_, i) => (hasId ? i - 1 : i) switch
        {
            -1 => ParamKind.Name,
            0 => ParamKind.Pattern,
            1 => ParamKind.CommandStore,
            2 => ParamKind.ClassName,
            _ => ParamKind.String,
        }).ToArray();
    }

    private static bool HasTriggerId(IReadOnlyList<ArgForm> forms) =>
        forms.Count >= 3 && forms[0] is not (ArgForm.Brace or ArgForm.Paren) &&
        forms[1] is ArgForm.Brace or ArgForm.Paren && forms[2] == ArgForm.Brace;

    /// <summary>Applies a trigger option string list (<c>nocr|prompt|case|stop|pri=10|regex|Skip|Param=5...</c>).</summary>
    private static void ApplyTriggerOptions(Trigger t, string options, Action<TriggerConditionType, int>? state0 = null)
    {
        var param = 0;
        TriggerConditionType? type = null;
        foreach (var raw in options.Split('|', ',', ' '))
        {
            var word = raw.Trim();
            if (word.Length == 0) continue;
            var eq = word.IndexOf('=');
            var key = (eq > 0 ? word[..eq] : word).ToLowerInvariant();
            var value = eq > 0 ? word[(eq + 1)..] : "";
            switch (key)
            {
                case "nocr": t.Flags &= ~TriggerFlags.OnLine; break;
                case "prompt": t.Flags |= TriggerFlags.OnPrompt; break;
                case "cr" or "newline": t.Flags |= TriggerFlags.OnLine; break;
                case "case": t.Flags |= TriggerFlags.CaseSensitive; break;
                case "color" or "ansi": t.Flags |= TriggerFlags.MatchColor; break;
                case "stop": t.Flags |= TriggerFlags.StopFurther; break;
                case "repeat": t.Flags |= TriggerFlags.RepeatMatches; break;
                case "temp": t.Flags |= TriggerFlags.Temporary; break;
                case "disable": t.Enabled = false; break;
                case "regex": t.PatternType = TriggerPatternType.Regex; break;
                case "verbatim": t.Pattern = VerbatimPattern(t.Pattern); break;
                case "pri" or "priority": if (int.TryParse(value, out var pri)) t.Priority = pri; break;
                case "param": int.TryParse(value, out param); break;
                default:
                    if (ParseStateType(key) is { } st) type = st;
                    break;
            }
        }
        if (type is { } tt) t.TriggerType = tt;
        if (type == TriggerConditionType.CommandInput) t.Flags = (t.Flags & ~TriggerFlags.OnLine) | TriggerFlags.OnInput;
        state0?.Invoke(t.TriggerType, param);
    }

    private static string VerbatimPattern(string pattern)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var ch in pattern)
        {
            if (!char.IsLetterOrDigit(ch) && ch != ' ') sb.Append('~');
            sb.Append(ch);
        }
        return sb.ToString();
    }

    /// <summary>Maps a trigger/condition type keyword to a state type.</summary>
    private static TriggerConditionType? ParseStateType(string keyword) => keyword.ToLowerInvariant() switch
    {
        "pattern" => TriggerConditionType.Pattern,
        "exp" or "expression" => TriggerConditionType.Expression,
        "alarm" => TriggerConditionType.Alarm,
        "input" or "command input" or "commandinput" or "oninput" => TriggerConditionType.CommandInput,
        "skip" => TriggerConditionType.Skip,
        "wait" => TriggerConditionType.Wait,
        "looppat" or "looppattern" => TriggerConditionType.LoopPattern,
        "looplines" => TriggerConditionType.LoopLines,
        "loopexp" => TriggerConditionType.LoopExpression,
        "dur" or "duration" => TriggerConditionType.Duration,
        "manual" => TriggerConditionType.Manual,
        "within" => TriggerConditionType.WithinLines,
        "reparse" => TriggerConditionType.Reparse,
        "mxp" => TriggerConditionType.Mxp,
        "telnet" => TriggerConditionType.Telnet,
        "gmcp" => TriggerConditionType.Gmcp,
        _ => null,
    };

    private static Flow DefineTrigger(CommandContext c)
    {
        var command = c.Statement.Command.Name;
        if (c.Count == 0)
        {
            List<Trigger>(c, t => $"{(t.Name.Length > 0 ? t.Name + ": " : "")}{{{t.Pattern}}} = {t.Script}");
            return Flow.Normal;
        }
        var hasId = HasTriggerId(c.Args.Select(a => a.Form).ToList());
        var offset = hasId ? 1 : 0;
        var id = hasId ? c.Text(0) : "";
        var patternArg = c.Args[offset];
        var isExpression = patternArg.Form == ArgForm.Paren;
        var pattern = c.Engine.SubstituteStored(isExpression ? patternArg.Content : c.Raw(offset), c.Frame);
        var script = c.Count > offset + 1 ? c.Stored(offset + 1) : "";
        var className = c.HasValue(offset + 2) ? c.Text(offset + 2) : null;
        var options = c.Count > offset + 3 ? string.Join('|', Enumerable.Range(offset + 3, c.Count - offset - 3).Select(c.Text)) : "";
        var cls = TargetClass(c, className);

        var trigger = Upsert<Trigger>(cls, c.Profile,
            t => hasId ? string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase) : t.Name.Length == 0 && t.Pattern == pattern,
            searchAll: className is null);
        trigger.Name = id;
        trigger.Pattern = pattern;
        trigger.Script = script;
        trigger.Conditions.Clear();
        trigger.Flags = TriggerFlags.Default;
        trigger.PatternType = command == "REGEX" ? TriggerPatternType.Regex : TriggerPatternType.ZMud;
        trigger.TriggerType = isExpression ? TriggerConditionType.Expression : TriggerConditionType.Pattern;
        switch (command)
        {
            case "TEMP":
                trigger.Flags |= TriggerFlags.Temporary;
                break;
            case "ONINPUT":
                trigger.Flags = TriggerFlags.OnInput;
                trigger.TriggerType = TriggerConditionType.CommandInput;
                break;
            case "MXPTRIG":
                trigger.TriggerType = TriggerConditionType.Mxp;
                break;
        }
        ApplyTriggerOptions(trigger, options);
        // &var captures only happen when the script runs, so make sure there is one.
        if (trigger.Script.Length == 0 && trigger.PatternType == TriggerPatternType.ZMud && pattern.Contains('&')) trigger.Script = "#NOOP";
        c.Engine.LastTrigger = trigger;
        c.Engine.OnSettingsChanged(trigger);
        return Flow.Normal;
    }

    private static Flow Condition(CommandContext c)
    {
        var hasId = HasTriggerId(c.Args.Select(a => a.Form).ToList());
        var offset = hasId ? 1 : 0;
        Trigger? trigger;
        if (hasId)
        {
            var id = c.Text(0);
            trigger = c.Profile.All<Trigger>().FirstOrDefault(t => string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase) || t.Pattern == id);
        }
        else trigger = c.Engine.LastTrigger is { Parent: not null } last ? last : null;
        if (trigger is null)
        {
            c.Error("no trigger to add a condition to");
            return Flow.Normal;
        }
        if (c.Count <= offset) return Flow.Normal;
        var patternArg = c.Args[offset];
        var condition = new TriggerCondition
        {
            Pattern = c.Engine.SubstituteStored(patternArg.Form == ArgForm.Paren ? patternArg.Content : c.Raw(offset), c.Frame),
            Script = c.Count > offset + 1 ? c.Stored(offset + 1) : "",
            ConditionType = patternArg.Form == ArgForm.Paren ? TriggerConditionType.Expression : TriggerConditionType.Pattern,
        };
        var options = c.Count > offset + 2 ? string.Join('|', Enumerable.Range(offset + 2, c.Count - offset - 2).Select(c.Text)) : "";
        var scratch = new Trigger { Pattern = condition.Pattern };
        var param = 0;
        ApplyTriggerOptions(scratch, options, (_, p) => param = p);
        condition.Flags = scratch.Flags;
        condition.PatternType = scratch.PatternType;
        condition.Param = param;
        if (scratch.TriggerType != TriggerConditionType.Pattern) condition.ConditionType = scratch.TriggerType;
        trigger.Conditions.Add(condition);
        c.Engine.OnSettingsChanged(trigger);
        return Flow.Normal;
    }

    // ------------------------------------------------------------------ classes

    private static readonly string[] ClassOptions = ["enable", "disable", "remove", "hidden", "menu", "setdef"];

    private static Flow Class(CommandContext c)
    {
        if (c.Count == 0)
        {
            foreach (var cls in c.Profile.All<ClassFolder>())
                c.Echo($"{cls.FullPath}: {(cls.Enabled ? "enabled" : "disabled")}");
            return Flow.Normal;
        }
        var name = c.Text(0).Trim();
        if (c.Count == 1)
        {
            c.Engine.DefaultClass = name is "" or "0" ? null : c.Engine.Variables.ResolveClassForCreatePublic(name, c.Frame);
            c.Engine.OnSettingsChanged(null);
            return Flow.Normal;
        }
        var target = c.Engine.Variables.ResolveClassForCreatePublic(name, c.Frame);
        var second = c.Text(1).Trim();
        var words = second.Split(['|', ',', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 0 && words.All(w => ClassOptions.Contains(w.ToLowerInvariant())))
        {
            foreach (var w in words)
            {
                switch (w.ToLowerInvariant())
                {
                    case "enable": target.Flags |= ClassFlags.EnableOnConnect; break;
                    case "disable": target.Flags |= ClassFlags.DisableOnConnect; break;
                }
            }
        }
        else target.Enabled = c.Expr(1).AsBool();
        c.Engine.OnSettingsChanged(target);
        return Flow.Normal;
    }

    /// <summary>#T+/#T-: enables or disables a class (searched first) or the setting with that id.</summary>
    private static Flow Toggle(CommandContext c, bool enable)
    {
        var name = c.Text(0).Trim();
        var type = c.HasValue(1) ? c.Text(1).Trim().ToLowerInvariant() : "";
        var item = FindSettingById(c, name, type);
        if (item is null) return NotFound(c, "class or setting");
        item.Enabled = enable;
        c.Engine.OnSettingsChanged(item is ClassFolder ? null : item);
        return Flow.Normal;
    }

    /// <summary>Finds a setting by id for #T+, #T-, %class, %trigger...: classes first, then other kinds.</summary>
    internal static SettingItem? FindSettingById(CommandContext c, string name, string type = "") =>
        FindSettingById(c.Profile, name, type);

    internal static SettingItem? FindSettingById(Profile profile, string name, string type = "")
    {
        if (name.Length == 0) return null;
        bool Wants(string t) => type.Length == 0 || type == t;
        if (Wants("class") || Wants("module"))
        {
            var path = name.StartsWith("//", StringComparison.Ordinal) ? name[2..] : name.StartsWith('/') ? name[1..] : name;
            var cls = name.Contains('/') ? profile.Root.ResolveClass(path) : profile.FindClassByName(name);
            if (cls is not null) return cls;
        }
        var all = profile.Root.Descendants().ToList();
        if (Wants("trigger"))
            if (all.OfType<Trigger>().FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase) || t.Pattern == name) is { } t) return t;
        if (Wants("alias"))
            if (all.OfType<Alias>().FirstOrDefault(a => NameIs(a.Name, name)) is { } a) return a;
        if (Wants("variable") || Wants("var"))
            if (all.OfType<Variable>().FirstOrDefault(v => NameIs(v.Name, name)) is { } v) return v;
        if (Wants("alarm"))
            if (all.OfType<Alarm>().FirstOrDefault(al => string.Equals(al.Name, name, StringComparison.OrdinalIgnoreCase)) is { } al) return al;
        if (Wants("macro") || Wants("key"))
            if (all.OfType<Macro>().FirstOrDefault(m => string.Equals(m.Key, KeyName(name), StringComparison.OrdinalIgnoreCase)) is { } m) return m;
        if (Wants("button"))
            if (all.OfType<Button>().FirstOrDefault(b => string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase)) is { } b) return b;
        if (Wants("event"))
            if (all.OfType<ModelEventHandler>().FirstOrDefault(e => string.Equals(e.EventName, name, StringComparison.OrdinalIgnoreCase)) is { } e) return e;
        if (Wants("path"))
            if (all.OfType<PathSetting>().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) is { } p) return p;
        if (Wants("status"))
            if (all.OfType<StatusBarItem>().FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) is { } s) return s;
        if (Wants("gauge"))
            if (all.OfType<Gauge>().FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)) is { } g) return g;
        return null;
    }

    // ------------------------------------------------------------------ keys, alarms, events, buttons

    private static string KeyName(string key) => key.Trim().TrimStart('<').TrimEnd('>').ToUpperInvariant();

    private static Flow Key(CommandContext c)
    {
        if (c.Count == 0)
        {
            List<Macro>(c, m => $"{m.Key} = {m.Script}");
            return Flow.Normal;
        }
        var key = KeyName(c.Text(0));
        var cls = TargetClass(c, c.HasValue(2) ? c.Text(2) : null);
        var macro = Upsert<Macro>(cls, c.Profile, m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase));
        macro.Key = key;
        macro.Script = c.Stored(1);
        c.Engine.OnSettingsChanged(macro);
        return Flow.Normal;
    }

    private static Flow Alarm(CommandContext c)
    {
        if (c.Count == 0)
        {
            List<Alarm>(c, a => $"{(a.Name.Length > 0 ? a.Name + ": " : "")}{{{a.TimeSpec}}} = {a.Script}");
            return Flow.Normal;
        }
        var hasId = c.Count >= 2 && c.Args[0].Form is not (ArgForm.Brace or ArgForm.Paren) && c.Args[1].Form == ArgForm.Brace;
        var offset = hasId ? 1 : 0;
        var id = hasId ? c.Text(0) : "";
        var spec = c.Raw(offset).Trim();
        if (spec.Contains('@') || spec.Contains('%')) spec = c.RenderText(spec).Trim();
        var profile = c.Profile;
        if (hasId && c.Count == 2)
        {
            // #ALARM id {pattern}: change the pattern of an existing alarm.
            var existing = profile.All<Alarm>().FirstOrDefault(a => string.Equals(a.Name, id, StringComparison.OrdinalIgnoreCase));
            if (existing is null) return NotFound(c, "alarm");
            existing.TimeSpec = spec;
            existing.Temporary = spec.StartsWith('+');
            c.Engine.OnSettingsChanged(existing);
            return Flow.Normal;
        }
        var cls = TargetClass(c, c.HasValue(offset + 2) ? c.Text(offset + 2) : null);
        var alarm = Upsert<Alarm>(cls, profile, a => hasId ? string.Equals(a.Name, id, StringComparison.OrdinalIgnoreCase) : a.Name.Length == 0 && a.TimeSpec == spec);
        alarm.Name = id;
        alarm.TimeSpec = spec;
        alarm.Script = c.Count > offset + 1 ? c.Stored(offset + 1) : "";
        alarm.Temporary = spec.StartsWith('+');
        c.Engine.OnSettingsChanged(alarm);
        return Flow.Normal;
    }

    private static Flow Event(CommandContext c)
    {
        if (c.Count == 0)
        {
            List<ModelEventHandler>(c, e => $"{e.EventName}({string.Join(", ", e.Parameters)}) = {e.Script}");
            return Flow.Normal;
        }
        var name = SettingName(c, 0);
        var eventName = VariableStore.BaseName(name);
        var cls = TargetClass(c, c.HasValue(2) ? c.Text(2) : null);
        var handler = cls.Children.OfType<ModelEventHandler>().FirstOrDefault(e => string.Equals(e.EventName, eventName, StringComparison.OrdinalIgnoreCase))
                      ?? cls.Add(new ModelEventHandler());
        handler.EventName = eventName;
        handler.Parameters.Clear();
        handler.Parameters.AddRange(VariableStore.DeclaredParameters(name));
        handler.Script = c.Count > 1 ? c.Stored(1) : "";
        c.Engine.OnSettingsChanged(handler);
        return Flow.Normal;
    }

    private static Flow Button(CommandContext c)
    {
        if (c.Count == 0)
        {
            List<Button>(c, b => $"{b.Name}: {b.Caption} = {b.Script}");
            return Flow.Normal;
        }
        var id = c.Text(0);
        var buttons = c.Profile.All<Button>().ToList();
        var existing = int.TryParse(id, out var n) && n >= 1 && n <= buttons.Count
            ? buttons[n - 1]
            : buttons.FirstOrDefault(b => string.Equals(b.Name, id, StringComparison.OrdinalIgnoreCase));
        if (c.Count == 1)
        {
            // Click the button.
            if (existing is null) return NotFound(c, "button");
            var script = existing.IsToggle && existing.OffScript is { } off && !existing.Enabled ? off : existing.Script;
            if (script.Length > 0) c.Host.RunScript(script, existing.Language, new Core.Scripting.ScriptContext { Source = existing });
            return Flow.Normal;
        }
        var button = existing is not null && id != "0" ? existing : TargetClass(c, null).Add(new Button { Name = int.TryParse(id, out _) ? "" : id });
        button.Caption = c.Text(1);
        if (c.Count > 2) button.Script = c.Stored(2);
        if (c.Count > 3)
        {
            button.OffCaption = c.Text(3);
            button.IsToggle = true;
        }
        if (c.Count > 4) button.OffScript = c.Stored(4);
        c.Engine.OnSettingsChanged(button);
        return Flow.Normal;
    }

    // ------------------------------------------------------------------ paths, gauges, status

    private static Flow Path(CommandContext c)
    {
        var walker = c.Engine.Speedwalk;
        if (c.Count == 0)
        {
            c.Echo(walker.Recording is null ? "No path is being recorded." : $"Current path: .{walker.RecordedPath}");
            return Flow.Normal;
        }
        var name = c.Text(0).Trim();
        var value = c.Count > 1 ? c.Text(1).Trim() : walker.RecordedPath;
        if (value.Length > 0 && value[0] == c.Profile.Syntax.SpeedwalkChar) value = value[1..];
        var path = Upsert<PathSetting>(TargetClass(c, null), c.Profile, p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        path.Name = name;
        path.Speedwalk = value;
        c.Engine.OnSettingsChanged(path);
        return Flow.Normal;
    }

    private static Flow Gauge(CommandContext c)
    {
        var id = c.Text(0);
        var cls = TargetClass(c, c.HasValue(5) ? c.Text(5) : null);
        var gauge = Upsert<Gauge>(cls, c.Profile, g => string.Equals(g.Name, id, StringComparison.OrdinalIgnoreCase));
        gauge.Name = id;
        if (c.Count > 1) gauge.Caption = c.Text(1);
        if (c.Count > 2) gauge.ValueExpression = c.Raw(2);
        if (c.Count > 3) gauge.MaxExpression = c.Raw(3);
        if (c.HasValue(6)) gauge.Color = c.Text(6);
        c.Engine.OnSettingsChanged(gauge);
        return Flow.Normal;
    }

    private static Flow Status(CommandContext c)
    {
        if (c.Count == 0)
        {
            List<StatusBarItem>(c, s => $"{s.Name}: {s.Expression}");
            return Flow.Normal;
        }
        var definition = c.Raw(0);
        var id = c.HasValue(2) ? c.Text(2) : "";
        var cls = TargetClass(c, c.HasValue(1) ? c.Text(1) : null);
        var item = Upsert<StatusBarItem>(cls, c.Profile, s => string.Equals(s.Name, id, StringComparison.OrdinalIgnoreCase));
        item.Name = id;
        item.Expression = definition;
        c.Engine.OnSettingsChanged(item);
        c.Host.SetStatus(c.RenderText(definition));
        return Flow.Normal;
    }

    // ------------------------------------------------------------------ trigger states

    private static Trigger? FindTrigger(CommandContext c, string id) =>
        c.Profile.All<Trigger>().FirstOrDefault(t => string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase) || t.Pattern == id);

    private static Flow State(CommandContext c)
    {
        Trigger? trigger;
        int? state = null;
        if (c.Count == 0) trigger = c.Engine.LastTrigger;
        else if (c.Count == 1 && c.Expr(0).IsInteger)
        {
            trigger = c.Engine.LastTrigger;
            state = c.Expr(0).AsInt32();
        }
        else
        {
            trigger = FindTrigger(c, c.Text(0));
            if (c.Count > 1) state = c.Expr(1).AsInt32();
        }
        if (trigger is null) return NotFound(c, "trigger");
        if (c.Host.TriggerControl is not { } control)
        {
            c.Warn("trigger states are not supported by this host");
            return Flow.Normal;
        }
        if (state is { } s and > 0) control.SetState(trigger, s);
        else control.Reset(trigger);
        return Flow.Normal;
    }

    private static Flow Set(CommandContext c)
    {
        Trigger? trigger;
        var index = 0;
        if (c.Count > 0 && !c.Expr(0).IsInteger)
        {
            trigger = FindTrigger(c, c.Text(0));
            index = 1;
        }
        else trigger = c.Engine.LastTrigger;
        if (trigger is null) return NotFound(c, "trigger");
        var state = c.Has(index) ? c.Expr(index).AsInt32() : 0;
        var value = !c.HasValue(index + 1) || c.Expr(index + 1).AsBool();
        if (c.Host.TriggerControl is not { } control)
        {
            c.Warn("trigger states are not supported by this host");
            return Flow.Normal;
        }
        if (state < 0) state = control.GetState(trigger);
        control.SetCondition(trigger, state, value);
        return Flow.Normal;
    }

    private static Flow Rename(CommandContext c)
    {
        var oldName = c.Raw(0).Trim();
        var newName = c.Raw(1).Trim().TrimStart('@', '.');
        SettingItem? item = oldName switch
        {
            ['@', ..] => c.Engine.Variables.Find(oldName[1..], c.Frame),
            ['.', ..] => c.Engine.Speedwalk.FindPath(oldName[1..]),
            _ => c.Profile.All<Alias>().FirstOrDefault(a => NameIs(a.Name, oldName)),
        };
        if (item is null) return NotFound(c, "setting");
        var paren = item.Name.IndexOf('(');
        item.Name = paren > 0 && !newName.Contains('(') ? newName + item.Name[paren..] : newName;
        c.Engine.OnSettingsChanged(item);
        return Flow.Normal;
    }

    private static Flow Direction(CommandContext c)
    {
        var chars = c.Text(0).Trim();
        if (chars.Length == 0) return Flow.Normal;
        var commands = c.TextValue(1).AsList().Strings.Where(s => s.Length > 0).ToList();
        var mapDir = c.HasValue(2) ? DirectionTable.ParseMapDirection(c.Text(2)) : commands.Count > 0 ? DirectionTable.ParseMapDirection(commands[0]) : Core.Mapping.Direction.Other;
        c.Engine.Directions.Define(chars[0], chars.Length > 1 ? chars[1] : null, commands, mapDir);
        c.Engine.Directions.Save(c.Profile);
        return Flow.Normal;
    }
}
