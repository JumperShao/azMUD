using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Lua.Tests;

/// <summary>The cMUD <c>zs</c> object, without a zScript engine attached (built-in fallback).</summary>
public sealed class ZsTests : LuaTestBase
{
    // ---------------------------------------------------------------- window object

    [Fact]
    public void Window_properties()
    {
        Assert.Equal("TestSession", Run("return zs.name"));
        Assert.Equal(1L, Run("return zs.windowid"));
        Assert.Equal(true, Run("return zs.isvalid"));
        Assert.Equal(false, Run("return zs.aborted"));
        Assert.Equal(true, Run("return windows[1] == zs and windows['testsession'] == zs and windows.other == nil"));
    }

    [Fact]
    public void Aborted_reflects_request_abort_until_next_execution()
    {
        Assert.Equal(false, Run("return zs.aborted"));
        Host.OnExecuteInput = (_, _) => Engine.RequestAbort();
        Assert.Equal(true, Run("azmud.execute('esc') return zs.aborted"));
        Assert.Equal(false, Run("return zs.aborted"));
    }

    [Fact]
    public void Zs_cannot_be_assigned()
    {
        Assert.Contains("cannot be assigned", RunError("zs.name = 'x'"));
    }

    // ---------------------------------------------------------------- variables

    [Fact]
    public void Var_reads_and_writes_persistent_variables()
    {
        Profile.GetOrCreateVariable("hp").Value = "90";
        Run("print(zs.var.hp) zs.var.hp = zs.var.hp + 10");
        Assert.Equal("90", Host.Echoes.Single());
        Assert.Equal("100", Profile.FindVariable("hp")!.Value);
        Assert.Contains(Profile.FindVariable("hp"), Host.SettingsChanged);
        Assert.Equal(100L, Run("return zs.var['hp']"));
    }

    [Fact]
    public void Var_creates_new_variables_in_the_current_class()
    {
        var cls = Profile.Root.Add(new ClassFolder { Name = "Stats" });
        var trigger = cls.Add(new Trigger { Pattern = "x" });
        Run("zs.var.newvar = 'hello'", new ScriptContext { Source = trigger });
        var v = Profile.FindVariable("newvar")!;
        Assert.Same(cls, v.Parent);
        Assert.Equal("hello", v.Value);
    }

    [Fact]
    public void Var_supports_class_paths()
    {
        var wa = Profile.Root.Add(new ClassFolder { Name = "WA" });
        wa.Add(new Variable { Name = "URL", Value = "http://x" });
        Assert.Equal("http://x", Run("return zs.var['//WA/URL']"));
        Run("zs.var['//WA/Other/thing'] = 5");
        Assert.Equal("5", Profile.Root.ResolveClass("WA/Other")!.Children.OfType<Variable>().Single().Value);
    }

    [Fact]
    public void Missing_variables_are_nil()
    {
        Assert.Equal(true, Run("return zs.var.nothere == nil"));
    }

    [Fact]
    public void String_lists_and_records_become_tables()
    {
        Profile.Root.Add(new Variable { Name = "list", Value = "a|b|c", Type = VariableType.StringList });
        Profile.Root.Add(new Variable { Name = "rec", Value = "name=Zugg|level=20", Type = VariableType.Record });
        Profile.Root.Add(new Variable { Name = "auto", Value = "x|y" });
        Assert.Equal("b", Run("return zs.var.list[2]"));
        Assert.Equal(3L, Run("return #zs.var.list"));
        Assert.Equal("Zugg/20", Run("return zs.var.rec.name .. '/' .. zs.var.rec.level"));
        Assert.Equal("y", Run("return zs.var.auto[2]"));
    }

    [Fact]
    public void Tables_assigned_to_variables_become_lists_and_records()
    {
        Run("zs.var.l = {'one', 'two', 'three'} zs.var.r = {hp = 10} zs.var.n = {a = {1, 2}}");
        var l = Profile.FindVariable("l")!;
        Assert.Equal(("one|two|three", VariableType.StringList), (l.Value, l.Type));
        var r = Profile.FindVariable("r")!;
        Assert.Equal(("hp=10", VariableType.Record), (r.Value, r.Type));
        var n = Profile.FindVariable("n")!;
        Assert.Equal("{\"a\":[1,2]}", n.Value);
        Assert.Equal(2L, Run("return zs.var.n.a[2]"));
    }

    [Fact]
    public void Numbers_and_booleans_are_stored_like_cmud()
    {
        Run("zs.var.half = 10 / 2 zs.var.pi = 3.25 zs.var.flag = true zs.var.gone = nil");
        Assert.Equal("5", Profile.FindVariable("half")!.Value);
        Assert.Equal("3.25", Profile.FindVariable("pi")!.Value);
        Assert.Equal("1", Profile.FindVariable("flag")!.Value);
        Assert.Equal("", Profile.FindVariable("gone")!.Value);
    }

