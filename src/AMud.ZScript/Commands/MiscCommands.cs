using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.ZScript.Runtime;
using AMud.ZScript.Syntax;

namespace AMud.ZScript.Commands;

/// <summary>Special characters, parsing, other script languages, script files and multi-window commands.</summary>
internal static partial class CommandRegistrations
{
    private static void RegisterMisc()
    {
        Reg("DEFAULT", c =>
        {
            var syntax = c.Profile.Syntax;
            c.Engine.SyntaxStack.Push(SyntaxChars.From(syntax));
            var spec = c.Count > 0 ? c.Raw(0) : "";
            var defaults = SyntaxChars.Default;
            char Pick(int i, char d) => i < spec.Length && spec[i] != 'x' ? spec[i] : d;
            syntax.CommandChar = Pick(0, defaults.Command);
            syntax.SeparatorChar = Pick(1, defaults.Separator);
            syntax.VariableChar = Pick(2, defaults.Variable);
            syntax.ParamChar = syntax.FunctionChar = Pick(4, defaults.Param);
            syntax.SpeedwalkChar = Pick(5, defaults.Speedwalk);
            syntax.EscapeChar = syntax.VerbatimChar = Pick(7, defaults.Escape);
            syntax.DirectChar = Pick(10, defaults.Direct);
            return Flow.Normal;
        }, "the history, focus, map-direction and class characters are not configurable");
        Reg("NODEF", c =>
        {
            if (c.Engine.SyntaxStack.Count == 0) return Flow.Normal;
            var saved = c.Engine.SyntaxStack.Pop();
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
        RegAsync("READ", ReadFile, "files are confined to ZScriptOptions.DataDirectory");
        Reg("LUA", c =>
        {
            c.Host.RunScript(c.Raw(0), ScriptLanguage.Lua, c.Script);
            return Flow.Normal;
        });
        RegAsync("EXECWIN", c => c.RunBlockAsync(1), "aMUD has one window per session: the commands run in the current one");
        Reg("IGNORE", c =>
        {
            // #IGNORE [value]: suspends (1) or resumes (0) all trigger processing; toggles without a value.
            if (TriggerControl(c) is not { } tc) return Flow.Normal;
            tc.IgnoreTriggers = c.HasValue(0) ? c.Expr(0).AsBool() : !tc.IgnoreTriggers;
            return Flow.Normal;
        });
        RegAsync("ALL", async c =>
        {
            var script = c.Engine.GetScript(c.Text(0));
            return await c.RunAsync(script.Root);
        }, "runs the commands in the current session only");

        foreach (var (name, why) in new[]
                 {
                     ("SS", "Windows Script Host is not available"), ("MSS", "Windows Script Host is not available"),
                     ("SCRIPT", "Windows Script Host is not available"), ("COM", "COM is Windows-only"), ("DDE", "DDE is Windows-only"),
                     ("AFK", "needs a UI dialog"), ("EDITOR", "needs the UI"), ("HISTORY", "command history is in the UI"),
                     ("H+", "command history is in the UI"), ("H-", "command history is in the UI"),
                     ("HISTLOAD", "command history is in the UI"), ("HISTSAVE", "command history is in the UI"),
                     ("MAKEWINDOW", "needs the UI"),
                     ("NAME", "needs the UI"), ("FREEZE", "needs the UI"), ("SCROLL", "needs the scrollback"),
                     ("IMAGE", "needs the UI"), ("WRAP", "word wrap is a UI preference"),
                     ("LOAD", "packages are loaded by the application"), ("UNLOAD", "packages are loaded by the application"),
                     ("LAUNCH", "launching programs is not allowed from scripts"), ("MEDIA", "no media player"),
                     ("PLUGIN", "not implemented in cMUD either"), ("FTP", "not implemented in cMUD either"),
                     ("DEBUGFILE", "no raw debug files"), ("WATCH", "no script debugger"), ("UNWATCH", "no script debugger"),
                     ("TEST", "internal cMUD command"), ("SQLDB", "SQL connections are not implemented"),
                     ("SQLCLOSE", "SQL connections are not implemented"),
                 })
        {
            if (!CommandTable.Get(name).IsImplemented) Unsupported(name, why);
        }
        foreach (var db in new[] { "DBCLOSE", "DBDELETE", "DBFIRST", "DBGET", "DBLOAD", "DBNEXT", "DBOFFLINE", "DBONLINE", "DBPREV", "DBPUT", "DBRESET", "DBSAVE", "NEW", "QUERY", "VIEW", "LOOPVIEW" })
            Unsupported(db, "the cMUD database module is not implemented");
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
        var frame = new ExecutionFrame(new ScriptContext { Args = args, Line = c.Line }, c.Frame);
        foreach (var line in lines)
        {
            if (line.Trim().Length == 0) continue;
            var script = c.Engine.GetScript(line, SyntaxChars.From(c.Profile.Syntax));
            var flow = await c.Interp.RunBlockAsync(script.Root, frame);
            if (flow == Flow.AbortAll) return flow;
        }
        return Flow.Normal;
    }
}
