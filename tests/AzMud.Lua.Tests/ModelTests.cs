using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Lua.Tests.Fakes;

namespace AzMud.Lua.Tests;

/// <summary>Settings fields and kinds of the Core model, reached through zs objects and the azmud API.</summary>
public sealed class ModelTests : LuaTestBase
{
    // ---------------------------------------------------------------- functions

    [Fact]
    public void Makefunc_creates_a_function_setting_with_parameters()
    {
        Run("f = zs.makefunc{'double($x)', 'return 2 * tonumber(zs.param(\"x\"))', 'Math', language = 'Lua'}");
        var f = Profile.All<FunctionSetting>().Single();
        Assert.Equal(("double", ScriptLanguage.Lua, "Math"), (f.Name, f.Language, f.Parent!.Name));
        Assert.Equal(["$x"], f.Parameters);
        Assert.Equal("double($x)|double|1|1", Run("return table.concat({f.fullname, f.name, zs.numfunc, #f.params}, '|')"));
        Assert.Equal("Func: double", Run("return tostring(zs.getfunc('double'))"));
        Assert.Equal(true, Run("return zs.getfunc(1) == f"));
        Assert.Equal(42L, Run("return zs.execfunc('double', 21)"));
        Assert.Equal(10L, Run("return f:execute(5)"));
        Run("zs.makefunc{'double', 'return 0', language = 'Lua'}");
        Assert.Equal(["$x"], Profile.All<FunctionSetting>().Single().Parameters); // kept when the name has no list
    }

    [Fact]
    public void Lua_function_bodies_receive_arguments_as_varargs()
    {
        Profile.Root.Add(new FunctionSetting { Name = "sum", Language = ScriptLanguage.Lua, Script = "local a, b = ... return tonumber(a) + tonumber(b)" });
        Assert.Equal(5L, Run("return zs.execfunc('@sum', 2, 3)"));
        // The host calls Lua-language function bodies through IScriptEngine.Run.
        IScriptEngine engine = Engine;
        Assert.Equal(9L, engine.Run(Profile.FindFunction("sum")!.Script, new ScriptContext { Args = ["4 5", "4", "5"] }));
    }

    [Fact]
    public void Execfunc_uses_the_hosts_zscript_engine_without_a_bridge()
    {
        var zscript = new FakeZScriptEngine { Result = "from zscript" };
        Host.RegisterEngine(zscript);
        Profile.Root.Add(new FunctionSetting { Name = "zf", Script = "#return $a", Parameters = { "$a" } });
        Assert.Equal("from zscript", Run("return zs.execfunc('zf', 'value')"));
        Assert.Equal("#return $a", zscript.LastCode);
        Assert.Equal("value", zscript.LastContext!.Named["a"]);
        Assert.Equal("value", zscript.LastContext.Args[1]);
    }

    [Fact]
    public void Disabled_functions_cannot_be_called()
    {
        Profile.Root.Add(new FunctionSetting { Name = "off", Enabled = false, Language = ScriptLanguage.Lua, Script = "return 1" });
        Assert.Contains("no function called 'off'", RunError("zs.execfunc('off')"));
    }

    [Fact]
    public void AzMud_func_with_a_callback_is_a_transient_function()
    {
        Run("azmud.func('triple', function(x) return tonumber(x) * 3 end)");
        var f = Profile.All<FunctionSetting>().Single();
        Assert.True(f.Transient);
        Assert.Equal(ScriptLanguage.Lua, f.Language);
        Assert.Equal(12L, Engine.Run(f.Script, new ScriptContext { Args = ["4", "4"] }));
        Assert.Equal(6L, Run("return zs.execfunc('triple', 2)"));
    }

    // ---------------------------------------------------------------- menus