    [Fact]
    public void Var_can_be_iterated()
    {
        Profile.GetOrCreateVariable("a").Value = "1";
        Profile.GetOrCreateVariable("b").Value = "2";
        Assert.Equal("a=1,b=2", Run("local t = {} for k, v in pairs(zs.var) do t[#t+1] = k .. '=' .. v end table.sort(t) return table.concat(t, ',')"));
    }

    // ---------------------------------------------------------------- commands (fallback, no zScript engine)

    [Fact]
    public void Output_commands_work_without_a_bridge()
    {
        Run("zs.cmd.echo('hello', 'world') zs.echo('short') zs.cmd.show('as mud') zs.cmd.send('kill orc') zs.sendraw('raw')");
        Assert.Equal(["hello world", "short"], Host.Echoes);
        Assert.Equal(["as mud"], Host.Shown);
        Assert.Equal(["kill orc"], Host.Sent);
        Assert.Equal(["raw"], Host.SentRaw);
    }

    [Fact]
    public void Command_names_are_case_insensitive()
    {
        Run("zs.Echo('a') zs.cmd.ECHO('b')");
        Assert.Equal(["a", "b"], Host.Echoes);
    }

    [Fact]
    public void Var_command_returns_a_var_object()
    {
        Run("local v = zs.cmd.var('gold', 100) print(v.name, v.value) zs.cmd.var('HashT', {})");
        Assert.Equal("gold 100", Host.Echoes.Single());
        Assert.Equal("100", Profile.FindVariable("gold")!.Value);
        Assert.NotNull(Profile.FindVariable("HashT"));
        Run("zs.cmd.unvar('gold')");
        Assert.Null(Profile.FindVariable("gold"));
    }

    [Fact]
    public void Alias_command_returns_an_alias_object_that_can_be_changed()
    {
        Run("""
            myalias = zs.alias("test", "#show hello")
            zs.execalias("test")
            myalias.value = "#show new script"
            zs.execalias("test", 123)
            """);
        var alias = Profile.All<Alias>().Single();
        Assert.Equal("#show new script", alias.Script);
        Assert.Equal(2, Host.ScriptsRun.Count(s => s.Language == ScriptLanguage.ZScript));
        var last = Host.ScriptsRun.Last(s => s.Language == ScriptLanguage.ZScript);
        Assert.Equal("#show new script", last.Code);
        Assert.Equal("123", last.Context.Args[1]);
        Assert.Same(alias, last.Context.Source);
    }

    [Fact]
    public void Fallback_trigger_class_and_toggle_commands()
    {
        Run("zs.cmd.trigger('^You are hungry', 'eat bread', 'Food') zs.cmd['t-']('Food')");
        var cls = Profile.FindClassByName("Food")!;
        Assert.False(cls.Enabled);
        Assert.Equal("eat bread", cls.Children.OfType<Trigger>().Single().Script);
        Run("zs.cmd['t+']('Food')");
        Assert.True(cls.Enabled);
    }

    [Fact]
    public void Fallback_raiseevent_and_sendgmcp()
    {
        Run("zs.cmd.raiseevent('onThing', 'a', 2) zs.cmd.sendgmcp('Char.Skills.Get', {group = 'elemancy'})");
        Assert.Equal("onThing", Host.Events.Single().Name);
        Assert.Equal(["a", "2"], Host.Events.Single().Args);
        Assert.Equal(("Char.Skills.Get", "{\"group\":\"elemancy\"}"), Host.GmcpSent.Single());
    }

    [Fact]
    public void Unknown_commands_explain_that_the_zscript_engine_is_missing()
    {
        Assert.Contains("no zScript engine is attached", RunError("zs.message('hi')"));
        Assert.Contains("needs the zScript engine", RunError("zs.cmd.message('hi')"));
        Assert.Contains("needs the zScript engine", RunError("zs.func.additem('a', 'b')"));
    }

    [Fact]
    public void Fallback_functions_and_system_variables()
    {
        Assert.Equal("orc", Run("return zs.func.param(1)", Captures("x", "orc")));
        Assert.Equal("TestSession", Run("return zs.sys.windowname"));
        Assert.Equal(4000L, Run("return zs.sys.port"));
        Assert.Equal("mud.example.org", Run("return zs.host()"));
    }

