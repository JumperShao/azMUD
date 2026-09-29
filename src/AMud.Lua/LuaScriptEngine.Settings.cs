using System.Globalization;
using System.Text.RegularExpressions;
using AMud.Core.Model;
using AMud.Core.Scripting;
using KeraLua;
using LuaState = KeraLua.Lua;
using EventHandler = AMud.Core.Model.EventHandler;

namespace AMud.Lua;

public sealed partial class LuaScriptEngine
{
    private const string CallbackComment = "Created by a Lua script; calls a Lua function (removed when the session closes)";
    private static readonly Regex CallbackBody = new("^return amud\\._invoke\\(\"([0-9a-fA-F]+)\", \\.\\.\\.\\)$", RegexOptions.CultureInvariant);

    /// <summary>Settings whose script calls a Lua function; they cannot survive the Lua state, so they are removed on dispose.</summary>
    private readonly HashSet<SettingItem> _callbackItems = new(ReferenceEqualityComparer.Instance);

    /// <summary>cMUD object properties that aMUD's model does not store; values are kept in memory so scripts can read them back.</summary>
    private static readonly HashSet<string> UnmodelledProperties = new(StringComparer.Ordinal)
    {
        "autoappend", "parsearg", "sorted", "submenu", "setdef", "isexternal", "haswindow", "isvisible", "attachcommand",
        "showstatbar", "trigcolor", "verbatim", "subclass", "showinbar", "showinwin", "toggle", "panelnum", "boolval",
        "butw", "buth", "butl", "butt", "autosize", "autopos", "offcol", "oncol", "transparent", "explore", "doinset",
        "bitname", "margin", "tooltip", "iconleft", "alignright", "dostack", "gaugelowcol", "gaugebackcol", "gaugelow",
        "textcol", "seper", "multistate", "ismenu", "isgauge", "showbar",
    };

    private static readonly Dictionary<string, object?> UnmodelledDefaults = new(StringComparer.Ordinal)
    {
        ["autoappend"] = false, ["parsearg"] = true, ["sorted"] = false, ["submenu"] = false, ["setdef"] = false,
        ["isexternal"] = false, ["haswindow"] = false, ["isvisible"] = true, ["attachcommand"] = true, ["showstatbar"] = true,
        ["trigcolor"] = 0L, ["verbatim"] = false, ["showinbar"] = true, ["showinwin"] = false, ["transparent"] = true,
        ["autosize"] = true, ["autopos"] = true, ["seper"] = false, ["multistate"] = false, ["ismenu"] = false,
        ["isgauge"] = false, ["showbar"] = true, ["panelnum"] = 1L,
    };

    private readonly Dictionary<(SettingItem, string), object?> _extraProperties = new();

    private void RegisterSettingNatives(LuaState L, int t)
    {
        Add(L, t, "sget", l => { PushValue(l, GetProperty(ItemOf(l, 1, "object"), Str(l, 2, "object"))); return 1; });
        Add(L, t, "sset", l =>
        {
            var item = ItemOf(l, 1, "object");
            SetProperty(item, Str(l, 2, "object"), ToObject(l, 3), "object");
            Host.NotifySettingsChanged(item);
            return 0;
        });
        Add(L, t, "sdescribe", l => { l.PushString(DescribeObject(ItemOf(l, 1, "object"))); return 1; });
        Add(L, t, "snotify", l => { Host.NotifySettingsChanged(ItemOf(l, 1, "object")); return 0; });
        Add(L, t, "sremove", l =>
        {
            var item = ItemOf(l, 1, "object:remove");
            if (item is ClassFolder { IsRoot: true }) throw new LuaApiException("the root class cannot be removed");
            item.Parent?.Remove(item);
            Host.NotifySettingsChanged(item);
            if (_callbackItems.Remove(item)) l.PushString(item.Id);
            else l.PushNil();
            return 1;
        });
        Add(L, t, "sexecute", NExecuteSetting);
        Add(L, t, "strigger", NTriggerControl);
        Add(L, t, "count", l => { l.PushInteger(ListOf(Str(l, 1, "count")).Count()); return 1; });
        Add(L, t, "get", l => { PushSetting(l, Lookup(Str(l, 1, "get"), ToObject(l, 2))); return 1; });
        Add(L, t, "make", NMake);
        Add(L, t, "curclass", l => { PushSetting(l, CurrentClass()); return 1; });
        Add(L, t, "curmodule", l => { PushSetting(l, ModuleOf(CurrentClass())); return 1; });
        Add(L, t, "module", l => { PushSetting(l, Host.Profile.Root); return 1; });
        Add(L, t, "find", l => { PushSetting(l, FindTarget(l, 1, OptStr(l, 2))); return 1; });
        Add(L, t, "setenabled", l =>
        {
            var item = FindTarget(l, 1, OptStr(l, 3));
            if (item is not null)
            {
                item.Enabled = Truthy(l, 2);
                Host.NotifySettingsChanged(item);
            }
            l.PushBoolean(item is not null);
            return 1;
        });
        Add(L, t, "isenabled", l =>
        {
            var item = FindTarget(l, 1, OptStr(l, 2));
            if (item is null) l.PushNil();
            else l.PushBoolean(item.IsEffectivelyEnabled);
            return 1;
        });
        Add(L, t, "classobj", l =>
        {
            var cls = ResolveClassArg(ToObject(l, 1), create: true)!;
            Host.NotifySettingsChanged(cls);
            PushSetting(l, cls);
            return 1;
        });
        Add(L, t, "resettriggers", _ =>
        {
            (Host.TriggerControl ?? throw new LuaApiException("trigger control is not available in this client")).ResetAll();
            return 0;
        });
    }