    [Fact]
    public void Makemenu_creates_menu_items()
    {
        Run("m = zs.makemenu{'Kill it', 'kill %1', 'Combat'} m.subclass = 'KillMenu'");
        var m = Profile.All<MenuItem>().Single();
        Assert.Equal(("", "Kill it", "kill %1", "Combat", "KillMenu"), (m.Name, m.Caption, m.Script, m.Parent!.Name, m.SubMenuClass));
        Assert.Equal("Kill it|Kill it|KillMenu|1", Run("return table.concat({m.name, m.caption, m.subclass, zs.nummenu}, '|')"));
        Assert.Equal(true, Run("return zs.getmenu('Kill it') == m and zs.getmenu(1) == m"));
        Run("zs.makemenu{name = 'm2', caption = 'Flee', value = 'flee'} zs.makemenu{'Kill it', 'kill all'}");
        var m2 = Profile.All<MenuItem>().Single(x => x.Name == "m2");
        Assert.Equal(("Flee", "flee"), (m2.Caption, m2.Script));
        Assert.Equal("kill all", m.Script); // existing item modified
        Assert.Equal("Flee", Run("return zs.getmenu('m2').caption"));
        Assert.Equal(true, Run("return zs.makemenu{'-'}.isseparator"));
    }

    [Fact]
    public void AzMud_menu_with_a_callback()
    {
        Run("clicked = 0 azmud.menu('Wave', function() clicked = clicked + 1 end)");
        var m = Profile.All<MenuItem>().Single();
        Assert.True(m.Transient);
        Engine.Execute(m.Script, new ScriptContext { Source = m });
        Assert.Equal(1L, Run("return clicked"));
    }

    // ---------------------------------------------------------------- events

    [Fact]
    public void Makeevent_keeps_the_id_separate_from_the_event_name()
    {
        Run("e = zs.makeevent{'onevent', 'commands', 'myclass', 'myevent'}");
        var e = Profile.All<EventSetting>().Single();
        Assert.Equal(("myevent", "onevent", "commands"), (e.Name, e.EventName, e.Script));
        Assert.Equal("myevent|onevent|onevent", Run("return table.concat({e.name, e.event, e.fullname}, '|')"));
        Assert.Equal(true, Run("return zs.getevent('myevent') == e and zs.getevent('onevent') == e and zs.getevent(1) == e"));
        Run("zs.makeevent{event = 'onevent', value = 'changed', name = 'myevent'}");
        Assert.Equal("changed", Profile.All<EventSetting>().Single().Script);
        Run("e.event = 'onother' e.id = 'renamed'");
        Assert.Equal(("renamed", "onother"), (e.Name, e.EventName));
        Assert.Equal("Event: onother (renamed)", Run("return tostring(e)"));
    }

    [Fact]
    public void Events_without_an_id_are_named_by_their_event()
    {
        Run("zs.makeevent{'onConnect', 'x'}");
        var e = Profile.All<EventSetting>().Single();
        Assert.Equal(("", "onConnect"), (e.Name, e.EventName));
        Assert.Equal("onConnect", Run("return zs.getevent('onConnect').name"));
    }

    [Fact]
    public void Event_parameters_are_bound_by_name()
    {
        Run("zs.makeevent{event = 'onLevel($level,$class)', lua = 'got = zs.param(\"level\") .. \"/\" .. zs.param(\"class\")'}");
        var e = Profile.All<EventSetting>().Single();
        Assert.Equal("onLevel", e.EventName);
        Assert.Equal(["$level", "$class"], e.Parameters);
        Host.RaiseEvent("onLevel", "10", "mage");
        Assert.Equal("10/mage", Run("return got"));
    }

    [Fact]
    public void AzMud_on_accepts_an_id()
    {
        Run("azmud.on('onTick', function() end, {name = 'ticker'}) azmud.on('onTick', function() ticked = true end, {name = 'ticker'})");
        var e = Profile.All<EventSetting>().Single();
        Assert.Equal(("ticker", "onTick"), (e.Name, e.EventName));
        Host.RaiseEvent("onTick");
        Assert.Equal(true, Run("return ticked"));
    }

    // ---------------------------------------------------------------- aliases

