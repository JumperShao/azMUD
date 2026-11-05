using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Lua.Tests;

/// <summary>The <c>zs</c> object talking to a zScript engine through <see cref="IZScriptBridge"/>.</summary>
public sealed class ZsBridgeTests : LuaTestBase
{
    public ZsBridgeTests() : base(withBridge: true)
    {
    }

    [Fact]
    public void Cmd_calls_the_bridge_with_evaluated_arguments()
    {
        IReadOnlyList<object?>? seen = null;
        Bridge!.Commands["message"] = (args, _) => { seen = args; return null; };
        Run("zs.cmd.message('Hello World', 42, {1, 2}, {k = 'v'})");
        Assert.NotNull(seen);
        Assert.Equal("Hello World", seen![0]);
        Assert.Equal(42L, seen[1]);
        Assert.Equal(new List<object?> { 1L, 2L }, seen[2]);
        Assert.Equal("v", ((Dictionary<string, object?>)seen[3]!)["k"]);
    }

    [Fact]
    public void Shorthand_prefers_commands_then_functions_then_system_variables()
    {
        Bridge!.Commands["message"] = (_, _) => null;
        Bridge.Functions["time"] = _ => "12:00";
        Bridge.SystemVariables["module"] = "Main";
        Run("zs.message('The time is: ' .. zs.time())");
        Assert.Equal(("cmd", "message"), (Bridge.Calls[^1].Kind, Bridge.Calls[^1].Name));
        Assert.Equal("The time is: 12:00", Bridge.Calls[^1].Args[0]);
        Assert.Equal("Main", Run("return zs.sys.module"));
    }

    [Fact]
    public void Shorthand_resolves_system_variables_as_functions()
    {
        Bridge!.SystemVariables["cr"] = "\n";
        Assert.Equal("\n", Run("return zs.cr()"));
        Assert.Equal("\n", Run("return zs.sys.cr"));
    }

    [Fact]
    public void Unknown_names_are_nil_with_a_bridge()
    {
        Assert.Equal(true, Run("return zs.nosuchthing == nil"));
    }

    [Fact]
    public void Func_returns_bridge_values_converted_to_lua()
    {
        Bridge!.Functions["additem"] = args => new List<object?> { "item1", "item2", args[0] };
        Bridge.Functions["eval"] = _ => 3.5;
        Assert.Equal("item1,item2,item3", Run("return table.concat(zs.func.additem('item3', 'item1|item2'), ',')"));
        Assert.Equal(3.5, Run("return zs.func.eval('7/2')"));
        Run("print(zs.func.additem('item3', 'item1|item2'))");
        Assert.Equal("{\"item1\", \"item2\", \"item3\"}", Host.Echoes.Single());
    }

    [Fact]
    public void Commands_that_create_settings_return_objects()
    {
        Bridge!.Commands["alias"] = (args, _) => Profile.Root.Add(new Alias { Name = (string)args[0]!, Script = (string)args[1]! });
        Run("myalias = zs.alias('test', '#show hello') myalias.value = '#show new script'");
        Assert.Equal("#show new script", Profile.All<Alias>().Single().Script);
    }

    [Fact]
    public void Native_output_commands_do_not_go_through_the_bridge()
    {
        Run("zs.echo('x') zs.cmd.send('y') zs.cmd.var('v', 1)");
        Assert.Empty(Bridge!.Calls);
        Assert.Equal(["x"], Host.Echoes);
        Assert.Equal(["y"], Host.Sent);
    }

    [Fact]
    public void Execfunc_calls_user_functions()
    {
        Bridge!.UserFunctions["test"] = args => $"got {args[0]}";
        Assert.Equal("got 123", Run("return zs.execfunc('test', 123)"));
    }

    [Fact]
    public void Bridge_exceptions_become_lua_errors_at_the_calling_line()
    {
        var error = RunError("local ok = 1\nzs.cmd.nosuch('x')", new ScriptContext());
        Assert.Contains("line 2", error);
        Bridge!.Functions["boom"] = _ => throw new InvalidOperationException("kaboom");
        Assert.Equal(false, Run("return (pcall(zs.func.boom))"));
        Assert.Contains("kaboom", RunError("zs.func.boom()"));
    }