    // ================================================================== lookup

    private static string NormalizeKind(string kind) => kind.ToLowerInvariant() switch
    {
        "timer" => "alarm",
        "key" => "macro",
        "function" => "func",
        "variable" => "var",
        "statusbar" => "status",
        var k => k,
    };

    private IEnumerable<SettingItem> ListOf(string kind)
    {
        var p = Host.Profile;
        return NormalizeKind(kind) switch
        {
            "alias" => p.All<Alias>(),
            "trigger" => p.Root.Descendants().Where(i => i is Trigger or Alarm),
            "var" => p.All<Variable>(),
            "event" => p.All<EventHandler>(),
            "path" => p.All<PathSetting>(),
            "button" => p.All<Button>(),
            "status" => p.All<StatusBarItem>(),
            "class" => p.All<ClassFolder>(),
            "module" => new SettingItem[] { p.Root }.Concat(p.All<ClassFolder>().Where(c => c.Flags.HasFlag(ClassFlags.Module))),
            "macro" => p.All<Macro>(),
            "alarm" => p.All<Alarm>(),
            "gauge" => p.All<Gauge>(),
            "func" or "menu" => [],
            var k => throw new LuaApiException($"unknown setting kind '{k}'"),
        };
    }

    /// <summary>cMUD zs.get&lt;kind&gt;(id): id is a 1-based index or a name/ID (patterns for triggers, captions for buttons).</summary>
    private SettingItem? Lookup(string kind, object? id)
    {
        var list = ListOf(kind);
        if (id is long or double)
        {
            var index = Convert.ToInt64(id, CultureInfo.InvariantCulture);
            return index >= 1 ? list.Skip((int)(index - 1)).FirstOrDefault() : null;
        }
        if (id is SettingItem item) return item;
        if (id is not string name) return null;
        if (NormalizeKind(kind) is "class" or "module")
        {
            if (NormalizeKind(kind) == "module" && string.Equals(name, Host.Profile.Name, StringComparison.OrdinalIgnoreCase)) return Host.Profile.Root;
            var byPath = name.IndexOfAny(['/', '\\']) >= 0 ? Host.Profile.Root.ResolveClass(name.TrimStart('/', '\\')) : null;
            if (byPath is not null) return byPath;
        }
        return list.FirstOrDefault(i => Matches(i, name));
    }

