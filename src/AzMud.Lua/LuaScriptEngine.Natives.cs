using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using KeraLua;
using LuaState = KeraLua.Lua;

namespace AzMud.Lua;

public sealed partial class LuaScriptEngine
{
    /// <summary>A native implementation: reads arguments from the stack, pushes results and returns their count. Throws on error.</summary>
    private delegate int Native(LuaState L);

    private static readonly Regex AnsiEscape = new("\u001b\\[[0-9;?]*[A-Za-z]", RegexOptions.Compiled);

    /// <summary>Engines by main Lua state, so the single static entry point can find the right instance.</summary>
    private static readonly ConcurrentDictionary<IntPtr, LuaScriptEngine> EnginesByState = new();

    /// <summary>
    /// The one native entry point. It is a static method marked for Mono AOT (iOS) reverse P/Invoke; each registered
    /// native is a C closure over this function whose first upvalue is the index into <see cref="_natives"/>.
    /// </summary>
    private static readonly LuaFunction StaticEntry = NativeEntry;

    private readonly List<Native> _natives = new();

    [MonoPInvokeCallback(typeof(LuaFunction))]
    private static int NativeEntry(IntPtr state)
    {
        var L = LuaState.FromIntPtr(state);
        if (!EnginesByState.TryGetValue(L.MainThread.Handle, out var engine))
        {
            L.PushBoolean(false);
            L.PushString("the Lua engine has been disposed");
            return 2;
        }
        return engine.Dispatch(L, engine._natives[(int)L.ToInteger(LuaState.UpValueIndex(1))]);
    }

    /// <summary>
    /// Registers a native in the table at <paramref name="table"/>. Natives never raise Lua errors from .NET code
    /// (that would longjmp across managed frames): they return <c>true, results...</c> or <c>false, message</c>, and the
    /// Lua-side wrapper raises the error at the caller's line.
    /// </summary>
    private void Add(LuaState L, int table, string name, Native impl)
    {
        _natives.Add(impl);
        L.PushString(name);
        L.PushInteger(_natives.Count - 1);
        L.PushCClosure(StaticEntry, 1);
        L.RawSet(table);
    }

    private int Dispatch(LuaState L, Native impl)
    {
        _states.Push(L);
        try
        {
            var n = impl(L);
            L.CheckStack(2);
            L.PushBoolean(true);
            L.Insert(-(n + 1));
            return n + 1;
        }
        catch (Exception ex)
        {
            L.CheckStack(2);
            L.PushBoolean(false);
            L.PushString(ex is LuaApiException ? ex.Message : ex.Message.Length > 0 ? ex.Message : ex.GetType().Name);
            return 2;
        }
        finally
        {
            _states.Pop();
        }
    }

    /// <summary>An error raised by the Lua API (bad arguments, missing features).</summary>
    private sealed class LuaApiException(string message) : Exception(message);

