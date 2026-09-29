using AMud.Core.Mapping;
using AMud.Core.Model;
using AMud.Core.Text;
using AMud.Import.Cmud;
using AMud.Import.Package;
using AMud.Import.Tests.Support;
using Microsoft.Data.Sqlite;


namespace AMud.Import.Tests;

public sealed class PackageWriterTests
{
    [Fact]
    public void Read_write_read_is_deep_equal()
    {
        var src = SyntheticPackage.BuildEverything();
        var a = CmudPackageReader.Read(src);
        var dst = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(a.Profile, dst);
        var b = CmudPackageReader.Read(dst);
        Assert.Empty(ProfileComparer.Diff(a.Profile, b.Profile, compareRows: true, compareIds: true));
    }

    [Fact]
    public void Rewritten_package_has_identical_settings_rows()
    {
        var src = SyntheticPackage.BuildEverything();
        var dst = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(CmudPackageReader.Read(src).Profile, dst);
        AssertSameRows(src, dst);
    }

    internal static void AssertSameRows(string expectedPkg, string actualPkg)
    {
        var x = Samples.Rows(expectedPkg);
        var y = Samples.Rows(actualPkg);
        Assert.Equal(x.Keys.Order(), y.Keys.Order());
        var diffs = new List<string>();
        foreach (var (id, r) in x)
        {
            var s = y[id];
            if (!r.ContentEquals(s)) diffs.Add($"row {id}:\n  expected {Dump(r)}\n  actual   {Dump(s)}");
        }
        using (var cx = Open(expectedPkg))
        using (var cy = Open(actualPkg))
        {
            foreach (var (table, order) in new[] { ("config", "pid"), ("desc", "id"), ("views", "id") })
            {
                var tx = Dump(cx, table, order);
                var ty = Dump(cy, table, order);
                if (tx != ty) diffs.Add($"{table} table differs:\n  expected {tx}\n  actual   {ty}");
            }
        }
        Assert.True(diffs.Count == 0, string.Join("\n", diffs));
    }

    private static SqliteConnection Open(string path)
    {
        var c = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        c.Open();
        return c;
    }