    private static bool Matches(SettingItem item, string name)
    {
        static bool Eq(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        return item switch
        {
            Trigger t => Eq(t.Name, name) || Eq(t.Pattern, name),
            Alarm a => Eq(a.Name, name) || Eq(a.TimeSpec, name),
            Button b => Eq(b.Name, name) || Eq(b.Caption, name),
            ClassFolder c => Eq(c.Name, name) || Eq(c.FullPath, name),
            _ => Eq(item.Name, name),
        };
    }

    /// <summary>Finds a setting for enable/disable/remove: a settings object, or a name looked up as a class, then a trigger, then anything.</summary>
    private SettingItem? FindTarget(LuaState L, int index, string? kind)
    {
        var target = ToObject(L, index);
        if (target is SettingItem item) return item;
        if (target is not string name) throw new LuaApiException("expected a name or a settings object");
        if (kind is not null) return Lookup(kind, name);
        return Host.Profile.FindClassByName(name)
            ?? (SettingItem?)Host.Profile.All<Trigger>().FirstOrDefault(t => Matches(t, name))
            ?? Host.Profile.Root.Descendants().FirstOrDefault(i => Matches(i, name));
    }

    /// <summary>Resolves a class argument (object, name or path). With <paramref name="create"/>, missing classes are created.</summary>
    private ClassFolder? ResolveClassArg(object? value, bool create)
    {
        switch (value)
        {
            case null: return null;
            case ClassFolder c: return c;
            case SettingItem: throw new LuaApiException("expected a class");
        }
        var name = ZScriptValues.ToText(value).Trim();
        if (name.Length == 0) return Host.Profile.Root;
        var root = Host.Profile.Root;
        if (name.IndexOfAny(['/', '\\', '|']) >= 0) return root.ResolveClass(name.TrimStart('/', '\\'), create);
        var existing = Host.Profile.FindClassByName(name);
        if (existing is not null || !create) return existing;
        return root.Add(new ClassFolder { Name = name });
    }

    private ClassFolder ModuleOf(ClassFolder cls)
    {
        for (var c = cls; c is not null; c = c.Parent)
            if (c.Flags.HasFlag(ClassFlags.Module)) return c;
        return Host.Profile.Root;
    }

    private bool IsAttached(SettingItem item)
    {
        var node = item;
        while (node.Parent is not null) node = node.Parent;
        return ReferenceEquals(node, Host.Profile.Root);
    }

    private static string KindName(SettingItem item) => item switch
    {
        Alias => "alias",
        Trigger => "trigger",
        Alarm => "alarm",
        Variable => "var",
        EventHandler => "event",
        ClassFolder => "class",
        Macro => "key",
        Button => "button",
        PathSetting => "path",
        Gauge => "gauge",
        StatusBarItem => "status",
        _ => item.Kind.ToString().ToLowerInvariant(),
    };

    private string DescribeObject(SettingItem item) => item switch
    {
        Alias a => $"Alias: {a.Name}",
        Trigger t => $"Trigger: {t.Pattern}",
        Alarm a => $"Alarm: {a.TimeSpec}",
        Variable v => $"Var: {v.Name}",
        EventHandler e => $"Event: {e.EventName}",
        ClassFolder { IsRoot: true } => $"Module: {Host.Profile.Name}",
        ClassFolder c => $"Class: {c.FullPath}",
        Macro m => $"Key: {m.Key}",
        Button b => $"Button: {(b.Name.Length > 0 ? b.Name : b.Caption)}",
        _ => $"{KindName(item)}: {item.Name}",
    };

    private int IndexOf(SettingItem item)
    {
        var kind = item switch { Alarm => "trigger", ClassFolder { IsRoot: true } => "module", _ => KindName(item) };
        var i = 0;
        foreach (var x in ListOf(kind))
        {
            i++;
            if (ReferenceEquals(x, item)) return i;
        }
        return 0;
    }

    // ================================================================== properties

    private static string LanguageName(ScriptLanguage l) => l == ScriptLanguage.Lua ? "Lua" : "zScript";

    private static ScriptLanguage ParseLanguage(object? value) =>
        ZScriptValues.ToText(value).Trim().ToLowerInvariant() switch
        {
            "lua" => ScriptLanguage.Lua,
            "zscript" or "cscript" or "zmud" or "cmud" or "" => ScriptLanguage.ZScript,
            var s => throw new LuaApiException($"unknown script language '{s}' (use \"Lua\" or \"zScript\")"),
        };

    private static bool ToBool(object? v) => v switch
    {
        null => false,
        bool b => b,
        long l => l != 0,
        double d => d != 0,
        string s => s.Length > 0 && s != "0" && !s.Equals("false", StringComparison.OrdinalIgnoreCase),
        _ => true,
    };

    private static int ToInt(object? v, string prop) => v switch
    {
        long l => (int)l,
        double d => (int)d,
        string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) => i,
        _ => throw new LuaApiException($"property '{prop}' expects a number"),
    };

