using System.Globalization;
using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using KeraLua;
using LuaState = KeraLua.Lua;

namespace AzMud.Lua;

public sealed partial class LuaScriptEngine
{
    private const string CallbackComment = "Created by a Lua script; calls a Lua function (not saved)";
    private static readonly Regex CallbackBody = new("^return azmud\\._invoke\\(\"([0-9a-fA-F]+)\", \\.\\.\\.\\)$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Settings whose script calls a Lua function. They are <see cref="SettingItem.Transient"/> (never saved) and are
    /// removed on dispose, because the function does not outlive the Lua state.
    /// </summary>
    private readonly HashSet<SettingItem> _callbackItems = new(ReferenceEqualityComparer.Instance);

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
                var enabled = Truthy(l, 2);
                if (item is ClassFolder folder) folder.SetEnabledTree(enabled);
                else item.Enabled = enabled;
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
        "menuitem" => "menu",
        "direction" => "dir",
        "tabword" => "tab",
        var k => k,
    };

    /// <summary>True for the window/module containers cMUD's zs.getmodule lists.</summary>
    private static bool IsModule(ClassFolder c) => c.ObjectType is ClassObjectType.Module or ClassObjectType.Window;

    private IEnumerable<SettingItem> ListOf(string kind)
    {
        var p = Host.Profile;
        return NormalizeKind(kind) switch
        {
            "alias" => p.All<Alias>(),
            "trigger" => p.Root.Descendants().Where(i => i is Trigger or Alarm),
            "var" => p.All<Variable>(),
            "event" => p.All<EventSetting>(),
            "func" => p.All<FunctionSetting>(),
            "menu" => p.All<MenuItem>(),
            "path" => p.All<PathSetting>(),
            "button" => p.All<Button>(),
            "status" => p.All<StatusBarItem>(),
            "class" => p.All<ClassFolder>(),
            "module" => new SettingItem[] { p.Root }.Concat(p.All<ClassFolder>().Where(IsModule)),
            "macro" => p.All<Macro>(),
            "alarm" => p.All<Alarm>(),
            "gauge" => p.All<Gauge>(),
            "tab" => p.All<TabWord>(),
            "dir" => p.All<DirectionSetting>(),
            "location" => p.All<LocationSetting>(),
            var k => throw new LuaApiException($"unknown setting kind '{k}'"),
        };
    }

    /// <summary>
    /// cMUD zs.get&lt;kind&gt;(id): id is a 1-based index or a name/ID. Names/IDs are matched first, then what else
    /// identifies the setting (patterns for triggers, captions for buttons and menus, event names for events).
    /// </summary>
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
        var materialized = list as IList<SettingItem> ?? list.ToList();
        return materialized.FirstOrDefault(i => i.Name.Length > 0 && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? materialized.FirstOrDefault(i => Matches(i, name));
    }

