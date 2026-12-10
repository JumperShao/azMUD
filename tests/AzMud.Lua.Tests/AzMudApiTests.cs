using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;
using AzMud.Lua.Tests.Fakes;

namespace AzMud.Lua.Tests;

public sealed class AzMudApiTests : LuaTestBase
{
    // ---------------------------------------------------------------- output / input

    [Fact]
    public void Utf8Gbk_round_trip()
    {
        // "中文" is D6 D0 CE C4 in GBK; u2g returns a true byte string, so #s is 4 and string.byte sees the GBK bytes.
        Assert.Equal(true, Run("local s = azmud.u2g('中文') return #s == 4 and string.byte(s,1) == 0xD6 and string.byte(s,2) == 0xD0 and string.byte(s,3) == 0xCE and string.byte(s,4) == 0xC4"));
        // The decoded string is a normal UTF-8 Lua literal again; both azmud.* and global aliases work.
        Assert.Equal("中文", Run("return azmud.g2u(azmud.u2g('中文'))"));
        Assert.Equal("中文", Run("return g2u(u2g('中文'))"));
        Assert.Equal(true, Run("return u2g == azmud.u2g and g2u == azmud.g2u"));
        // ASCII passes through unchanged; non-string input to g2u is rejected.
        Assert.Equal("abc", Run("return g2u(u2g('abc'))"));
        Assert.Contains("azmud.g2u", RunError("return g2u(42)"));
    }

    [Fact]
    public void Send_sends_each_argument_as_a_line()
    {
        Run("azmud.send('n', 'e', 3) send('say', 'hi') sendraw('\\3')");
        Assert.Equal(["n", "e", "3", "say hi"], Host.Sent);
        Assert.Equal(["\u0003"], Host.SentRaw);
    }

    [Fact]
    public void Print_and_echo_display_values_like_cmud()
    {
        Run("print('value is', 1) echo(10/2) print({1, 'two', {x = true}}) print(nil) azmud.print('p') azmud.say('s')");
        Assert.Equal(["value is 1", "5", "{1, \"two\", {x = true}}", "nil", "p", "s"], Host.Said);
        Assert.Empty(Host.Echoes);
        Assert.Empty(Host.Shown);
    }

    [Fact]
    public void Uppercase_Print_is_local_output_without_triggers()
    {
        Run("Print('local', 10/2, {1, 'two'}) azmud.Print('p')");
        Assert.Equal(["local 5 {1, \"two\"}", "p"], Host.Echoes);
        Assert.Empty(Host.Shown);
    }

    [Fact]
    public void Echo_with_colours_produces_a_styled_line()
    {
        Run("azmud.echo('Warning!', 'bold red on #000080')");
        var line = Host.EchoLines.Single();
        var style = line.Runs.Single().Style;
        Assert.Equal("Warning!", line.Text);
        Assert.True(line.IsLocal);
        Assert.Equal("#CD0000", style.Foreground.ToHex());
        Assert.Equal("#000080", style.Background.ToHex());
        Assert.True(style.Has(TextAttributes.Bold));
        Run("azmud.echo('x', 'yellow', 'blue')");
        Assert.Equal("#0000EE", Host.EchoLines[1].Runs[0].Style.Background.ToHex());
    }

    [Fact]
    public void Cecho_parses_colour_markup()
    {
        Run("azmud.cecho('<red>Danger:<reset> run <<now>')");
        var line = Host.EchoLines.Single();
        Assert.Equal("Danger: run <now>", line.Text);
        Assert.Equal("#CD0000", line.Runs[0].Style.Foreground.ToHex());
        Assert.True(line.Runs[1].Style.Foreground.IsDefault);
    }

    [Fact]
    public void Execute_show_zscript_and_misc_host_calls()
    {
        Run("""
            azmud.execute('kill orc;loot')
            azmud.show('A line from the MUD')
            azmud.mxp('<b>bold</b>')
            azmud.zscript('#echo hi')
            azmud.status('ready')
            azmud.sound('ding.wav') azmud.beep()
            azmud.clear()
            azmud.connect('other.host', 23) azmud.disconnect()
            """);
        Assert.Equal(["kill orc;loot"], Host.Inputs);
        Assert.Equal(["A line from the MUD"], Host.Shown);
        Assert.Equal(["<b>bold</b>"], Host.MxpShown);
        Assert.Contains(Host.ScriptsRun, s => s.Code == "#echo hi" && s.Language == ScriptLanguage.ZScript);
        Assert.Equal(["ready"], Host.Statuses);
        Assert.Equal(["ding.wav", null], Host.Sounds);
        Assert.Equal(1, Host.Clears);
        Assert.Equal(("other.host", 23), Host.Connects.Single());
        Assert.Equal(1, Host.Disconnects);
    }