    [Fact]
    public void Makefunc_creates_the_setting_itself()
    {
        Run("zs.makefunc{'myfunc', 'commands', 'myclass'}");
        Assert.Empty(Bridge!.Calls);
        var f = Profile.All<FunctionSetting>().Single();
        Assert.Equal(("myfunc", "commands", ScriptLanguage.ZScript, "myclass"), (f.Name, f.Script, f.Language, f.Parent!.Name));
    }

    [Fact]
    public void Execfunc_runs_zscript_functions_through_the_bridge()
    {
        Profile.Root.Add(new FunctionSetting { Name = "twice", Script = "#return %1*2" });
        Bridge!.UserFunctions["twice"] = args => Convert.ToInt64(args[0]) * 2;
        Assert.Equal(14L, Run("return zs.execfunc('twice', 7)"));
        Assert.Equal(("userfunc", "twice"), (Bridge.Calls[^1].Kind, Bridge.Calls[^1].Name));
    }

    [Fact]
    public void Execfunc_runs_lua_functions_without_the_bridge()
    {
        Profile.Root.Add(new FunctionSetting { Name = "luafn", Script = "return 'lua ' .. ...", Language = ScriptLanguage.Lua });
        Assert.Equal("lua x", Run("return zs.execfunc('luafn', 'x')"));
        Assert.Empty(Bridge!.Calls);
    }

    [Fact]
    public void Expanded_string_variables_are_expanded_by_the_bridge()
    {
        Profile.Root.Add(new Variable { Name = "greeting", Value = "hi @name", Type = VariableType.ExpandedString });
        Bridge!.Functions["expand"] = args => ((string)args[0]!).Replace("@name", "Bob");
        Assert.Equal("hi Bob", Run("return zs.var.greeting"));
        Assert.Equal("hi @name", Run("return zs.getvar('greeting').text"));
    }

    [Fact]
    public void Expression_variables_are_evaluated_by_the_bridge()
    {
        Profile.Root.Add(new Variable { Name = "calc", Value = "@hp*2", Type = VariableType.Expression });
        Bridge!.Evaluator = e => e == "@hp*2" ? 84L : null;
        Assert.Equal(84L, Run("return zs.var.calc"));
    }

    [Fact]
    public void AzMud_eval_uses_the_bridge()
    {
        Bridge!.Evaluator = e => e.Length;
        Assert.Equal(5L, Run("return azmud.eval('1+2*3')"));
    }

    [Fact]
    public void HashSet_example_from_the_cmud_forums_runs_unchanged()
    {
        // A Lua #FUNCTION published on the cMUD forums (HashSet by Arminas), lightly trimmed.
        Bridge!.Functions["vartype"] = args =>
        {
            var v = Profile.FindVariable((string)args[0]!);
            if (args.Count > 1 && v is not null) v.Type = ZScriptValues.FromCmudVarType(Convert.ToInt32(args[1]));
            return v is null ? -1L : (long)ZScriptValues.ToCmudVarType(v.Type);
        };
        const string hashSet = """
            local nparams, var
            nparams=zs.numparam
            if nparams < 3 then
              print("HashSet requires at least three arguments.")
              do return end
            end
            var=zs.param("1")
            tvar=zs.var[var]
            if zs.func.vartype(var) == -1 then
              zs.cmd.var(var,{})
              zs.func.vartype(var,5)
              tvar=zs.var[var]
            end
            local key, val
            val = zs.param(nparams)
            key = zs.param(nparams-1)
            local function fset(s1,s2) assert(loadstring(s1..s2))() end
            if val == 'nil' then
              fset("tvar['"..key.."']","=nil")
            else
              fset("tvar['"..key.."']",'="' .. val .. '"')
            end
            zs.var[var]=tvar
            """;
        Run(hashSet, Captures("Planets tatooine 500", "Planets", "tatooine", "500"));
        Run(hashSet, Captures("Planets hoth 20", "Planets", "hoth", "20"));
        var planets = Profile.FindVariable("Planets")!;
        Assert.Equal(VariableType.Record, planets.Type);
        var record = ZScriptValues.ParseRecord(planets.Value);
        Assert.Equal("500", record["tatooine"]);
        Assert.Equal("20", record["hoth"]);
    }
}
