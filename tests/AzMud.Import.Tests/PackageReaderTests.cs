using System.Text;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.Import.Cmud;
using AzMud.Import.Package;
using AzMud.Import.Tests.Support;


namespace AzMud.Import.Tests;

public sealed class PackageReaderTests
{
    private static readonly Lazy<PackageImportResult> Everything = new(() => CmudPackageReader.Read(SyntheticPackage.BuildEverything()));

    private static PackageImportResult R => Everything.Value;
    private static Profile P => R.Profile;
    private static CmudProfileData D => R.Data;

    private static T One<T>(Func<T, bool> pred) where T : SettingItem => P.All<T>().Single(pred);

    [Fact]
    public void Primary_window_is_flattened_into_root_with_connection_and_metadata()
    {
        Assert.Equal("Everything", P.Name);
        Assert.Equal("mud.example.org", P.Host);
        Assert.Equal(4000, P.Port);
        Assert.Equal("Everything.dbm", P.MapFile);
        Assert.Equal("forestseer", P.Character);
        Assert.Equal(ClassObjectType.Window, P.Root.ObjectType);
        Assert.Equal("{E69A4DB3-220F-444B-B645-6764B9A3CEAE}", P.Root.Guid);
        Assert.Equal(0, D.Get(P.Root)!.PackageRow!.Id);

        Assert.Equal("Everything", R.Metadata!.Name);
        Assert.Equal("1.2", R.Metadata.Version);
        Assert.Equal("All kinds & flags", R.Metadata.Description);
        Assert.Equal(300, R.Metadata.MinVersion);
        Assert.Equal(399, R.Metadata.MaxVersion);
        Assert.Contains(D.Config, c => c.PreferenceId.Value == 350 && c.ValStr!.StartsWith("fore:clSilver"));
    }

    [Fact]
    public void Other_top_level_objects_become_module_folders()
    {
        var chat = P.Root.FindClass("Chat")!;
        var lib = P.Root.FindClass("Lib")!;
        var map = P.Root.FindClass("EverMap Map")!;
        Assert.All(new[] { chat, lib, map }, f => Assert.True(f.IsObject));
        Assert.Equal(ClassObjectType.Window, chat.ObjectType);
        Assert.Equal(ClassObjectType.Module, lib.ObjectType);
        Assert.Equal(ClassObjectType.Map, map.ObjectType);
        Assert.Equal("{769F11FA-BFEE-4121-9CEA-68560BA6F820}", lib.Guid);
        Assert.Equal("#say loaded", lib.OnEnableScript); // the module's val is its OnEnable script
        Assert.Equal("chatalias", Assert.Single(chat.Children).Name);
        var libVar = (Variable)lib.ResolveClass("Data")!.Children.Single();
        Assert.Equal(VariableType.Record, libVar.Type);
        Assert.Equal("Lib/Data", libVar.ClassPath);
    }

    [Fact]
    public void Classes_nest_with_enabled_flags_and_options()
    {
        var combat = P.Root.FindClass("Combat")!;
        Assert.True(combat.Enabled);
        Assert.Equal("fighting stuff", combat.Comment);
        var healing = combat.FindClass("Healing")!;
        Assert.False(healing.Enabled);
        Assert.Equal(ClassFlags.EnableOnConnect, healing.Flags);
        var opts = P.Root.FindClass("Opts")!;
        Assert.Equal(ClassFlags.DisableOnConnect | ClassFlags.Remove, opts.Flags);
        Assert.Equal("Combat/Healing", healing.FullPath);
    }

    [Fact]
    public void Aliases_keep_script_arglist_and_language()
    {
        var kk = One<Alias>(a => a.Name == "kk");
        Assert.Equal("kill %1\nkick %1", kk.Script);
        Assert.Equal(["$target", "$amount"], kk.Parameters);
        Assert.Equal(40, kk.Priority);
        var gg = One<Alias>(a => a.Name == "gg");
        Assert.Equal(ScriptLanguage.Lua, gg.Language);
        Assert.Equal("loot", gg.Comment);
        Assert.Equal(0, gg.Priority); // '' priority
    }

    [Theory]
    [InlineData("var0", VariableType.Auto)]
    [InlineData("var1", VariableType.Integer)]
    [InlineData("var2", VariableType.ExpandedString)]
    [InlineData("var3", VariableType.String)]
    [InlineData("var4", VariableType.StringList)]
    [InlineData("var5", VariableType.Record)]
    [InlineData("var6", VariableType.Array)]
    [InlineData("var7", VariableType.Float)]
    [InlineData("var8", VariableType.ComObject)]
    public void Variable_types_map_to_core(string name, VariableType type)
    {
        Assert.Equal(type, One<Variable>(x => x.Name == name).Type);
    }

