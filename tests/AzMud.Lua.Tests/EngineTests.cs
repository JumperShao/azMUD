using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Lua.Tests;

public sealed class EngineTests : LuaTestBase
{
    [Fact]
    public void Language_is_lua()
    {
        Assert.Equal(ScriptLanguage.Lua, Engine.Language);
        Assert.True(Engine.IsInitialized);
    }

    [Fact]
    public void Executes_and_keeps_globals_between_scripts()
    {
        Run("counter = 41");
        Run("counter = counter + 1");
        Assert.Equal(42L, Run("return counter"));
    }

    [Fact]
    public void Compiles_each_distinct_script_once()
    {
        var before = Engine.CompileCount;
        for (var i = 0; i < 5; i++) Run("n = (n or 0) + 1");
        Assert.Equal(before + 1, Engine.CompileCount);
        Assert.Equal(5L, Run("return n"));
        Run("x = 1");
        Assert.Equal(before + 3, Engine.CompileCount);
    }

    [Fact]
    public void Cache_evicts_least_recently_used_scripts()
    {
        using var engine = new LuaScriptEngine(new LuaEngineOptions { CacheCapacity = 2 });
        var host = new Fakes.FakeClientHost();
        host.RegisterEngine(engine);
        engine.Run("a = 1", new ScriptContext());
        engine.Run("b = 2", new ScriptContext());
        engine.Run("a = 1", new ScriptContext()); // a is now most recent
        engine.Run("c = 3", new ScriptContext()); // evicts b
        Assert.Equal(2, engine.CachedScriptCount);
        var compiles = engine.CompileCount;
        engine.Run("a = 1", new ScriptContext());
        Assert.Equal(compiles, engine.CompileCount);
        engine.Run("b = 2", new ScriptContext());
        Assert.Equal(compiles + 1, engine.CompileCount);
        Assert.Empty(host.Errors);
    }

    [Fact]
    public void Run_returns_converted_values()
    {
        Assert.Equal("hi", Run("return 'hi'"));
        Assert.Equal(3.5, Run("return 7/2"));
        Assert.Equal(true, Run("return 1 < 2"));
        Assert.Null(Run("return nil"));
        var list = Assert.IsType<List<object?>>(Run("return {'a', 'b'}"));
        Assert.Equal(["a", "b"], list);
        var dict = Assert.IsType<Dictionary<string, object?>>(Run("return {hp = 10}"));
        Assert.Equal(10L, dict["hp"]);
    }

    [Fact]
    public void Evaluate_formats_results_for_zscript()
    {
        var ctx = new ScriptContext();
        Assert.Equal("3", Engine.Evaluate("1 + 2", ctx));
        Assert.Equal("5", Engine.Evaluate("10 / 2", ctx));
        Assert.Equal("1", Engine.Evaluate("2 > 1", ctx));
        Assert.Equal("0", Engine.Evaluate("2 < 1", ctx));
        Assert.Equal("", Engine.Evaluate("nil", ctx));
        Assert.Equal("a|b|c", Engine.Evaluate("{'a','b','c'}", ctx));
        Assert.Equal("7", Engine.Evaluate("local x = 7 return x", ctx));
        Assert.Empty(Host.Errors);
    }

    [Fact]
    public void Evaluate_reports_syntax_errors_and_returns_empty()
    {
        Assert.Equal("", Engine.Evaluate("1 +", new ScriptContext()));
        Assert.Single(Host.Errors);
        Assert.Contains("syntax error", Host.Errors[0]);
    }

    [Fact]
    public void Captures_are_passed_as_varargs()
    {
        Assert.Equal("orc|12", Run("local who, dmg = ... return who .. '|' .. dmg", Captures("orc hits for 12", "orc", "12")));
    }

    [Fact]
    public void CallFunction_invokes_global_functions_with_dotted_names()
    {
        Run("lib = { add = function(a, b) return a + b end }");
        Assert.Equal(5L, Engine.CallFunction("lib.add", 2L, 3L));
        Engine.CallFunction("missing.fn");
        Assert.Contains("not a Lua function", Host.Errors.Single());
    }

    [Fact]
    public void Runtime_errors_report_setting_and_line()
    {
        var trigger = Profile.Root.Add(new Trigger { Name = "hpwatch", Pattern = "^HP: (\\d+)", Language = ScriptLanguage.Lua });
        var error = RunError("local a = 1\nlocal b = nil\nreturn a + b", new ScriptContext { Source = trigger });
        Assert.Equal("Lua error in trigger \"hpwatch\" line 3: attempt to perform arithmetic on a nil value (local 'b')", error);
    }

    [Fact]
    public void Syntax_errors_report_line()
    {
        var alias = Profile.Root.Add(new Alias { Name = "heal", Language = ScriptLanguage.Lua });
        var error = RunError("send('x')\nif then", new ScriptContext { Source = alias });
        Assert.StartsWith("Lua syntax error in alias \"heal\" line 2:", error);
    }

    [Fact]
    public void Errors_raised_by_api_calls_point_at_the_calling_line()
    {
        var error = RunError("local x = 1\n\nazmud.echo('ok', 'notacolour')");
        Assert.Contains("line 3", error);
        Assert.Contains("unknown colour or style 'notacolour'", error);
    }