    [Fact]
    public void Wait_suspends_the_script()
    {
        Run("zs.echo('before') zs.wait(1000) zs.echo('after')");
        Assert.Equal(["before"], Host.Echoes);
        Assert.Equal(1, Engine.WaitingCount);
        Host.Scheduler.Advance(0.999);
        Assert.Equal(["before"], Host.Echoes);
        Host.Scheduler.Advance(0.001);
        Assert.Equal(["before", "after"], Host.Echoes);
        Assert.Equal(0, Engine.WaitingCount);
    }

    [Fact]
    public void Wait_via_cmd_table()
    {
        Run("for i = 1, 3 do zs.cmd.wait(100) zs.echo(i) end");
        Host.Scheduler.Advance(0.35);
        Assert.Equal(["1", "2", "3"], Host.Echoes);
    }

    [Fact]
    public void Abort_cancels_waiting_scripts()
    {
        Run("zs.wait(100) zs.echo('never')");
        Engine.RequestAbort();
        Host.Scheduler.Advance(1);
        Assert.Empty(Host.Echoes);
    }

    [Fact]
    public void Wait_inside_a_user_coroutine_is_an_error()
    {
        Assert.Contains("not inside a coroutine", RunError("coroutine.wrap(function() zs.wait(10) end)()"));
    }

    // ---------------------------------------------------------------- settings objects

    [Fact]
    public void Make_functions_accept_positional_and_named_properties()
    {
        Run("""
            a = zs.makealias{"myalias", "commands", "myclass"}
            b = zs.makealias{name="other", value="more", class="myclass"}
            t = zs.maketrigger{"you get (\\d+) coins", "split %1", isregex=true}
            v = zs.makevar{"myvar", "val", "myclass"}
            e = zs.makeevent{"onevent", "commands", "myclass", "myevent"}
            p = zs.makepath{"mypath", "3n2e", "myclass"}
            s = zs.makestatus{"mybar", "@hp", "myclass"}
            k = zs.makebutton{"test", "#show clicked", offcol=255, transparent=false}
            """);
        var cls = Profile.FindClassByName("myclass")!;
        var alias = cls.Children.OfType<Alias>().Single(a => a.Name == "myalias");
        Assert.Equal(("commands", ScriptLanguage.ZScript), (alias.Script, alias.Language));
        Assert.Equal("more", cls.Children.OfType<Alias>().Single(a => a.Name == "other").Script);
        var trigger = Profile.All<Trigger>().Single();
        Assert.Equal(("you get (\\d+) coins", TriggerPatternType.Regex, "split %1"), (trigger.Pattern, trigger.PatternType, trigger.Script));
        Assert.Equal("val", cls.Children.OfType<Variable>().Single().Value);
        Assert.Equal("onevent", cls.Children.OfType<EventSetting>().Single().EventName);
        Assert.Equal("3n2e", cls.Children.OfType<PathSetting>().Single().Speedwalk);
        Assert.Equal("@hp", cls.Children.OfType<StatusBarItem>().Single().Expression);
        var button = Profile.All<Button>().Single();
        Assert.Equal(("test", "#show clicked"), (button.Caption, button.Script));
        Assert.Equal(255L, Run("return k.offcol"));
        Assert.Equal(false, Run("return k.transparent"));
    }

    [Fact]
    public void Make_modifies_existing_settings()
    {
        Run("zs.makealias{'a1', 'one'} zs.makealias{'a1', 'two'}");
        Assert.Equal("two", Profile.All<Alias>().Single().Script);
    }

    [Fact]
    public void Get_and_num_functions()
    {
        Profile.Root.Add(new Alias { Name = "a1" });
        Profile.Root.Add(new Alias { Name = "a2", Enabled = false });
        Profile.Root.Add(new Trigger { Name = "tid", Pattern = "^pat" });
        Profile.Root.Add(new Alarm { TimeSpec = "*5" });
        Profile.Root.Add(new Variable { Name = "MyVariable", Value = "v" });
        var cls = Profile.Root.Add(new ClassFolder { Name = "C1" });
        Assert.Equal(2L, Run("return zs.numalias"));
        Assert.Equal(2L, Run("return zs.numtrigger"));
        Assert.Equal(1L, Run("return zs.numvar"));
        Assert.Equal(1L, Run("return zs.numclass"));
        Assert.Equal(0L, Run("return zs.numfunc"));
        Assert.Equal("a2", Run("return zs.getalias(2).name"));
        Assert.Equal("a2", Run("return zs.getalias('A2').name")); // disabled settings are found too
        Assert.Equal("^pat", Run("return zs.gettrigger('tid').fullname"));
        Assert.Equal(true, Run("return zs.gettrigger(2).isalarm"));
        Assert.Equal("v", Run("local myvar = zs.getvar('MyVariable') return myvar.value"));
        Assert.Equal("C1", Run("return zs.getclass('C1').name"));
        Assert.Equal(true, Run("return zs.getalias('nothere') == nil"));
        Assert.Same(cls, Engine.Run("return zs.getclass(1)", new ScriptContext()));
    }