    private object? GetProperty(SettingItem item, string key)
    {
        key = key.ToLowerInvariant();
        switch (key)
        {
            case "name": return item is ClassFolder { IsRoot: true } ? Host.Profile.Name : item.Name;
            case "uid": return item.Id;
            case "kind": return KindName(item);
            case "index": return (long)IndexOf(item);
            case "isvalid": return IsAttached(item);
            case "class": return item.Parent;
            case "classpath": return item.ClassPath;
            case "enabled": return item.Enabled;
            case "priority": return (long)item.Priority;
            case "comment": return item.Comment ?? "";
            case "language": return item is ScriptedSetting ss ? LanguageName(ss.Language) : null;
            case "value" or "script": return ValueOf(item);
        }
        switch (item)
        {
            case Alias a when key is "isregex" or "regex": return a.IsRegex;
            case Variable v:
                switch (key)
                {
                    case "fullname": return v.Name;
                    case "usedef": return v.UseDefault;
                    case "defval" or "default": return v.DefaultValue ?? "";
                    case "vartype": return (long)ZScriptValues.ToCmudVarType(v.Type);
                    case "type": return v.Type.ToString().ToLowerInvariant();
                    case "text" or "rawvalue": return v.Value;
                }
                break;
            case Trigger t:
                switch (key)
                {
                    case "trigger" or "pattern" or "fullname": return t.Pattern;
                    case "isregex" or "regex": return t.PatternType == TriggerPatternType.Regex;
                    case "waitcr" or "online": return t.Has(TriggerFlags.OnLine);
                    case "bothcr" or "prompt": return t.Has(TriggerFlags.OnPrompt);
                    case "iscommand" or "input": return t.Has(TriggerFlags.OnInput);
                    case "exclusive" or "stop": return t.Has(TriggerFlags.StopFurther);
                    case "iscolor" or "matchcolor": return t.Has(TriggerFlags.MatchColor);
                    case "casesensitive": return t.Has(TriggerFlags.CaseSensitive);
                    case "repeat": return t.Has(TriggerFlags.RepeatMatches);
                    case "temp" or "oneshot": return t.Has(TriggerFlags.Temporary);
                    case "isalarm": return false;
                    case "isexp": return false;
                    case "curcond" or "state": return (long)(Host.TriggerControl?.GetState(t) ?? 0);
                    case "condkind":
                        var state = Host.TriggerControl?.GetState(t) ?? 0;
                        return state <= 0 || state > t.Conditions.Count ? "pattern" : t.Conditions[state - 1].ConditionType.ToString().ToLowerInvariant();
                    case "numconds" or "states": return (long)(t.Conditions.Count + 1);
                }
                break;
            case Alarm a:
                switch (key)
                {
                    case "trigger" or "pattern" or "fullname" or "spec" or "interval": return a.TimeSpec;
                    case "isalarm": return true;
                    case "temp" or "oneshot": return a.Temporary;
                    case "remaining": return Host.AlarmControl?.GetRemaining(a)?.TotalSeconds;
                }
                break;
            case EventHandler e:
                switch (key)
                {
                    case "event" or "fullname": return e.EventName;
                    case "params" or "parameters": return e.Parameters.ToList();
                }
                break;
            case ClassFolder c:
                switch (key)
                {
                    case "fullname": return c.IsRoot ? Host.Profile.Name : c.FullPath;
                    case "eninit" or "enableonconnect": return c.Flags.HasFlag(ClassFlags.EnableOnConnect);
                    case "disinit" or "disableonconnect": return c.Flags.HasFlag(ClassFlags.DisableOnConnect);
                    case "ispublished" or "ismodule": return c.IsRoot || c.Flags.HasFlag(ClassFlags.Module);
                    case "haswindow": return c.IsRoot;
                }
                break;
            case Button b:
                switch (key)
                {
                    case "caption" or "oncaption": return b.Caption;
                    case "offcaption": return b.OffCaption ?? b.Caption;
                    case "oncommand": return b.Script;
                    case "offcommand": return b.OffScript ?? b.Script;
                    case "istoggle": return b.IsToggle;
                    case "fullname": return b.Caption;
                }
                break;
            case Macro m when key is "key" or "fullname": return m.Key;
            case PathSetting p when key is "path" or "speedwalk" or "fullname": return p.Speedwalk;
            case StatusBarItem s when key is "expression": return s.Expression;
            case Gauge g:
                switch (key)
                {
                    case "caption" or "fullname": return g.Caption;
                    case "gaugemax" or "max": return g.MaxExpression;
                    case "color": return g.Color;
                }
                break;
        }
        if (key == "fullname") return item.Name;
        if (_extraProperties.TryGetValue((item, key), out var extra)) return extra;
        if (UnmodelledProperties.Contains(key)) return UnmodelledDefaults.GetValueOrDefault(key);
        throw new LuaApiException($"{KindName(item)} objects have no property '{key}'");
    }

    private object? ValueOf(SettingItem item) => item switch
    {
        ScriptedSetting s => s.Script,
        Variable v => v.Type == VariableType.Expression && Bridge is { } bridge
            ? bridge.Evaluate(v.Value, CurrentContext)
            : ZScriptValues.FromVariable(v),
        PathSetting p => p.Speedwalk,
        StatusBarItem s => s.Expression,
        Gauge g => g.ValueExpression,
        _ => "",
    };