    [Fact]
    public void Alias_parameters_and_options()
    {
        Run("a = zs.makealias{'kk($target)', 'kill $target', autoappend = true, parsearg = false}");
        var alias = Profile.All<Alias>().Single();
        Assert.Equal(("kk", true, false), (alias.Name, alias.AutoAppend, alias.ParseArguments));
        Assert.Equal(["$target"], alias.Parameters);
        Assert.Equal("kk|kk($target)|$target|true|false", Run(
            "return table.concat({a.name, a.fullname, a.params[1], tostring(a.autoappend), tostring(a.parsearg)}, '|')"));
        Run("a.params = '$who, $n' a.autoappend = false");
        Assert.Equal(["$who", "$n"], alias.Parameters);
        Assert.False(alias.AutoAppend);
        Run("a.name = 'kill($x)'");
        Assert.Equal(("kill", "$x"), (alias.Name, alias.Parameters.Single()));
        Assert.Equal(true, Run("return zs.getalias('kill') == a"));
    }

    [Fact]
    public void Execalias_binds_alias_parameters()
    {
        Profile.Root.Add(new Alias { Name = "hit", Language = ScriptLanguage.Lua, Script = "hitwho = zs.param('who')", Parameters = { "$who" } });
        Run("zs.execalias('hit', 'orc')");
        Assert.Equal("orc", Run("return hitwho"));
    }

    [Fact]
    public void Aliases_default_to_parsing_arguments()
    {
        Assert.Equal(true, Run("return zs.makealias{'plain', 'x'}.parsearg"));
    }

    // ---------------------------------------------------------------- variables

    [Theory]
    [InlineData(0, VariableType.Auto)]
    [InlineData(1, VariableType.Integer)]
    [InlineData(2, VariableType.ExpandedString)]
    [InlineData(3, VariableType.String)]
    [InlineData(4, VariableType.StringList)]
    [InlineData(5, VariableType.Record)]
    [InlineData(6, VariableType.Array)]
    [InlineData(7, VariableType.Float)]
    [InlineData(8, VariableType.ComObject)]
    public void Vartype_uses_cmud_codes(int code, VariableType type)
    {
        Run($"v = zs.makevar{{'v', ''}} v.vartype = {code}");
        Assert.Equal(type, Profile.FindVariable("v")!.Type);
        Assert.Equal((long)code, Run("return v.vartype"));
    }

    [Fact]
    public void Json_and_expression_variables_report_record_and_expanded_codes()
    {
        Profile.Root.Add(new Variable { Name = "j", Type = VariableType.Json, Value = "{}" });
        Profile.Root.Add(new Variable { Name = "x", Type = VariableType.Expression, Value = "1+1" });
        Assert.Equal("5|2|json|expression", Run("local j, x = zs.getvar('j'), zs.getvar('x') return table.concat({j.vartype, x.vartype, j.type, x.type}, '|')"));
        Run("zs.getvar('x').type = 'expanded'");
        Assert.Equal(VariableType.ExpandedString, Profile.FindVariable("x")!.Type);
        Run("zs.getvar('x').type = 'expression'");
        Assert.Equal(VariableType.Expression, Profile.FindVariable("x")!.Type);
    }

    [Fact]
    public void Expanded_and_expression_variables_are_text_without_the_zscript_engine()
    {
        Profile.Root.Add(new Variable { Name = "e", Type = VariableType.ExpandedString, Value = "hp @hp|x" });
        Assert.Equal("hp @hp|x", Run("return zs.var.e"));
    }

    [Fact]
    public void Sorted_string_lists_stay_sorted()
    {
        Run("v = zs.makevar{'list', 'x', sorted = true} zs.var.list = {'pear', 'Apple', 'fig'}");
        var v = Profile.FindVariable("list")!;
        Assert.True(v.Sorted);
        Assert.Equal(("Apple|fig|pear", VariableType.StringList), (v.Value, v.Type));
        Assert.Equal(true, Run("return v.sorted"));
        v.Sorted = false;
        v.Value = "c|b|a";
        Run("v.sorted = true");
        Assert.Equal("a|b|c", v.Value);
    }

    [Fact]
    public void Varfunc_parameters()
    {
        Run("v = zs.makevar{'greet', 'hello %1', params = {'$who'}, vartype = 2}");
        var v = Profile.FindVariable("greet")!;
        Assert.Equal((VariableType.ExpandedString, "$who"), (v.Type, v.Parameters.Single()));
        Assert.Equal("greet($who)", Run("return v.fullname"));
    }