    [Fact]
    public void Profile_and_connection_info()
    {
        Assert.Equal("TestSession|mud.example.org|4000|Bob", Run("local p = azmud.profile() return table.concat({p.name, p.host, p.port, p.character}, '|')"));
        Assert.Equal(true, Run("return azmud.isconnected()"));
        Assert.Equal(true, Run("return azmud.time() > 1600000000"));
        Assert.Equal(LuaScriptEngine.ApiVersion, Run("return azmud.version"));
    }

    [Fact]
    public void Eval_without_a_bridge_is_an_error()
    {
        Assert.Contains("no zScript engine", RunError("azmud.eval('1+1')"));
    }

    // ---------------------------------------------------------------- variables

    [Fact]
    public void Variables_api()
    {
        Run("azmud.setvar('gold', 50) azmud.vars.silver = 7 azmud.setvar('inclass', 1, 'Money')");
        Assert.Equal("50", Profile.FindVariable("gold")!.Value);
        Assert.Equal("7", Profile.FindVariable("silver")!.Value);
        Assert.Equal("Money", Profile.FindVariable("inclass")!.Parent!.Name);
        Assert.Equal(57L, Run("return azmud.getvar('gold') + azmud.vars.silver"));
        Assert.Equal(true, Run("return azmud.delvar('gold')"));
        Assert.Null(Profile.FindVariable("gold"));
        Assert.Equal(false, Run("return azmud.delvar('gold')"));
    }

    // ---------------------------------------------------------------- settings

    [Fact]
    public void Trigger_with_a_lua_function_callback()
    {
        Run("hits = {} azmud.trigger('^(\\\\w+) hits you', function(who) hits[#hits+1] = who end, {regex = true, name = 'hit'})");
        var trigger = Profile.All<Trigger>().Single();
        Assert.Equal(("hit", "^(\\w+) hits you", TriggerPatternType.Regex, ScriptLanguage.Lua), (trigger.Name, trigger.Pattern, trigger.PatternType, trigger.Language));
        // The client's trigger engine runs the setting's script with the captures:
        Engine.Execute(trigger.Script, new ScriptContext { Args = ["orc hits you", "orc"], Source = trigger });
        Engine.Execute(trigger.Script, new ScriptContext { Args = ["elf hits you", "elf"], Source = trigger });
        Assert.Equal("orc,elf", Run("return table.concat(hits, ',')"));
        Assert.Contains(trigger, Host.SettingsChanged);
    }

    [Fact]
    public void Trigger_with_a_string_body_is_a_lua_script_by_default()
    {
        Run("azmud.trigger{pattern = 'You are hungry', script = \"azmud.send('eat bread')\", class = 'Food', prompt = true, priority = 3}");
        var trigger = Profile.All<Trigger>().Single();
        Assert.Equal(("azmud.send('eat bread')", ScriptLanguage.Lua, "Food", 3), (trigger.Script, trigger.Language, trigger.Parent!.Name, trigger.Priority));
        Assert.True(trigger.Has(TriggerFlags.OnPrompt));
        Run("azmud.trigger('^zmud', nil, {zscript = '#echo hi'})");
        Assert.Equal(ScriptLanguage.ZScript, Profile.All<Trigger>().Single(t => t.Pattern == "^zmud").Language);
    }

    [Fact]
    public void Named_triggers_are_replaced_not_duplicated()
    {
        Run("azmud.trigger('a', function() end, {name = 't1'}) azmud.trigger('b', function() end, {name = 't1'})");
        var trigger = Profile.All<Trigger>().Single();
        Assert.Equal("b", trigger.Pattern);
    }

    [Fact]
    public void Alias_with_callback_receives_arguments()
    {
        Run("azmud.alias('heal', function(target) azmud.send('cast heal ' .. (target or 'me')) end)");
        var alias = Profile.All<Alias>().Single();
        Engine.Execute(alias.Script, new ScriptContext { Args = ["bob", "bob"], Source = alias });
        Engine.Execute(alias.Script, new ScriptContext { Args = [""], Source = alias });
        Assert.Equal(["cast heal bob", "cast heal me"], Host.Sent);
    }

