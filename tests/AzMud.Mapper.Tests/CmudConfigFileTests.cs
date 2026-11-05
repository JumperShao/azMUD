using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using Xunit.Abstractions;

namespace AzMud.Mapper.Tests;

/// <summary>
/// cMUD's per-map files next to the <c>.dbm</c>: the binary mapper configuration (<c>.zfg</c>) and the Map Preferences
/// keys of the <c>.ini</c> (docs/formats/cmud-other-files.md §1–2).
/// </summary>
public sealed class CmudConfigFileTests(ITestOutputHelper output)
{
    /// <summary>A version-214 <c>.zfg</c> laid out like the user's 2021 sample.</summary>
    internal static byte[] Zfg214(string exitKeyword, string promptPattern, bool perl = true)
    {
        var b = new List<byte> { 0xD6 };
        foreach (var n in new[] { 0, -1, -1, 0, 0, 1, 0 }) b.AddRange(BitConverter.GetBytes(n));
        b.AddRange([0, 0, 0, 0, 0, 0, 0, 1, 0, 0]);
        void Str(string s)
        {
            b.AddRange(BitConverter.GetBytes((ushort)s.Length));
            b.AddRange(System.Text.Encoding.ASCII.GetBytes(s));
        }
        Str(exitKeyword);
        b.AddRange([0, 1, 0, 0, 0, 0, 2, (byte)'s', 0, 0, 0, 0, 1]);
        Str(promptPattern);
        b.AddRange([0, (byte)(perl ? 1 : 0), 0, 0, 0, 0, 0, 0]);
        return b.ToArray();
    }

    [Fact]
    public void A_version_214_zfg_gives_its_exit_keyword_prompt_pattern_and_numbers()
    {
        var bytes = Zfg214("exit", @"^\[ \w+\: \w+    \]");
        Assert.Equal(87, bytes.Length); // the size of the 2021 sample
        var zfg = CmudMapperConfigFile.Parse(bytes)!;
        Assert.True(zfg.IsDecoded);
        Assert.False(zfg.IsBlank);
        Assert.Equal(214, zfg.Version);
        Assert.Equal("exit", zfg.ExitKeyword);
        Assert.Equal(@"^\[ \w+\: \w+    \]", zfg.PromptPattern);
        Assert.True(zfg.PromptIsRegex);
        Assert.Equal([0, -1, -1, 0, 0, 1, 0], zfg.Numbers);

        // Other lengths of the two strings move the fields after them.
        var longer = CmudMapperConfigFile.Parse(Zfg214("obvious exits", "*>", perl: false))!;
        Assert.Equal(("obvious exits", "*>", false), (longer.ExitKeyword, longer.PromptPattern, longer.PromptIsRegex));
        Assert.True(CmudMapperConfigFile.IsBinary(bytes));
    }

    [Fact]
    public void Blank_truncated_and_unknown_zfg_files_are_reported_not_misread()
    {
        var blank = CmudMapperConfigFile.Parse([0xD3, .. new byte[60]])!; // the 2009 samples
        Assert.True(blank.IsBlank);
        Assert.Equal(211, blank.Version);
        Assert.Equal("", blank.PromptPattern);
        Assert.Null(CmudMapperConfigFile.Parse([]));
        var bytes = Zfg214("exit", "^>");
        Assert.False(CmudMapperConfigFile.Parse(bytes[..^3])!.IsDecoded); // truncated
        bytes[0] = 0xD7;
        Assert.False(CmudMapperConfigFile.Parse(bytes)!.IsDecoded); // a version whose layout is not known
        Assert.False(CmudMapperConfigFile.IsBinary("[Mapper]\r\ncapture=Text\r\n"u8));
    }

    [Fact]
    public void The_real_zfg_files_decode()
    {
        var path = TestMaps.Reference("new-cmud/CMUD/Aardwolf/aardwolf.zfg");
        if (path is null)
        {
            output.WriteLine("testData/new-cmud/CMUD/Aardwolf/aardwolf.zfg not present; skipped.");
            return;
        }
        var zfg = CmudMapperConfigFile.Load(path)!;
        Assert.True(zfg.IsDecoded);
        Assert.Equal("exit", zfg.ExitKeyword);
        Assert.Equal(@"^\[ \w+\: \w+    \]", zfg.PromptPattern);
        Assert.Equal(Zfg214(zfg.ExitKeyword, zfg.PromptPattern), File.ReadAllBytes(path)); // the layout accounts for every byte
        if (TestMaps.Reference("aardmap.zfg") is { } old) Assert.True(CmudMapperConfigFile.Load(old)!.IsBlank);
    }