    // ---------------------------------------------------------------- triggers

    [Fact]
    public void Trigger_flags_and_line_colour()
    {
        Run("t = zs.maketrigger{'^x', 'y', verbatim = true, notrig = true, trigcolor = 12, exclusive = true}");
        var t = Profile.All<Trigger>().Single();
        Assert.True(t.Has(TriggerFlags.Verbatim));
        Assert.True(t.Has(TriggerFlags.NoTriggerOnTrigger));
        Assert.True(t.Has(TriggerFlags.StopFurther));
        Assert.Equal("12", t.LineColor);
        Assert.Equal(TriggerConditionType.Pattern, t.TriggerType);
        Assert.Equal("true|true|12|pattern|pattern", Run(
            "return table.concat({tostring(t.verbatim), tostring(t.notrig), t.trigcolor, t.type, t.condkind}, '|')"));
        Run("t.verbatim = false t.trigcolor = 0 t.linecolor = 'red'");
        Assert.False(t.Has(TriggerFlags.Verbatim));
        Assert.Equal("red", t.LineColor);
        Run("t.trigcolor = 0");
        Assert.Null(t.LineColor);
        Assert.Equal(0L, Run("return t.trigcolor"));
    }

    [Fact]
    public void Trigger_types()
    {
        Run("t = zs.maketrigger{'@hp < 10', 'flee', isexp = true}");
        var t = Profile.All<Trigger>().Single();
        Assert.Equal(TriggerConditionType.Expression, t.TriggerType);
        Assert.Equal("true|expression|expression", Run("return tostring(t.isexp) .. '|' .. t.type .. '|' .. t.condkind"));
        Run("t.iscommand = true");
        Assert.Equal(TriggerConditionType.CommandInput, t.TriggerType);
        Assert.True(t.Has(TriggerFlags.OnInput));
        Assert.Equal(true, Run("return t.iscommand"));
        Run("t.iscommand = false");
        Assert.Equal(TriggerConditionType.Pattern, t.TriggerType);
        Assert.False(t.Has(TriggerFlags.OnInput));
        Run("t.type = 'mxp' t.param = 3");
        Assert.Equal((TriggerConditionType.Mxp, 3), (t.TriggerType, t.Param));
        Run("t.condkind = 'looplines'");
        Assert.Equal(TriggerConditionType.LoopLines, t.TriggerType);
        Assert.Contains("unknown trigger type", RunError("t.type = 'bogus'"));
        Assert.Contains("cannot be of type alarm", RunError("t.type = 'alarm'"));
    }

    [Fact]
    public void AzMud_trigger_options()
    {
        Run("azmud.trigger('Char.Vitals', 'x', {type = 'gmcp', verbatim = true, notrig = true, linecolor = 'bright red', param = 2})");
        var t = Profile.All<Trigger>().Single();
        Assert.Equal((TriggerConditionType.Gmcp, "bright red", 2), (t.TriggerType, t.LineColor, t.Param));
        Assert.True(t.Has(TriggerFlags.Verbatim | TriggerFlags.NoTriggerOnTrigger));
        Run("azmud.trigger('^say', 'x', {input = true})");
        var input = Profile.All<Trigger>().Single(x => x.Pattern == "^say");
        Assert.True(input.IsInputTrigger);
        Assert.Equal(TriggerConditionType.CommandInput, input.TriggerType);
        Run("azmud.trigger('hp', 'x', {type = 'expression'})");
        Assert.Equal(TriggerConditionType.Expression, Profile.All<Trigger>().Single(x => x.Pattern == "hp").TriggerType);
    }

    [Fact]
    public void Condkind_of_a_later_state()
    {
        var control = new StateControl { State = 1 };
        Host.TriggerControl = control;
        var t = Profile.Root.Add(new Trigger { Name = "multi", Pattern = "a" });
        t.Conditions.Add(new TriggerCondition { Pattern = "b", ConditionType = TriggerConditionType.WithinLines });
        Assert.Equal("withinlines", Run("return zs.gettrigger('multi').condkind"));
        Run("zs.gettrigger('multi').condkind = 'skip'");
        Assert.Equal(TriggerConditionType.Skip, t.Conditions[0].ConditionType);
        Assert.Equal(TriggerConditionType.Pattern, t.TriggerType);
    }