    private void SetProperty(SettingItem item, string key, object? value, string fn)
    {
        key = key.ToLowerInvariant();
        string S() => ZScriptValues.ToText(value);
        switch (key)
        {
            case "index" or "isvalid" or "kind" or "uid" or "classpath" or "isalarm":
                throw new LuaApiException($"property '{key}' is read-only");
            case "name" when item is EventHandler e: e.EventName = S(); return;
            case "name":
                if (item is ClassFolder { IsRoot: true }) throw new LuaApiException("the module name cannot be changed from Lua");
                item.Name = S();
                return;
            case "enabled": item.Enabled = ToBool(value); return;
            case "priority": item.Priority = ToInt(value, key); return;
            case "comment": item.Comment = value is null ? null : S(); return;
            case "class":
                if (item is ClassFolder { IsRoot: true }) throw new LuaApiException("the root class cannot be moved");
                var cls = ResolveClassArg(value, create: true) ?? Host.Profile.Root;
                if (item is ClassFolder moving && IsAncestor(moving, cls)) throw new LuaApiException("a class cannot be moved inside itself");
                cls.Add(item);
                return;
            case "language" when item is ScriptedSetting ls: ls.Language = ParseLanguage(value); return;
            case "value" or "script":
                SetValue(item, value);
                return;
        }
        switch (item)
        {
            case Alias a when key is "isregex" or "regex": a.IsRegex = ToBool(value); return;
            case Variable v:
                switch (key)
                {
                    case "usedef": v.UseDefault = ToBool(value); return;
                    case "defval" or "default": v.DefaultValue = value is null ? null : S(); return;
                    case "vartype": v.Type = value is string vs && !int.TryParse(vs, out _) ? ParseVarType(vs) : ZScriptValues.FromCmudVarType(ToInt(value, key)); return;
                    case "type": v.Type = ParseVarType(S()); return;
                    case "text" or "rawvalue": v.Value = S(); return;
                }
                break;
            case Trigger t:
                switch (key)
                {
                    case "trigger" or "pattern" or "fullname": t.Pattern = S(); return;
                    case "isregex" or "regex": t.PatternType = ToBool(value) ? TriggerPatternType.Regex : TriggerPatternType.ZMud; return;
                    case "waitcr" or "online": SetFlag(t, TriggerFlags.OnLine, value); return;
                    case "bothcr" or "prompt": SetFlag(t, TriggerFlags.OnPrompt, value); return;
                    case "iscommand" or "input": SetFlag(t, TriggerFlags.OnInput, value); return;
                    case "exclusive" or "stop": SetFlag(t, TriggerFlags.StopFurther, value); return;
                    case "iscolor" or "matchcolor": SetFlag(t, TriggerFlags.MatchColor, value); return;
                    case "casesensitive": SetFlag(t, TriggerFlags.CaseSensitive, value); return;
                    case "repeat": SetFlag(t, TriggerFlags.RepeatMatches, value); return;
                    case "temp" or "oneshot": SetFlag(t, TriggerFlags.Temporary, value); return;
                    case "curcond" or "state":
                        (Host.TriggerControl ?? throw new LuaApiException("trigger control is not available in this client")).SetState(t, ToInt(value, key));
                        return;
                    case "isexp" or "condkind" or "numconds" or "states": throw new LuaApiException($"property '{key}' is read-only");
                }
                break;
            case Alarm a:
                switch (key)
                {
                    case "trigger" or "pattern" or "fullname" or "spec": a.TimeSpec = S(); return;
                    case "interval": a.TimeSpec = FormatInterval(value, a.Temporary); return;
                    case "temp" or "oneshot":
                        a.Temporary = ToBool(value);
                        return;
                    case "remaining":
                        var control = Host.AlarmControl ?? throw new LuaApiException("alarm control is not available in this client");
                        control.SetRemaining(a, TimeSpan.FromSeconds(Convert.ToDouble(value ?? 0, CultureInfo.InvariantCulture)));
                        return;
                }
                break;
            case EventHandler e:
                switch (key)
                {
                    case "event" or "fullname": e.EventName = S(); return;
                    case "params" or "parameters":
                        e.Parameters.Clear();
                        e.Parameters.AddRange(value is string ps
                            ? ps.Split([',', ' ', '|'], StringSplitOptions.RemoveEmptyEntries)
                            : (ZScriptValues.AsList(value) ?? []).Select(ZScriptValues.ToText));
                        return;
                }
                break;
            case ClassFolder c:
                switch (key)
                {
                    case "eninit" or "enableonconnect": c.Flags = ToBool(value) ? c.Flags | ClassFlags.EnableOnConnect : c.Flags & ~ClassFlags.EnableOnConnect; return;
                    case "disinit" or "disableonconnect": c.Flags = ToBool(value) ? c.Flags | ClassFlags.DisableOnConnect : c.Flags & ~ClassFlags.DisableOnConnect; return;
                    case "ispublished" or "ismodule": c.Flags = ToBool(value) ? c.Flags | ClassFlags.Module : c.Flags & ~ClassFlags.Module; return;
                    case "fullname": throw new LuaApiException("property 'fullname' is read-only for classes");
                }
                break;
            case Button b:
                switch (key)
                {
                    case "caption" or "oncaption" or "fullname": b.Caption = S(); return;
                    case "offcaption": b.OffCaption = S(); return;
                    case "oncommand": b.Script = S(); return;
                    case "offcommand": b.OffScript = S(); return;
                    case "istoggle": b.IsToggle = ToBool(value); return;
                }
                break;
            case Macro m when key is "key" or "fullname": m.Key = S(); return;
            case PathSetting p when key is "path" or "speedwalk" or "fullname": p.Speedwalk = S(); return;
            case StatusBarItem s when key is "expression": s.Expression = S(); return;
            case Gauge g:
                switch (key)
                {
                    case "caption" or "fullname": g.Caption = S(); return;
                    case "gaugemax" or "max": g.MaxExpression = S(); return;
                    case "color": g.Color = S(); return;
                }
                break;
        }
        if (key == "fullname")
        {
            item.Name = S();
            return;
        }
        if (UnmodelledProperties.Contains(key))
        {
            _extraProperties[(item, key)] = value;
            return;
        }
        throw new LuaApiException($"{KindName(item)} objects have no property '{key}'");
    }

