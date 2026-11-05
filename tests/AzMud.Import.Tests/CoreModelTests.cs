using System.Text.Json.Nodes;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.Import.Cmud;
using AzMud.Import.Native;
using AzMud.Import.Package;
using AzMud.Import.Tests.Support;
using AzMud.Import.Xml;

namespace AzMud.Import.Tests;

/// <summary>The Core model's cMUD settings through every import/export path: package, XML and native JSON.</summary>
public sealed class CoreModelTests
{
    private static Profile RoundTripNative(Profile p) => NativeProfileSerializer.Deserialize(NativeProfileSerializer.Serialize(p));

    private static Profile RoundTripPackage(Profile p)
    {
        var path = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(p, path);
        return CmudPackageReader.Read(path).Profile;
    }

    [Fact]
    public void New_kinds_and_fields_round_trip_through_native_json()
    {
        var p = PackageWriterTests.BuildProfile();
        var combat = p.Root.FindClass("Combat")!;
        combat.OnDisableScript = "#echo off";
        combat.ScriptLanguage = ScriptLanguage.Lua;
        p.All<Trigger>().Single(t => t.Name == "cased").Flags |= TriggerFlags.Verbatim | TriggerFlags.NoTriggerOnTrigger;
        var kk = p.All<Alias>().Single(a => a.Name == "kk");
        kk.AutoAppend = true;
        kk.ParseArguments = false;
        p.All<Variable>().Single(v => v.Name == "list").Sorted = true;
        p.All<Trigger>().Single(t => t.Name == "multi").Conditions[0].Extensions["cmud.x"] = "1";
        p.UseTls = true;
        p.SessionIcon = "sword.png";
        p.ColorCodes.Enabled = true;

        var json = NativeProfileSerializer.Serialize(p);
        var back = NativeProfileSerializer.Deserialize(json);
        Assert.Empty(ProfileComparer.Diff(p, back));
        Assert.Contains("\"type\": \"function\"", json);
        Assert.Contains("\"type\": \"menu\"", json);
        Assert.Contains("\"type\": \"tab\"", json);
        Assert.Contains("\"type\": \"direction\"", json);
        Assert.Contains("\"type\": \"location\"", json);
        Assert.Contains("\"button.width\": \"60\"", json);
        Assert.Equal(json, NativeProfileSerializer.Serialize(back)); // deterministic
    }

    [Fact]
    public void Transient_settings_are_not_persisted()
    {
        var p = new Profile { Name = "T" };
        p.Root.Add(new Alias { Name = "kept", Script = "x" });
        p.Root.Add(new Alias { Name = "callback", Script = "return azmud._invoke('1')", Transient = true });
        var runtime = p.Root.Add(new ClassFolder { Name = "Runtime", Transient = true });
        runtime.Add(new Variable { Name = "inside" });
        Assert.True(runtime.Children[0].IsEffectivelyTransient);

        var native = RoundTripNative(p);
        Assert.Equal(["kept"], native.Root.Descendants().Select(d => d.Name));
        var pkg = RoundTripPackage(p);
        Assert.Equal(["kept"], pkg.Root.Descendants().Select(d => d.Name));
        // XML is an export format: it marks them "not saved".
        var xml = CmudXmlWriter.Write(p);
        Assert.Contains("saved=\"false\"", xml);
        Assert.True(CmudXmlReader.Read(xml).Profile.All<Alias>().Single(a => a.Name == "callback").Transient);
    }

    [Fact]
    public void Password_is_only_saved_when_the_user_opts_in()
    {
        var p = new Profile { Name = "P", Character = "hero", Password = "hunter2" };
        var json = NativeProfileSerializer.Serialize(p);
        Assert.DoesNotContain("hunter2", json);
        Assert.Null(NativeProfileSerializer.Deserialize(json).Password);

        p.SavePassword = true;
        var back = RoundTripNative(p);
        Assert.Equal("hunter2", back.Password);
        Assert.True(back.SavePassword);
    }