    [Fact]
    public void Variable_values_defaults_and_lists()
    {
        Assert.Equal(new[] { "a", "b", "c|d" }, StringList.Parse(One<Variable>(v => v.Name == "var4").Value));
        Assert.Equal("k=v|q=\"x|y\"", One<Variable>(v => v.Name == "var5").Value);
        Assert.Equal("def", One<Variable>(v => v.Name == "withDefault").DefaultValue);
        var varfunc = One<Variable>(v => v.Name == "varfunc");
        Assert.Equal(VariableType.ExpandedString, varfunc.Type);
        Assert.Equal(["$a", "$b"], varfunc.Parameters);
    }

    [Fact]
    public void Path_is_imported()
    {
        Assert.Equal(".3n2ws", One<PathSetting>(p => p.Name == "goshop").Speedwalk);
    }

    [Fact]
    public void Trigger_option_bits_decode()
    {
        var plain = One<Trigger>(t => t.Pattern == "glaze over");
        Assert.Equal(TriggerFlags.OnLine, plain.Flags);
        Assert.Equal(TriggerPatternType.ZMud, plain.PatternType);
        Assert.Equal("", plain.Name);

        var prompt = One<Trigger>(t => t.Pattern.StartsWith("What be thy name"));
        Assert.Equal(TriggerFlags.OnPrompt, prompt.Flags); // 158: newline bit clear, prompt bit set

        var regex = One<Trigger>(t => t.Name == "RaiseSpellOff");
        Assert.Equal(TriggerPatternType.Regex, regex.PatternType);
        Assert.Equal("#gag\n#raiseevent onSpellOff %1", regex.Script);

        var ansi = One<Trigger>(t => t.Name == "RaiseChannel");
        Assert.True(ansi.Has(TriggerFlags.MatchColor));
        Assert.False(ansi.Enabled);

        var input = One<Trigger>(t => t.Name == "laser");
        Assert.True(input.Has(TriggerFlags.OnInput));
        Assert.Equal(TriggerConditionType.CommandInput, input.TriggerType);
        Assert.True(input.Has(TriggerFlags.OnPrompt));
        Assert.Equal(TriggerPatternType.Regex, input.PatternType);

        var exp = One<Trigger>(t => t.Pattern == "@hp < 10");
        Assert.Equal(TriggerConditionType.Expression, exp.TriggerType);
        Assert.Equal(TriggerConditionType.Pattern, plain.TriggerType);

        Assert.Equal(TriggerPatternType.Regex, One<Trigger>(t => t.Pattern == "regex type").PatternType);
    }

    [Fact]
    public void Long_patterns_with_truncated_idname_have_no_id_and_keep_trigcolor()
    {
        var t = One<Trigger>(x => x.Pattern.StartsWith("\\b(((https?"));
        Assert.Equal("", t.Name);
        Assert.Equal("red", t.LineColor);
        Assert.Contains("<MRU>", D.Get(t)!.PackageRow!.Options);
    }

    [Fact]
    public void Alarm_triggers_become_alarms()
    {
        var saver = One<Alarm>(a => a.Name == "saver");
        Assert.Equal("*5", saver.TimeSpec);
        Assert.False(saver.Temporary);
        var once = One<Alarm>(a => a.TimeSpec == "+30");
        Assert.True(once.Temporary);
        Assert.Equal("", once.Name);
    }

    [Fact]
    public void Multi_state_trigger_rows_become_conditions()
    {
        var t = One<Trigger>(x => x.Name == "multi");
        Assert.Equal(3, t.Conditions.Count);
        Assert.Equal(TriggerConditionType.WithinLines, t.Conditions[0].ConditionType);
        Assert.Equal(5, t.Conditions[0].Param);
        Assert.Equal("^You finish", t.Conditions[0].Pattern);
        Assert.Equal(TriggerConditionType.Wait, t.Conditions[1].ConditionType);
        Assert.Equal(2000, t.Conditions[1].Param);
        Assert.Equal(TriggerConditionType.LoopLines, t.Conditions[2].ConditionType);
        Assert.Equal(3, t.Conditions[2].Param);
        Assert.Equal(TriggerPatternType.Regex, t.Conditions[2].PatternType);
        Assert.Equal("finished", t.Conditions[0].Name);
        Assert.Equal("", t.Conditions[1].Name);
        // The layout is VERIFIED (cMUD 3.34), so it is no longer reported as a guess.
        Assert.DoesNotContain(R.Warnings, w => w.Code == ImportWarningCodes.UnverifiedMultiState);
        // State rows are not also imported as separate triggers.
        Assert.DoesNotContain(P.All<Trigger>(), x => x.Pattern == "^You finish");
    }

