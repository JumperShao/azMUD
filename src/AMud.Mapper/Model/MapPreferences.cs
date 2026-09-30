using System.Globalization;
using AMud.Mapper.Pathing;

namespace AMud.Mapper.Model;

/// <summary>
/// cMUD mapper preferences, as stored in the map's <c>*.ini</c> next to the <c>.dbm</c> (<c>[Options]</c>,
/// <c>[Colors]</c>, <c>[Startup]</c>; see docs/formats/cmud-other-files.md §2). Defaults are cMUD's defaults.
/// </summary>
public sealed class MapPreferences
{
    // [Options]
    public bool AutoDoor { get; set; } = true;
    public bool SaveDoorPath { get; set; }
    public string DefaultDoor { get; set; } = "door";
    public bool SendDoorDir { get; set; }
    public bool ConnectStub { get; set; } = true;
    public bool AlwaysConnect { get; set; }
    public bool AutoConnect { get; set; }
    public bool ShowGrid { get; set; }
    public int GridInc { get; set; }
    public int GridIncY { get; set; }
    public bool UseRoomName { get; set; }
    public bool ShowRoomNum { get; set; }
    public bool ShowTested { get; set; }
    public bool DrawDoNotEnter { get; set; } = true;
    public bool FillAbove { get; set; }
    public bool FillBelow { get; set; } = true;
    public bool AutoCenter { get; set; }
    public bool ShowPath { get; set; } = true;
    public string LookCommand { get; set; } = "look";

    /// <summary>Speedwalk mode (<c>MapSpeed</c>, <c>%walkmode</c>): 0 fast, 1 safe (default), 2 slow (INFERRED).</summary>
    public int MapSpeed { get; set; } = 1;

    /// <summary>Parse mode (<c>ParseMode</c>, <c>%parsemode</c>): 0 full, 1 brief, 2 look (INFERRED key name).</summary>
    public int ParseMode { get; set; }
    public string FontName { get; set; } = "Segoe UI";
    public int FontSize { get; set; } = 9;
    public int FontStyle { get; set; }
    public CmudColor FontColor { get; set; } = new(0);

    // [Colors]
    /// <summary>Map background (<c>Color</c>; clNone = window colour, white).</summary>
    public CmudColor Background { get; set; } = CmudColor.None;
    /// <summary>Default room fill (<c>RoomCol</c>, silver).</summary>
    public CmudColor RoomColor { get; set; } = new(12632256);
    /// <summary>Link colour (<c>LineCol</c>, black).</summary>
    public CmudColor LineColor { get; set; } = new(0);
    /// <summary>Selection highlight (<c>SelectCol</c>, red).</summary>
    public CmudColor SelectColor { get; set; } = new(255);
    public CmudColor AboveColor { get; set; } = new(12632256);
    public CmudColor BelowColor { get; set; } = new(12632256);
    public CmudColor GridColor { get; set; } = new(12632256);
    public CmudColor HighlightColor { get; set; } = new(-16777196);
    public CmudColor DimColor { get; set; } = new(-16777200);
    public int MapHue { get; set; } = -1;

    // [Startup]
    public int StartRoom { get; set; }
    public int RecallRoom { get; set; }

