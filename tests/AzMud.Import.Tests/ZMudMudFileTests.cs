using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Import.Tests.Support;
using AzMud.Import.ZMud;

namespace AzMud.Import.Tests;

/// <summary>
/// zMUD binary settings files (<c>*.MUD</c>, docs/formats/zmud-mud-file.md): synthetic files written in the documented
/// layout, and the files shipped with zMUD 7.21 when they are in testData/downloads/zmud721 (local only).
/// </summary>
public sealed class ZMudMudFileTests
{
    private static T One<T>(SettingsImportResult r, Func<T, bool>? where = null) where T : SettingItem =>
        r.Profile.All<T>().Single(where ?? (_ => true));

    private static SettingsImportResult Import(ZMudFixture f) => SettingsImporter.Import(f.WriteTemp());

    [Fact]
    public void A_mud_file_is_detected_and_converted_with_a_compatibility_report()
    {
        var path = new ZMudFixture().Alias("k", "kill").WriteTemp();
        Assert.Equal(SettingsFormat.ZMudSettings, SettingsImporter.DetectFormat(path));
        var r = SettingsImporter.Import(path);
        Assert.Equal(SettingsFormat.ZMudSettings, r.Format);
        Assert.NotNull(r.CompatibilityReport);
        // KB 2681: Auto Append "is also enabled by default for any aliases imported from a zMUD *.MUD file".
        Assert.True(One<Alias>(r).AutoAppend);
        Assert.Contains(r.CompatibilityReport!.Converted, i => i.Message.Contains("Auto Append"));
    }

    [Fact]
    public void Detection_does_not_depend_on_the_extension()
    {
        var path = new ZMudFixture().Alias("k", "kill").WriteTemp("settings.bin");
        Assert.Equal(SettingsFormat.ZMudSettings, SettingsImporter.DetectFormat(path));
    }

