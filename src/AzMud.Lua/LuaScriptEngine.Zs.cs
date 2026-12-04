using AzMud.Core.Model;
using AzMud.Core.Scripting;
using KeraLua;
using LuaState = KeraLua.Lua;

namespace AzMud.Lua;

public sealed partial class LuaScriptEngine
{
    /// <summary>Commands always implemented natively (identical semantics with or without the zScript engine).</summary>
    private static readonly HashSet<string> NativeCommands = new(StringComparer.Ordinal)
    {
        "echo", "say", "print", "show", "send", "sendraw", "sendprompt", "var", "variable", "unvar", "wait",
    };

    /// <summary>Commands implemented natively only when no zScript engine is attached.</summary>
    private static readonly HashSet<string> FallbackCommands = new(StringComparer.Ordinal)
    {
        "alias", "al", "trigger", "tr", "action", "ac", "regex", "alarm", "event", "class", "cl", "t+", "t-",
        "gag", "ga", "sub", "su", "raiseevent", "raise", "sendgmcp", "beep", "play", "clr", "mxp", "cr", "status",
    };

    private static readonly HashSet<string> FallbackFunctions = new(StringComparer.Ordinal) { "param", "params", "numparam" };

    private static readonly HashSet<string> FallbackSystemVariables = new(StringComparer.Ordinal)
    {
        "windowname", "module", "session", "host", "port", "char", "character", "numparam", "connected",
    };

    private void RegisterZsNatives(LuaState L, int t)
    {
        Add(L, t, "resolve", NResolve);
        Add(L, t, "cmd", NCommand);
        Add(L, t, "func", NFunction);
        Add(L, t, "sys", NSystemVariable);
        Add(L, t, "execalias", NExecAlias);
        Add(L, t, "execfunc", NExecFunc);
    }

    private static string CommandName(string name) => name.TrimStart('#').ToLowerInvariant();

    private int NResolve(LuaState L)
    {
        var name = CommandName(Str(L, 1, "zs"));
        string? kind;
        if (NativeCommands.Contains(name)) kind = "cmd";
        else if (Bridge is { } bridge)
            kind = bridge.HasCommand(name) ? "cmd" : bridge.HasFunction(name) ? "func" : bridge.HasSystemVariable(name) ? "sys" : null;
        else
            kind = FallbackCommands.Contains(name) ? "cmd"
                : FallbackFunctions.Contains(name) ? "func"
                : FallbackSystemVariables.Contains(name) ? "sys"
                : "nobridge";
        if (kind is null) L.PushNil();
        else L.PushString(kind);
        return 1;
    }

    private int NCommand(LuaState L)
    {
        var name = CommandName(Str(L, 1, "zs.cmd"));
        var args = ReadArgs(L, 2);
        SettingItem? result;
        if (NativeCommands.Contains(name)) result = NativeCommand(name, args);
        else if (Bridge is { } bridge) result = bridge.ExecuteCommand(name, args, CurrentContext);
        else if (FallbackCommands.Contains(name)) result = FallbackCommand(name, args);
        else throw new LuaApiException($"zs.cmd.{name}: #{name.ToUpperInvariant()} needs the zScript engine, which is not attached");
        if (result is null) return 0;
        PushSetting(L, result);
        return 1;
    }

    private int NFunction(LuaState L)
    {
        var name = Str(L, 1, "zs.func").TrimStart('%').ToLowerInvariant();
        var args = ReadArgs(L, 2);
        if (Bridge is { } bridge)
        {
            PushValue(L, bridge.CallFunction(name, args, CurrentContext));
            return 1;
        }
        var ctx = CurrentContext;
        switch (name)
        {
            case "numparam": L.PushInteger(Math.Max(0, ctx.Args.Count - 1)); return 1;
            case "param":
                var n = args.Count > 0 ? Convert.ToInt32(args[0] is string s ? long.Parse(s) : args[0] ?? 0L) : 0;
                L.PushString(n >= 0 && n < ctx.Args.Count ? ctx.Args[n] : "");
                return 1;
            case "params":
                var from = args.Count > 0 ? Convert.ToInt32(args[0] is string s2 ? long.Parse(s2) : args[0] ?? 1L) : 1;
                L.PushString(from < ctx.Args.Count ? string.Join(" ", ctx.Args.Skip(Math.Max(0, from))) : "");
                return 1;
        }
        throw new LuaApiException($"zs.func.{name}: %{name} needs the zScript engine, which is not attached");
    }