    /// <summary>Raw key/values by "Section.Key", including keys not modelled above.</summary>
    public Dictionary<string, string> Raw { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A copy of these preferences.</summary>
    public MapPreferences Clone()
    {
        var copy = (MapPreferences)MemberwiseClone();
        copy.Raw = new Dictionary<string, string>(Raw, StringComparer.OrdinalIgnoreCase);
        return copy;
    }

    /// <summary>Path options implied by these preferences.</summary>
    public PathOptions ToPathOptions() => new()
    {
        SendDoorCommands = AutoDoor,
        DoorCommandsInSpeedwalk = SaveDoorPath,
    };

    /// <summary>
    /// Looks for <c>&lt;map&gt;.ini</c> next to a map file and loads it; returns defaults when there is none.
    /// </summary>
    public static MapPreferences ForMap(string mapPath)
    {
        var ini = Path.ChangeExtension(mapPath, ".ini");
        return File.Exists(ini) ? Load(ini) : new MapPreferences();
    }

    /// <summary>Parses a cMUD mapper ini file.</summary>
    public static MapPreferences Load(string iniPath) => Parse(File.ReadAllText(iniPath));

    /// <summary>Parses cMUD mapper ini text.</summary>
    public static MapPreferences Parse(string text) => Parse(text, null);

    /// <summary>
    /// Parses cMUD mapper ini text over <paramref name="baseline"/>: keys that are present override it, the others keep
    /// the baseline's values. For a mapper configuration file (<paramref name="configFile"/>, <c>#CONFIG</c>), keys
    /// before any section or in <c>[Config]</c> are read as <c>[Options]</c>.
    /// </summary>
    public static MapPreferences Parse(string text, MapPreferences? baseline, bool configFile = false)
    {
        var p = baseline?.Clone() ?? new MapPreferences();
        var section = configFile ? "Options" : "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                if (configFile && section.Equals("Config", StringComparison.OrdinalIgnoreCase)) section = "Options";
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            p.Raw[section + "." + line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }

        bool B(string key, bool def) => p.Raw.TryGetValue(key, out var v) ? v.Trim() is "1" or "true" or "True" : def;
        int I(string key, int def) => p.Raw.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : def;
        string S(string key, string def) => p.Raw.TryGetValue(key, out var v) ? v : def;
        CmudColor C(string key, CmudColor def) => p.Raw.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? new CmudColor(n) : def;

        p.AutoDoor = B("Options.AutoDoor", p.AutoDoor);
        p.SaveDoorPath = B("Options.SaveDoorPath", p.SaveDoorPath);
        p.DefaultDoor = S("Options.DefDoor", p.DefaultDoor);
        p.SendDoorDir = B("Options.SendDoorDir", p.SendDoorDir);
        p.ConnectStub = B("Options.ConnectStub", p.ConnectStub);
        p.AlwaysConnect = B("Options.AlwaysConnect", p.AlwaysConnect);
        p.AutoConnect = B("Options.AutoConnect", p.AutoConnect);
        p.ShowGrid = B("Options.ShowGrid", p.ShowGrid);
        p.GridInc = I("Options.GridInc", p.GridInc);
        p.GridIncY = I("Options.GridIncY", p.GridIncY);
        p.UseRoomName = B("Options.UseRoomName", p.UseRoomName);
        p.ShowRoomNum = B("Options.ShowRoomNum", p.ShowRoomNum);
        p.ShowTested = B("Options.ShowTested", p.ShowTested);
        p.DrawDoNotEnter = B("Options.DrawDoNotEnter", p.DrawDoNotEnter);
        p.FillAbove = B("Options.FillAbove", p.FillAbove);
        p.FillBelow = B("Options.FillBelow", p.FillBelow);
        p.AutoCenter = B("Options.AutoCenter", p.AutoCenter);
        p.ShowPath = B("Options.ShowPath", p.ShowPath);
        p.LookCommand = S("Options.LookCommand", p.LookCommand);
        p.MapSpeed = I("Options.MapSpeed", p.MapSpeed);
        p.ParseMode = I("Options.ParseMode", p.ParseMode);
        p.FontName = S("Options.FontName", p.FontName);
        p.FontSize = I("Options.FontSize", p.FontSize);
        p.FontStyle = I("Options.FontStyle", p.FontStyle);
        p.FontColor = C("Options.FontCol", p.FontColor);
        p.Background = C("Colors.Color", p.Background);
        p.RoomColor = C("Colors.RoomCol", p.RoomColor);
        p.LineColor = C("Colors.LineCol", p.LineColor);
        p.SelectColor = C("Colors.SelectCol", p.SelectColor);
        p.AboveColor = C("Colors.AboveCol", p.AboveColor);
        p.BelowColor = C("Colors.BelowCol", p.BelowColor);
        p.GridColor = C("Colors.GridCol", p.GridColor);
        p.HighlightColor = C("Colors.HighlightColor", p.HighlightColor);
        p.DimColor = C("Colors.DimColor", p.DimColor);
        p.MapHue = I("Colors.MapHue", p.MapHue);
        p.StartRoom = I("Startup.StartRoom", p.StartRoom);
        p.RecallRoom = I("Startup.RecallRoom", p.RecallRoom);
        return p;
    }
}