    [Fact]
    public void Common_object_properties()
    {
        var cls = Profile.Root.Add(new ClassFolder { Name = "Combat" });
        cls.Add(new Alias { Name = "k", Script = "kill %1", Comment = "note", Priority = 5 });
        Assert.Equal("k|1|true|Combat|kill %1|true|k|5|note|zScript", Run("""
            local a = zs.getalias('k')
            return table.concat({a.name, a.index, tostring(a.isvalid), a.class.name, a.value, tostring(a.enabled),
              a.fullname, a.priority, a.comment, a.language}, '|')
            """));
        Run("local a = zs.getalias('k') a.enabled = false a.priority = 9 a.comment = 'x' a.language = 'Lua' a.class = 'Other'");
        var alias = Profile.All<Alias>().Single();
        Assert.Equal((false, 9, "x", ScriptLanguage.Lua, "Other"), (alias.Enabled, alias.Priority, alias.Comment, alias.Language, alias.Parent!.Name));
        Assert.Equal("Alias: k", Run("return tostring(zs.getalias('k'))"));
    }

    [Fact]
    public void Objects_are_identity_stable_and_detect_deletion()
    {
        var alias = Profile.Root.Add(new Alias { Name = "gone" });
        Assert.Equal(true, Run("o1 = zs.getalias('gone') return o1 == zs.getalias(1)"));
        Profile.Root.Remove(alias);
        Assert.Equal(false, Run("return o1.isvalid"));
    }

    [Fact]
    public void Trigger_object_flags()
    {
        Run("t = zs.maketrigger{'^Prompt>', 'x', bothcr=true, exclusive=true} t.waitcr = false");
        var t = Profile.All<Trigger>().Single();
        Assert.True(t.Has(TriggerFlags.OnPrompt));
        Assert.True(t.Has(TriggerFlags.StopFurther));
        Assert.False(t.Has(TriggerFlags.OnLine));
        Assert.Equal("true|true|false|false|0|pattern", Run(
            "return table.concat({tostring(t.bothcr), tostring(t.exclusive), tostring(t.isregex), tostring(t.iscommand), t.curcond, t.condkind}, '|')"));
    }

    [Fact]
    public void Variable_object_properties()
    {
        Run("v = zs.makevar{'hp', '10'} v.usedef = true v.defval = '5' v.vartype = 1");
        var v = Profile.FindVariable("hp")!;
        Assert.Equal((true, "5", VariableType.Integer), (v.UseDefault, v.DefaultValue, v.Type));
        Assert.Equal(1L, Run("return v.vartype"));
        Assert.Equal(10L, Run("return v.value"));
    }

    [Fact]
    public void Class_objects_and_current_class()
    {
        var cls = Profile.Root.Add(new ClassFolder { Name = "Healing" });
        var trigger = cls.Add(new Trigger { Pattern = "x" });
        Assert.Equal("Healing", Run("return zs.curclass.name", new ScriptContext { Source = trigger }));
        Assert.Equal("TestSession", Run("return zs.curmodule.name"));
        Assert.Equal("TestSession", Run("return zs.module.name"));
        Run("local c = zs.getclass('Healing') c.eninit = true c.enabled = false");
        Assert.True(cls.Flags.HasFlag(ClassFlags.EnableOnConnect));
        Assert.False(cls.Enabled);
    }

    [Fact]
    public void Endupdate_notifies_the_host()
    {
        Profile.Root.Add(new Alias { Name = "a" });
        Host.SettingsChanged.Clear();
        Run("local a = zs.getalias('a') a:beginupdate() a:endupdate()");
        Assert.Single(Host.SettingsChanged);
    }

    [Fact]
    public void Unknown_properties_are_errors()
    {
        Profile.Root.Add(new Alias { Name = "a" });
        Assert.Contains("no property 'bogus'", RunError("return zs.getalias('a').bogus"));
        Assert.Contains("read-only", RunError("zs.getalias('a').index = 3"));
    }

    [Fact]
    public void Execfunc_of_an_unknown_function_is_an_error()
    {
        Assert.Contains("no function called 'f'", RunError("zs.execfunc('f', 1)"));
    }

    [Fact]
    public void Zscript_functions_need_the_zscript_engine()
    {
        Run("zs.makefunc{'f', '#return 1'}");
        Assert.Contains("zScript engine is not attached", RunError("zs.execfunc('f', 1)"));
    }
}