    [Fact]
    public void Fallback_trigger_command_sets_the_pattern_type()
    {
        Run("zs.cmd.trigger('^x', 'y')");
        Assert.Equal(TriggerConditionType.Pattern, Profile.All<Trigger>().Single().TriggerType);
    }

    // ---------------------------------------------------------------- keys

    [Fact]
    public void Macro_options()
    {
        Run("k = zs.makekey{'F2', 'flee', chain = true, nosend = true}");
        var m = Profile.All<Macro>().Single();
        Assert.Equal(MacroOptions.DaisyChain, m.Options);
        Assert.Equal("true|false|true|false|1", Run(
            "return table.concat({tostring(k.chain), tostring(k.send), tostring(k.nosend), tostring(k.append), k.options}, '|')"));
        Run("k.append = true k.send = true");
        Assert.Equal(MacroOptions.DaisyChain | MacroOptions.Append | MacroOptions.Send, m.Options);
        Run("k.options = 2");
        Assert.Equal(MacroOptions.Send, m.Options);
        Assert.Equal(MacroOptions.Default, Profile.Root.Add(new Macro()).Options);
        Assert.Equal(true, Run("return azmud.key('F3', 'x').send"));
    }

    // ---------------------------------------------------------------- classes and modules

    [Fact]
    public void Class_flags()
    {
        Run("c = zs.makeclass{'Menus'} c.submenu = true c.setdef = true c.hidden = true c.disinit = true");
        var c = Profile.FindClassByName("Menus")!;
        Assert.Equal(ClassFlags.SubMenu | ClassFlags.SetDefault | ClassFlags.Hidden | ClassFlags.DisableOnConnect, c.Flags);
        Assert.Equal("true|true|true|false|true", Run(
            "return table.concat({tostring(c.submenu), tostring(c.setdef), tostring(c.hidden), tostring(c.eninit), tostring(c.disinit)}, '|')"));
        Run("c.setdef = false");
        Assert.False(c.Has(ClassFlags.SetDefault));
    }

    [Fact]
    public void Class_scripts_and_guid()
    {
        Run("c = zs.makeclass{'Combat'} c.onenable = 'azmud.echo(\"on\")' c.ondisable = '#echo off' c.language = 'Lua' c.guid = '{1234}'");
        var c = Profile.FindClassByName("Combat")!;
        Assert.Equal(("azmud.echo(\"on\")", "#echo off", ScriptLanguage.Lua, "{1234}"), (c.OnEnableScript, c.OnDisableScript, c.ScriptLanguage, c.Guid));
        Assert.Equal("Lua|{1234}", Run("return c.language .. '|' .. c.guid"));
    }

    [Fact]
    public void Modules_are_classes_with_the_module_object_type()
    {
        var lib = Profile.Root.Add(new ClassFolder { Name = "Lib", ObjectType = ClassObjectType.Module });
        var inner = lib.Add(new ClassFolder { Name = "Inner" });
        var trigger = inner.Add(new Trigger { Pattern = "x" });
        Profile.Root.Add(new ClassFolder { Name = "Plain" });
        Assert.Equal(2L, Run("return zs.nummodule"));
        Assert.Equal("Lib", Run("return zs.getmodule('Lib').name"));
        Assert.Equal("Lib", Run("return zs.curmodule.name", new ScriptContext { Source = trigger }));
        Assert.Equal("true|false|module", Run("local m = zs.getmodule('Lib') return tostring(m.ispublished) .. '|' .. tostring(m.haswindow) .. '|' .. m.objecttype"));
        Assert.Equal("Module: Lib", Run("return tostring(zs.getmodule('Lib'))"));
        Run("local p = zs.getclass('Plain') p.ismodule = true");
        Assert.Equal(ClassObjectType.Module, Profile.FindClassByName("Plain")!.ObjectType);
        Run("local p = zs.getclass('Plain') p.objecttype = 'window'");
        Assert.Equal(ClassObjectType.Window, Profile.FindClassByName("Plain")!.ObjectType);
        Assert.Equal(true, Run("return zs.getclass('Plain').haswindow"));
        Run("local p = zs.getclass('Plain') p.haswindow = false");
        Assert.Equal(ClassObjectType.Class, Profile.FindClassByName("Plain")!.ObjectType);
        Assert.Contains("root class", RunError("zs.module.ismodule = true"));
    }