    private void SetValue(SettingItem item, object? value)
    {
        switch (item)
        {
            case Variable v: ZScriptValues.AssignVariable(v, value); break;
            case ScriptedSetting s:
                s.Script = ZScriptValues.ToText(value);
                _callbackItems.Remove(s);
                break;
            case PathSetting p: p.Speedwalk = ZScriptValues.ToText(value); break;
            case StatusBarItem st: st.Expression = ZScriptValues.ToText(value); break;
            case Gauge g: g.ValueExpression = ZScriptValues.ToText(value); break;
            default: throw new LuaApiException($"{KindName(item)} objects have no value");
        }
    }

    private static bool IsAncestor(ClassFolder candidate, ClassFolder node)
    {
        for (var c = node; c is not null; c = c.Parent)
            if (ReferenceEquals(c, candidate)) return true;
        return false;
    }

    private static void SetFlag(Trigger t, TriggerFlags flag, object? value) =>
        t.Flags = ToBool(value) ? t.Flags | flag : t.Flags & ~flag;

    private static VariableType ParseVarType(string name) => name.Trim().ToLowerInvariant() switch
    {
        "auto" or "autotype" => VariableType.Auto,
        "string" or "literal" => VariableType.String,
        "integer" or "int" or "number" => VariableType.Integer,
        "float" or "real" => VariableType.Float,
        "stringlist" or "list" => VariableType.StringList,
        "record" or "database" or "table" or "db" => VariableType.Record,
        "expression" or "expanded" => VariableType.Expression,
        "json" => VariableType.Json,
        var s => throw new LuaApiException($"unknown variable type '{s}'"),
    };