    [Fact]
    public void Timer_settings_are_alarms()
    {
        Run("azmud.timer(30, function() azmud.send('save') end, {name = 'autosave'}) azmud.timer{interval = 5, once = true, script = 'x = 1'}");
        var alarms = Profile.All<Alarm>().ToList();
        Assert.Equal(("autosave", "*30"), (alarms[0].Name, alarms[0].TimeSpec));
        Assert.Equal(("+5", true, ScriptLanguage.Lua), (alarms[1].TimeSpec, alarms[1].Temporary, alarms[1].Language));
        Engine.Execute(alarms[0].Script, new ScriptContext { Source = alarms[0] });
        Assert.Equal(["save"], Host.Sent);
    }

    [Fact]
    public void Keys_and_buttons()
    {
        Run("azmud.key('F5', function() azmud.send('flee') end) azmud.button('Heal', 'azmud.send(\"heal\")', {name = 'healbtn'})");
        var key = Profile.All<Macro>().Single();
        Assert.Equal("F5", key.Key);
        Engine.Execute(key.Script, new ScriptContext { Source = key });
        var button = Profile.All<Button>().Single();
        Assert.Equal(("Heal", "healbtn", ScriptLanguage.Lua), (button.Caption, button.Name, button.Language));
        Run("azmud.get('healbtn'):execute()");
        Assert.Equal(["flee", "heal"], Host.Sent);
    }

    [Fact]
    public void Events_on_raise_and_off()
    {
        Run("got = {} handle = azmud.on('onLevel', function(level, class) got[#got+1] = level .. ':' .. class end)");
        Run("azmud.raise('onLevel', 10, 'mage')");
        Assert.Equal("10:mage", Run("return table.concat(got, ',')"));
        Assert.Equal(["10", "mage"], Host.Events.Single().Args);
        Run("azmud.off(handle) azmud.raise('onLevel', 11, 'mage')");
        Assert.Equal("10:mage", Run("return table.concat(got, ',')"));
        Assert.Empty(Profile.All<EventSetting>());
    }

    [Fact]
    public void Enable_disable_and_find_settings_and_classes()
    {
        var cls = Profile.Root.Add(new ClassFolder { Name = "Combat" });
        cls.Add(new Trigger { Name = "flee", Pattern = "^You are hurt" });
        Run("azmud.disable('Combat')");
        Assert.False(cls.Enabled);
        Assert.Equal(false, Run("return azmud.isenabled('flee')"));
        Run("azmud.enable('Combat') azmud.disable('flee')");
        Assert.True(cls.Enabled);
        Assert.False(Profile.All<Trigger>().Single().Enabled);
        Assert.Equal("^You are hurt", Run("return azmud.get('flee').pattern"));
        Assert.Equal(false, Run("return azmud.enable('nothing')"));
        Assert.Equal(true, Run("return azmud.isenabled('nothing') == nil"));
        Assert.Equal(true, Run("return azmud.remove('flee')"));
        Assert.Empty(Profile.All<Trigger>());
        Run("local c = azmud.class('New/Sub') c:disable()");
        Assert.False(Profile.Root.ResolveClass("New/Sub")!.Enabled);
    }

    [Fact]
    public void Setting_object_methods()
    {
        Run("t = azmud.trigger('x', 'azmud.send(\"fired\")') t:disable()");
        Assert.False(Profile.All<Trigger>().Single().Enabled);
        Run("t:enable() t:execute()");
        Assert.True(Profile.All<Trigger>().Single().Enabled);
        Assert.Equal(["fired"], Host.Sent);
        Run("t:remove()");
        Assert.Empty(Profile.All<Trigger>());
        Assert.Contains("with ':'", RunError("azmud.trigger('y', 'z').enable()"));
    }

    [Fact]
    public void Callback_settings_are_removed_on_dispose_and_stale_ones_on_startup()
    {
        Run("azmud.trigger('x', function() end) azmud.trigger('y', 'plain script')");
        Assert.Equal(2, Profile.All<Trigger>().Count());
        Engine.Dispose();
        Assert.Equal("y", Profile.All<Trigger>().Single().Pattern);

        // A callback setting persisted by an earlier session is cleaned up when a new engine starts.
        var stale = Profile.Root.Add(new Trigger { Pattern = "old", Language = ScriptLanguage.Lua, Script = "return azmud._invoke(\"0123abcd\", ...)" });
        var host2 = new FakeClientHost();
        host2.Profile.Root.Add(stale);
        using var engine2 = new LuaScriptEngine();
        host2.RegisterEngine(engine2);
        Assert.Empty(host2.Profile.All<Trigger>());
    }