    [Fact]
    public void Profile_fields_map_to_the_config_table()
    {
        var p = new Profile { Name = "Aard", SessionIcon = "cmudicon" };
        p.ColorCodes.Enabled = true;
        p.ColorCodes.Prefix = "@F";
        var path = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(p, path);
        var r = CmudPackageReader.Read(path);
        Assert.Equal("cmudicon", r.Data.FindConfig(ConfigIds.Icon)!.ValStr);
        Assert.Equal("R", r.Data.FindConfig(ConfigIds.ColorCodeFirst + 11)!.ValStr);
        Assert.Equal(1, r.Data.FindConfig(ConfigIds.ColorCodeEnabled)!.ValInt.Value);
        Assert.Equal("cmudicon", r.Profile.SessionIcon);
        Assert.True(r.Profile.ColorCodes.Enabled);
        Assert.Equal("@F", r.Profile.ColorCodes.Prefix);
        Assert.Equal(ColorCodeOptions.AardwolfCodes, r.Profile.ColorCodes.Codes);

        // Turning translation off is written back; the codes stay.
        r.Profile.ColorCodes.Enabled = false;
        var again = RoundTripPackage(r.Profile);
        Assert.False(again.ColorCodes.Enabled);
        Assert.Equal(15, again.ColorCodes.Codes.Count);
        Assert.True(new Profile().ColorCodes.IsDefault);
    }

    [Fact]
    public void New_kinds_and_fields_round_trip_through_a_package()
    {
        var p = PackageWriterTests.BuildProfile();
        var back = RoundTripPackage(p);
        var fn = back.All<FunctionSetting>().Single();
        Assert.Equal(("MySum", "#RETURN ($a+$b)"), (fn.Name, fn.Script));
        Assert.Equal(["$a", "$b"], fn.Parameters);
        var menu = back.All<MenuItem>().Single();
        Assert.Equal(("killmenu", "Kill", "Targets"), (menu.Name, menu.Caption, menu.SubMenuClass));
        Assert.Equal("Zugg the Great", back.All<TabWord>().Single().Value);
        var n = back.All<DirectionSetting>().Single(d => d.Character == "n");
        Assert.Equal(("Combat", Direction.North), (n.ClassPath, n.MapDirection));
        Assert.Null(back.All<DirectionSetting>().Single(d => d.Character == "p").MapDirection); // cMUD "none"
        var loc = back.All<LocationSetting>().Single();
        Assert.Equal((42, new RgbColor(255, 0, 0), "{X}"), (loc.RoomId, loc.Color, loc.MapGuid));
        Assert.Equal(ClassFlags.EnableOnConnect | ClassFlags.Remove, back.Root.FindClass("Combat")!.Flags);
        Assert.Equal("#echo on", back.Root.FindClass("Combat")!.OnEnableScript);
        Assert.Equal(MacroOptions.Append, back.All<Macro>().Single(m => m.Key == "F6").Options);
        var go = back.All<Button>().Single(b => b.Name == "b1");
        Assert.Equal(("goState", "Go now", "red"), (go.Variable, go.ToolTip, go.GetExtension("button.color")));
        var sep = back.All<Button>().Single(b => b.Caption == "-");
        Assert.Equal(ButtonType.Separator, sep.Type);
        var hpg = back.All<Gauge>().Single();
        Assert.Equal(("@maxhp/5", "yellow", "#202020"), (hpg.LowExpression, hpg.GetExtension("gauge.lowColor"), hpg.GetExtension("gauge.backColor")));
        var ev = back.All<EventSetting>().Single();
        Assert.Equal(("killHandler", "onKill"), (ev.Name, ev.EventName));
        Assert.Equal(TriggerConditionType.LoopExpression, back.All<Trigger>().Single(t => t.Name == "loop").TriggerType);
        Assert.Equal(4, back.All<Trigger>().Single(t => t.Name == "loop").Param);
        Assert.Equal(TriggerConditionType.Mxp, back.All<Trigger>().Single(t => t.Name == "mxp").TriggerType);
        Assert.Equal("red", back.All<Trigger>().Single(t => t.Name == "rx").LineColor);
        Assert.Equal(["$n"], back.All<Variable>().Single(v => v.Name == "half").Parameters);
        Assert.Equal(VariableType.Array, back.All<Variable>().Single(v => v.Name == "arr").Type);
    }