    [Fact]
    public void Map_preferences_read_the_speedwalking_and_prompt_keys()
    {
        var p = MapPreferences.Parse("[Options]\r\nMaxSteps=5\r\nDoubleSpeed=0\r\nWarnWalk=0\r\nWalkRefresh=1\r\nPromptStepSafe=1\r\n" +
                                     "PromptStepSlow=0\r\nBlankPrompt=0\r\nAutoDiag=1\r\nShowOutput=0\r\nDrawPaused=0\r\nTrackWindow=0\r\n" +
                                     "ColorvNum=1\r\nRealCol=255\r\nRoomHint=<name>\\n#<id>\r\n");
        Assert.Equal(5, p.MaxSteps);
        Assert.False(p.DoubleSpeed);
        Assert.False(p.WarnWalk);
        Assert.True(p.WalkRefresh);
        Assert.Equal((true, false, false), (p.PromptStepSafe, p.PromptStepSlow, p.BlankPrompt));
        Assert.True(p.AutoDiag);
        Assert.Equal((false, false, false), (p.ShowOutput, p.DrawPaused, p.TrackWindow));
        Assert.True(p.ColorRoomsWithoutRealVnum);
        Assert.Equal(255, p.RealVnumColor.Value);
        Assert.Equal(@"<name>\n#<id>", p.RoomHint);

        // Defaults are cMUD's; a negative step count is none.
        var d = new MapPreferences();
        Assert.Equal((0, true, true, true), (d.MaxSteps, d.DoubleSpeed, d.PromptStepSlow, d.BlankPrompt));
        Assert.Equal(0, MapPreferences.Parse("[Options]\r\nMaxSteps=-3\r\n").MaxSteps);
    }

    [Fact]
    public void The_safe_walk_burst_defaults_to_the_maps_MaxSteps_until_the_session_sets_one()
    {
        var options = new Dictionary<string, string>();
        var s = MapperSettings.Load(options);
        Assert.Null(s.SafeWalkBurst); // the map's MaxSteps applies (SessionMapper.WalkTo)
        s.Save(options);
        Assert.False(options.ContainsKey(MapperSettings.KeyPrefix + "walk.burst"));
        s.SafeWalkBurst = 0; // the session asks for "all at once" whatever the map says
        s.Save(options);
        Assert.Equal("0", options[MapperSettings.KeyPrefix + "walk.burst"]);
        Assert.Equal(0, MapperSettings.Load(options).SafeWalkBurst);
    }

    [Fact]
    public void Saving_map_preferences_writes_only_what_changed_and_keeps_the_other_keys()
    {
        var dir = Path.Combine(Path.GetTempPath(), "azmud-mapper-tests", "ini-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var ini = Path.Combine(dir, "Map.ini");
        File.WriteAllText(ini, "[Options]\r\nDoubleSpeed=1\r\nMaxSteps=0\r\nShowNearby2=0\r\nSplitSize=150\r\n[Config]\r\naardwolf.zfg=\r\n");
        var original = MapPreferences.Load(ini);
        var edited = original.Clone();
        edited.MaxSteps = 8;
        Assert.Equal(1, edited.SaveChanges(ini, original));
        var text = File.ReadAllText(ini);
        Assert.Contains("MaxSteps=8\r\n", text);
        Assert.Contains("SplitSize=150\r\n", text); // a key azMUD does not model
        Assert.Contains("[Config]\r\naardwolf.zfg=\r\n", text);
        Assert.Equal(8, MapPreferences.Load(ini).MaxSteps);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void The_real_2021_map_ini_is_read()
    {
        var path = TestMaps.Reference("new-cmud/CMUD/Aardwolf/Aardwolf.dbm");
        if (path is null)
        {
            output.WriteLine("testData/new-cmud/CMUD/Aardwolf/Aardwolf.dbm not present; skipped.");
            return;
        }
        var p = MapPreferences.ForMap(path);
        Assert.Equal((0, true, true, 1), (p.MaxSteps, p.DoubleSpeed, p.WarnWalk, p.MapSpeed));
        Assert.Equal((false, true, true), (p.PromptStepSafe, p.PromptStepSlow, p.BlankPrompt));
        Assert.Equal((5, true, 538), (p.StartRoom, p.DoStart, p.RecallRoom));
        Assert.Equal(@"<name>\n#<id>", p.RoomHint);
        Assert.Equal(8421504, p.RealVnumColor.Value);
        Assert.Equal("door", p.DefaultDoor);
        Assert.Equal("door", p.ToPathOptions().DefaultDoorName);
    }
}