    private int NSystemVariable(LuaState L)
    {
        var name = Str(L, 1, "zs.sys").TrimStart('%').ToLowerInvariant();
        if (Bridge is { } bridge)
        {
            PushValue(L, bridge.HasSystemVariable(name) ? bridge.GetSystemVariable(name, CurrentContext) : null);
            return 1;
        }
        var p = Host.Profile;
        object? value = name switch
        {
            "windowname" or "module" or "session" => p.Name,
            "host" => p.Host,
            "port" => (long)p.Port,
            "char" or "character" => p.Character ?? "",
            "numparam" => (long)Math.Max(0, CurrentContext.Args.Count - 1),
            "connected" => Host.IsConnected ? 1L : 0L,
            _ => null,
        };
        PushValue(L, value);
        return 1;
    }

    private int NExecAlias(LuaState L)
    {
        var name = Str(L, 1, "zs.execalias");
        var alias = Host.Profile.FindAlias(name)
            ?? Host.Profile.All<Alias>().FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new LuaApiException($"zs.execalias: there is no alias called '{name}'");
        var args = new List<string>();
        for (var i = 2; i <= L.GetTop(); i++) args.Add(Text(L, i));
        Host.RunScript(alias.Script, alias.Language, ContextFor(alias, args));
        return 0;
    }

    /// <summary>
    /// zs.execfunc(name, ...): calls a user function (<see cref="FunctionSetting"/>) and returns its value. Lua functions
    /// run here; zScript functions, and names that are not function settings (e.g. #VARFUNC variables), go to the
    /// zScript engine.
    /// </summary>
    private int NExecFunc(LuaState L)
    {
        var name = Str(L, 1, "zs.execfunc").TrimStart('@', '%');
        var args = ReadArgs(L, 2);
        if (Host.Profile.FindFunction(name) is { } function)
        {
            PushValue(L, CallFunctionSetting(function, args));
            return 1;
        }
        var bridge = Bridge ?? throw new LuaApiException($"zs.execfunc: there is no function called '{name}'");
        PushValue(L, bridge.CallUserFunction(name, args, CurrentContext));
        return 1;
    }

    private static string Arg(IReadOnlyList<object?> args, int i) => i < args.Count ? ZScriptValues.ToText(args[i]) : "";

    private SettingItem? NativeCommand(string name, List<object?> args)
    {
        switch (name)
        {
            case "echo" or "say" or "print":
                Host.Echo(string.Join(" ", args.Select(ZScriptValues.ToText)));
                return null;
            case "show":
                Host.Show(string.Join(" ", args.Select(ZScriptValues.ToText)));
                return null;
            case "send":
                Host.Send(string.Join(" ", args.Select(ZScriptValues.ToText)));
                return null;
            case "sendraw" or "sendprompt":
                Host.SendRaw(string.Join(" ", args.Select(ZScriptValues.ToText)));
                return null;
            case "var" or "variable":
            {
                // #VAR name [value] [default] [class]
                if (args.Count == 0) throw new LuaApiException("zs.cmd.var: a variable name is required");
                var cls = args.Count > 3 && args[3] is not null ? ResolveClassArg(args[3], create: true) : null;
                var v = ResolveVariable(Arg(args, 0), create: true, cls)!;
                if (cls is not null && v.Parent != cls) cls.Add(v);
                if (args.Count > 1) ZScriptValues.AssignVariable(v, args[1]);
                if (args.Count > 2 && args[2] is not null) v.DefaultValue = Arg(args, 2);
                Host.NotifySettingsChanged(v);
                return v;
            }
            case "unvar":
            {
                var v = ResolveVariable(Arg(args, 0), create: false, null);
                if (v?.Parent is { } parent)
                {
                    parent.Remove(v);
                    Host.NotifySettingsChanged(v);
                }
                return null;
            }
        }
        throw new LuaApiException($"zs.cmd.{name} is not available here");
    }