    [Fact]
    public void Unencodable_values_are_reported_when_writing_a_package()
    {
        var p = new Profile { Name = "W" };
        p.Root.Add(new Trigger { Pattern = "x", Flags = TriggerFlags.OnLine | TriggerFlags.Verbatim });
        p.Root.Add(new Trigger { Pattern = "Char", TriggerType = TriggerConditionType.Telnet });
        p.Root.Add(new ClassFolder { Name = "C", OnDisableScript = "#echo off" });
        p.Root.Add(new Variable { Name = "e", Type = VariableType.Expression });
        var w = CmudPackageWriter.Write(p, TempFiles.NewPath(".pkg")).Warnings;
        Assert.Contains(w, x => x.Message.Contains("Verbatim"));
        Assert.Contains(w, x => x.Message.Contains("Telnet"));
        Assert.Contains(w, x => x.Message.Contains("OnDisable"));
        Assert.Contains(w, x => x.Message.Contains("Expression"));
    }

    [Fact]
    public void New_kinds_round_trip_through_xml()
    {
        var p = PackageWriterTests.BuildProfile();
        p.Root.FindClass("Combat")!.OnDisableScript = "#echo off";
        var xml = CmudXmlWriter.Write(p);
        var back = CmudXmlReader.Read(xml, profileName: p.Name).Profile;
        var diff = ProfileComparer.Diff(p, back, compareRows: false).Where(d => d.StartsWith("root/")).ToList();
        Assert.True(diff.Count == 0, string.Join("\n", diff));
        Assert.Contains("<onenable>#echo on</onenable>", xml);
        Assert.Contains("<menu id=\"killmenu\" submenu=\"Targets\">", xml);
        Assert.Contains("width=\"60\"", xml);
    }