    /// <summary>Converts a number of seconds to a cMUD alarm time spec: "*5" repeats every 5s, "+5" fires once after 5s.</summary>
    private static string FormatInterval(object? value, bool once)
    {
        if (value is string s && !double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out _)) return s;
        var seconds = Convert.ToDouble(value ?? 0, CultureInfo.InvariantCulture);
        if (seconds <= 0) throw new LuaApiException("timer interval must be greater than zero");
        return (once ? "+" : "*") + ZScriptValues.FormatNumber(seconds);
    }

    // ================================================================== creating settings

    /// <summary>
    /// make(kind, spec, withCallback, defaultLanguage) → object, callbackId. Implements zs.make&lt;kind&gt;{...} (cMUD) and
    /// amud.trigger/alias/timer/on/key/button. Existing settings with the same name/ID (or pattern) are modified.
    /// </summary>
    private int NMake(LuaState L)
    {
        var kind = NormalizeKind(Str(L, 1, "make"));
        if (L.Type(2) != LuaType.Table) throw new LuaApiException("expected a table of properties");
        var withCallback = Truthy(L, 3);
        var defaultLanguage = ParseLanguage(OptStr(L, 4) ?? "zscript");
        var fn = "make" + kind;

        // Positional and named properties.
        var positional = new List<object?>();
        var named = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var t = L.AbsIndex(2);
        var n = L.RawLen(t);
        for (var i = 1; i <= n; i++)
        {
            L.RawGetInteger(t, i);
            positional.Add(ToObject(L, -1));
            L.Pop(1);
        }
        L.PushNil();
        while (L.Next(t))
        {
            if (L.Type(-2) == LuaType.String) named[L.ToString(-2, false)!] = ToObject(L, -1);
            L.Pop(1);
        }

        string[] slots = kind switch
        {
            "trigger" => ["pattern", "value", "class", "name"],
            "alarm" => ["interval", "value", "class", "name"],
            "event" => ["event", "value", "class", "name"],
            "button" => ["caption", "value", "class", "name"],
            "macro" => ["key", "value", "class"],
            "class" => ["name"],
            _ => ["name", "value", "class"],
        };
        for (var i = 0; i < positional.Count && i < slots.Length; i++)
            named.TryAdd(slots[i], positional[i]);
        string? Take(params string[] keys)
        {
            foreach (var k in keys)
                if (named.Remove(k, out var v) && v is not null) return ZScriptValues.ToText(v);
            return null;
        }

        // Script body: value/script (default language), zscript = ..., lua = ...
        object? body = null;
        ScriptLanguage? language = null;
        if (named.Remove("zscript", out var zs) && zs is not null) { body = zs; language = ScriptLanguage.ZScript; }
        else if (named.Remove("lua", out var lua) && lua is not null) { body = lua; language = ScriptLanguage.Lua; }
        else if (named.Remove("value", out var v1) && v1 is not null) body = v1;
        else if (named.Remove("script", out var v2) && v2 is not null) body = v2;
        named.Remove("value");
        named.Remove("script");
        if (named.Remove("language", out var lang) && lang is not null) language = ParseLanguage(lang);

        var classArg = named.Remove("class", out var c) ? c : null;
        var cls = classArg is null ? CurrentClass() : ResolveClassArg(classArg, create: true)!;
        var profile = Host.Profile;
        SettingItem item;
        switch (kind)
        {
            case "alias":
            {
                var name = Take("name", "pattern") ?? throw new LuaApiException($"{fn}: an alias needs a name");
                item = profile.All<Alias>().FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
                    ?? cls.Add(new Alias { Name = name });
                break;
            }
            case "var":
            {
                var name = Take("name") ?? throw new LuaApiException($"{fn}: a variable needs a name");
                item = ResolveVariable(name, create: true, cls)!;
                break;
            }
            case "trigger":
            {
                var pattern = Take("pattern", "trigger") ?? throw new LuaApiException($"{fn}: a trigger needs a pattern");
                var id = Take("name", "id");
                var existing = id is not null
                    ? profile.All<Trigger>().FirstOrDefault(x => string.Equals(x.Name, id, StringComparison.OrdinalIgnoreCase))
                    : cls.Children.OfType<Trigger>().FirstOrDefault(x => x.Name.Length == 0 && x.Pattern == pattern);
                var trig = existing ?? cls.Add(new Trigger());
                trig.Pattern = pattern;
                if (id is not null) trig.Name = id;
                item = trig;
                break;
            }
            case "alarm":
            {
                var once = named.Remove("once", out var o) && ToBool(o);
                var specValue = named.Remove("interval", out var iv) ? iv : null;
                var spec = Take("spec", "trigger", "pattern") ?? (specValue is null ? null : FormatInterval(specValue, once))
                    ?? throw new LuaApiException($"{fn}: a timer needs an interval (seconds) or a time spec");
                var id = Take("name", "id");
                var existing = id is null ? null : profile.All<Alarm>().FirstOrDefault(x => string.Equals(x.Name, id, StringComparison.OrdinalIgnoreCase));
                var alarm = existing ?? cls.Add(new Alarm());
                alarm.TimeSpec = spec;
                if (once) alarm.Temporary = true;
                if (id is not null) alarm.Name = id;
                item = alarm;
                break;
            }
            case "event":
            {
                var evName = Take("event", "name") ?? throw new LuaApiException($"{fn}: an event handler needs an event name");
                named.Remove("name");
                named.Remove("id");
                var text = body is null ? "" : ZScriptValues.ToText(body);
                var handler = withCallback ? null : cls.Children.OfType<EventHandler>().FirstOrDefault(e =>
                    string.Equals(e.EventName, evName, StringComparison.OrdinalIgnoreCase) && e.Script == text);
                item = handler ?? cls.Add(new EventHandler { EventName = evName });
                break;
            }
            case "button":
            {
                var caption = Take("caption");
                var id = Take("name", "id");
                var existing = profile.All<Button>().FirstOrDefault(b =>
                    id is not null ? string.Equals(b.Name, id, StringComparison.OrdinalIgnoreCase) : caption is not null && b.Name.Length == 0 && b.Caption == caption);
                var button = existing ?? cls.Add(new Button());
                if (caption is not null) button.Caption = caption;
                if (id is not null) button.Name = id;
                item = button;
                break;
            }
            case "macro":
            {
                var key = Take("key", "name") ?? throw new LuaApiException($"{fn}: a key binding needs a key");
                item = profile.All<Macro>().FirstOrDefault(m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase))
                    ?? cls.Add(new Macro { Key = key });
                break;
            }
            case "path":
            {
                var name = Take("name") ?? throw new LuaApiException($"{fn}: a path needs a name");
                item = profile.All<PathSetting>().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    ?? cls.Add(new PathSetting { Name = name });
                break;
            }
            case "status":
            {
                var name = Take("name") ?? "";
                item = (name.Length > 0 ? profile.All<StatusBarItem>().FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) : null)
                    ?? cls.Add(new StatusBarItem { Name = name });
                break;
            }
            case "gauge":
            {
                var name = Take("name") ?? "";
                item = (name.Length > 0 ? profile.All<Gauge>().FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) : null)
                    ?? cls.Add(new Gauge { Name = name });
                break;
            }
            case "class":
            {
                var name = Take("name") ?? throw new LuaApiException($"{fn}: a class needs a name");
                var parent = classArg is null ? profile.Root : cls;
                item = name.IndexOfAny(['/', '\\']) >= 0 ? profile.Root.ResolveClass(name.TrimStart('/', '\\'), create: true)!
                    : parent.FindClass(name) ?? parent.Add(new ClassFolder { Name = name });
                break;
            }
            case "func":
            {
                var bridge = Bridge ?? throw new LuaApiException($"zs.makefunc: user functions need the zScript engine, which is not attached");
                var name = Take("name") ?? throw new LuaApiException($"{fn}: a function needs a name");
                var created = bridge.ExecuteCommand("function", [name, body is null ? "" : ZScriptValues.ToText(body), cls.FullPath], CurrentContext);
                PushSetting(L, created);
                L.PushNil();
                return 2;
            }
            case "menu":
                throw new LuaApiException("zs.makemenu: menus are not supported yet");
            default:
                throw new LuaApiException($"cannot create settings of kind '{kind}'");
        }

        if (withCallback)
        {
            if (item is not ScriptedSetting cs) throw new LuaApiException($"{fn}: {KindName(item)} settings cannot call a Lua function");
            cs.Script = $"return amud._invoke(\"{item.Id}\", ...)";
            cs.Language = ScriptLanguage.Lua;
            item.Comment ??= CallbackComment;
            _callbackItems.Add(item);
        }
        else if (body is not null)
        {
            SetValue(item, body);
            if (item is ScriptedSetting s) s.Language = language ?? defaultLanguage;
        }
        else if (language is { } explicitLanguage && item is ScriptedSetting s2)
            s2.Language = explicitLanguage;

        if (classArg is not null && item.Parent != cls && item is not ClassFolder) cls.Add(item);
        foreach (var (key, value) in named) SetProperty(item, key, value, fn);
        Host.NotifySettingsChanged(item);
        PushSetting(L, item);
        if (withCallback) L.PushString(item.Id);
        else L.PushNil();
        return 2;
    }

    // ================================================================== object methods

    private int NExecuteSetting(LuaState L)
    {
        var item = ItemOf(L, 1, "object:execute");
        var args = new List<string>();
        for (var i = 2; i <= L.GetTop(); i++) args.Add(Text(L, i));
        var all = new List<string> { string.Join(" ", args) };
        all.AddRange(args);
        var context = new ScriptContext { Args = all, Source = item, Line = CurrentContext.Line };
        switch (item)
        {
            case ScriptedSetting s: Host.RunScript(s.Script, s.Language, context); break;
            case PathSetting p: Host.ExecuteInput(Host.Profile.Syntax.SpeedwalkChar + p.Speedwalk, context); break;
            default: throw new LuaApiException($"{KindName(item)} objects cannot be executed");
        }
        return 0;
    }

    private int NTriggerControl(LuaState L)
    {
        var item = ItemOf(L, 1, "object");
        var op = Str(L, 2, "object");
        if (item is Alarm alarm && op is "suspend" or "resume")
        {
            var ac = Host.AlarmControl ?? throw new LuaApiException("alarm control is not available in this client");
            L.PushBoolean(op == "suspend" ? ac.Suspend(alarm) : ac.Resume(alarm));
            return 1;
        }
        if (item is not Trigger trigger) throw new LuaApiException($"{op}() is only available for triggers and alarms");
        var tc = Host.TriggerControl ?? throw new LuaApiException("trigger control is not available in this client");
        switch (op)
        {
            case "reset": tc.Reset(trigger); break;
            case "fire": tc.Fire(trigger, CurrentContext.Line); break;
            case "suspend": tc.Suspend(trigger); break;
            case "resume": tc.Resume(trigger); break;
            case "setcondition": tc.SetCondition(trigger, (int)Int(L, 3, "setcondition"), L.IsNoneOrNil(4) || Truthy(L, 4)); break;
            default: throw new LuaApiException($"unknown trigger operation '{op}'");
        }
        return 0;
    }

    // ================================================================== callback settings lifetime

    /// <summary>Removes settings left over from a previous session whose script called a Lua function that no longer exists.</summary>
    private void RemoveStaleCallbackSettings()
    {
        var stale = Host.Profile.Root.Descendants().OfType<ScriptedSetting>()
            .Where(s => s.Language == ScriptLanguage.Lua && CallbackBody.IsMatch(s.Script))
            .ToList();
        foreach (var s in stale) s.Parent?.Remove(s);
        if (stale.Count > 0) Host.NotifySettingsChanged();
    }

    private void RemoveCallbackSettings()
    {
        if (_host is null || _callbackItems.Count == 0) return;
        foreach (var item in _callbackItems) item.Parent?.Remove(item);
        _callbackItems.Clear();
        try
        {
            _host.NotifySettingsChanged();
        }
        catch
        {
            // host may already be shutting down
        }
    }
}