    [Fact]
    public void Missing_callback_gives_a_clear_error()
    {
        var error = RunError("azmud._invoke('deadbeef')");
        Assert.Contains("no longer exists", error);
    }

    [Fact]
    public void Trigger_control_is_exposed_on_objects()
    {
        var control = new FakeTriggerControl();
        Host.TriggerControl = control;
        var t = Profile.Root.Add(new Trigger { Name = "multi", Pattern = "a" });
        t.Conditions.Add(new TriggerCondition { Pattern = "b", ConditionType = TriggerConditionType.WithinLines });
        Run("local t = azmud.get('multi') t.state = 1 t:setcondition(1) t:fire() t:suspend() t:resume() t:reset() azmud.resettriggers()");
        Assert.Equal(["set 1", "cond 1 True", "fire", "suspend", "resume", "reset", "resetall"], control.Log);
        control.State = 1;
        Assert.Equal("1|withinlines|2", Run("local t = azmud.get('multi') return t.curcond .. '|' .. t.condkind .. '|' .. t.states"));
    }

    [Fact]
    public void Alarm_control_is_exposed_on_objects()
    {
        var control = new FakeAlarmControl();
        Host.AlarmControl = control;
        Profile.Root.Add(new Alarm { Name = "tick", TimeSpec = "*60" });
        Assert.Equal(12.5, Run("local a = azmud.get('tick') a.remaining = 12.5 a:suspend() a:resume() return a.remaining"));
        Assert.Equal(["set 12.5", "suspend", "resume"], control.Log);
    }

    [Fact]
    public void Trigger_control_missing_is_reported()
    {
        Profile.Root.Add(new Trigger { Name = "t", Pattern = "a" });
        Assert.Contains("not available", RunError("azmud.get('t'):reset()"));
    }

    // ---------------------------------------------------------------- JSON and colours

    [Fact]
    public void Json_encode_and_decode()
    {
        Assert.Equal("{\"a\":[1,2,3],\"b\":\"x\"}", Run("return azmud.json.encode({a = {1, 2, 3}, b = 'x'})"));
        Assert.Equal("[]", Run("return azmud.json.encode(azmud.json.array())"));
        Assert.Equal("{}", Run("return azmud.json.encode({})"));
        Assert.Equal("[1,null,3]", Run("return azmud.json.encode({1, azmud.json.null, 3})"));
        Assert.Equal("orc|2|true", Run("local t = azmud.json.decode('{\"name\":\"orc\",\"hp\":[1,2],\"alive\":true}') return t.name .. '|' .. #t.hp .. '|' .. tostring(t.alive)"));
        Assert.Contains("invalid JSON", RunError("azmud.json.decode('{oops')"));
        Assert.Contains("cannot encode a function", RunError("azmud.json.encode({f = print})"));
        Assert.Contains("\n", (string)Run("return azmud.json.encode({a = 1}, true)")!);
    }

    [Fact]
    public void Colour_helpers()
    {
        Assert.Equal("\u001b[1;38;2;255;0;0m", Run("return azmud.ansi('bold bright red')"));
        Assert.Equal("\u001b[0m", Run("return azmud.ansi('reset')"));
        Assert.Equal("plain", Run("return azmud.stripansi('\\27[1;31mplain\\27[0m')"));
        Assert.Equal("#cd0000|#0000ee|true", Run("local c = azmud.color.parse('bold red on blue') return c.fg:lower() .. '|' .. c.bg:lower() .. '|' .. tostring(c.bold)"));
        Assert.Equal("#ff8000", Run("return azmud.color.rgb(255, 128, 0)"));
        Assert.Equal("#ff0000", Run("return azmud.color.frombgr(255)"));
        Assert.Equal(255L, Run("return azmud.color.tobgr('#ff0000')"));
        Assert.Equal(true, Run("local n = azmud.color.names() for _, v in ipairs(n) do if v == 'orange' then return true end end return false"));
    }

    // ---------------------------------------------------------------- map

