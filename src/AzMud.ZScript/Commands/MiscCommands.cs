using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

/// <summary>Special characters, parsing, other script languages, script files and multi-window commands.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterMisc()
    {
        Reg("DEFAULT", c =>
        {
            var syntax = c.Profile.Syntax;
            var engine = c.Engine;
            engine.SyntaxStack.Push(SyntaxChars.From(syntax));
            engine.ExtraCharStack.Push((engine.HistoryChar, engine.FocusChar, engine.MapDirChar, engine.ClassChar, engine.DbChar));
            var spec = c.Count > 0 ? c.Raw(0) : "";
            var defaults = SyntaxChars.Default;
            char Pick(int i, char d) => i < spec.Length && spec[i] != 'x' ? spec[i] : d;
            syntax.CommandChar = Pick(0, defaults.Command);
            syntax.SeparatorChar = Pick(1, defaults.Separator);
            syntax.VariableChar = Pick(2, defaults.Variable);
            syntax.ParamChar = syntax.FunctionChar = Pick(4, defaults.Param);
            syntax.SpeedwalkChar = Pick(5, defaults.Speedwalk);
            syntax.EscapeChar = syntax.VerbatimChar = Pick(7, defaults.Escape);
            // cMUD's order (PrefData.SpecialChar): ... 9 MapDir, 10 DB, 11 Class, 12 Line (the direct-send character).
            syntax.DirectChar = Pick(11, defaults.Direct);
            engine.HistoryChar = Pick(3, '!');
            engine.FocusChar = Pick(6, ':');
            engine.MapDirChar = Pick(8, '>');
            engine.DbChar = Pick(9, '&');
            engine.ClassChar = Pick(10, '/');
            return Flow.Normal;
        });
        Reg("NODEF", c =>
        {
            if (c.Engine.SyntaxStack.Count == 0) return Flow.Normal;
            var saved = c.Engine.SyntaxStack.Pop();
            if (c.Engine.ExtraCharStack.TryPop(out var extra))
                (c.Engine.HistoryChar, c.Engine.FocusChar, c.Engine.MapDirChar, c.Engine.ClassChar, c.Engine.DbChar) = extra;
            var syntax = c.Profile.Syntax;
            syntax.CommandChar = saved.Command;
            syntax.SeparatorChar = saved.Separator;
            syntax.VariableChar = saved.Variable;
            syntax.ParamChar = syntax.FunctionChar = saved.Param;
            syntax.SpeedwalkChar = saved.Speedwalk;
            syntax.EscapeChar = syntax.VerbatimChar = saved.Escape;
            syntax.DirectChar = saved.Direct;
            return Flow.Normal;
        });
        Reg("VERBATIM", c =>
        {
            c.Engine.ParsingEnabled = c.HasValue(0) ? c.Expr(0).AsBool() : !c.Engine.ParsingEnabled;
            return Flow.Normal;
        });
        RegAsync("READ", ReadFile);
        Reg("LUA", c =>
        {
            c.Host.RunScript(c.Raw(0), ScriptLanguage.Lua, c.Script);
            return Flow.Normal;
        });
        Reg("RELOADLUA", c =>
        {
            // #RELOADLUA [rerunOnLoad]: a fresh Lua state (globals, require cache, Lua-made settings...).
            var engine = c.Host.GetEngine(ScriptLanguage.Lua);
            if (engine is null)
            {
                c.Error("the Lua engine is not available in this session");
                return Flow.Normal;
            }
            try
            {
                engine.Reset();
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
            {
                c.Error($"cannot reload Lua: {ex.Message}");
                return Flow.Normal;
            }
            // Startup Lua lives in onLoad handlers, so re-run it by default; 0 leaves the fresh state empty.
            if (!c.HasValue(0) || c.Expr(0).AsBool()) c.Host.RaiseEvent("onLoad");
            return Flow.Normal;
        });
        Reg("CSLOAD", c =>
        {
            if (c.Host.PluginHost is not { } plugins)
            {
                c.Error("this session does not support C# plugins");
                return Flow.Normal;
            }
            try
            {
                var alias = c.HasValue(1) ? c.Text(1) : null;
                c.Echo("[CS] " + plugins.Load(c.Text(0), alias));
            }
            catch (Exception ex)
            {
                // Trimming can strip framework exception messages, so include the type name too.
                var detail = ex is System.Reflection.ReflectionTypeLoadException rle
                    ? string.Join("; ", rle.LoaderExceptions.Select(e => e?.Message).Where(m => !string.IsNullOrEmpty(m)))
                    : ex.Message;
                c.Error($"cannot load plugin: {ex.GetType().Name}: {detail}");
            }
            return Flow.Normal;
        });
        Reg("CSUNLOAD", c =>
        {
            if (c.Host.PluginHost is not { } plugins)
            {
                c.Error("this session does not support C# plugins");
                return Flow.Normal;
            }
            if (!plugins.Unload(c.Text(0))) c.Error($"plugin '{c.Text(0)}' is not loaded");
            else c.Echo($"[CS] unloaded '{c.Text(0)}'");
            return Flow.Normal;
        });
        Reg("CSLIST", c =>
        {
            if (c.Host.PluginHost is not { } plugins)
            {
                c.Error("this session does not support C# plugins");
                return Flow.Normal;
            }
            var loaded = plugins.LoadedPlugins.OrderBy(a => a, StringComparer.OrdinalIgnoreCase).ToArray();
            c.Echo(loaded.Length == 0 ? "[CS] no plugins loaded" : "[CS] loaded: " + string.Join(", ", loaded));
            return Flow.Normal;
        });
        Reg("IGNORE", c =>
        {
            // #IGNORE [value]: suspends (1) or resumes (0) all trigger processing; toggles without a value.
            if (TriggerControl(c) is not { } tc) return Flow.Normal;
            tc.IgnoreTriggers = c.HasValue(0) ? c.Expr(0).AsBool() : !tc.IgnoreTriggers;
            return Flow.Normal;
        });

        NotApplicable("DDE", "DDE (Dynamic Data Exchange) is a Windows-only inter-process protocol");
    }

    /// <summary>
    /// #READ file [args]: runs each line of a script file as if typed (%1.. replaced by the arguments).
    /// #READ filenum [record] [args]: reads a line or record from a #FILE slot and runs it.
    /// </summary>
    private static async ValueTask<Flow> ReadFile(CommandContext c)
    {
        var name = c.Text(0).Trim();
        string[] lines;
        var firstArg = 1;
        if (int.TryParse(name, out var slot))
        {
            var line = c.Engine.Files.Read(slot, c.HasValue(1) ? (int)c.Expr(1).AsInteger() : 0);
            if (line is null) return Flow.Normal;
            lines = [line];
            firstArg = 2;
        }
        else
        {
            try
            {
                var path = c.Engine.Files.ResolvePath(name) ?? throw new IOException("the file must be inside the data directory");
                if (c.HasValue(1) && c.Text(1).Trim().Equals("raw", StringComparison.OrdinalIgnoreCase))
                {
                    // #READ file raw: replays a #DEBUGFILE raw file as though received from the MUD.
                    if (!c.Host.ReplayData(File.ReadAllBytes(path))) c.Error("replaying raw data is not supported by this host");
                    return Flow.Normal;
                }
                lines = File.ReadAllLines(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                c.Error($"cannot read \"{name}\": {ex.Message}");
                return Flow.Normal;
            }
        }
        var extra = Enumerable.Range(firstArg, Math.Max(0, c.Count - firstArg)).Select(c.Text).ToList();
        if (extra is ["_noexpand"]) extra.Clear();
        var args = new List<string> { string.Join(' ', extra) };
        args.AddRange(extra);
        var cmud = c.Engine.CmudBug(ZScriptEngine.CmudBugs.ReadStatements, c.Frame);
        if (cmud) lines = CmudStatements(lines, c.Profile.Syntax.EscapeChar);
        var frame = new ExecutionFrame(new ScriptContext { Args = args, Line = c.Line }, c.Frame);
        foreach (var line in lines)
        {
            if (line.Trim().Length == 0) continue;
            // cMUD compiles each statement on its own, so its $locals don't reach the next one.
            if (cmud) frame = new ExecutionFrame(new ScriptContext { Args = args, Line = c.Line }, c.Frame);
            var script = c.Engine.GetScript(line, SyntaxChars.From(c.Profile.Syntax));
            Flow flow;
            try
            {
                flow = await c.Interp.RunBlockAsync(c.Engine.Runnable(script, null), frame);
            }
            catch (ZScriptRuntimeException ex)
            {
                // cMUD 3.34 reports an error in one line and goes on with the next.
                c.Engine.ReportError($"#READ \"{name}\": {ex.Message}");
                continue;
            }
            if (flow == Flow.AbortAll) return flow;
        }
        return Flow.Normal;
    }

    /// <summary>
    /// cMUD's #READ: drops lines whose first character is <c>;</c> and joins physical lines until <c>{</c> and
    /// <c>}</c> balance, ignoring braces inside <c>"..."</c> and after the escape character.
    /// </summary>
    internal static string[] CmudStatements(IReadOnlyList<string> lines, char escape)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        var depth = 0;
        foreach (var line in lines)
        {
            if (current.Length == 0 && line.StartsWith(';')) continue;
            if (current.Length > 0) current.Append("\r\n");
            current.Append(line);
            var quoted = false;
            for (var i = 0; i < line.Length; i++)
            {
                var ch = line[i];
                if (ch == escape)
                {
                    i++;
                    continue;
                }
                if (ch == '"') quoted = !quoted;
                else if (!quoted && ch == '{') depth++;
                else if (!quoted && ch == '}' && depth > 0) depth--;
            }
            if (depth == 0)
            {
                result.Add(current.ToString());
                current.Clear();
            }
        }
        if (current.Length > 0) result.Add(current.ToString());
        return result.ToArray();
    }
}
