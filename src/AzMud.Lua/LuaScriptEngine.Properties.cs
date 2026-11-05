using System.Globalization;
using AzMud.Core.Mapping;
using AzMud.Core.Model;

namespace AzMud.Lua;

/// <summary>
/// Properties of zScript objects (cMUD's Lua object model). Every property reads or writes the setting itself, so
/// everything a script sets is saved with the profile: first-class members where Core models them, otherwise
/// <see cref="SettingItem.Extensions"/> (<c>button.width</c>, <c>gauge.lowColor</c>, <c>cmud.isExternal</c>...).
/// </summary>
public sealed partial class LuaScriptEngine
{
    private enum ExtType
    {
        Text,
        Bool,
        Number,
    }

    /// <summary>A cMUD object property stored in <see cref="SettingItem.Extensions"/>.</summary>
    private readonly record struct ExtProp(string Key, ExtType Type, object? Default = null);

    private static ExtProp BoolExt(string key, bool def) => new(key, ExtType.Bool, def);
    private static ExtProp NumExt(string key, long? def = null) => new(key, ExtType.Number, def);
    private static ExtProp TextExt(string key) => new(key, ExtType.Text);

    /// <summary>Button properties (cMUD Lua names and azMUD aliases) → <c>button.*</c> / <c>gauge.*</c> extensions.</summary>
    private static readonly Dictionary<string, ExtProp> ButtonExtensions = new(StringComparer.Ordinal)
    {
        ["panelnum"] = NumExt("button.panel", 1), ["panel"] = NumExt("button.panel", 1),
        ["boolval"] = TextExt("button.value"),
        ["butw"] = NumExt("button.width"), ["width"] = NumExt("button.width"),
        ["buth"] = NumExt("button.height"), ["height"] = NumExt("button.height"),
        ["butl"] = NumExt("button.left"), ["left"] = NumExt("button.left"),
        ["butt"] = NumExt("button.top"), ["top"] = NumExt("button.top"),
        ["autosize"] = BoolExt("button.autoSize", true),
        ["autopos"] = BoolExt("button.autoPos", true),
        ["offcol"] = NumExt("button.offColor"), ["offcolor"] = NumExt("button.offColor"),
        ["oncol"] = NumExt("button.color"), ["color"] = NumExt("button.color"),
        ["textcol"] = NumExt("button.textColor"), ["textcolor"] = NumExt("button.textColor"),
        ["transparent"] = BoolExt("button.transparent", true),
        ["explore"] = BoolExt("button.toolStyle", false),
        ["doinset"] = BoolExt("button.inset", false), ["inset"] = BoolExt("button.inset", false),
        ["bitname"] = TextExt("button.image"), ["image"] = TextExt("button.image"),
        ["margin"] = NumExt("button.margin"),
        ["iconleft"] = BoolExt("button.iconLeft", false),
        ["alignright"] = BoolExt("button.alignRight", false),
        ["dostack"] = BoolExt("button.stack", false),
        ["showbar"] = BoolExt("button.showBar", true),
        ["options"] = TextExt("button.options"),
        ["gaugelowcol"] = NumExt("gauge.lowColor"),
        ["gaugebackcol"] = NumExt("gauge.backColor"),
        ["gaugemax"] = TextExt("gauge.max"),
        ["gaugelow"] = TextExt("gauge.low"),
    };

    private static readonly Dictionary<string, ExtProp> GaugeExtensions = new(StringComparer.Ordinal)
    {
        ["gaugelowcol"] = NumExt("gauge.lowColor"), ["lowcolor"] = NumExt("gauge.lowColor"),
        ["gaugebackcol"] = NumExt("gauge.backColor"), ["backcolor"] = NumExt("gauge.backColor"),
    };

    private static readonly Dictionary<string, ExtProp> StatusExtensions = new(StringComparer.Ordinal)
    {
        ["showinbar"] = BoolExt("status.showInBar", true),
        ["showinwin"] = BoolExt("status.showInWin", false),
    };

    /// <summary>cMUD module/window properties azMUD does not interpret.</summary>
    private static readonly Dictionary<string, ExtProp> ClassExtensions = new(StringComparer.Ordinal)
    {
        ["isexternal"] = BoolExt("cmud.isExternal", false),
        ["isvisible"] = BoolExt("cmud.isVisible", true),
        ["attachcommand"] = BoolExt("cmud.attachCommand", true),
        ["showstatbar"] = BoolExt("cmud.showStatBar", true),
    };