    [Fact]
    public void Map_access()
    {
        var map = new FakeMapService()
            .AddRoom(1, "Town Square", "Town", new AzMud.Core.Mapping.ExitInfo(AzMud.Core.Mapping.Direction.North, "n", 2, false, false, false))
            .AddRoom(2, "North Road");
        map.Paths[(1, 2)] = ["n"];
        map.Paths[(1, 3)] = ["n", "n", "enter portal"];
        Host.Map = map;
        map.SetCurrentRoom(1);
        Assert.Equal(1L, Run("return azmud.map.current()"));
        Assert.Equal("Town Square|Town|n|2|road", Run("local r = azmud.map.room() return table.concat({r.name, r.zone, r.exits[1].dir, r.exits[1].to, r.properties.terrain}, '|')"));
        Assert.Equal("North Road", Run("return azmud.map.room(2).name"));
        Assert.Equal(1L, Run("return #azmud.map.find('north')"));
        Assert.Equal("n,n,enter portal", Run("return table.concat(azmud.map.path(3), ',')"));
        Assert.Equal("nn.enter portal", Run("return azmud.map.speedwalk(3)"));
        Assert.Equal(true, Run("return azmud.map.walk(3)"));
        Assert.Equal(["n", "n", "enter portal"], Host.Inputs);
        Assert.Equal(false, Run("return azmud.map.walk(99)"));
        Assert.Equal(true, Run("return azmud.map.path(99) == nil"));
        Run("azmud.map.setprop(2, 'visited', true) azmud.map.move('n') azmud.map.cancelmove()");
        Assert.Equal("1", Run("return azmud.map.getprop(2, 'visited')"));
        // Room types (the real map's: AzMud.Mapper.Tests.RoomKindTests); a map without them answers safely.
        Assert.Equal(0L, Run("return #azmud.map.kinds()"));
        Assert.Equal(-1L, Run("return azmud.map.setkind('shop', 'red', 64)"));
        Assert.Equal(false, Run("return azmud.map.removekind('shop')"));
        Assert.Equal(true, Run("return azmud.map.kindprop('shop', 'name') == nil"));
        Assert.Equal(["n"], map.Moves);
        Assert.Equal(1, map.CancelledMoves);
        Assert.Equal(true, Run("return azmud.map.setroom(2)"));
        Assert.Equal(2, map.CurrentRoomId);
    }

    [Fact]
    public void Map_room_change_listeners()
    {
        var map = new FakeMapService().AddRoom(1, "A").AddRoom(2, "B");
        Host.Map = map;
        Run("rooms = {} listener = azmud.map.onchange(function(id) rooms[#rooms+1] = azmud.map.room(id).name end)");
        map.SetCurrentRoom(1);
        map.SetCurrentRoom(2);
        Assert.Equal("A,B", Run("return table.concat(rooms, ',')"));
        Run("listener.cancel()");
        map.SetCurrentRoom(1);
        Assert.Equal("A,B", Run("return table.concat(rooms, ',')"));
    }

    [Fact]
    public void Map_without_a_map()
    {
        Assert.Equal(false, Run("return azmud.map.available()"));
        Assert.Equal(true, Run("return azmud.map.current() == nil"));
        Assert.Contains("no map is loaded", RunError("azmud.map.room(1)"));
    }

    private sealed class FakeTriggerControl : ITriggerControl
    {
        public List<string> Log { get; } = new();
        public int State { get; set; }
        public int GetState(Trigger trigger) => State;
        public void SetState(Trigger trigger, int state) => Log.Add($"set {state}");
        public void SetCondition(Trigger trigger, int state, bool value = true) => Log.Add($"cond {state} {value}");
        public void Reset(Trigger trigger) => Log.Add("reset");
        public void ResetAll() => Log.Add("resetall");
        public void Fire(Trigger trigger, LineContext? line = null) => Log.Add("fire");
        public void Suspend(Trigger trigger) => Log.Add("suspend");
        public void Resume(Trigger trigger) => Log.Add("resume");
        public void CheckExpressions() => Log.Add("check");
    }

    private sealed class FakeAlarmControl : IAlarmControl
    {
        private TimeSpan? _remaining;
        public List<string> Log { get; } = new();
        public TimeSpan? GetRemaining(Alarm alarm) => _remaining;
        public bool SetRemaining(Alarm alarm, TimeSpan remaining) { _remaining = remaining; Log.Add($"set {remaining.TotalSeconds}"); return true; }
        public bool Suspend(Alarm alarm) { Log.Add("suspend"); return true; }
        public bool Resume(Alarm alarm) { Log.Add("resume"); return true; }
    }
}