    [Fact]
    public void Trigger_states_in_the_old_guessed_layout_are_read_and_rewritten_as_cmud_writes_them()
    {
        // Before a real sample existed azMUD wrote a state with owner = the trigger and parent = the class.
        string path;
        using (var p = new SyntheticPackage())
        {
            p.Row(0, 0, SyntheticPackage.NoParent, "Old", "", owner: SyntheticPackage.NoParent);
            p.Row(1, 1, 0, "C", "", priority: "");
            p.Row(214, 5, 1, "^old layout", "#echo old", opt: 137L, priority: 2140L, idname: "oldmulti");
            p.Row(215, 5, 1, "^old second", "#echo old2", opt: 137L, owner: 214L, priority: 2140L);
            path = p.Path;
        }
        var r = CmudPackageReader.Read(path);
        var t = r.Profile.All<Trigger>().Single();
        Assert.Equal("^old second", Assert.Single(t.Conditions).Pattern);
        var rewritten = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(r.Profile, rewritten);
        var row = Samples.Rows(rewritten)[215];
        Assert.Equal((214L, 1L), (row.Parent.Value, row.Owner.Value));
    }

    [Fact]
    public void Gmcp_trigger_type_17_is_read_as_a_gmcp_trigger()
    {
        var t = One<Trigger>(x => x.Pattern == "room*");
        Assert.Equal(TriggerConditionType.Gmcp, t.TriggerType);
        Assert.DoesNotContain(R.Warnings, w => w.Code == ImportWarningCodes.UnknownSubkind && w.Message.Contains("17"));
    }

    [Fact]
    public void Macros_keep_key_names_codes_and_options()
    {
        var f1 = One<Macro>(m => m.Key == "F1");
        Assert.Equal("rrun 1", f1.Script);
        Assert.Equal(MacroOptions.Send, f1.Options);
        var k8 = One<Macro>(m => m.Key == "KEY8");
        Assert.Equal(MacroOptions.Send | MacroOptions.DaisyChain, k8.Options);
        Assert.Single(P.All<Macro>(), m => m.Key == "CTRL-ALT-F1");
        Assert.DoesNotContain(R.Warnings, w => w.Location == "settings.id=302"); // code matches the name
    }

    [Fact]
    public void Buttons_and_gauges()
    {
        var look = One<Button>(b => b.Caption == "Look");
        Assert.Equal("look", look.Script);
        Assert.False(look.IsToggle);
        var auto = One<Button>(b => b.Name == "autobtn");
        Assert.True(auto.IsToggle);
        Assert.Equal("Manual", auto.OffCaption);
        Assert.Equal("#t- auto", auto.OffScript);
        var hp = One<Gauge>(g => g.Caption == "HP");
        Assert.Equal("@hp", hp.ValueExpression);
        Assert.Equal("@maxhp", hp.MaxExpression);
        Assert.Equal("red", hp.Color);
        Assert.Equal(ButtonType.Separator, One<Button>(b => b.Caption == "-").Type);
        Assert.Equal(ButtonType.Toggle, auto.Type);
    }

    [Fact]
    public void Directions_are_structured()
    {
        Assert.Equal(3, R.Directions.Count);
        var n = R.Directions.Single(d => d.Character == "n");
        Assert.Equal("s", n.ReverseCharacter);
        Assert.Equal(Direction.North, n.MapDirection);
        Assert.Equal(new[] { "n", "north" }, n.Commands);
        Assert.Same(P.Root.FindClass("Opts"), n.Parent); // directions live in their class
        var h = R.Directions.Single(d => d.Character == "h");
        Assert.Equal(Direction.NorthWest, h.MapDirection);
        Assert.Equal("l", h.ReverseCharacter);
        var x = R.Directions.Single(d => d.Character == "x");
        Assert.Null(x.ReverseCharacter);
        Assert.Equal(Direction.Other, x.MapDirection); // cMUD code 10 = other
        Assert.Same(P.Root, x.Parent);
        Assert.Equal(3, P.Active<DirectionSetting>().Count());
    }