    private static bool Matches(SettingItem item, string name)
    {
        static bool Eq(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        return item switch
        {
            Trigger t => Eq(t.Name, name) || Eq(t.Pattern, name),
            Alarm a => Eq(a.Name, name) || Eq(a.TimeSpec, name),
            Button b => Eq(b.Name, name) || Eq(b.Caption, name),
            EventSetting e => Eq(e.Name, name) || Eq(e.EventName, name),
            MenuItem m => Eq(m.Name, name) || Eq(m.Caption, name),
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

    /// <summary>The window or module containing <paramref name="cls"/> (cMUD zs.curmodule), or the root.</summary>
    private ClassFolder ModuleOf(ClassFolder cls)
    {
        for (var c = cls; c is not null; c = c.Parent)
            if (IsModule(c)) return c;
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
        EventSetting => "event",
        FunctionSetting => "func",
        MenuItem => "menu",
        ClassFolder => "class",
        Macro => "key",
        Button => "button",
        PathSetting => "path",
        Gauge => "gauge",
        StatusBarItem => "status",
        TabWord => "tab",
        DirectionSetting => "dir",
        LocationSetting => "location",
        _ => item.Kind.ToString().ToLowerInvariant(),
    };

    private string DescribeObject(SettingItem item) => item switch
    {
        Alias a => $"Alias: {a.Name}",
        Trigger t => $"Trigger: {t.Pattern}",
        Alarm a => $"Alarm: {a.TimeSpec}",
        Variable v => $"Var: {v.Name}",
        EventSetting e => e.Name.Length > 0 ? $"Event: {e.EventName} ({e.Name})" : $"Event: {e.EventName}",
        FunctionSetting f => $"Func: {f.Name}",
        MenuItem m => $"Menu: {(m.Name.Length > 0 ? m.Name : m.Caption)}",
        ClassFolder { IsRoot: true } => $"Module: {Host.Profile.Name}",
        ClassFolder c when IsModule(c) => $"Module: {c.FullPath}",
        ClassFolder c => $"Class: {c.FullPath}",
        Macro m => $"Key: {m.Key}",
        Button b => $"Button: {(b.Name.Length > 0 ? b.Name : b.Caption)}",
        DirectionSetting d => $"Direction: {d.Character}",
        TabWord w => $"Tab: {w.Name}",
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
    /// azmud.trigger/alias/timer/on/key/button. Existing settings with the same name/ID (or pattern) are modified.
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
                var raw = Take("name", "pattern") ?? throw new LuaApiException($"{fn}: an alias needs a name");
                var parameters = new List<string>();
                var name = SplitParameters(raw, parameters);
                var alias = profile.All<Alias>().FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
                    ?? cls.Add(new Alias { Name = name });
                if (raw.Trim() != name) ReplaceList(alias.Parameters, parameters);
                item = alias;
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
                var trig = existing ?? cls.Add(new Trigger { TriggerType = TriggerConditionType.Pattern });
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
                // cMUD: zs.makeevent{event, value, class, name}: the name is the handler's ID, separate from the event.
                var evName = Take("event", "eventname");
                var id = Take("name", "id");
                if (evName is null)
                {
                    evName = id ?? throw new LuaApiException($"{fn}: an event handler needs an event name");
                    id = null;
                }
                var parameters = new List<string>();
                var bare = SplitParameters(evName, parameters);
                var text = body is null ? "" : ZScriptValues.ToText(body);
                var handler = id is not null
                    ? profile.All<EventSetting>().FirstOrDefault(e => string.Equals(e.Name, id, StringComparison.OrdinalIgnoreCase))
                    : withCallback ? null : cls.Children.OfType<EventSetting>().FirstOrDefault(e =>
                        e.Name.Length == 0 && string.Equals(e.EventName, bare, StringComparison.OrdinalIgnoreCase) && e.Script == text);
                handler ??= cls.Add(new EventSetting());
                handler.EventName = bare;
                if (evName.Trim() != bare) ReplaceList(handler.Parameters, parameters);
                if (id is not null) handler.Name = id;
                item = handler;
                break;
            }
            case "func":
            {
                var raw = Take("name") ?? throw new LuaApiException($"{fn}: a function needs a name");
                var parameters = new List<string>();
                var name = SplitParameters(raw, parameters);
                var func = profile.All<FunctionSetting>().FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
                    ?? cls.Add(new FunctionSetting { Name = name });
                if (raw.Trim() != name) ReplaceList(func.Parameters, parameters);
                item = func;
                break;
            }
            case "menu":
            {
                // zs.makemenu{"caption", commands, class}: the first value is the caption unless a caption is given,
                // in which case it is the item's ID.
                var caption = Take("caption");
                var id = Take("id");
                var nameArg = Take("name");
                if (caption is null) caption = nameArg;
                else id ??= nameArg;
                if (caption is null && id is null) throw new LuaApiException($"{fn}: a menu item needs a caption");
                var existing = id is not null
                    ? profile.All<MenuItem>().FirstOrDefault(m => string.Equals(m.Name, id, StringComparison.OrdinalIgnoreCase))
                    : profile.All<MenuItem>().FirstOrDefault(m => m.Name.Length == 0 && m.Caption == caption);
                var menu = existing ?? cls.Add(new MenuItem());
                if (id is not null) menu.Name = id;
                menu.Caption = caption ?? (menu.Caption.Length > 0 ? menu.Caption : id!);
                item = menu;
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
            case "tab":
            {
                var word = Take("name", "word") ?? throw new LuaApiException($"{fn}: a tab word needs a word");
                item = profile.All<TabWord>().FirstOrDefault(w => string.Equals(w.Name, word, StringComparison.OrdinalIgnoreCase))
                    ?? cls.Add(new TabWord { Name = word });
                break;
            }
            case "dir":
            {
                var ch = Take("name", "char", "character") ?? throw new LuaApiException($"{fn}: a direction needs a speedwalk character");
                item = profile.All<DirectionSetting>().FirstOrDefault(d => d.Character == ch)
                    ?? cls.Add(new DirectionSetting { Character = ch });
                break;
            }
            default:
                throw new LuaApiException($"cannot create settings of kind '{kind}'");
        }

        if (withCallback)
        {
            if (item is not ScriptedSetting cs) throw new LuaApiException($"{fn}: {KindName(item)} settings cannot call a Lua function");
            cs.Script = CallbackScript(item);
            cs.Language = ScriptLanguage.Lua;
            // The function lives only in this Lua state, so the setting must never be saved.
            item.Transient = true;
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

    private static void ReplaceList(List<string> target, List<string> values)
    {
        target.Clear();
        target.AddRange(values);
    }

    private static string CallbackScript(SettingItem item) => $"return azmud._invoke(\"{item.Id}\", ...)";

    // ================================================================== object methods

    /// <summary>
    /// The context for running a setting with arguments: <c>%0</c> = all arguments, <c>%1..</c>, and the setting's
    /// declared parameters (<c>$name</c>) bound to them by position in <see cref="ScriptContext.Named"/>.
    /// </summary>
    private ScriptContext ContextFor(SettingItem item, IReadOnlyList<string> args)
    {
        var all = new List<string>(args.Count + 1) { string.Join(" ", args) };
        all.AddRange(args);
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<string> parameters = item switch
        {
            Alias a => a.Parameters,
            FunctionSetting f => f.Parameters,
            EventSetting e => e.Parameters,
            Variable v => v.Parameters,
            _ => [],
        };
        for (var i = 0; i < parameters.Count; i++)
            named[parameters[i].TrimStart('$', '%', '&')] = i < args.Count ? args[i] : "";
        return new ScriptContext { Args = all, Named = named, Source = item, Line = CurrentContext.Line };
    }

    private int NExecuteSetting(LuaState L)
    {
        var item = ItemOf(L, 1, "object:execute");
        var args = new List<string>();
        for (var i = 2; i <= L.GetTop(); i++) args.Add(Text(L, i));
        var context = ContextFor(item, args);
        switch (item)
        {
            case FunctionSetting f:
                PushValue(L, CallFunctionSetting(f, args.Cast<object?>().ToList()));
                return 1;
            case ScriptedSetting s: Host.RunScript(s.Script, s.Language, context); break;
            case PathSetting p: Host.ExecuteInput(Host.Profile.Syntax.SpeedwalkChar + p.Speedwalk, context); break;
            case DirectionSetting d: Host.ExecuteInput(d.Command, context); break;
            default: throw new LuaApiException($"{KindName(item)} objects cannot be executed");
        }
        return 0;
    }

    /// <summary>
    /// Calls a user function (#FUNCTION) and returns its value. Lua bodies run directly in this engine; zScript bodies
    /// go through the bridge, or the host's zScript engine (<see cref="IScriptEngine.Run"/>) when there is no bridge.
    /// </summary>
    private object? CallFunctionSetting(FunctionSetting f, IReadOnlyList<object?> args)
    {
        var texts = args.Select(ZScriptValues.ToText).ToList();
        if (f.Language == ScriptLanguage.Lua) return Run(f.Script, ContextFor(f, texts));
        if (Bridge is { } bridge) return bridge.CallUserFunction(f.Name, args, CurrentContext);
        if (Host.GetEngine(ScriptLanguage.ZScript) is { } zscript) return zscript.Run(f.Script, ContextFor(f, texts));
        throw new LuaApiException($"function '{f.Name}' is written in zScript, and the zScript engine is not attached");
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

    /// <summary>
    /// Safety net: removes Lua callback settings (<c>return azmud._invoke("id", ...)</c>) found when the engine starts.
    /// Callback settings are <see cref="SettingItem.Transient"/>, so persistence never saves them; leftovers can only
    /// come from profiles saved before that flag existed or copied in from elsewhere, and their function is gone.
    /// </summary>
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

    /// <summary>
    /// <see cref="IScriptEngine.SettingsChanged"/>: when a callback setting's script was replaced from outside (the
    /// settings editor, zScript), it no longer calls a Lua function, so it becomes an ordinary setting: it is saved
    /// again and no longer removed on dispose.
    /// </summary>
    public void SettingsChanged(SettingItem? item)
    {
        if (_callbackItems.Count == 0) return;
        if (item is null)
        {
            foreach (var s in _callbackItems.ToList()) ReleaseIfNotCallback(s);
        }
        else if (_callbackItems.Contains(item)) ReleaseIfNotCallback(item);
    }

    private void ReleaseIfNotCallback(SettingItem item)
    {
        if (item is ScriptedSetting { Language: ScriptLanguage.Lua } s && s.Script == CallbackScript(s)) return;
        _callbackItems.Remove(item);
        item.Transient = false;
    }
}