    [Fact]
    public void An_unreadable_mud_file_says_so()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"azmud-{Guid.NewGuid():N}.mud");
        File.WriteAllBytes(path, [0x42, 0x00, 0x13, 0x37, 0, 0, 0, 0]);
        var ex = Assert.Throws<UnsupportedFormatException>(() => SettingsImporter.DetectFormat(path));
        Assert.Contains("zMUD settings file", ex.Message);
    }

    [Fact]
    public void Classes_nest_by_their_bar_separated_path_and_keep_their_options()
    {
        var r = Import(new ZMudFixture()
            .Class("System", comment: "Settings used by the zMUD system.", enableOnConnect: true)
            .Class("System|Automapper", enabled: false, parent: "System")
            .Class("autoloot", enabled: false, disableOnConnect: true)
            .Alias("x", "y", cls: "System|Automapper"));
        var system = r.Profile.Root.FindClass("System")!;
        Assert.Equal("Settings used by the zMUD system.", system.Comment);
        Assert.Equal(ClassFlags.EnableOnConnect, system.Flags);
        var mapper = system.FindClass("Automapper")!;
        Assert.False(mapper.Enabled);
        Assert.Same(mapper, One<Alias>(r).Parent);
        var loot = r.Profile.Root.FindClass("autoloot")!;
        Assert.False(loot.Enabled);
        Assert.Equal(ClassFlags.DisableOnConnect, loot.Flags);
    }

    [Fact]
    public void A_class_used_but_not_defined_is_created()
    {
        var r = Import(new ZMudFixture().Trigger("^You are hungry.$", "eat bread", cls: "food"));
        Assert.Equal("food", One<Trigger>(r).Parent!.Name);
    }

    [Fact]
    public void Macros_get_zmud_key_names_and_options()
    {
        var r = Import(new ZMudFixture()
            .Macro(0x74, 0, "score")
            .Macro(0x74, 1, "attr")
            .Macro(0x4A, 2, "emote whistles")
            .Macro(0x61, 4, "recall")
            .Macro(0x6A, 0, "open door ", send: false)
            .Macro(0x68, 0, "n", cls: "System|Keypad", chain: true));
        Assert.Equal(["F5", "SHIFT-F5", "ALT-J", "CTRL-KEY1", "MUL", "KEY8"], r.Profile.All<Macro>().Select(m => m.Key));
        Assert.Equal(MacroOptions.Send, One<Macro>(r, m => m.Key == "F5").Options);
        Assert.Equal(MacroOptions.None, One<Macro>(r, m => m.Key == "MUL").Options);
        Assert.Equal(MacroOptions.Send | MacroOptions.DaisyChain, One<Macro>(r, m => m.Key == "KEY8").Options);
        Assert.Equal("Keypad", One<Macro>(r, m => m.Key == "KEY8").Parent!.Name);
    }

    [Fact]
    public void Special_aliases_become_events_and_scripts_are_converted()
    {
        var r = Import(new ZMudFixture()
            .Alias("atconnect", "#CR", comment: "Executed when first connecting to the MUD")
            .Alias("em", "#IF (@a & @b) {x}", enabled: false));
        var ev = One<EventSetting>(r);
        Assert.Equal("onConnect", ev.EventName);
        Assert.Equal("#CR", ev.Script);
        Assert.Equal("Executed when first connecting to the MUD", ev.Comment);
        var em = One<Alias>(r);
        Assert.False(em.Enabled);
        Assert.Equal("#IF (@a && @b) {x}", em.Script); // KB 2625: zMUD's & is cMUD's &&
    }

    [Fact]
    public void Variables_keep_their_default_and_use_default()
    {
        var r = Import(new ZMudFixture()
            .Variable("autosac", "0", "0", useDefault: true)
            .Variable("hp", "911")
            .Variable("calc", "[1+2]"));
        var sac = One<Variable>(r, v => v.Name == "autosac");
        Assert.True(sac.UseDefault);
        Assert.Equal("0", sac.DefaultValue);
        var hp = One<Variable>(r, v => v.Name == "hp");
        Assert.False(hp.UseDefault);
        Assert.Equal("911", hp.Value);
        Assert.Equal("(1+2)", One<Variable>(r, v => v.Name == "calc").Value);
    }

    [Fact]
    public void Paths_and_directions_are_imported()
    {
        var r = Import(new ZMudFixture()
            .Path("spider", "2s13ws2wnwu")
            .Direction('n', 's', 0, "n|north", "System|Directions")
            .Direction('h', 'l', 7, "nw|northwest"));
        Assert.Equal("2s13ws2wnwu", One<PathSetting>(r).Speedwalk);
        var n = One<DirectionSetting>(r, d => d.Character == "n");
        Assert.Equal("s", n.ReverseCharacter);
        Assert.Equal(Direction.North, n.MapDirection);
        Assert.Equal(["n", "north"], n.Commands);
        Assert.Equal(Direction.NorthWest, One<DirectionSetting>(r, d => d.Character == "h").MapDirection);
    }

    [Fact]
    public void Triggers_keep_newline_and_prompt_and_alarms_become_alarms()
    {
        var r = Import(new ZMudFixture()
            .Trigger("^Password: ", "#PW", "Autolog", newline: false, prompt: true)
            .Trigger("<(%d)hp>", "#var hp %1", enabled: false)
            .Trigger("-*10:00", "save", type: 2));
        var pw = One<Trigger>(r, t => t.Pattern == "^Password: ");
        Assert.Equal(TriggerFlags.OnPrompt, pw.Flags);
        Assert.Equal("Autolog", pw.Parent!.Name);
        var hp = One<Trigger>(r, t => t.Pattern == "<(%d)hp>");
        Assert.Equal(TriggerFlags.OnLine, hp.Flags);
        Assert.False(hp.Enabled);
        var alarm = One<Alarm>(r);
        Assert.Equal("-*10:00", alarm.TimeSpec);
        Assert.Equal("save", alarm.Script);
    }

    [Fact]
    public void Old_layout_triggers_are_read()
    {
        var r = Import(new ZMudFixture { Old = true }
            .Variable("hp", "911")
            .Trigger("(*) tells the group,", "#sub {%1:}"));
        Assert.Equal("911", One<Variable>(r).Value);
        Assert.Equal("(*) tells the group,", One<Trigger>(r).Pattern);
    }

    [Fact]
    public void Buttons_toggles_and_the_status_line()
    {
        var r = Import(new ZMudFixture { Status = "Hp: @hp" }
            .Button("Chars", "#MENU {File|Open}", image: "CHAR")
            .Button("Join", "em is now auto-rescuing", onCaption: "Rescue", offValue: "em is now auto-joining", variable: "@autoresc", toggle: true));
        var chars = One<Button>(r, b => b.Caption == "Chars");
        Assert.Equal(ButtonType.Push, chars.Type);
        Assert.Equal("#MENU {File|Open}", chars.Script);
        Assert.Equal("CHAR", chars.GetExtension("button.image"));
        var rescue = One<Button>(r, b => b.Type == ButtonType.Toggle);
        Assert.Equal("Rescue", rescue.Caption);
        Assert.Equal("Join", rescue.OffCaption);
        Assert.Equal("em is now auto-rescuing", rescue.Script);
        Assert.Equal("em is now auto-joining", rescue.OffScript);
        Assert.Equal("@autoresc", rescue.Variable);
        Assert.Equal("Hp: @hp", One<StatusBarItem>(r).Expression);
    }

    [Fact]
    public void Unknown_option_bytes_are_reported()
    {
        var r = Import(new ZMudFixture().Trigger("x", "y", unknownByte4: 1));
        Assert.Contains(r.Warnings, w => w.Code == ImportWarningCodes.UnverifiedBits && w.Message.Contains("byte 4"));
    }

    [Fact]
    public void A_truncated_file_is_a_settings_import_error()
    {
        var bytes = new ZMudFixture().Alias("abc", "def").Alias("ghi", "jkl").ToBytes();
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"azmud-{Guid.NewGuid():N}.mud");
        File.WriteAllBytes(path, bytes[..60]);
        Assert.Throws<SettingsImportException>(() => SettingsImporter.Import(path));
    }

    // ---------------------------------------------------------------- the zMUD 7.21 files (local only)

    private static string Zmud(params string[] parts) => System.IO.Path.Combine([Samples.Dir("downloads", "zmud721")!, .. parts]);

    [SamplesFact("downloads/zmud721")]
    public void Every_shipped_mud_file_decodes_to_its_end_of_settings()
    {
        foreach (var name in new[] { "default.mud", "global.mud", "Sample/Sample.mud", "Sample/Tell.mud", "Sample/Gossip.mud", "Sample/Group.mud" })
        {
            var path = Zmud(name.Split('/'));
            if (!File.Exists(path)) continue;
            var f = ZMudSettingsFile.Read(path);
            Assert.True(f.UnknownBytes.Count == 0, name + ": " + string.Join("; ", f.UnknownBytes));
            Assert.Equal("Courier", f.FontName);
            Assert.Equal(SettingsFormat.ZMudSettings, SettingsImporter.DetectFormat(path));
        }
    }

    [SamplesFact("downloads/zmud721")]
    public void The_sample_character_imports_every_setting()
    {
        var path = Zmud("Sample", "Sample.mud");
        if (!File.Exists(path)) return;
        var f = ZMudSettingsFile.Read(path);
        Assert.Equal(ZMudLayout.Current, f.Layout);
        Assert.Equal((14, 16, 24, 24, 11, 36, 8), (f.Classes.Count, f.Macros.Count, f.Aliases.Count, f.Variables.Count, f.Paths.Count, f.Triggers.Count, f.Buttons.Count));

        var r = SettingsImporter.Import(path);
        Assert.Equal(23, r.Profile.All<Alias>().Count());
        Assert.Equal("onConnect", One<EventSetting>(r).EventName);
        Assert.Equal(35, r.Profile.All<Trigger>().Count());
        Assert.Equal("-*10:00", One<Alarm>(r).TimeSpec);
        Assert.Equal(16, r.Profile.All<Macro>().Count());
        Assert.Equal("emote whistles the theme to Jeopardy", One<Macro>(r, m => m.Key == "ALT-J").Script);
        Assert.Equal(8, r.Profile.All<Button>().Count());
        Assert.Equal("drink @container", One<Alias>(r, a => a.Name == "dj").Script);
        Assert.Equal("2s13ws2wnwu", One<PathSetting>(r, p => p.Name == "spider").Speedwalk);
        Assert.Equal(TriggerFlags.OnPrompt, One<Trigger>(r, t => t.Pattern == "^Password: ").Flags);
        Assert.Equal("Autolog", One<Trigger>(r, t => t.Pattern == "^Password: ").Parent!.Name);
        Assert.StartsWith("Hp: @hp", One<StatusBarItem>(r).Expression);
        Assert.Equal(["Automapper", "AutomapperAll", "Directions", "DirectionsDiag", "Keypad", "KeypadDiag"],
            r.Profile.Root.FindClass("System")!.Children.OfType<ClassFolder>().Select(c => c.Name).Order());
    }

    [SamplesFact("downloads/zmud721")]
    public void The_default_settings_have_the_keypad_and_the_directions()
    {
        var path = Zmud("default.mud");
        if (!File.Exists(path)) return;
        var r = SettingsImporter.Import(path);
        Assert.Equal(11, r.Profile.All<Macro>().Count());
        Assert.Equal("nw", One<Macro>(r, m => m.Key == "KEY7").Script);
        Assert.Equal(10, r.Directions.Count);
        Assert.Equal(["n", "north"], r.Directions.Single(d => d.Character == "n").Commands);
        Assert.Equal("~recall %-1;#RECALL", One<Alias>(r, a => a.Name == "recall").Script);
    }
}
