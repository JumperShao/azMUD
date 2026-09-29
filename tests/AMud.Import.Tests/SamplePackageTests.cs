using System.Text;
using AMud.Core.Model;
using AMud.Import.Cmud;
using AMud.Import.Native;
using AMud.Import.Package;
using AMud.Import.Tests.Support;
using Xunit.Abstractions;
using EventHandler = AMud.Core.Model.EventHandler;

namespace AMud.Import.Tests;

/// <summary>Integration tests over the local-only real cMUD packages in references/ (skipped when absent).</summary>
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
        n += d.Directions.Count(x => x.PackageRow is not null) + d.Locations.Count(x => x.PackageRow is not null) + d.Unsupported.Count;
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
        var objects = p.All<ClassFolder>().Count(f => r.Data.Get(f)?.ObjectType is not null);
        Add("windows/modules", objects + (r.Data.Get(p.Root)?.ObjectType is not null ? 1 : 0));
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
        Add("events", p.All<EventHandler>().Count());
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
        Assert.Equal(MapDirection.NorthWest, nw.MapDirection);
        Assert.Equal("l", nw.ReverseCharacter);
        Assert.Equal(new[] { "nw", "northwest" }, nw.Commands);
        Assert.Equal("Defines standard English directions.", dirs.Metadata!.Description);
        Assert.Equal("DirectionsDiag", dirs.Profile.All<ClassFolder>().Single(f => f.Id == nw.ParentId).Name);

        var keypad = CmudPackageReader.Read(Path.Combine(dir, "English Keypad.pkg"));
        var k8 = keypad.Profile.All<Macro>().Single(m => m.Key == "KEY8");
        Assert.Equal("n", k8.Script);
        Assert.Equal(CmudMacroOptions.Send | CmudMacroOptions.DaisyChain, keypad.Data.Get(k8)!.MacroOptions);
        Assert.Equal(11, keypad.Profile.All<Macro>().Count());

        var mapper = CmudPackageReader.Read(Path.Combine(dir, "Mapper.pkg"));
        var module = mapper.Root.FindClass("Mapper")!;
        Assert.Equal(CmudObjectType.Module, mapper.Data.Get(module)!.ObjectType);
        var mapData = mapper.Profile.All<Variable>().Single(v => v.Name == "mapData");
        Assert.Equal(VariableType.Record, mapData.Type);
        Assert.Equal("Mapper/Data", mapData.ClassPath);
        Assert.StartsWith("exits=ESW|", mapData.Value);
        var next = mapper.Profile.All<Trigger>().Single(t => t.Name == "nextPage");
        Assert.Equal("$", next.Pattern);
        Assert.True(next.Has(TriggerFlags.OnInput));
        Assert.False(next.Enabled);
        Assert.Equal("roomKey", mapper.Data.Get(mapper.Profile.All<Alias>().Single(a => a.Name == "rrun"))!.ArgList);
        Assert.Equal(12, mapper.Profile.All<Macro>().Count(m => m.Key.StartsWith('F')));
        var onPrompt = mapper.Profile.All<EventHandler>().Single(e => e.EventName == "onPrompt");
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
        var windows = r.Root.Children.OfType<ClassFolder>().Where(f => r.Data.Get(f)?.ObjectType == CmudObjectType.Window).Select(f => f.Name).ToList();
        Assert.Equal(new[] { "Ftalk", "Clan", "Group", "Helper", "Personal" }, windows);
        var map = r.Root.FindClass("AardMap Map")!;
        Assert.Equal(CmudObjectType.Map, r.Data.Get(map)!.ObjectType);
        var loc = Assert.Single(r.Locations);
        Assert.Equal("forestseer", loc.Name);
        Assert.Equal("11916", loc.RoomId);
        Assert.Equal(r.Data.Get(map)!.Guid, loc.MapGuid);
        Assert.Equal("#sendprompt %char(8)", r.Profile.All<Trigger>().Single(t => t.Pattern == "glaze over").Script);
        // Aardwolf colour-code preferences are kept in the config table.
        Assert.Equal("@F", r.Data.FindConfig(ConfigIds.ColorCodePrefix)!.ValStr);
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