    [Fact]
    public void Version_1_documents_are_migrated()
    {
        const string v1 = """
            {
              "format": "azmud-profile", "formatVersion": 1, "name": "Old",
              "root": { "type": "class", "id": "root", "children": [
                { "type": "class", "name": "Lib", "id": "lib", "flags": "EnableOnConnect, Module",
                  "cmud": { "guid": "{G}", "classOptions": "Hidden, Menu" }, "children": [
                  { "type": "alias", "name": "kk($t)", "script": "kill $t", "cmud": { "autoAppend": true } } ] },
                { "type": "event", "name": "onKill", "cmud": { "argList": "$who" } },
                { "type": "variable", "name": "half", "variableType": "Expression", "value": "%1/2" },
                { "type": "variable", "name": "arr", "cmud": { "variableType": "Array", "json": "[1]", "sorted": true } },
                { "type": "trigger", "name": "t", "pattern": "x", "flags": "OnLine",
                  "cmud": { "stateType": "LoopLines", "param": 5, "lineColor": "red", "verbatim": true, "triggerOnTrigger": false,
                            "properties": { "@custom": "yes" } },
                  "conditions": [ { "pattern": "y", "flags": "OnLine", "cmud": { "stateType": "SkipLines" } } ] },
                { "type": "trigger", "name": "in", "pattern": "^h$", "flags": "OnInput" },
                { "type": "macro", "name": "F1", "cmud": { "macroOptions": "DaisyChain, Send" } },
                { "type": "button", "name": "b", "isToggle": true }
              ] },
              "cmud": {
                "directions": [ { "character": "n", "reverse": "s", "mapDirection": "North", "commands": ["n", "north"], "parentId": "lib" },
                                { "character": "p", "mapDirection": "None", "commands": ["portal"] } ],
                "locations": [ { "name": "me", "color": 255, "roomId": "42", "mapGuid": "{G}" } ]
              }
            }
            """;
        var p = NativeProfileSerializer.Deserialize(v1);
        var lib = p.Root.FindClass("Lib")!;
        Assert.Equal(ClassObjectType.Module, lib.ObjectType);
        Assert.Equal("{G}", lib.Guid);
        Assert.Equal(ClassFlags.EnableOnConnect | ClassFlags.Hidden | ClassFlags.SubMenu, lib.Flags);
        var kk = lib.Children.OfType<Alias>().Single();
        Assert.Equal(("kk", true), (kk.Name, kk.AutoAppend));
        Assert.Equal(["$t"], kk.Parameters);
        var ev = p.All<EventSetting>().Single();
        Assert.Equal(("", "onKill"), (ev.Name, ev.EventName));
        Assert.Equal(["$who"], ev.Parameters);
        Assert.Equal(VariableType.ExpandedString, p.All<Variable>().Single(v => v.Name == "half").Type);
        var arr = p.All<Variable>().Single(v => v.Name == "arr");
        Assert.Equal((VariableType.Array, true, "[1]"), (arr.Type, arr.Sorted, arr.GetExtension(CmudExtensions.Json)));
        var t = p.All<Trigger>().Single(x => x.Name == "t");
        Assert.Equal((TriggerConditionType.LoopLines, 5, "red"), (t.TriggerType, t.Param, t.LineColor));
        Assert.Equal(TriggerFlags.OnLine | TriggerFlags.Verbatim | TriggerFlags.NoTriggerOnTrigger, t.Flags);
        Assert.Equal("yes", t.GetExtension("xml:@custom"));
        Assert.Equal(TriggerConditionType.Skip, t.Conditions.Single().ConditionType);
        Assert.Equal(TriggerConditionType.CommandInput, p.All<Trigger>().Single(x => x.Name == "in").TriggerType);
        Assert.Equal(MacroOptions.DaisyChain | MacroOptions.Send, p.All<Macro>().Single().Options);
        Assert.Equal(ButtonType.Toggle, p.All<Button>().Single().Type);
        var n = p.All<DirectionSetting>().Single(d => d.Character == "n");
        Assert.Same(lib, n.Parent);
        Assert.Equal((Direction.North, "s"), (n.MapDirection!.Value, n.ReverseCharacter));
        Assert.Null(p.All<DirectionSetting>().Single(d => d.Character == "p").MapDirection);
        var loc = p.All<LocationSetting>().Single();
        Assert.Equal((42, new RgbColor(255, 0, 0)), (loc.RoomId, loc.Color));
        Assert.Contains("\"formatVersion\": 2", NativeProfileSerializer.Serialize(p));
    }

    [Fact]
    public void Clone_copies_lists_extensions_and_subtrees()
    {
        var cls = new ClassFolder { Name = "C", ObjectType = ClassObjectType.Module, Guid = "{G}" };
        var t = cls.Add(new Trigger { Name = "t", Pattern = "x", LineColor = "red", Param = 3 });
        t.Conditions.Add(new TriggerCondition { Pattern = "y", Param = 1 });
        t.SetExtension("button.width", "5");
        var a = cls.Add(new Alias { Name = "a" });
        a.Parameters.Add("$x");

        var copy = (ClassFolder)cls.Clone();
        Assert.NotEqual(cls.Id, copy.Id);
        Assert.Null(copy.Parent);
        var t2 = copy.Children.OfType<Trigger>().Single();
        Assert.NotSame(t, t2);
        Assert.NotEqual(t.Id, t2.Id);
        Assert.Same(copy, t2.Parent);
        Assert.Equal(("red", 3, "5"), (t2.LineColor, t2.Param, t2.GetExtension("button.width")));
        t2.Conditions[0].Param = 9;
        t2.SetExtension("button.width", "6");
        copy.Children.OfType<Alias>().Single().Parameters.Add("$y");
        Assert.Equal(1, t.Conditions[0].Param);
        Assert.Equal("5", t.GetExtension("button.width"));
        Assert.Equal(["$x"], a.Parameters);
        Assert.Equal(t.Id, t.Clone(newIds: false).Id);
    }
}