    /// <summary>Minimal zScript command set used when no zScript engine is attached.</summary>
    private SettingItem? FallbackCommand(string name, List<object?> args)
    {
        var ctx = CurrentContext;
        var profile = Host.Profile;
        ClassFolder ClassArg(int i) => i < args.Count && args[i] is not null && Arg(args, i).Length > 0
            ? ResolveClassArg(args[i], create: true)! : CurrentClass();
        SettingItem Changed(SettingItem item)
        {
            Host.NotifySettingsChanged(item);
            return item;
        }
        switch (name)
        {
            case "alias" or "al":
            {
                var aliasName = Arg(args, 0);
                if (aliasName.Length == 0) throw new LuaApiException("zs.cmd.alias: an alias name is required");
                var alias = profile.All<Alias>().FirstOrDefault(a => string.Equals(a.Name, aliasName, StringComparison.OrdinalIgnoreCase))
                    ?? ClassArg(2).Add(new Alias { Name = aliasName });
                if (args.Count > 1) { alias.Script = Arg(args, 1); alias.Language = ScriptLanguage.ZScript; }
                return Changed(alias);
            }
            case "trigger" or "tr" or "action" or "ac" or "regex":
            {
                var pattern = Arg(args, 0);
                var cls = ClassArg(2);
                var trig = cls.Children.OfType<Trigger>().FirstOrDefault(x => x.Pattern == pattern) ?? cls.Add(new Trigger { Pattern = pattern, TriggerType = TriggerConditionType.Pattern });
                if (name == "regex") trig.PatternType = TriggerPatternType.Regex;
                if (args.Count > 1) { trig.Script = Arg(args, 1); trig.Language = ScriptLanguage.ZScript; }
                return Changed(trig);
            }
            case "alarm":
            {
                var spec = Arg(args, 0);
                var cls = ClassArg(2);
                var alarm = cls.Children.OfType<Alarm>().FirstOrDefault(x => x.TimeSpec == spec) ?? cls.Add(new Alarm { TimeSpec = spec });
                if (args.Count > 1) { alarm.Script = Arg(args, 1); alarm.Language = ScriptLanguage.ZScript; }
                return Changed(alarm);
            }
            case "event":
            {
                var cls = ClassArg(2);
                var handler = cls.Add(new EventSetting { EventName = Arg(args, 0), Script = Arg(args, 1) });
                return Changed(handler);
            }
            case "class" or "cl":
            {
                var cls = ResolveClassArg(args.Count > 0 ? args[0] : null, create: true) ?? profile.Root;
                if (args.Count > 1)
                {
                    var state = Arg(args, 1).ToLowerInvariant();
                    if (state is "0" or "off" or "disable" or "disabled") cls.SetEnabledTree(false);
                    else if (state is "1" or "on" or "enable" or "enabled") cls.SetEnabledTree(true);
                }
                return Changed(cls);
            }
            case "t+" or "t-":
            {
                var target = Arg(args, 0);
                var item = profile.FindClassByName(target)
                    ?? (SettingItem?)profile.All<Trigger>().FirstOrDefault(t => Matches(t, target))
                    ?? profile.Root.Descendants().FirstOrDefault(i => Matches(i, target));
                if (item is null) return null;
                item.Enabled = name == "t+";
                return Changed(item);
            }
            case "gag" or "ga":
                if (ctx.Line is { } gagLine) gagLine.Gagged = true;
                return null;
            case "sub" or "su":
            {
                var line = ctx.Line ?? throw new LuaApiException("zs.cmd.sub: no line is being processed");
                var text = Arg(args, 0);
                var (start, length, _) = Range(line, null, null);
                line.Line.Replace(start, length, text);
                line.MatchStart = start;
                line.MatchLength = text.Length;
                return null;
            }
            case "raiseevent" or "raise":
                Host.RaiseEvent(Arg(args, 0), args.Skip(1).Select(ZScriptValues.ToText).ToArray());
                return null;
            case "sendgmcp":
            {
                var data = args.Count > 1 ? args[1] : null;
                Host.SendGmcp(Arg(args, 0), data switch
                {
                    null => null,
                    string s => s,
                    _ => ZScriptValues.ToJson(data),
                });
                return null;
            }
            case "beep": Host.PlaySound(null); return null;
            case "play": Host.PlaySound(Arg(args, 0)); return null;
            case "clr": Host.ClearScreen(); return null;
            case "mxp": Host.ShowMxp(string.Join(" ", args.Select(ZScriptValues.ToText))); return null;
            case "cr": Host.Send(""); return null;
            case "status": Host.SetStatus(string.Join(" ", args.Select(ZScriptValues.ToText))); return null;
        }
        throw new LuaApiException($"zs.cmd.{name} is not available without the zScript engine");
    }
}