    [Fact]
    public void Script_error_event_carries_details()
    {
        LuaScriptError? seen = null;
        Engine.ScriptError += (_, e) => seen = e;
        var cls = Profile.Root.Add(new ClassFolder { Name = "Combat" });
        var t = cls.Add(new Trigger { Pattern = "x" });
        RunError("error('boom')", new ScriptContext { Source = t });
        Assert.NotNull(seen);
        Assert.Equal("boom", seen!.Message);
        Assert.Equal(1, seen.Line);
        Assert.Same(t, seen.Source);
        Assert.Equal("trigger \"x\" (Combat)", seen.Where);
        Assert.False(seen.IsSyntaxError);
        Assert.Contains("traceback", seen.Traceback);
    }

    [Fact]
    public void Errors_in_other_chunks_name_the_chunk()
    {
        Run("function helper()\n  error('bad helper')\nend", new ScriptContext { Source = Profile.Root.Add(new Alias { Name = "lib" }) });
        var error = RunError("helper()", new ScriptContext { Source = Profile.Root.Add(new Alias { Name = "user" }) });
        Assert.Equal("Lua error in alias \"user\" (alias \"lib\":2): bad helper", error);
    }

    [Fact]
    public void Runaway_scripts_are_stopped_by_instruction_limit()
    {
        using var engine = new LuaScriptEngine(new LuaEngineOptions { MaxInstructions = 100_000, TimeLimit = null });
        var host = new Fakes.FakeClientHost();
        host.RegisterEngine(engine);
        LuaScriptError? err = null;
        engine.ScriptError += (_, e) => err = e;
        engine.Run("local i = 0\nwhile true do i = i + 1 end", new ScriptContext());
        Assert.NotNull(err);
        Assert.True(err!.IsLimitExceeded);
        Assert.Contains("instructions", err.Message);
        Assert.Equal(2, err.Line);
        // the engine is still usable afterwards
        Assert.Equal(2L, engine.Run("return 1 + 1", new ScriptContext()));
    }

    [Fact]
    public void Runaway_scripts_cannot_escape_the_limit_with_pcall()
    {
        using var engine = new LuaScriptEngine(new LuaEngineOptions { MaxInstructions = 100_000, TimeLimit = null });
        var host = new Fakes.FakeClientHost();
        host.RegisterEngine(engine);
        engine.Run("while true do pcall(function() while true do end end) end", new ScriptContext());
        Assert.Contains("instructions", host.Errors.Single());
    }

    [Fact]
    public void Runaway_coroutines_are_stopped_too()
    {
        using var engine = new LuaScriptEngine(new LuaEngineOptions { MaxInstructions = 100_000, TimeLimit = null });
        var host = new Fakes.FakeClientHost();
        host.RegisterEngine(engine);
        engine.Run("local co = coroutine.wrap(function() while true do end end) co()", new ScriptContext());
        Assert.Contains("instructions", host.Errors.Single());
    }

    [Fact]
    public void Runaway_scripts_are_stopped_by_time_limit()
    {
        using var engine = new LuaScriptEngine(new LuaEngineOptions { MaxInstructions = null, TimeLimit = TimeSpan.FromMilliseconds(50) });
        var host = new Fakes.FakeClientHost();
        host.RegisterEngine(engine);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        engine.Run("while true do end", new ScriptContext());
        Assert.Contains("longer than 0.05 seconds", host.Errors.Single());
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void Memory_hogs_are_stopped()
    {
        using var engine = new LuaScriptEngine(new LuaEngineOptions { MemoryLimitBytes = 32L * 1024 * 1024, MaxInstructions = null });
        var host = new Fakes.FakeClientHost();
        host.RegisterEngine(engine);
        engine.Run("local t = {} local i = 0 while true do i = i + 1 t[i] = string.rep('x', 1000) .. i end", new ScriptContext());
        Assert.Contains("memory", host.Errors.Single());
    }

    [Fact]
    public void Deep_nesting_is_reported_instead_of_crashing()
    {
        Host.OnExecuteInput = (input, ctx) => Engine.Execute("azmud.execute('again')", ctx ?? new ScriptContext());
        Engine.Execute("azmud.execute('again')", new ScriptContext());
        Assert.Contains(Host.Errors, e => e.Contains("nested too deeply"));
    }

    [Fact]
    public void Dispose_is_idempotent_and_blocks_further_use()
    {
        Engine.Dispose();
        Engine.Dispose();
        Assert.Throws<ObjectDisposedException>(() => Engine.Run("return 1", new ScriptContext()));
    }

    [Fact]
    public void Command_line_prints_expression_values_and_runs_statements()
    {
        Engine.ExecuteCommandLine("1 + 2, 'x'");
        Engine.ExecuteCommandLine("y = 5");
        Engine.ExecuteCommandLine("y * 2 -- comment");
        Engine.ExecuteCommandLine("azmud.send('n')");
        Assert.Equal(["3 x", "10"], Host.Echoes);
        Assert.Equal(["n"], Host.Sent);
        Engine.ExecuteCommandLine("oops(");
        Assert.StartsWith("Lua syntax error in command line", Host.Errors.Single());
    }

    [Fact]
    public void Strings_are_utf8()
    {
        Run("azmud.echo('héllo wörld ✓')");
        Assert.Equal("héllo wörld ✓", Host.Echoes.Single());
        Assert.Equal(3L, Run("return utf8.len('✓ab')"));
    }
}