    [Fact]
    public void Unmodelled_module_properties_are_saved_as_extensions()
    {
        var lib = Profile.Root.Add(new ClassFolder { Name = "Lib", ObjectType = ClassObjectType.Module });
        Assert.Equal("false|true", Run("local m = zs.getmodule('Lib') return tostring(m.isexternal) .. '|' .. tostring(m.isvisible)"));
        Run("local m = zs.getmodule('Lib') m.isexternal = true m.isvisible = false m.showstatbar = false");
        Assert.Equal(("1", "0", "0"), (lib.GetExtension("cmud.isExternal"), lib.GetExtension("cmud.isVisible"), lib.GetExtension("cmud.showStatBar")));
        Assert.Equal("true|false", Run("local m = zs.getmodule('Lib') return tostring(m.isexternal) .. '|' .. tostring(m.isvisible)"));
    }

    // ---------------------------------------------------------------- buttons, gauges, status

    [Fact]
    public void Button_type_variable_and_tooltip()
    {
        Run("b = zs.makebutton{'Sneak', 'sneak', istoggle = true, toggle = 'sneaking', tooltip = 'Toggle sneaking'}");
        var b = Profile.All<Button>().Single();
        Assert.Equal((ButtonType.Toggle, "sneaking", "Toggle sneaking"), (b.Type, b.Variable, b.ToolTip));
        Assert.Equal("toggle|sneaking|Toggle sneaking|true", Run("return table.concat({b.type, b.variable, b.hint, tostring(b.istoggle)}, '|')"));
        Run("b.multistate = true");
        Assert.Equal(ButtonType.MultiState, b.Type);
        Run("b.multistate = false");
        Assert.Equal(ButtonType.Push, b.Type);
        Run("b.type = 'separator'");
        Assert.Equal((ButtonType.Separator, true), (b.Type, Run("return b.seper")));
        Run("b.type = 3");
        Assert.Equal(ButtonType.Gauge, b.Type);
        Assert.Contains("unknown button type", RunError("b.type = 'wobbly'"));
    }

    [Fact]
    public void Button_geometry_and_colours_are_saved_as_extensions()
    {
        Run("b = zs.makebutton{'test', '#show clicked', offcol = 255, transparent = false} b.width = 80 b.buth = 24 b.bitname = 'sword.png' b.autosize = false");
        var b = Profile.All<Button>().Single();
        Assert.Equal("255", b.Extensions["button.offColor"]);
        Assert.Equal("0", b.Extensions["button.transparent"]);
        Assert.Equal("80", b.Extensions["button.width"]);
        Assert.Equal("24", b.Extensions["button.height"]);
        Assert.Equal("sword.png", b.Extensions["button.image"]);
        Assert.Equal("0", b.Extensions["button.autoSize"]);
        Assert.Equal("80|24|255|false|false|sword.png", Run(
            "return table.concat({b.butw, b.height, b.offcol, tostring(b.transparent), tostring(b.autosize), b.image}, '|')"));
        // Defaults when unset, and nil removes a value.
        Assert.Equal("true|1|true", Run("return table.concat({tostring(b.autopos), b.panelnum, tostring(b.showbar)}, '|')"));
        Run("b.width = nil");
        Assert.False(b.Extensions.ContainsKey("button.width"));
        // The extensions table and raw extension keys.
        Run("b['button.toolbar'] = 'Main'");
        Assert.Equal("Main", b.GetExtension("button.toolbar"));
        Assert.Equal("Main|255", Run("local e = b.extensions return e['button.toolbar'] .. '|' .. e['button.offColor']"));
        Assert.Equal("Main", Run("return b['button.toolbar']"));
    }