    [Fact]
    public void Events_status_location_and_unsupported()
    {
        var ev = One<EventSetting>(e => e.EventName == "onChannel");
        Assert.Equal(new[] { "$channel", "$text" }, ev.Parameters);
        Assert.Equal("Lib", ev.ClassPath);
        Assert.Empty(One<EventSetting>(e => e.EventName == "onLoad").Parameters);

        Assert.Equal("HP: @hp", One<StatusBarItem>(s => s.Name == "hpstat").Expression);

        var loc = Assert.Single(R.Locations);
        Assert.Equal("forestseer", loc.Name);
        Assert.Equal(new RgbColor(0, 0, 255), loc.Color); // TColor 0xFF0000 is BGR blue
        Assert.Equal(11916, loc.RoomId);
        Assert.Equal("{AC2BB904-7E56-4AC4-A614-97BCEDF7149C}", loc.MapGuid);

        var menu = One<MenuItem>(m => m.Caption == "Kill");
        Assert.Equal("kill %selword", menu.Script);
        Assert.Equal("", menu.Name);
        Assert.Equal("zugg", One<TabWord>(_ => true).Name);
        var fn = One<FunctionSetting>(f => f.Name == "MySum");
        Assert.Equal("#RETURN ($a+$b)", fn.Script);
        Assert.Equal(["$a", "$b"], fn.Parameters);

        Assert.Equal(new[] { (CmudKind)42 }, R.Unsupported.Select(u => u.Kind).ToArray());
        Assert.Single(R.Warnings, w => w.Code == ImportWarningCodes.UnknownKind);
        Assert.DoesNotContain(R.Warnings, w => w.Code == ImportWarningCodes.UnsupportedKind);
    }

    [Fact]
    public void Row_counts_match_the_file()
    {
        var path = SyntheticPackage.BuildEverything();
        var r = CmudPackageReader.Read(path);
        Assert.Equal(Samples.CountByKind(path), r.RowCountsByKind);
    }

    [Fact]
    public void Line_endings_are_kept_when_normalization_is_off()
    {
        var r = CmudPackageReader.Read(SyntheticPackage.BuildEverything(), new CmudImportOptions { NormalizeLineEndings = false });
        Assert.Equal("kill %1\r\nkick %1", r.Profile.All<Alias>().Single(a => a.Name == "kk").Script);
    }

    [Fact]
    public void Without_flattening_every_root_object_is_a_folder()
    {
        var r = CmudPackageReader.Read(SyntheticPackage.BuildEverything(), new CmudImportOptions { FlattenPrimaryWindow = false });
        Assert.Equal(new[] { "Everything", "Chat", "Lib", "EverMap Map" }, r.Root.Children.Select(c => c.Name).ToArray());
    }

    [Fact]
    public void Legacy_sqlite2_packages_are_rejected_clearly()
    {
        var path = TempFiles.NewPath(".pkg");
        var bytes = new byte[1024];
        Encoding.ASCII.GetBytes("** This file contains an SQLite 2.1 database **").CopyTo(bytes, 0);
        File.WriteAllBytes(path, bytes);
        var ex = Assert.Throws<UnsupportedLegacyPackageException>(() => CmudPackageReader.Read(path));
        Assert.Contains("early cMUD beta", ex.Message);
        Assert.Contains("re-save it in cMUD 3.x", ex.Message);
        Assert.StartsWith("** This file contains an SQLite 2.1 database **", ex.Header);
        Assert.Throws<UnsupportedLegacyPackageException>(() => SettingsImporter.Import(path));
    }

    [Fact]
    public void Non_package_files_are_rejected()
    {
        var path = TempFiles.NewPath(".pkg");
        File.WriteAllText(path, "hello");
        Assert.Throws<SettingsImportException>(() => CmudPackageReader.Read(path));
    }

    [Fact]
    public void Orphan_rows_are_placed_at_top_level_with_warning()
    {
        using var p = new SyntheticPackage();
        p.Row(0, 0, SyntheticPackage.NoParent, "S", owner: SyntheticPackage.NoParent);
        p.Row(1, 2, 77, "lost", "x");
        p.Row(2, 2, 3, "under alias", "y");
        p.Row(3, 2, 0, "host", "z");
        p.Dispose();
        var r = CmudPackageReader.Read(p.Path);
        Assert.Contains(r.Root.Children, c => c.Name == "lost");
        Assert.Contains(r.Root.Children, c => c.Name == "under alias");
        Assert.Equal(2, r.Warnings.Count(w => w.Code == ImportWarningCodes.OrphanRow));
    }
}
