using System.Text;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.Import.Cmud;
using AzMud.Import.Native;
using AzMud.Import.Package;
using AzMud.Import.Tests.Support;
using Xunit.Abstractions;


namespace AzMud.Import.Tests;

/// <summary>Integration tests over the local-only real cMUD packages in testData/ (skipped when absent).</summary>
public sealed class SamplePackageTests
{
    private readonly ITestOutputHelper _out;

    public SamplePackageTests(ITestOutputHelper output) => _out = output;

    [SamplesFact("Packages")]
    public void Every_sample_package_imports_counts_match_and_round_trips()
    {
        var summary = new StringBuilder();
        var failures = new List<string>();
        foreach (var pkg in Samples.Sqlite3Packages())
        {
            var name = Samples.RelativeName(pkg);
            var r = CmudPackageReader.Read(pkg);

            // Counts by kind equal SELECT COUNT(*) GROUP BY kind.
            var expected = Samples.CountByKind(pkg);
            if (!expected.OrderBy(k => k.Key).SequenceEqual(r.RowCountsByKind.OrderBy(k => k.Key)))
                failures.Add($"{name}: kind counts differ");

            // Every row is represented exactly once in the model.
            var represented = CountRepresented(r);
            if (represented != expected.Values.Sum()) failures.Add($"{name}: {represented} rows represented, {expected.Values.Sum()} in file");

            if (r.Warnings.Any(w => w.Code == ImportWarningCodes.UnknownKind)) failures.Add($"{name}: unknown kind warnings");
            if (r.Warnings.Any(w => w.Severity >= ImportWarningSeverity.Warning)) failures.Add($"{name}: warnings: {string.Join("; ", r.WarningsAtLeast(ImportWarningSeverity.Warning))}");

            // pkg -> pkg: identical settings rows.
            var rewritten = TempFiles.NewPath(".pkg");
            CmudPackageWriter.Write(r.Profile, rewritten);
            try { PackageWriterTests.AssertSameRows(pkg, rewritten); }
            catch (Exception ex) { failures.Add($"{name}: pkg rewrite differs: {ex.Message}"); }

            // pkg -> native JSON -> pkg: identical settings rows.
            var json = NativeProfileSerializer.Serialize(r.Profile);
            var viaNative = TempFiles.NewPath(".pkg");
            CmudPackageWriter.Write(NativeProfileSerializer.Deserialize(json), viaNative);
            try { PackageWriterTests.AssertSameRows(pkg, viaNative); }
            catch (Exception ex) { failures.Add($"{name}: native round trip differs: {ex.Message}"); }

            summary.AppendLine(Summarize(name, r));
        }
        _out.WriteLine(summary.ToString());
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static int CountRepresented(PackageImportResult r)
    {
        var d = r.Data;
        var n = d.Items.Values.Count(e => e.PackageRow is not null);
        n += d.Items.Values.Sum(e => e.Conditions?.Count(c => c?.PackageRow is not null) ?? 0);
        n += d.Unsupported.Count;
        return n;
    }

    internal static string Summarize(string name, SettingsImportResult r)
    {
        var p = r.Profile;
        var parts = new List<string>();
        void Add(string label, int count)
        {
            if (count > 0) parts.Add($"{label} {count}");
        }
        var objects = p.All<ClassFolder>().Count(f => f.IsObject);
        Add("windows/modules", objects + (p.Root.IsObject ? 1 : 0));
        Add("classes", p.All<ClassFolder>().Count() - objects);
        Add("aliases", p.All<Alias>().Count());
        Add("variables", p.All<Variable>().Count());
        Add("paths", p.All<PathSetting>().Count());
        Add("triggers", p.All<Trigger>().Count());
        Add("trigger states", p.All<Trigger>().Sum(t => t.Conditions.Count));
        Add("alarms", p.All<Alarm>().Count());
        Add("macros", p.All<Macro>().Count());
        Add("buttons", p.All<Button>().Count());
        Add("gauges", p.All<Gauge>().Count());
        Add("status", p.All<StatusBarItem>().Count());
        Add("events", p.All<EventSetting>().Count());
        Add("functions", p.All<FunctionSetting>().Count());
        Add("menu items", p.All<MenuItem>().Count());
        Add("tab words", p.All<TabWord>().Count());
        Add("directions", r.Directions.Count);
        Add("locations", r.Locations.Count);
        Add("unsupported", r.Unsupported.Count);
        var kinds = r is PackageImportResult pr ? "; rows by kind {" + string.Join(", ", pr.RowCountsByKind.OrderBy(k => k.Key).Select(k => $"{k.Key}:{k.Value}")) + "}" : "";
        var warn = r.Warnings.GroupBy(w => $"{w.Severity}/{w.Code}").Select(g => $"{g.Key}×{g.Count()}");
        var conn = p.Host.Length > 0 ? $" host={p.Host}:{p.Port}" : "";
        var map = p.MapFile is null ? "" : $" map={Path.GetFileName(p.MapFile)}";
        var chr = p.Character is null ? "" : $" char={p.Character}";
        var meta = r.Metadata is { } m ? $" [\"{m.Name}\" v{m.Version} cMUD {m.MinVersion}-{m.MaxVersion}]" : "";
        return $"{name}{meta}: {(parts.Count == 0 ? "(no settings)" : string.Join(", ", parts))}{kinds}{conn}{map}{chr}; warnings: {(warn.Any() ? string.Join(", ", warn) : "none")}";
    }

    [SamplesFact("Packages")]
    public void Spot_check_known_settings()
    {
        var dir = Samples.PackagesDir!;

        var dirs = CmudPackageReader.Read(Path.Combine(dir, "English Directions.pkg"));
        Assert.Equal(10, dirs.Directions.Count);
        var nw = dirs.Directions.Single(d => d.Character == "h");
        Assert.Equal(Direction.NorthWest, nw.MapDirection);
        Assert.Equal("l", nw.ReverseCharacter);
        Assert.Equal(new[] { "nw", "northwest" }, nw.Commands);
        Assert.Equal("Defines standard English directions.", dirs.Metadata!.Description);
        Assert.Equal("DirectionsDiag", nw.Parent!.Name);

        var keypad = CmudPackageReader.Read(Path.Combine(dir, "English Keypad.pkg"));
        var k8 = keypad.Profile.All<Macro>().Single(m => m.Key == "KEY8");
        Assert.Equal("n", k8.Script);
        Assert.Equal(MacroOptions.Send | MacroOptions.DaisyChain, k8.Options);
        Assert.Equal(11, keypad.Profile.All<Macro>().Count());

        var mapper = CmudPackageReader.Read(Path.Combine(dir, "Mapper.pkg"));
        var module = mapper.Root.FindClass("Mapper")!;
        Assert.Equal(ClassObjectType.Module, module.ObjectType);
        var mapData = mapper.Profile.All<Variable>().Single(v => v.Name == "mapData");
        Assert.Equal(VariableType.Record, mapData.Type);
        Assert.Equal("Mapper/Data", mapData.ClassPath);
        Assert.StartsWith("exits=ESW|", mapData.Value);
        var next = mapper.Profile.All<Trigger>().Single(t => t.Name == "nextPage");
        Assert.Equal("$", next.Pattern);
        Assert.True(next.Has(TriggerFlags.OnInput));
        Assert.False(next.Enabled);
        Assert.Equal(["roomKey"], mapper.Profile.All<Alias>().Single(a => a.Name == "rrun").Parameters);
        Assert.Equal(TriggerConditionType.CommandInput, next.TriggerType);
        Assert.Equal(12, mapper.Profile.All<Macro>().Count(m => m.Key.StartsWith('F')));
        var onPrompt = mapper.Profile.All<EventSetting>().Single(e => e.EventName == "onPrompt");
        Assert.Equal(16, onPrompt.Parameters.Count);
        Assert.Equal("$tnl", onPrompt.Parameters[0]);

        var ev = CmudPackageReader.Read(Path.Combine(dir, "Eventhandler.pkg"));
        var spellOff = ev.Profile.All<Trigger>().Single(t => t.Name == "RaiseSpellOff");
        Assert.Equal(TriggerPatternType.Regex, spellOff.PatternType);
        Assert.Equal("Eventhandler/Triggers/Unsafe", spellOff.ClassPath);
        Assert.Equal("#gag\n#raiseevent onSpellOff %1", spellOff.Script);
        Assert.True(ev.Profile.All<Trigger>().Single(t => t.Name == "RaiseChannel").Has(TriggerFlags.MatchColor));
        Assert.False(ev.Root.FindClass("Eventhandler")!.FindClass("DefinedEvents")!.Enabled);

        var laser = CmudPackageReader.Read(Path.Combine(dir, "Lasertag.pkg")).Profile.All<Trigger>().Single();
        Assert.Equal("laser", laser.Name);
        Assert.True(laser.Has(TriggerFlags.OnInput));

        var channels = CmudPackageReader.Read(Path.Combine(dir, "Channels.pkg"));
        var cd = channels.Profile.All<Variable>().Single(v => v.Name == "channelData");
        Assert.Contains("clantalk", StringList.Parse(cd.Value).Select(i => i.Split('=')[0]));

        var urls = CmudPackageReader.Read(Path.Combine(dir, "Clickable URLs.pkg")).Profile.All<Trigger>().ToList();
        Assert.Equal(2, urls.Count);
        Assert.All(urls, t => Assert.Equal(TriggerPatternType.Regex, t.PatternType));
        Assert.All(urls, t => Assert.Equal("", t.Name)); // idname is the (truncated) pattern

        var aard = CmudPackageReader.Read(Path.Combine(dir, "Aardwolf.pkg"));
        Assert.Equal("Aardwolf", aard.Profile.Name);
        Assert.Equal(TriggerFlags.OnPrompt, aard.Profile.All<Trigger>().Single(t => t.Pattern.StartsWith("Password")).Flags);
        Assert.Equal("autolog", aard.Root.FindClass("autolog")!.Name);
        Assert.False(aard.Root.FindClass("autolog")!.Enabled);
    }

    [SamplesFact("aardwolf")]
    public void Aardwolf_session_package_windows_map_and_location()
    {
        var r = CmudPackageReader.Read(Path.Combine(Samples.AardwolfDir!, "aardwolf.pkg"));
        Assert.Equal("Aardwolf", r.Profile.Name);
        Assert.Equal("AardMap.dbm", r.Profile.MapFile);
        Assert.Equal("forestseer", r.Profile.Character);
        var windows = r.Root.Children.OfType<ClassFolder>().Where(f => f.ObjectType == ClassObjectType.Window).Select(f => f.Name).ToList();
        Assert.Equal(new[] { "Ftalk", "Clan", "Group", "Helper", "Personal" }, windows);
        var map = r.Root.FindClass("AardMap Map")!;
        Assert.Equal(ClassObjectType.Map, map.ObjectType);
        var loc = Assert.Single(r.Locations);
        Assert.Equal("forestseer", loc.Name);
        Assert.Equal(11916, loc.RoomId);
        Assert.Equal(new RgbColor(0, 0, 255), loc.Color);
        Assert.Equal(map.Guid, loc.MapGuid);
        Assert.Equal("#sendprompt %char(8)", r.Profile.All<Trigger>().Single(t => t.Pattern == "glaze over").Script);
        // Aardwolf colour-code preferences are mapped to the profile (and kept in the config table for export).
        Assert.Equal("@F", r.Data.FindConfig(ConfigIds.ColorCodePrefix)!.ValStr);
        Assert.True(r.Profile.ColorCodes.Enabled);
        Assert.Equal("@F", r.Profile.ColorCodes.Prefix);
        Assert.Equal(ColorCodeOptions.AardwolfCodes, r.Profile.ColorCodes.Codes);
        Assert.Equal("cmudicon", CmudPackageReader.Read(Path.Combine(Samples.PackagesDir!, "Aardwolf.pkg")).Profile.SessionIcon);
    }

    /// <summary>
    /// The user's 2021 cMUD 3.34 session package (<c>testData/new-cmud/CMUD/Aardwolf/Aardwolf.pkg</c>), the first sample
    /// with multi-state triggers, GMCP triggers, paths, functions, a menu item, record variables with a JSON form and
    /// Use Default variables (docs/formats/cmud-package-pkg.md §10).
    /// </summary>
    [SamplesFact("new-cmud/CMUD/Aardwolf")]
    public void Aardwolf_2021_session_package_multi_state_gmcp_and_json_variables()
    {
        var r = CmudPackageReader.Read(Path.Combine(Samples.Aardwolf2021Dir!, "Aardwolf.pkg"));
        var p = r.Profile;
        Assert.Equal("Aardwolf.dbm", p.MapFile);
        Assert.Equal("forestseer", p.Character);
        Assert.Equal(82, p.All<PathSetting>().Count());
        Assert.Equal(36, p.All<FunctionSetting>().Count());
        Assert.Equal(4, p.All<FunctionSetting>().Count(f => f.Language == ScriptLanguage.Lua));
        Assert.Equal("Add Mob", Assert.Single(p.All<MenuItem>()).Caption);

        // Multi-state triggers: 13 states in 7 triggers (parent = the trigger, owner = its class); states keep their IDs.
        var triggers = p.All<Trigger>().ToList();
        Assert.Equal(13, triggers.Sum(t => t.Conditions.Count));
        var quest = triggers.Single(t => t.Name == "onQRequest");
        Assert.Equal(6, quest.Conditions.Count);
        var prompt = triggers.Single(t => t.Name == "mainPromptTriggerLine1");
        Assert.Equal("mainPromptTriggerLine2", Assert.Single(prompt.Conditions).Name);
        var pup = triggers.Single(t => t.Name == "onPupTrig").Conditions.Single();
        Assert.Equal(("onPupComplete", TriggerConditionType.WithinLines, 8), (pup.Name, pup.ConditionType, pup.Param));

        // GMCP triggers (subkind 17): the pattern is the GMCP package name.
        var gmcp = triggers.Where(t => t.TriggerType == TriggerConditionType.Gmcp).Select(t => t.Pattern).Order().ToList();
        Assert.Equal(["comm.channel*", "room*"], gmcp);

        // Record variables: the JSON form is in userval, the default value in <defval>, opt bit 0 = Use Default.
        var map = p.All<Variable>().Single(v => v.Name == "MapData");
        Assert.Null(map.DefaultValue);
        Assert.StartsWith("{\"ExplorableRooms\":32902", map.GetExtension(CmudExtensions.Json));
        var movement = p.All<Variable>().Single(v => v.Name == "MovementData");
        Assert.Equal("InSpeedwalk=0|LastRoom=Unknown", movement.DefaultValue);
        Assert.False(movement.UseDefault);
        var tunes = p.All<Variable>().Single(v => v.Name == "myTunes");
        Assert.Equal(("0", true), (tunes.DefaultValue, tunes.UseDefault));

        // Directions: the reverse character is in userint only (opt 0), and read from there.
        var north = r.Directions.Single(d => d.Character == "n");
        Assert.Equal(("s", Direction.North), (north.ReverseCharacter, north.MapDirection));

        // The location marker points at a room of the 2021 map.
        Assert.Equal(11268, Assert.Single(r.Locations).RoomId);
        Assert.DoesNotContain(r.Warnings, w => w.Severity >= ImportWarningSeverity.Warning);
    }

    [SamplesFact("Packages")]
    public void Legacy_sqlite2_samples_are_rejected()
    {
        var legacy = Samples.LegacyFiles().ToList();
        Assert.NotEmpty(legacy);
        foreach (var f in legacy)
        {
            var ex = Assert.Throws<UnsupportedLegacyPackageException>(() => SettingsImporter.Import(f));
            _out.WriteLine($"{Samples.RelativeName(f)}: {ex.Message}");
        }
    }
}