    [Fact]
    public void Button_extensions_survive_clone()
    {
        Run("zs.makebutton{'x', 'y', oncol = 65280, dostack = true}");
        var copy = (Button)Profile.All<Button>().Single().Clone();
        Assert.Equal(("65280", "1"), (copy.GetExtension("button.color"), copy.GetExtension("button.stack")));
    }

    [Fact]
    public void Gauge_properties()
    {
        Run("g = zs.makegauge{'hpgauge', '@hp', caption = 'HP', gaugemax = '@maxhp', gaugelow = '@maxhp/4', color = 'red', gaugelowcol = 255, gaugebackcol = 0}");
        var g = Profile.All<Gauge>().Single();
        Assert.Equal(("HP", "@hp", "@maxhp", "@maxhp/4", "red"), (g.Caption, g.ValueExpression, g.MaxExpression, g.LowExpression, g.Color));
        Assert.Equal(("255", "0"), (g.GetExtension("gauge.lowColor"), g.GetExtension("gauge.backColor")));
        Assert.Equal("@maxhp/4|255", Run("return g.gaugelow .. '|' .. g.lowcolor"));
    }

    [Fact]
    public void Status_bar_display_options_are_saved_as_extensions()
    {
        Run("s = zs.makestatus{'bar', '@hp', showinwin = true}");
        var s = Profile.All<StatusBarItem>().Single();
        Assert.Equal("1", s.GetExtension("status.showInWin"));
        Assert.Equal("true|true", Run("return tostring(s.showinbar) .. '|' .. tostring(s.showinwin)"));
    }

    // ---------------------------------------------------------------- tab words and directions

    [Fact]
    public void Tab_words()
    {
        Run("w = azmud.tab('Gandalf', 'Gandalf the Grey')");
        var w = Profile.All<TabWord>().Single();
        Assert.Equal(("Gandalf", "Gandalf the Grey"), (w.Name, w.Value));
        Assert.Equal("Gandalf the Grey", Run("return azmud.get('Gandalf', 'tab').value"));
    }

    [Fact]
    public void Direction_settings()
    {
        Run("d = azmud.direction('q', 'enter portal|portal', {reverse = 'z', mapdir = 'ne'})");
        var d = Profile.All<DirectionSetting>().Single();
        Assert.Equal(("q", "z", Direction.NorthEast), (d.Character, d.ReverseCharacter, d.MapDirection));
        Assert.Equal(["enter portal", "portal"], d.Commands);
        Assert.Equal("q|z|ne|enter portal|2", Run("return table.concat({d.char, d.reverse, d.mapdir, d.command, #d.commands}, '|')"));
        Run("d.mapdir = nil");
        Assert.Null(d.MapDirection);
        Run("d:execute()");
        Assert.Equal(["enter portal"], Host.Inputs);
    }

    [Fact]
    public void Map_directions_come_from_direction_settings_or_the_stock_table()
    {
        Assert.Equal("n,s,w,e,u,d,h,j,k,l|nw", Run(
            "local c = {} for _, d in ipairs(azmud.map.directions()) do c[#c+1] = d.char end return table.concat(c, ',') .. '|' .. azmud.map.directions()[7].command"));
        Profile.Root.Add(new DirectionSetting { Character = "f", MapDirection = Direction.North, Commands = { "forward" } });
        Profile.Root.Add(new DirectionSetting { Character = "x", Enabled = false, Commands = { "off" } });
        Assert.Equal("f|forward|n|1", Run("local t = azmud.map.directions() local d = t[1] return table.concat({d.char, d.command, d.dir, #t}, '|')"));
    }

    // ---------------------------------------------------------------- transient callback settings

    [Fact]
    public void Callback_settings_are_transient()
    {
        Run("t1 = azmud.trigger('a', function() end) t2 = azmud.trigger('b', 'azmud.send(1)') azmud.alias('c', function() end) azmud.timer(5, function() end)");
        var triggers = Profile.All<Trigger>().ToList();
        Assert.True(triggers.Single(t => t.Pattern == "a").Transient);
        Assert.False(triggers.Single(t => t.Pattern == "b").Transient);
        Assert.True(Profile.All<Alias>().Single().Transient);
        Assert.True(Profile.All<Alarm>().Single().Transient);
        Assert.Equal(true, Run("return t1.transient"));
        // Giving it a script body makes it an ordinary, saved setting.
        Run("t1.value = 'azmud.send(2)'");
        Assert.False(triggers.Single(t => t.Pattern == "a").Transient);
        Engine.Dispose();
        Assert.Equal(2, Profile.All<Trigger>().Count());
    }