    private static string Dump(SqliteConnection c, string table, string order)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT * FROM [{table}] ORDER BY {order}";
        var sb = new System.Text.StringBuilder();
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            for (var i = 0; i < r.FieldCount; i++)
                sb.Append(r.IsDBNull(i) ? "NULL" : r.GetValue(i) is string s ? $"'{s}'" : r.GetValue(i)).Append(i + 1 < r.FieldCount ? "," : "; ");
        }
        return sb.ToString();
    }

    private static string Dump(CmudRow r) =>
        string.Join(" ", CmudRow.ColumnNames.Zip(r.ToDbValues(), (n, v) => $"{n}={(v is DBNull ? "NULL" : v is string s ? $"'{s}'" : v)}"));

    [Fact]
    public void Written_file_has_the_cmud_schema()
    {
        var p = new Profile { Name = "Blank" };
        var path = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(p, path);
        using var c = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT sql FROM sqlite_master WHERE sql IS NOT NULL ORDER BY name";
        var sqls = new List<string>();
        using (var r = cmd.ExecuteReader()) while (r.Read()) sqls.Add(r.GetString(0));
        Assert.Equal(CmudPackageWriter.Schema.Order(), sqls.Order());
        cmd.CommandText = "PRAGMA page_size";
        Assert.Equal(1024L, cmd.ExecuteScalar());
        cmd.CommandText = "SELECT id, kind, parent, flag, enabled, name FROM settings";
        using (var r = cmd.ExecuteReader())
        {
            Assert.True(r.Read());
            Assert.Equal(0L, r.GetInt64(0));
            Assert.Equal(0L, r.GetInt64(1));
            Assert.Equal(1048575L, r.GetInt64(2));
            Assert.Equal(128L, r.GetInt64(3));
            Assert.Equal(-1L, r.GetInt64(4));
            Assert.Equal("Blank", r.GetString(5));
        }
        cmd.CommandText = "SELECT pid, id, parent, valint FROM config";
        using (var r = cmd.ExecuteReader())
        {
            Assert.True(r.Read());
            Assert.Equal(1L, r.GetInt64(0));
            Assert.Equal(0L, r.GetInt64(1));
            Assert.True(r.IsDBNull(2));
            Assert.Equal(3L, r.GetInt64(3));
            Assert.False(r.Read());
        }
        cmd.CommandText = "SELECT name, desc FROM desc";
        using (var r = cmd.ExecuteReader())
        {
            Assert.True(r.Read());
            Assert.Equal("Blank", r.GetString(0));
            Assert.Equal("<minvers>300</minvers><maxvers>399</maxvers>", r.GetString(1));
        }
    }

    /// <summary>A profile built in code (as aMUD would create it) survives export and re-import.</summary>
    [Fact]
    public void Profile_built_in_code_round_trips()
    {
        var p = BuildProfile();
        var path = TempFiles.NewPath(".pkg");
        var w = CmudPackageWriter.Write(p, path);
        Assert.True(w.RowCount > 10);
        var back = CmudPackageReader.Read(path).Profile;
        var diffs = ProfileComparer.Diff(p, back, compareRows: false);
        // Guids generated on export for new objects, and the case-sensitive flag (no known pkg bit), are compared separately.
        diffs.RemoveAll(d => d.Contains(".Guid: '' != '{") || d.Contains("/cased[") || d == "root.ObjectType: 'Class' != 'Window'");
        Assert.True(diffs.Count == 0, string.Join("\n", diffs));
        Assert.StartsWith("{", back.Root.FindClass("Lib")!.Guid);

        var t = back.All<Trigger>().Single(x => x.Name == "multi");
        Assert.Equal(3, t.Conditions.Count);
        Assert.Equal(TriggerConditionType.Alarm, t.Conditions[2].ConditionType);
        Assert.Equal("blue", t.Conditions[0].LineColor);
        Assert.Equal("60", back.All<Button>().Single(b => b.Name == "b1").GetExtension("button.width"));
        Assert.Contains(w.Warnings, x => x.Code == ImportWarningCodes.UnverifiedMultiState);
        Assert.Contains(w.Warnings, x => x.Code == ImportWarningCodes.NotRepresentable && x.Message.Contains("CaseSensitive"));
    }

    [Fact]
    public void Edits_after_import_are_written()
    {
        var a = CmudPackageReader.Read(SyntheticPackage.BuildEverything());
        var p = a.Profile;
        var kk = p.All<Alias>().Single(x => x.Name == "kk");
        kk.Script = "kill %1";
        var t = p.All<Trigger>().Single(x => x.Pattern == "glaze over");
        t.Flags |= TriggerFlags.OnPrompt;
        t.PatternType = TriggerPatternType.Regex;
        p.Root.FindClass("Combat")!.Add(new Variable { Name = "fresh", Value = "1", Type = VariableType.Integer });
        p.All<ClassFolder>().Single(f => f.Name == "Healing").Enabled = true;
        p.All<DirectionSetting>().Single(d => d.Character == "n").Commands.Add("n!");
        p.MapFile = "/some/where/Other.dbm";
        p.Character = null;

        var path = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(p, path);
        var b = CmudPackageReader.Read(path);
        Assert.Equal("kill %1", b.Profile.All<Alias>().Single(x => x.Name == "kk").Script);
        var t2 = b.Profile.All<Trigger>().Single(x => x.Pattern == "glaze over");
        Assert.Equal(TriggerFlags.OnLine | TriggerFlags.OnPrompt, t2.Flags);
        Assert.Equal(TriggerPatternType.Regex, t2.PatternType);
        Assert.Equal(137L | 2 | 64, b.Data.Get(t2)!.PackageRow!.Opt.Value); // unknown bits 128|8 kept
        var fresh = b.Profile.All<Variable>().Single(v => v.Name == "fresh");
        Assert.Equal(VariableType.Integer, fresh.Type);
        Assert.Equal("Combat", fresh.ClassPath);
        Assert.True(b.Profile.All<ClassFolder>().Single(f => f.Name == "Healing").Enabled);
        Assert.Equal(new[] { "n", "north", "n!" }, b.Directions.Single(d => d.Character == "n").Commands);
        Assert.Equal("Other.dbm", b.Profile.MapFile);
        Assert.Null(b.Profile.Character);
        // New row gets a fresh id above the existing ones; scripts are written with CRLF.
        Assert.True(b.Data.Get(fresh)!.PackageRow!.Id > 900);
        Assert.Equal("kill %1", b.Data.Get(b.Profile.All<Alias>().Single(x => x.Name == "kk"))!.PackageRow!.Val);
    }

    [Fact]
    public void New_scripts_are_written_with_crlf()
    {
        var p = new Profile { Name = "S" };
        p.Root.Add(new Alias { Name = "two", Script = "a\nb" });
        var path = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(p, path);
        Assert.Equal("a\r\nb", Samples.Rows(path).Values.Single(r => r.Name == "two").Val);
        Assert.Equal("a\nb", CmudPackageReader.Read(path).Profile.All<Alias>().Single().Script);
    }

    [Fact]
    public void Library_profile_without_root_content_writes_only_modules()
    {
        var p = new Profile { Name = "Mapper" };
        var m = p.Root.Add(new ClassFolder { Name = "Mapper", ObjectType = ClassObjectType.Module });
        m.Add(new Alias { Name = "lr", Script = "x" });
        var path = TempFiles.NewPath(".pkg");
        CmudPackageWriter.Write(p, path);
        var rows = Samples.Rows(path);
        var mod = rows.Values.Single(r => r.Kind.Value == 0);
        Assert.Equal(320, mod.Opt.Value);
        Assert.Equal(1048575, mod.Parent.Value);
        var alias = rows.Values.Single(r => r.Kind.Value == 2);
        Assert.Equal(mod.Id, alias.Parent.Value);
        Assert.Equal(mod.Id, alias.PkgId.Value);
    }

    internal static Profile BuildProfile()
    {
        var p = new Profile { Name = "Coded", Host = "mud.example.org", Port = 4000, MapFile = "coded.dbm", Character = "hero" };
        var combat = p.Root.Add(new ClassFolder { Name = "Combat", Flags = ClassFlags.EnableOnConnect | ClassFlags.Remove, OnEnableScript = "#echo on" });
        var inner = combat.Add(new ClassFolder { Name = "Inner", Enabled = false, Comment = "notes" });
        var kk = combat.Add(new Alias { Name = "kk", Script = "kill %1\nkick %1", Priority = 10 });
        kk.Parameters.Add("$target");
        inner.Add(new Variable { Name = "hp", Value = "100", Type = VariableType.Integer, DefaultValue = "50" });
        inner.Add(new Variable { Name = "list", Value = "a|b", Type = VariableType.StringList });
        inner.Add(new Variable { Name = "rec", Value = "a=1|b=2", Type = VariableType.Record });
        inner.Add(new Variable { Name = "lit", Value = "@x", Type = VariableType.String });
        inner.Add(new Variable { Name = "exp", Value = "@x", Type = VariableType.ExpandedString });
        inner.Add(new Variable { Name = "flt", Value = "1.5", Type = VariableType.Float });
        inner.Add(new Variable { Name = "arr", Value = "x", Type = VariableType.Array });
        var vf = inner.Add(new Variable { Name = "half", Value = "%1/2", Type = VariableType.ExpandedString });
        vf.Parameters.Add("$n");
        p.Root.Add(new PathSetting { Name = "shop", Speedwalk = "3n2w" });
        p.Root.Add(new Trigger { Pattern = "^You are hungry", Script = "eat", Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt });
        p.Root.Add(new Trigger { Name = "rx", Pattern = @"^(\w+) tells you", Script = "reply", PatternType = TriggerPatternType.Regex, Flags = TriggerFlags.OnLine | TriggerFlags.MatchColor, LineColor = "red" });
        p.Root.Add(new Trigger { Name = "input", Pattern = "^h$", Script = "cast heal", Flags = TriggerFlags.OnInput | TriggerFlags.OnLine, TriggerType = TriggerConditionType.CommandInput });
        p.Root.Add(new Trigger { Name = "cased", Pattern = "Zugg", Script = "wave", Flags = TriggerFlags.OnLine | TriggerFlags.CaseSensitive });
        p.Root.Add(new Trigger { Name = "expr", Pattern = "@hp < 10", Script = "flee", TriggerType = TriggerConditionType.Expression });
        p.Root.Add(new Trigger { Name = "loop", Pattern = "@on", Script = "go", TriggerType = TriggerConditionType.LoopExpression, Param = 4 });
        p.Root.Add(new Trigger { Name = "mxp", Pattern = "color red", Script = "x", TriggerType = TriggerConditionType.Mxp });
        var multi = p.Root.Add(new Trigger { Name = "multi", Pattern = "^start", Script = "a" });
        multi.Conditions.Add(new TriggerCondition { Pattern = "^end", Script = "b", ConditionType = TriggerConditionType.WithinLines, Param = 3, LineColor = "blue" });
        multi.Conditions.Add(new TriggerCondition { Pattern = "", Script = "c", ConditionType = TriggerConditionType.Wait, Param = 500 });
        multi.Conditions.Add(new TriggerCondition { Pattern = "*10", Script = "d", ConditionType = TriggerConditionType.Alarm });
        p.Root.Add(new Alarm { Name = "tick", TimeSpec = "*30", Script = "save" });
        p.Root.Add(new Macro { Key = "F5", Script = "look" });
        p.Root.Add(new Macro { Key = "CTRL-KEY8", Script = "north", Options = MacroOptions.DaisyChain | MacroOptions.Send });
        p.Root.Add(new Macro { Key = "F6", Script = "cast ", Options = MacroOptions.Append });
        var go = p.Root.Add(new Button { Name = "b1", Caption = "Go", Script = "go", Variable = "goState", ToolTip = "Go now" });
        go.SetExtension("button.width", "60");
        go.SetExtension("button.color", "red");
        p.Root.Add(new Button { Caption = "Auto", Script = "#t+ a", IsToggle = true, OffCaption = "Man", OffScript = "#t- a" });
        p.Root.Add(new Button { Caption = "-", Type = ButtonType.Separator });
        var hpg = p.Root.Add(new Gauge { Name = "hpg", Caption = "HP", ValueExpression = "@hp", MaxExpression = "@maxhp", LowExpression = "@maxhp/5", Color = "red" });
        hpg.SetExtension("gauge.lowColor", "yellow");
        hpg.SetExtension("gauge.backColor", "#202020");
        p.Root.Add(new StatusBarItem { Name = "st", Expression = "HP: @hp" });
        var ev = p.Root.Add(new EventSetting { EventName = "onKill", Name = "killHandler", Script = "#say $who", Language = ScriptLanguage.Lua });
        ev.Parameters.Add("$who");
        var fn = p.Root.Add(new FunctionSetting { Name = "MySum", Script = "#RETURN ($a+$b)" });
        fn.Parameters.AddRange(["$a", "$b"]);
        p.Root.Add(new MenuItem { Name = "killmenu", Caption = "Kill", Script = "kill %selword", SubMenuClass = "Targets" });
        p.Root.Add(new TabWord { Name = "zugg", Value = "Zugg the Great" });
        var n = combat.Add(new DirectionSetting { Character = "n", ReverseCharacter = "s", MapDirection = Direction.North, Priority = 20 });
        n.Commands.AddRange(["n", "north"]);
        var portal = p.Root.Add(new DirectionSetting { Character = "p", MapDirection = null });
        portal.Commands.Add("enter portal");
        p.Root.Add(new LocationSetting { Name = "me", Color = new RgbColor(255, 0, 0), RoomId = 42, MapGuid = "{X}" });
        // Modules are package-root objects: cMUD lists them after the session window's settings.
        var lib = p.Root.Add(new ClassFolder { Name = "Lib", ObjectType = ClassObjectType.Module });
        lib.Add(new Alias { Name = "libalias", Script = "x" });
        return p;
    }
}