    private static Dictionary<string, ExtProp>? ExtensionTable(SettingItem item) => item switch
    {
        Button => ButtonExtensions,
        Gauge => GaugeExtensions,
        StatusBarItem => StatusExtensions,
        ClassFolder => ClassExtensions,
        _ => null,
    };

    private static object? ReadExtension(SettingItem item, ExtProp p)
    {
        var s = item.GetExtension(p.Key);
        if (s is null) return p.Default;
        return p.Type switch
        {
            ExtType.Bool => ToBool(s),
            ExtType.Number when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) => l,
            ExtType.Number when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
            _ => s,
        };
    }

    private static void WriteExtension(SettingItem item, ExtProp p, object? value) =>
        item.SetExtension(p.Key, value is null ? null : p.Type == ExtType.Bool ? (ToBool(value) ? "1" : "0") : ZScriptValues.ToText(value));

    // ================================================================== reading

    private object? GetProperty(SettingItem item, string key)
    {
        key = key.ToLowerInvariant();
        // Raw extension access: obj["button.width"], obj["cmud.json"].
        if (key.Contains('.')) return item.GetExtension(key);
        switch (key)
        {
            case "name": return DisplayName(item);
            case "uid": return item.Id;
            case "kind": return KindName(item);
            case "index": return (long)IndexOf(item);
            case "isvalid": return IsAttached(item);
            case "class": return item.Parent;
            case "classpath": return item.ClassPath;
            case "enabled": return item.Enabled;
            case "priority": return (long)item.Priority;
            case "comment": return item.Comment ?? "";
            case "transient": return item.Transient;
            case "extensions": return item.Extensions.ToDictionary(kv => kv.Key, kv => (object?)kv.Value, StringComparer.OrdinalIgnoreCase);
            case "language":
                return item switch
                {
                    ScriptedSetting ss => LanguageName(ss.Language),
                    ClassFolder c => LanguageName(c.ScriptLanguage),
                    _ => null,
                };
            case "value" or "script": return ValueOf(item);
        }
        switch (item)
        {
            case Alias a:
                switch (key)
                {
                    case "isregex" or "regex": return a.IsRegex;
                    case "autoappend": return a.AutoAppend;
                    case "parsearg": return a.ParseArguments;
                    case "params" or "parameters" or "arglist": return a.Parameters.ToList();
                    case "fullname": return WithParameters(a.Name, a.Parameters);
                }
                break;
            case Variable v:
                switch (key)
                {
                    case "fullname": return WithParameters(v.Name, v.Parameters);
                    case "usedef": return v.UseDefault;
                    case "defval" or "default": return v.DefaultValue ?? "";
                    case "vartype": return (long)ZScriptValues.ToCmudVarType(v.Type);
                    case "type": return v.Type.ToString().ToLowerInvariant();
                    case "text" or "rawvalue": return v.Value;
                    case "sorted": return v.Sorted;
                    case "params" or "parameters" or "arglist": return v.Parameters.ToList();
                }
                break;
            case Trigger t:
                switch (key)
                {
                    case "trigger" or "pattern" or "fullname": return t.Pattern;
                    case "isregex" or "regex": return t.PatternType == TriggerPatternType.Regex;
                    case "waitcr" or "online": return t.Has(TriggerFlags.OnLine);
                    case "bothcr" or "prompt": return t.Has(TriggerFlags.OnPrompt);
                    case "iscommand" or "input": return t.IsInputTrigger;
                    case "isexp": return t.TriggerType == TriggerConditionType.Expression;
                    case "exclusive" or "stop": return t.Has(TriggerFlags.StopFurther);
                    case "iscolor" or "matchcolor": return t.Has(TriggerFlags.MatchColor);
                    case "verbatim": return t.Has(TriggerFlags.Verbatim);
                    case "notrig": return t.Has(TriggerFlags.NoTriggerOnTrigger);
                    case "casesensitive": return t.Has(TriggerFlags.CaseSensitive);
                    case "repeat": return t.Has(TriggerFlags.RepeatMatches);
                    case "temp" or "oneshot": return t.Has(TriggerFlags.Temporary);
                    case "trigcolor":
                        if (string.IsNullOrEmpty(t.LineColor)) return 0L;
                        return long.TryParse(t.LineColor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var colour) ? colour : t.LineColor;
                    case "linecolor": return t.LineColor;
                    case "type" or "triggertype": return TriggerTypeName(t.TriggerType);
                    case "param": return (long)t.Param;
                    case "isalarm": return false;
                    case "curcond" or "state": return (long)(Host.TriggerControl?.GetState(t) ?? 0);
                    case "condkind":
                        var state = Host.TriggerControl?.GetState(t) ?? 0;
                        return TriggerTypeName(state <= 0 || state > t.Conditions.Count ? t.TriggerType : t.Conditions[state - 1].ConditionType);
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
            case EventSetting e:
                switch (key)
                {
                    case "event" or "eventname" or "fullname": return e.EventName;
                    case "id": return e.Name;
                    case "params" or "parameters" or "arglist": return e.Parameters.ToList();
                }
                break;
            case FunctionSetting f:
                switch (key)
                {
                    case "fullname": return WithParameters(f.Name, f.Parameters);
                    case "params" or "parameters" or "arglist": return f.Parameters.ToList();
                }
                break;
            case MenuItem m:
                switch (key)
                {
                    case "caption" or "fullname": return m.Caption;
                    case "id": return m.Name;
                    case "subclass" or "submenu": return m.SubMenuClass ?? "";
                    case "isseparator" or "separator": return m.IsSeparator;
                }
                break;
            case ClassFolder c:
                switch (key)
                {
                    case "fullname": return c.IsRoot ? Host.Profile.Name : c.FullPath;
                    case "eninit" or "enableonconnect": return c.Has(ClassFlags.EnableOnConnect);
                    case "disinit" or "disableonconnect": return c.Has(ClassFlags.DisableOnConnect);
                    case "submenu": return c.Has(ClassFlags.SubMenu);
                    case "setdef": return c.Has(ClassFlags.SetDefault);
                    case "hidden": return c.Has(ClassFlags.Hidden);
                    case "ispublished" or "ismodule": return c.ObjectType == ClassObjectType.Module;
                    case "haswindow": return c.IsRoot || c.ObjectType == ClassObjectType.Window;
                    case "objecttype" or "objtype": return c.ObjectType.ToString().ToLowerInvariant();
                    case "guid": return c.Guid;
                    case "onenable": return c.OnEnableScript;
                    case "ondisable": return c.OnDisableScript;
                }
                break;
            case Button b:
                switch (key)
                {
                    case "caption" or "oncaption": return b.Caption;
                    case "offcaption": return b.OffCaption ?? b.Caption;
                    case "oncommand": return b.Script;
                    case "offcommand": return b.OffScript ?? b.Script;
                    case "istoggle": return b.Type == ButtonType.Toggle;
                    case "seper" or "isseparator": return b.Type == ButtonType.Separator;
                    case "multistate": return b.Type == ButtonType.MultiState;
                    case "ismenu": return b.Type == ButtonType.Menu;
                    case "isgauge": return b.Type == ButtonType.Gauge;
                    case "type": return b.Type.ToString().ToLowerInvariant();
                    case "toggle" or "variable": return b.Variable ?? "";
                    case "tooltip" or "hint": return b.ToolTip ?? "";
                    case "fullname": return b.Caption;
                }
                break;
            case Macro m:
                switch (key)
                {
                    case "key" or "fullname": return m.Key;
                    case "options": return (long)m.Options;
                    case "chain" or "daisychain": return m.Has(MacroOptions.DaisyChain);
                    case "send": return m.Has(MacroOptions.Send);
                    case "nosend": return !m.Has(MacroOptions.Send);
                    case "append": return m.Has(MacroOptions.Append);
                }
                break;
            case PathSetting p when key is "path" or "speedwalk" or "fullname": return p.Speedwalk;
            case StatusBarItem s when key is "expression": return s.Expression;
            case Gauge g:
                switch (key)
                {
                    case "caption" or "fullname": return g.Caption;
                    case "gaugemax" or "max": return g.MaxExpression;
                    case "gaugelow" or "low": return g.LowExpression ?? "";
                    case "color" or "oncol": return g.Color;
                }
                break;
            case TabWord tw when key is "word" or "fullname": return tw.Name;
            case DirectionSetting d:
                switch (key)
                {
                    case "char" or "character" or "fullname": return d.Character;
                    case "reverse" or "revchar": return d.ReverseCharacter;
                    case "mapdir" or "dir": return d.MapDirection is { } md ? DirectionName(md) : null;
                    case "commands": return d.Commands.ToList();
                    case "command": return d.Command;
                }
                break;
            case LocationSetting loc:
                switch (key)
                {
                    case "roomid" or "room": return loc.RoomId is { } r ? (long)r : null;
                    case "color": return loc.Color.ToHex().ToLowerInvariant();
                    case "mapguid": return loc.MapGuid;
                }
                break;
        }
        if (ExtensionTable(item) is { } table && table.TryGetValue(key, out var ext)) return ReadExtension(item, ext);
        if (key == "fullname") return item.Name;
        throw new LuaApiException($"{KindName(item)} objects have no property '{key}'");
    }

    /// <summary>cMUD's <c>name</c>: the ID where the setting has one, else what identifies it.</summary>
    private string DisplayName(SettingItem item) => item switch
    {
        ClassFolder { IsRoot: true } => Host.Profile.Name,
        EventSetting e when e.Name.Length == 0 => e.EventName,
        MenuItem m when m.Name.Length == 0 => m.Caption,
        _ => item.Name,
    };

    private static string WithParameters(string name, IReadOnlyCollection<string> parameters) =>
        parameters.Count == 0 ? name : name + "(" + string.Join(",", parameters) + ")";

    private object? ValueOf(SettingItem item) => item switch
    {
        ScriptedSetting s => s.Script,
        Variable v => VariableValue(v),
        PathSetting p => p.Speedwalk,
        StatusBarItem s => s.Expression,
        Gauge g => g.ValueExpression,
        TabWord t => t.Value ?? "",
        DirectionSetting d => string.Join("|", d.Commands),
        LocationSetting l => l.RoomId is { } r ? (long)r : null,
        _ => "",
    };

    /// <summary>
    /// A variable's value for Lua. azMUD expression variables are evaluated and cMUD expanded strings are expanded
    /// (<c>%expand</c>) by the zScript engine when it is attached; otherwise the stored text is returned.
    /// </summary>
    private object? VariableValue(Variable v)
    {
        if (Bridge is { } bridge)
        {
            if (v.Type == VariableType.Expression) return bridge.Evaluate(v.Value, CurrentContext);
            if (v.Type == VariableType.ExpandedString && bridge.HasFunction("expand"))
                return bridge.CallFunction("expand", [v.Value], CurrentContext);
        }
        return ZScriptValues.FromVariable(v);
    }

    // ================================================================== writing

    private void SetProperty(SettingItem item, string key, object? value, string fn)
    {
        key = key.ToLowerInvariant();
        string S() => ZScriptValues.ToText(value);
        string? OptS() => value is null ? null : S();
        if (key.Contains('.'))
        {
            item.SetExtension(key, OptS());
            return;
        }
        switch (key)
        {
            case "index" or "isvalid" or "kind" or "uid" or "classpath" or "isalarm" or "extensions":
                throw new LuaApiException($"property '{key}' is read-only");
            case "name":
                SetName(item, S());
                return;
            case "enabled": item.Enabled = ToBool(value); return;
            case "priority": item.Priority = ToInt(value, key); return;
            case "comment": item.Comment = OptS(); return;
            case "transient": item.Transient = ToBool(value); return;
            case "class":
                if (item is ClassFolder { IsRoot: true }) throw new LuaApiException("the root class cannot be moved");
                var cls = ResolveClassArg(value, create: true) ?? Host.Profile.Root;
                if (item is ClassFolder moving && IsAncestor(moving, cls)) throw new LuaApiException("a class cannot be moved inside itself");
                cls.Add(item);
                return;
            case "language" when item is ScriptedSetting ls: ls.Language = ParseLanguage(value); return;
            case "language" when item is ClassFolder lc: lc.ScriptLanguage = ParseLanguage(value); return;
            case "value" or "script":
                SetValue(item, value);
                return;
        }
        switch (item)
        {
            case Alias a:
                switch (key)
                {
                    case "isregex" or "regex": a.IsRegex = ToBool(value); return;
                    case "autoappend": a.AutoAppend = ToBool(value); return;
                    case "parsearg": a.ParseArguments = ToBool(value); return;
                    case "params" or "parameters" or "arglist": SetList(a.Parameters, value); return;
                    case "fullname": SetName(a, S()); return;
                }
                break;
            case Variable v:
                switch (key)
                {
                    case "usedef": v.UseDefault = ToBool(value); return;
                    case "defval" or "default": v.DefaultValue = OptS(); return;
                    case "vartype":
                        v.Type = value is string vs && !int.TryParse(vs, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                            ? ParseVarType(vs)
                            : ZScriptValues.FromCmudVarType(ToInt(value, key));
                        return;
                    case "type": v.Type = ParseVarType(S()); return;
                    case "text" or "rawvalue": v.Value = S(); return;
                    case "sorted":
                        v.Sorted = ToBool(value);
                        if (v.Sorted && v.Type == VariableType.StringList) ZScriptValues.AssignVariable(v, ZScriptValues.ParseList(v.Value));
                        return;
                    case "params" or "parameters" or "arglist": SetList(v.Parameters, value); return;
                }
                break;
            case Trigger t:
                switch (key)
                {
                    case "trigger" or "pattern" or "fullname": t.Pattern = S(); return;
                    case "isregex" or "regex": t.PatternType = ToBool(value) ? TriggerPatternType.Regex : TriggerPatternType.ZMud; return;
                    case "waitcr" or "online": SetFlag(t, TriggerFlags.OnLine, value); return;
                    case "bothcr" or "prompt": SetFlag(t, TriggerFlags.OnPrompt, value); return;
                    case "iscommand" or "input":
                        if (ToBool(value)) SetTriggerType(t, TriggerConditionType.CommandInput);
                        else if (t.IsInputTrigger) SetTriggerType(t, TriggerConditionType.Pattern);
                        return;
                    case "isexp":
                        if (ToBool(value)) SetTriggerType(t, TriggerConditionType.Expression);
                        else if (t.TriggerType == TriggerConditionType.Expression) SetTriggerType(t, TriggerConditionType.Pattern);
                        return;
                    case "type" or "triggertype": SetTriggerType(t, ParseTriggerType(S(), state0: true)); return;
                    case "param": t.Param = ToInt(value, key); return;
                    case "exclusive" or "stop": SetFlag(t, TriggerFlags.StopFurther, value); return;
                    case "iscolor" or "matchcolor": SetFlag(t, TriggerFlags.MatchColor, value); return;
                    case "verbatim": SetFlag(t, TriggerFlags.Verbatim, value); return;
                    case "notrig": SetFlag(t, TriggerFlags.NoTriggerOnTrigger, value); return;
                    case "casesensitive": SetFlag(t, TriggerFlags.CaseSensitive, value); return;
                    case "repeat": SetFlag(t, TriggerFlags.RepeatMatches, value); return;
                    case "temp" or "oneshot": SetFlag(t, TriggerFlags.Temporary, value); return;
                    case "trigcolor" or "linecolor":
                        t.LineColor = value is null or false || S() is "" or "0" ? null : S();
                        return;
                    case "curcond" or "state":
                        (Host.TriggerControl ?? throw new LuaApiException("trigger control is not available in this client")).SetState(t, ToInt(value, key));
                        return;
                    case "condkind":
                        var state = Host.TriggerControl?.GetState(t) ?? 0;
                        if (state <= 0 || state > t.Conditions.Count) SetTriggerType(t, ParseTriggerType(S(), state0: true));
                        else t.Conditions[state - 1].ConditionType = ParseTriggerType(S(), state0: false);
                        return;
                    case "numconds" or "states": throw new LuaApiException($"property '{key}' is read-only");
                }
                break;
            case Alarm a:
                switch (key)
                {
                    case "trigger" or "pattern" or "fullname" or "spec": a.TimeSpec = S(); return;
                    case "interval": a.TimeSpec = FormatInterval(value, a.Temporary); return;
                    case "temp" or "oneshot": a.Temporary = ToBool(value); return;
                    case "remaining":
                        var control = Host.AlarmControl ?? throw new LuaApiException("alarm control is not available in this client");
                        control.SetRemaining(a, TimeSpan.FromSeconds(Convert.ToDouble(value ?? 0, CultureInfo.InvariantCulture)));
                        return;
                }
                break;
            case EventSetting e:
                switch (key)
                {
                    case "event" or "eventname" or "fullname": SetEventName(e, S()); return;
                    case "id": e.Name = S(); return;
                    case "params" or "parameters" or "arglist": SetList(e.Parameters, value); return;
                }
                break;
            case FunctionSetting f:
                switch (key)
                {
                    case "fullname": SetName(f, S()); return;
                    case "params" or "parameters" or "arglist": SetList(f.Parameters, value); return;
                }
                break;
            case MenuItem m:
                switch (key)
                {
                    case "caption" or "fullname": m.Caption = S(); return;
                    case "id": m.Name = S(); return;
                    case "subclass" or "submenu": m.SubMenuClass = string.IsNullOrEmpty(OptS()) ? null : S(); return;
                    case "isseparator" or "separator": throw new LuaApiException($"property '{key}' is read-only (set the caption to \"-\")");
                }
                break;
            case ClassFolder c:
                switch (key)
                {
                    case "eninit" or "enableonconnect": SetClassFlag(c, ClassFlags.EnableOnConnect, value); return;
                    case "disinit" or "disableonconnect": SetClassFlag(c, ClassFlags.DisableOnConnect, value); return;
                    case "submenu": SetClassFlag(c, ClassFlags.SubMenu, value); return;
                    case "setdef": SetClassFlag(c, ClassFlags.SetDefault, value); return;
                    case "hidden": SetClassFlag(c, ClassFlags.Hidden, value); return;
                    case "ispublished" or "ismodule": SetObjectType(c, ClassObjectType.Module, value); return;
                    case "haswindow": SetObjectType(c, ClassObjectType.Window, value); return;
                    case "objecttype" or "objtype":
                        if (c.IsRoot) throw new LuaApiException("the root class's object type cannot be changed");
                        c.ObjectType = Enum.TryParse<ClassObjectType>(S(), ignoreCase: true, out var ot) && !int.TryParse(S(), out _)
                            ? ot
                            : throw new LuaApiException($"unknown object type '{S()}' (use class, window, module or map)");
                        return;
                    case "guid": c.Guid = OptS(); return;
                    case "onenable": c.OnEnableScript = S(); return;
                    case "ondisable": c.OnDisableScript = S(); return;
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
                    case "istoggle": SetButtonType(b, ButtonType.Toggle, value); return;
                    case "seper" or "isseparator": SetButtonType(b, ButtonType.Separator, value); return;
                    case "multistate": SetButtonType(b, ButtonType.MultiState, value); return;
                    case "ismenu": SetButtonType(b, ButtonType.Menu, value); return;
                    case "isgauge": SetButtonType(b, ButtonType.Gauge, value); return;
                    case "type":
                        b.Type = value is long or double
                            ? (ButtonType)ToInt(value, key)
                            : Enum.TryParse<ButtonType>(S().Replace("-", ""), ignoreCase: true, out var bt)
                                ? bt
                                : throw new LuaApiException($"unknown button type '{S()}' (use push, toggle, multistate, gauge, separator or menu)");
                        return;
                    case "toggle" or "variable": b.Variable = string.IsNullOrEmpty(OptS()) ? null : S(); return;
                    case "tooltip" or "hint": b.ToolTip = string.IsNullOrEmpty(OptS()) ? null : S(); return;
                }
                break;
            case Macro m:
                switch (key)
                {
                    case "key" or "fullname": m.Key = S(); return;
                    case "options": m.Options = (MacroOptions)ToInt(value, key); return;
                    case "chain" or "daisychain": SetMacroOption(m, MacroOptions.DaisyChain, ToBool(value)); return;
                    case "send": SetMacroOption(m, MacroOptions.Send, ToBool(value)); return;
                    case "nosend": SetMacroOption(m, MacroOptions.Send, !ToBool(value)); return;
                    case "append": SetMacroOption(m, MacroOptions.Append, ToBool(value)); return;
                }
                break;
            case PathSetting p when key is "path" or "speedwalk" or "fullname": p.Speedwalk = S(); return;
            case StatusBarItem s when key is "expression": s.Expression = S(); return;
            case Gauge g:
                switch (key)
                {
                    case "caption" or "fullname": g.Caption = S(); return;
                    case "gaugemax" or "max": g.MaxExpression = S(); return;
                    case "gaugelow" or "low": g.LowExpression = string.IsNullOrEmpty(OptS()) ? null : S(); return;
                    case "color" or "oncol": g.Color = OptS(); return;
                }
                break;
            case TabWord tw when key is "word" or "fullname": tw.Name = S(); return;
            case DirectionSetting d:
                switch (key)
                {
                    case "char" or "character" or "fullname": d.Character = S(); return;
                    case "reverse" or "revchar": d.ReverseCharacter = string.IsNullOrEmpty(OptS()) ? null : S(); return;
                    case "mapdir" or "dir": d.MapDirection = value is null or "" ? null : ParseDirection(value); return;
                    case "commands" or "command": SetValue(d, value); return;
                }
                break;
            case LocationSetting loc:
                switch (key)
                {
                    case "roomid" or "room": SetValue(loc, value); return;
                    case "color": loc.Color = ParseColorValue(value, key); return;
                    case "mapguid": loc.MapGuid = OptS(); return;
                }
                break;
        }
        if (ExtensionTable(item) is { } table && table.TryGetValue(key, out var ext))
        {
            WriteExtension(item, ext, value);
            return;
        }
        if (key == "fullname")
        {
            item.Name = S();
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
                if (_callbackItems.Remove(s)) s.Transient = false;
                break;
            case PathSetting p: p.Speedwalk = ZScriptValues.ToText(value); break;
            case StatusBarItem st: st.Expression = ZScriptValues.ToText(value); break;
            case Gauge g: g.ValueExpression = ZScriptValues.ToText(value); break;
            case TabWord t: t.Value = value is null ? null : ZScriptValues.ToText(value); break;
            case DirectionSetting d: SetList(d.Commands, value, separators: ['|']); break;
            case LocationSetting l: l.RoomId = value is null or "" ? null : ToInt(value, "roomid"); break;
            default: throw new LuaApiException($"{KindName(item)} objects have no value");
        }
    }

    /// <summary>Sets a setting's name. Names of aliases and functions may carry their parameters: <c>kk($target)</c>.</summary>
    private void SetName(SettingItem item, string name)
    {
        switch (item)
        {
            case ClassFolder { IsRoot: true }:
                throw new LuaApiException("the module name cannot be changed from Lua");
            case Alias a:
                a.Name = SplitParameters(name, a.Parameters);
                break;
            case FunctionSetting f:
                f.Name = SplitParameters(name, f.Parameters);
                break;
            default:
                item.Name = name;
                break;
        }
    }

    private static void SetEventName(EventSetting e, string name) => e.EventName = SplitParameters(name, e.Parameters);

    /// <summary>
    /// Splits <c>name($a,$b)</c> into the name and its parameters (stored in <paramref name="parameters"/>). A name without
    /// a parameter list is returned unchanged and leaves <paramref name="parameters"/> alone.
    /// </summary>
    private static string SplitParameters(string name, List<string> parameters)
    {
        name = name.Trim();
        var open = name.IndexOf('(');
        if (open <= 0 || !name.EndsWith(')')) return name;
        parameters.Clear();
        parameters.AddRange(name[(open + 1)..^1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return name[..open].TrimEnd();
    }

    /// <summary>Replaces a list from a Lua table or a separated string (<c>"$a,$b"</c>).</summary>
    private static void SetList(List<string> list, object? value, char[]? separators = null)
    {
        list.Clear();
        if (value is null) return;
        list.AddRange(value is string s
            ? s.Split(separators ?? [',', ' ', '|'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : (ZScriptValues.AsList(value) ?? [value]).Select(ZScriptValues.ToText));
    }

    private static bool IsAncestor(ClassFolder candidate, ClassFolder node)
    {
        for (var c = node; c is not null; c = c.Parent)
            if (ReferenceEquals(c, candidate)) return true;
        return false;
    }

    private static void SetFlag(Trigger t, TriggerFlags flag, object? value) =>
        t.Flags = ToBool(value) ? t.Flags | flag : t.Flags & ~flag;

    /// <summary>Sets the state-0 type; #ONINPUT triggers also keep the <see cref="TriggerFlags.OnInput"/> flag.</summary>
    private static void SetTriggerType(Trigger t, TriggerConditionType type)
    {
        t.TriggerType = type;
        t.Flags = type == TriggerConditionType.CommandInput ? t.Flags | TriggerFlags.OnInput : t.Flags & ~TriggerFlags.OnInput;
    }

    private static void SetClassFlag(ClassFolder c, ClassFlags flag, object? value) =>
        c.Flags = ToBool(value) ? c.Flags | flag : c.Flags & ~flag;

    private static void SetObjectType(ClassFolder c, ClassObjectType type, object? value)
    {
        if (c.IsRoot) throw new LuaApiException("the root class's object type cannot be changed");
        if (ToBool(value)) c.ObjectType = type;
        else if (c.ObjectType == type) c.ObjectType = ClassObjectType.Class;
    }

    private static void SetButtonType(Button b, ButtonType type, object? value)
    {
        if (ToBool(value)) b.Type = type;
        else if (b.Type == type) b.Type = ButtonType.Push;
    }

    private static void SetMacroOption(Macro m, MacroOptions option, bool on) =>
        m.Options = on ? m.Options | option : m.Options & ~option;

    // ================================================================== value parsing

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
        bool b => b ? 1 : 0,
        string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) => i,
        _ => throw new LuaApiException($"property '{prop}' expects a number"),
    };

    private static VariableType ParseVarType(string name) => name.Trim().ToLowerInvariant() switch
    {
        "auto" or "autotype" => VariableType.Auto,
        "string" or "literal" => VariableType.String,
        "expanded" or "expandedstring" or "expand" => VariableType.ExpandedString,
        "integer" or "int" or "number" => VariableType.Integer,
        "float" or "real" => VariableType.Float,
        "stringlist" or "list" => VariableType.StringList,
        "record" or "database" or "table" or "db" => VariableType.Record,
        "array" => VariableType.Array,
        "comobject" or "com" => VariableType.ComObject,
        "expression" => VariableType.Expression,
        "json" => VariableType.Json,
        var s => throw new LuaApiException($"unknown variable type '{s}'"),
    };

    /// <summary>Trigger/state type names as in #TRIGGER/#CONDITION options (<c>exp</c>, <c>input</c>, <c>looppat</c>...).</summary>
    private static TriggerConditionType ParseTriggerType(string name, bool state0)
    {
        var type = name.Trim().ToLowerInvariant().Replace(" ", "") switch
        {
            "pattern" or "" => TriggerConditionType.Pattern,
            "exp" or "expression" => TriggerConditionType.Expression,
            "input" or "commandinput" or "oninput" or "command" => TriggerConditionType.CommandInput,
            "mxp" or "mxptrig" => TriggerConditionType.Mxp,
            "gmcp" => TriggerConditionType.Gmcp,
            "telnet" => TriggerConditionType.Telnet,
            "within" or "withinlines" => TriggerConditionType.WithinLines,
            "nextline" => TriggerConditionType.NextLine,
            "wait" => TriggerConditionType.Wait,
            "dur" or "duration" => TriggerConditionType.Duration,
            "skip" => TriggerConditionType.Skip,
            "reparse" => TriggerConditionType.Reparse,
            "looppat" or "looppattern" => TriggerConditionType.LoopPattern,
            "looplines" => TriggerConditionType.LoopLines,
            "loopexp" or "loopexpression" => TriggerConditionType.LoopExpression,
            "manual" => TriggerConditionType.Manual,
            "alarm" => TriggerConditionType.Alarm,
            var s => throw new LuaApiException($"unknown trigger type '{s}'"),
        };
        if (state0 && type == TriggerConditionType.Alarm)
            throw new LuaApiException("a trigger cannot be of type alarm; create a timer (zs.makealarm / azmud.timer) instead");
        return type;
    }

    private static string TriggerTypeName(TriggerConditionType type) => type.ToString().ToLowerInvariant();

    private static readonly string[] DirectionNames = ["n", "ne", "e", "se", "s", "sw", "w", "nw", "u", "d", "in", "out", "other"];

    private static string DirectionName(Direction d) => DirectionNames[Math.Clamp((int)d, 0, DirectionNames.Length - 1)];

    private static Direction ParseDirection(object value)
    {
        if (value is long or double)
        {
            var n = ToInt(value, "mapdir");
            return n is >= 0 and <= 12 ? (Direction)n : throw new LuaApiException($"unknown map direction {n}");
        }
        var s = ZScriptValues.ToText(value).Trim().ToLowerInvariant().Replace("-", "").Replace(" ", "");
        var i = Array.IndexOf(DirectionNames, s);
        if (i >= 0) return (Direction)i;
        return Enum.TryParse<Direction>(s, ignoreCase: true, out var d) && !int.TryParse(s, out _)
            ? d
            : throw new LuaApiException($"unknown map direction '{s}'");
    }

    private static Core.Text.RgbColor ParseColorValue(object? value, string prop)
    {
        if (value is long or double) return LuaStyles.FromBgr(ToInt(value, prop));
        var s = ZScriptValues.ToText(value);
        return LuaStyles.TryParseColor(s, out var c) && !c.IsDefault ? c : throw new LuaApiException($"property '{prop}': unknown colour '{s}'");
    }
}