    [Fact]
    public void Callback_settings_edited_elsewhere_become_ordinary_settings()
    {
        Run("azmud.trigger('a', function() end)");
        var t = Profile.All<Trigger>().Single();
        t.Script = "#echo edited";
        t.Language = ScriptLanguage.ZScript;
        Host.NotifySettingsChanged(t);
        Assert.False(t.Transient);
        Engine.Dispose();
        Assert.Same(t, Profile.All<Trigger>().Single());
    }

    [Fact]
    public void Transient_can_be_set_from_scripts()
    {
        Run("azmud.trigger{pattern = 'x', script = 'y', transient = true}");
        Assert.True(Profile.All<Trigger>().Single().Transient);
    }

    // ---------------------------------------------------------------- IScriptEngine

    [Fact]
    public void Run_and_abort_through_the_script_engine_interface()
    {
        IScriptEngine engine = Engine;
        Assert.Equal(42L, engine.Run("return 42", new ScriptContext()));
        Assert.Equal("b", engine.Run("return ...", new ScriptContext { Args = ["a b", "b"] }));
        Host.OnExecuteInput = (_, _) => engine.Abort();
        Assert.Equal(true, engine.Run("azmud.execute('x') return zs.aborted", new ScriptContext()));
        Run("zs.wait(100) zs.echo('never')");
        engine.Abort();
        Host.Scheduler.Advance(1);
        Assert.Empty(Host.Echoes);
    }

    // ---------------------------------------------------------------- map

    [Fact]
    public void Map_vnum_moves_and_path_rooms()
    {
        var map = new FakeMapService().AddRoom(1, "Square", "Town", 3001).AddRoom(2, "Road");
        map.PathRooms[(1, 2)] = [1, 5, 2];
        Host.Map = map;
        map.SetCurrentRoom(1);
        Assert.Equal(3001L, Run("return azmud.map.room().vnum"));
        Assert.Equal(true, Run("return azmud.map.room(2).vnum == nil"));
        Assert.Equal("true|false", Run("return tostring(azmud.map.move('n')) .. '|' .. tostring(azmud.map.move('dance'))"));
        Run("azmud.map.cancelmove() azmud.map.cancelmove(true) azmud.map.confirmmove()");
        Assert.Equal((1, 1, 1), (map.CancelledMoves, map.CancelledAllMoves, map.ConfirmedMoves));
        Assert.Equal("1,5,2", Run("return table.concat(azmud.map.pathrooms(2), ',')"));
        Assert.Equal(true, Run("return azmud.map.pathrooms(9) == nil"));
    }

    private sealed class StateControl : ITriggerControl
    {
        public int State { get; set; }
        public int GetState(Trigger trigger) => State;
        public void SetState(Trigger trigger, int state) => State = state;
        public void SetCondition(Trigger trigger, int state, bool value = true) { }
        public void Reset(Trigger trigger) { }
        public void ResetAll() { }
        public void Fire(Trigger trigger, LineContext? line = null) { }
        public void Suspend(Trigger trigger) { }
        public void Resume(Trigger trigger) { }
        public void CheckExpressions() { }
    }

    private sealed class FakeZScriptEngine : IScriptEngine
    {
        public object? Result { get; init; }
        public string? LastCode { get; private set; }
        public ScriptContext? LastContext { get; private set; }
        public ScriptLanguage Language => ScriptLanguage.ZScript;
        public void Initialize(IClientHost host) { }
        public void Execute(string code, ScriptContext context) => Run(code, context);
        public string Evaluate(string expression, ScriptContext context) => "";

        public object? Run(string code, ScriptContext context)
        {
            LastCode = code;
            LastContext = context;
            return Result;
        }
    }
}