    private void RegisterNatives(LuaState L, int t)
    {
        Add(L, t, "over", NativeOver);

        // output / input
        Add(L, t, "echo", NEcho);
        Add(L, t, "cecho", l => { Host.Echo(LuaStyles.ParseMarkup(Str(l, 1, "cecho"))); return 0; });
        Add(L, t, "say", l => { Host.Say(Text(l, 1), CurrentContext.Line); return 0; });
        Add(L, t, "sendline", l => { Host.Send(Text(l, 1)); return 0; });
        Add(L, t, "sendraw", l => { Host.SendRaw(Text(l, 1)); return 0; });
        Add(L, t, "show", l => { Host.Show(Text(l, 1)); return 0; });
        Add(L, t, "mxp", l => { Host.ShowMxp(Text(l, 1)); return 0; });
        Add(L, t, "execute", l => { Host.ExecuteInput(Text(l, 1), CurrentContext); return 0; });
        Add(L, t, "zscript", l => { Host.RunScript(Text(l, 1), ScriptLanguage.ZScript, CurrentContext); return 0; });
        Add(L, t, "eval", l =>
        {
            var bridge = Bridge ?? throw new LuaApiException("azmud.eval: no zScript engine is attached");
            PushValue(l, bridge.Evaluate(Str(l, 1, "azmud.eval"), CurrentContext));
            return 1;
        });
        Add(L, t, "status", l => { Host.SetStatus(Text(l, 1)); return 0; });
        Add(L, t, "sound", l => { Host.PlaySound(OptStr(l, 1)); return 0; });
        Add(L, t, "clear", _ => { Host.ClearScreen(); return 0; });
        Add(L, t, "connect", l => { Host.Connect(Str(l, 1, "azmud.connect"), (int)Int(l, 2, "azmud.connect")); return 0; });
        Add(L, t, "disconnect", _ => { Host.Disconnect(); return 0; });
        Add(L, t, "isconnected", l => { l.PushBoolean(Host.IsConnected); return 1; });
        Add(L, t, "profile", NProfile);
        Add(L, t, "time", l => { l.PushNumber(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0); return 1; });
        Add(L, t, "aborted", l => { l.PushBoolean(_abortRequested); return 1; });
        Add(L, t, "windowname", l => { l.PushString(Host.Profile.Name); return 1; });
        Add(L, t, "raise", NRaise);

        // UTF-8/Unicode <-> GBK byte-string conversion (Lua strings are byte containers; PushBuffer/ToBuffer keep raw bytes).
        Add(L, t, "u2g", NUtf8ToGbk);
        Add(L, t, "g2u", NGbkToUtf8);

        // execution context
        Add(L, t, "numparam", l => { l.PushInteger(Math.Max(0, CurrentContext.Args.Count - 1)); return 1; });
        Add(L, t, "param", NParam);
        Add(L, t, "params", NParams);
        Add(L, t, "match", NMatch);
        Add(L, t, "matchcount", l => { l.PushInteger(Math.Max(0, CurrentContext.Args.Count - 1)); return 1; });
        Add(L, t, "matchkeys", NMatchKeys);
        Add(L, t, "source", l => { PushSetting(l, CurrentContext.Source); return 1; });

        // current line
        Add(L, t, "hasline", l => { l.PushBoolean(CurrentContext.Line is not null); return 1; });
        Add(L, t, "lineget", NLineGet);
        Add(L, t, "lineset", NLineSet);
        Add(L, t, "linesub", NLineSub);
        Add(L, t, "linecolor", NLineColor);
        Add(L, t, "lineinsert", NLineInsert);
        Add(L, t, "linestyles", NLineStyles);

        // variables
        Add(L, t, "varget", NVarGet);
        Add(L, t, "varset", NVarSet);
        Add(L, t, "varnames", l =>
        {
            PushValue(l, Host.Profile.All<Variable>().Select(v => v.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
            return 1;
        });
        Add(L, t, "vardelete", l =>
        {
            var v = ResolveVariable(Str(l, 1, "azmud.delvar"), create: false, null);
            if (v?.Parent is { } parent)
            {
                parent.Remove(v);
                Host.NotifySettingsChanged(v);
            }
            l.PushBoolean(v is not null);
            return 1;
        });

        RegisterSettingNatives(L, t);
        RegisterZsNatives(L, t);
        RegisterServiceNatives(L, t);
    }

    private void PushPreludeOptions(LuaState L)
    {
        var allow = Options.AllowedUnsafeFeatures;
        var hasLimits = Options.MaxInstructions is not null || Options.TimeLimit is not null || Options.MemoryLimitBytes is not null;
        L.NewTable();
        L.PushInteger(hasLimits ? Math.Max(1, Options.CheckInterval) : 0);
        L.SetField(-2, "checkInterval");
        L.PushBoolean(Options.Lua51Compatibility);
        L.SetField(-2, "lua51");
        L.PushString(ApiVersion);
        L.SetField(-2, "version");
        L.NewTable();
        void Flag(string name, LuaUnsafeFeatures f)
        {
            L.PushBoolean(allow.HasFlag(f));
            L.SetField(-2, name);
        }
        Flag("io", LuaUnsafeFeatures.Io);
        Flag("osprocess", LuaUnsafeFeatures.OsProcess);
        Flag("osfiles", LuaUnsafeFeatures.OsFiles);
        Flag("debug", LuaUnsafeFeatures.Debug);
        Flag("bytecode", LuaUnsafeFeatures.Bytecode);
        Flag("nativemodules", LuaUnsafeFeatures.NativeModules);
        Flag("anypath", LuaUnsafeFeatures.AnyFilePath);
        L.SetField(-2, "allow");
    }

    // ================================================================== argument helpers

    private static string TypeOf(LuaState L, int i) => L.Type(i) is LuaType.None ? "no value" : L.TypeName(i);

    /// <summary>A required string argument (numbers are converted).</summary>
    private static string Str(LuaState L, int i, string fn)
    {
        switch (L.Type(i))
        {
            case LuaType.String: return L.ToString(i, false) ?? "";
            case LuaType.Number: return NumberText(L, i);
            default: throw new LuaApiException($"bad argument #{i} to '{fn}' (string expected, got {TypeOf(L, i)})");
        }
    }

    private static string? OptStr(LuaState L, int i) => L.Type(i) switch
    {
        LuaType.String => L.ToString(i, false),
        LuaType.Number => NumberText(L, i),
        _ => null,
    };

    /// <summary>Any value as zScript text (nil → "", booleans → 1/0, tables → lists/records).</summary>
    private string Text(LuaState L, int i) => L.Type(i) switch
    {
        LuaType.String => L.ToString(i, false) ?? "",
        LuaType.Number => NumberText(L, i),
        LuaType.Nil or LuaType.None => "",
        _ => ZScriptValues.ToText(ToObject(L, i)),
    };

    private static string NumberText(LuaState L, int i) =>
        L.IsInteger(i) ? L.ToInteger(i).ToString(CultureInfo.InvariantCulture) : ZScriptValues.FormatNumber(L.ToNumber(i));

    private static double Num(LuaState L, int i, string fn)
    {
        if (L.Type(i) == LuaType.Number) return L.ToNumber(i);
        if (L.Type(i) == LuaType.String && double.TryParse(L.ToString(i, false), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
        throw new LuaApiException($"bad argument #{i} to '{fn}' (number expected, got {TypeOf(L, i)})");
    }

    private static long Int(LuaState L, int i, string fn)
    {
        var d = Num(L, i, fn);
        if (d != Math.Floor(d)) throw new LuaApiException($"bad argument #{i} to '{fn}' (number has no integer representation)");
        return (long)d;
    }

    private static long? OptInt(LuaState L, int i, string fn) => L.IsNoneOrNil(i) ? null : Int(L, i, fn);

    private static bool Truthy(LuaState L, int i) => L.Type(i) is not (LuaType.Nil or LuaType.None) && (L.Type(i) != LuaType.Boolean || L.ToBoolean(i));

    /// <summary>Reads a style argument: a spec string ("bold red on blue"), or nil.</summary>
    private static StyleSpec? OptStyle(LuaState L, int i, string fn)
    {
        if (L.IsNoneOrNil(i)) return null;
        var s = Str(L, i, fn);
        return LuaStyles.TryParse(s, out var spec) ? spec : throw new LuaApiException($"{fn}: unknown colour or style '{s}'");
    }

    /// <summary>Combines a foreground spec and a separate background colour argument.</summary>
    private static StyleSpec CombineStyle(StyleSpec? fg, StyleSpec? bg)
    {
        var spec = fg ?? default;
        if (bg is { } b) spec = spec with { Background = b.Background ?? b.Foreground ?? spec.Background, Attributes = spec.Attributes | b.Attributes };
        return spec;
    }

    private List<object?> ReadArgs(LuaState L, int from)
    {
        var list = new List<object?>();
        var top = L.GetTop();
        for (var i = from; i <= top; i++) list.Add(ToObject(L, i));
        return list;
    }

    // ================================================================== output

    private int NEcho(LuaState L)
    {
        var text = Text(L, 1);
        var fg = OptStyle(L, 2, "azmud.echo");
        var bg = OptStyle(L, 3, "azmud.echo");
        if (fg is null && bg is null)
        {
            Host.Echo(text);
            return 0;
        }
        var style = CombineStyle(fg, bg).ApplyTo(TextStyle.Default);
        Host.Echo(new StyledLine(text, style) { IsLocal = true });
        return 0;
    }

    private int NUtf8ToGbk(LuaState L)
    {
        // The argument is normal Unicode text (Lua source and strings are UTF-8; Str decodes it). Return the raw GBK
        // bytes so Lua holds a true byte string: #s and string.byte see the GBK bytes, not a UTF-8 re-encoding.
        var bytes = EncodingBridge.Utf8ToGbk(Str(L, 1, "azmud.u2g"));
        L.PushBuffer(bytes);
        return 1;
    }

    private int NGbkToUtf8(LuaState L)
    {
        // The argument is a GBK byte string; read its raw bytes and decode. PushString encodes the Unicode result as
        // UTF-8, so the returned Lua string compares equal to a UTF-8 source literal of the same Chinese text.
        if (L.Type(1) is not LuaType.String) throw new LuaApiException("bad argument #1 to 'azmud.g2u' (string expected, got " + TypeOf(L, 1) + ")");
        var bytes = L.ToBuffer(1) ?? [];
        L.PushString(EncodingBridge.GbkToUtf8(bytes));
        return 1;
    }

    private int NProfile(LuaState L)
    {
        var p = Host.Profile;
        PushValue(L, new Dictionary<string, object?>
        {
            ["name"] = p.Name,
            ["host"] = p.Host,
            ["port"] = (long)p.Port,
            ["character"] = p.Character,
            ["mapfile"] = p.MapFile,
            ["encoding"] = p.Encoding,
        });
        return 1;
    }

    private int NRaise(LuaState L)
    {
        var name = Str(L, 1, "azmud.raise");
        var args = new string[Math.Max(0, L.GetTop() - 1)];
        for (var i = 0; i < args.Length; i++) args[i] = Text(L, i + 2);
        Host.RaiseEvent(name, args);
        return 0;
    }

    // ================================================================== context

    private int NParam(LuaState L)
    {
        var ctx = CurrentContext;
        if (TryIndex(L, 1, out var n))
            L.PushString(n >= 0 && n < ctx.Args.Count ? ctx.Args[(int)n] ?? "" : "");
        else if (L.Type(1) == LuaType.String)
            L.PushString(ctx.Named.TryGetValue(L.ToString(1, false)!.TrimStart('$', '%', '&'), out var v) ? v : "");
        else
            L.PushString("");
        return 1;
    }

    private int NParams(LuaState L)
    {
        var args = CurrentContext.Args;
        var n = TryIndex(L, 1, out var i) ? (int)Math.Max(0, i) : 1;
        L.PushString(n < args.Count ? string.Join(" ", args.Skip(n)) : "");
        return 1;
    }

    private static bool TryIndex(LuaState L, int i, out long n)
    {
        n = 0;
        if (L.Type(i) == LuaType.Number)
        {
            var d = L.ToNumber(i);
            n = (long)d;
            return d == Math.Floor(d);
        }
        return L.Type(i) == LuaType.String && long.TryParse(L.ToString(i, false), NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
    }

    private int NMatch(LuaState L)
    {
        var ctx = CurrentContext;
        if (TryIndex(L, 1, out var n))
        {
            if (n >= 0 && n < ctx.Args.Count) L.PushString(ctx.Args[(int)n] ?? "");
            else L.PushNil();
        }
        else if (L.Type(1) == LuaType.String && ctx.Named.TryGetValue(L.ToString(1, false)!, out var v))
            L.PushString(v);
        else
            L.PushNil();
        return 1;
    }

    private int NMatchKeys(LuaState L)
    {
        var ctx = CurrentContext;
        var keys = new List<object?>();
        for (var i = 0; i < ctx.Args.Count; i++) keys.Add((long)i);
        keys.AddRange(ctx.Named.Keys);
        PushValue(L, keys);
        return 1;
    }

    // ================================================================== current line

    private LineContext RequireLine(string fn) =>
        CurrentContext.Line ?? throw new LuaApiException($"{fn}: no line is being processed (only available in triggers)");

    private int NLineGet(LuaState L)
    {
        var line = CurrentContext.Line;
        var key = Str(L, 1, "azmud.line");
        if (line is null)
        {
            L.PushNil();
            return 1;
        }
        switch (key)
        {
            case "text": L.PushString(line.Line.Text); break;
            case "length": L.PushInteger(line.Line.Length); break;
            case "prompt" or "isprompt": L.PushBoolean(line.IsPrompt); break;
            case "gagged": L.PushBoolean(line.Gagged); break;
            case "stopped": L.PushBoolean(line.StopProcessing); break;
            case "matchstart": L.PushInteger(line.MatchStart + 1); break;
            case "matchlength": L.PushInteger(line.MatchLength); break;
            case "matchtext":
                var text = line.Line.Text;
                var start = Math.Clamp(line.MatchStart, 0, text.Length);
                L.PushString(text.Substring(start, Math.Clamp(line.MatchLength, 0, text.Length - start)));
                break;
            case "time": L.PushNumber(new DateTimeOffset(line.Line.Timestamp).ToUnixTimeMilliseconds() / 1000.0); break;
            default: throw new LuaApiException($"azmud.line has no property '{key}'");
        }
        return 1;
    }

    private int NLineSet(LuaState L)
    {
        var key = Str(L, 1, "azmud.line");
        var line = RequireLine("azmud.line");
        switch (key)
        {
            case "gagged": line.Gagged = Truthy(L, 2); break;
            case "stop" or "stopped": line.StopProcessing = Truthy(L, 2); break;
            case "text": line.Line.Replace(0, line.Line.Length, Text(L, 2)); break;
            default: throw new LuaApiException($"azmud.line property '{key}' cannot be set");
        }
        return 0;
    }

    /// <summary>Resolves an optional 1-based (start, length) range; defaults to the trigger match, or the whole line.</summary>
    private static (int Start, int Length, bool IsMatch) Range(LineContext line, long? start, long? length)
    {
        var total = line.Line.Length;
        if (start is null)
        {
            if (line.MatchLength > 0) return (line.MatchStart, line.MatchLength, true);
            return (0, total, false);
        }
        var s = (int)Math.Clamp(start.Value - 1, 0, total);
        var len = length is null or < 0 ? total - s : (int)Math.Clamp(length.Value, 0, total - s);
        return (s, len, false);
    }

    private int NLineSub(LuaState L)
    {
        var line = RequireLine("azmud.line:sub");
        var text = Text(L, 1);
        var (start, length, isMatch) = Range(line, OptInt(L, 2, "azmud.line:sub"), OptInt(L, 3, "azmud.line:sub"));
        line.Line.Replace(start, length, text);
        if (isMatch || start == line.MatchStart)
        {
            line.MatchStart = start;
            line.MatchLength = text.Length;
        }
        return 0;
    }

    private int NLineColor(LuaState L)
    {
        var line = RequireLine("azmud.line:color");
        var spec = CombineStyle(OptStyle(L, 1, "azmud.line:color"), OptStyle(L, 2, "azmud.line:color"));
        var (start, length, _) = Range(line, OptInt(L, 3, "azmud.line:color"), OptInt(L, 4, "azmud.line:color"));
        line.Line.Restyle(start, length, spec.ApplyTo);
        return 0;
    }

    private int NLineInsert(LuaState L)
    {
        var line = RequireLine("azmud.line:insert");
        var text = Text(L, 1);
        var spec = CombineStyle(OptStyle(L, 2, "azmud.line:insert"), OptStyle(L, 3, "azmud.line:insert"));
        line.InsertAfter.Add(new StyledLine(text, spec.ApplyTo(TextStyle.Default)) { IsLocal = true });
        return 0;
    }

    private int NLineStyles(LuaState L)
    {
        var line = RequireLine("azmud.line:styles");
        var runs = new List<object?>();
        var pos = 1;
        foreach (var r in line.Line.Runs)
        {
            var s = r.Style;
            runs.Add(new Dictionary<string, object?>
            {
                ["text"] = r.Text,
                ["start"] = (long)pos,
                ["fg"] = s.Foreground.ToHex(),
                ["bg"] = s.Background.ToHex(),
                ["bold"] = s.Has(TextAttributes.Bold),
                ["italic"] = s.Has(TextAttributes.Italic),
                ["underline"] = s.Has(TextAttributes.Underline),
                ["blink"] = s.Has(TextAttributes.Blink),
                ["reverse"] = s.Has(TextAttributes.Reverse),
                ["strike"] = s.Has(TextAttributes.Strikethrough),
                ["faint"] = s.Has(TextAttributes.Faint),
                ["link"] = s.Link,
            });
            pos += r.Text.Length;
        }
        PushValue(L, runs);
        return 1;
    }

    // ================================================================== variables

    /// <summary>
    /// Finds (or creates) a variable. Names may carry a class path, as in cMUD: <c>"//Pkg/Class/name"</c> or <c>"Class/name"</c>.
    /// New variables go into <paramref name="cls"/>, the path's class, or the class of the running setting.
    /// </summary>
    private Variable? ResolveVariable(string name, bool create, ClassFolder? cls)
    {
        var profile = Host.Profile;
        var trimmed = name.TrimStart('@');
        var sep = trimmed.LastIndexOfAny(['/', '\\']);
        if (sep >= 0)
        {
            var path = trimmed[..sep].TrimStart('/', '\\');
            var varName = trimmed[(sep + 1)..];
            var folder = path.Length == 0 ? profile.Root : profile.Root.ResolveClass(path) ?? profile.FindClassByName(path.Split('/', '\\').Last());
            if (folder is null)
            {
                if (!create) return null;
                folder = profile.Root.ResolveClass(path, create: true)!;
            }
            var found = folder.Children.OfType<Variable>().FirstOrDefault(v => string.Equals(v.Name, varName, StringComparison.OrdinalIgnoreCase));
            if (found is not null || !create) return found;
            return folder.Add(new Variable { Name = varName });
        }
        var existing = profile.FindVariable(trimmed);
        if (existing is not null || !create) return existing;
        return (cls ?? CurrentClass()).Add(new Variable { Name = trimmed });
    }

    private int NVarGet(LuaState L)
    {
        var v = ResolveVariable(Str(L, 1, "zs.var"), create: false, null);
        if (v is null)
        {
            L.PushNil();
            return 1;
        }
        PushValue(L, VariableValue(v));
        return 1;
    }

    private int NVarSet(LuaState L)
    {
        var name = Str(L, 1, "zs.var");
        var cls = L.IsNoneOrNil(3) ? null : ResolveClassArg(ToObject(L, 3), create: true);
        var isNew = ResolveVariable(name, create: false, null) is null;
        var v = ResolveVariable(name, create: true, cls)!;
        if (!isNew && cls is not null && v.Parent != cls) cls.Add(v);
        ZScriptValues.AssignVariable(v, ToObject(L, 2));
        Host.NotifySettingsChanged(v);
        return 0;
    }

    /// <summary>The class of the running setting (cMUD "current class"), or the root.</summary>
    private ClassFolder CurrentClass()
    {
        var source = CurrentContext.Source;
        if (source is ClassFolder { IsRoot: false } c && IsAttached(c)) return c;
        return source?.Parent is { } p && IsAttached(p) ? p : Host.Profile.Root;
    }

    private static string StripAnsi(string text) => AnsiEscape.Replace(text, "");
}
