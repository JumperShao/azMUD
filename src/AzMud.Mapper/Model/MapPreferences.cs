using System.Globalization;
using AzMud.Mapper.Pathing;
using AzMud.Mapper.Tracking;

namespace AzMud.Mapper.Model;

/// <summary>
/// cMUD mapper preferences, as stored in the map's <c>*.ini</c> next to the <c>.dbm</c> (<c>[Options]</c>,
/// <c>[Colors]</c>, <c>[Startup]</c>; see docs/formats/cmud-other-files.md §2). Defaults are cMUD's defaults.
/// </summary>
public sealed class MapPreferences
{
    // [Options]

    /// <summary>
    /// Strings and Doors › "Auto Door creation" (<c>AutoDoor</c>; checked in cMUD 3.34 in October 2026: unticking it writes
    /// <c>AutoDoor=0</c>): an exit the MUD shows as closed (<c>(north)</c>) is mapped as a door link. It does not decide
    /// whether doors are opened: cMUD sends the door string for door links whatever it says (see <see cref="OpenDoors"/>).
    /// </summary>
    public bool AutoDoor { get; set; } = true;

    /// <summary>
    /// "Open doors while walking": walks and typed moves send a door link's door string before going through. cMUD always
    /// does; azMUD can switch it off, under a key of its own (<c>OpenDoors</c>), not cMUD's <c>AutoDoor</c>.
    /// </summary>
    public bool OpenDoors { get; set; } = true;
    public bool SaveDoorPath { get; set; }

    /// <summary>Strings and Doors › "Default door name if %2 is not defined" (<c>DefDoor</c>): <c>%2</c> of a door script for a link with no door name.</summary>
    public string DefaultDoor { get; set; } = "door";

    /// <summary>
    /// Strings and Doors › "Only send door command, do not send direction" (<c>SendDoorDir</c>, INFERRED): a walk through a
    /// door link sends the door command in place of the move (the door command moves you, <c>open %1;%1</c>).
    /// </summary>
    public bool SendDoorDir { get; set; }

    public bool ConnectStub { get; set; } = true;
    public bool AlwaysConnect { get; set; }

    /// <summary>
    /// Interface › Auto Connect (<c>AutoConnect</c>): a room made in Map mode is linked to the rooms next to it on the grid
    /// (<see cref="AutoDiag"/> picks all directions or not diagonals). Off = cMUD's None.
    /// </summary>
    public bool AutoConnect { get; set; }

    /// <summary>
    /// Interface › "Only autoconnect using keypad": Auto Connect only for rooms made with the keypad (Zone › Keyboard
    /// Creation), not for rooms mapped from the MUD. cMUD's key for it is not known (perhaps <c>AlwaysConnect</c>
    /// inverted, which azMUD uses for another option), so azMUD keeps it under a key of its own, <c>AutoConnectKeypad</c>.
    /// </summary>
    public bool AutoConnectKeypad { get; set; } = true;

    /// <summary>cMUD's Auto Connect choice: None, Not diagonals (<see cref="AutoConnect"/>), All directions (with <see cref="AutoDiag"/>).</summary>
    public AutoConnectMode AutoConnectMode
    {
        get => !AutoConnect ? AutoConnectMode.None : AutoDiag ? AutoConnectMode.AllDirections : AutoConnectMode.NotDiagonals;
        set
        {
            AutoConnect = value != AutoConnectMode.None;
            AutoDiag = value == AutoConnectMode.AllDirections;
        }
    }

    public bool ShowGrid { get; set; }

    /// <summary>Snap to Grid (<c>Snap</c>): dragged rooms, new rooms and bends snap to the zone's grid.</summary>
    public bool Snap { get; set; } = true;

    /// <summary>Drag to Select rooms (<c>DragSelect</c>): dragging on empty map space selects (off: it scrolls the map).</summary>
    public bool DragSelect { get; set; } = true;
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

    // The keys below are named after Map Preferences' labels (docs/formats/cmud-other-files.md §2; INFERRED from the
    // key names and the dialog's check boxes). azMUD uses them all except DrawPaused, which is read so it survives (every
    // key is kept on save anyway).

    /// <summary>
    /// Speedwalking › "Maximum steps in Safe mode" (<c>MaxSteps</c>): a Safe walk sends this many steps, then waits for
    /// them to be confirmed; 0 = all at once. The default for the session's Safe-mode burst (<c>walk.burst</c>).
    /// </summary>
    public int MaxSteps { get; set; }

    /// <summary>Speedwalking › "Speedwalk when double-click on room" (<c>DoubleSpeed</c>).</summary>
    public bool DoubleSpeed { get; set; } = true;

    /// <summary>
    /// Speedwalking › "Warn about long speedwalks" (<c>WarnWalk</c>): a walk started from the map with more than
    /// <see cref="WarnWalkSteps"/> steps asks first.
    /// </summary>
    public bool WarnWalk { get; set; } = true;

    /// <summary>
    /// How many steps make a walk long for <see cref="WarnWalk"/>. cMUD's limit is not known, so this is azMUD's own key
    /// (<c>WarnWalkSteps</c>, 50 by default).
    /// </summary>
    public int WarnWalkSteps { get; set; } = DefaultWarnWalkSteps;

    /// <summary>The default of <see cref="WarnWalkSteps"/>.</summary>
    public const int DefaultWarnWalkSteps = 50;

    /// <summary>
    /// Speedwalking › "Update map on each step" (<c>WalkRefresh</c>, INFERRED key): the map view scrolls with the marker at
    /// every step of a Safe or Slow walk; off (cMUD's default), the marker moves but the view is scrolled to it only when
    /// the walk ends.
    /// </summary>
    public bool WalkRefresh { get; set; }

    /// <summary>
    /// MUD Prompt › "Wait for prompt in SAFE speedwalking" (<c>PromptStepSafe</c>): a Safe walk sends its next burst of
    /// steps on the prompt after the last one is confirmed, not at once.
    /// </summary>
    public bool PromptStepSafe { get; set; }

    /// <summary>
    /// MUD Prompt › "Wait for prompt in SLOW speedwalking" (<c>PromptStepSlow</c>): a Slow walk sends its next step on the
    /// prompt after the room is confirmed, not at once.
    /// </summary>
    public bool PromptStepSlow { get; set; } = true;

    /// <summary>MUD Prompt › "Allow blank line to trigger speedwalking as prompt" (<c>BlankPrompt</c>): for the prompt waits, a blank line is a prompt.</summary>
    public bool BlankPrompt { get; set; } = true;

    /// <summary>Interface › Auto Connect "All directions" (with <see cref="AutoConnect"/>) vs "Not diagonals" (<c>AutoDiag</c>; INFERRED).</summary>
    public bool AutoDiag { get; set; }

    /// <summary>
    /// Interface › "Output room info when offline" (<c>ShowOutput</c>): while the session is not connected, moving on the map
    /// (keyboard creation, Set Current Position) shows the room's name, description and exits in the session window.
    /// </summary>
    public bool ShowOutput { get; set; } = true;

    /// <summary>Appearance › "Draw symbol in Pause rooms" (<c>DrawPaused</c>). Not used by azMUD yet.</summary>
    public bool DrawPaused { get; set; } = true;

    /// <summary>
    /// Appearance › "Track session window changes" (<c>TrackWindow</c>): on a map several sessions share, the map follows
    /// the location of whichever session window is active (the App's map panel, <c>MapperViewModel.OnActiveSessionChanged</c>).
    /// </summary>
    public bool TrackWindow { get; set; } = true;

    /// <summary>Appearance › "Color rooms without Real vNum" (<c>ColorvNum</c>, room flag 1024 unset) in <see cref="RealVnumColor"/>.</summary>
    public bool ColorRoomsWithoutRealVnum { get; set; }

    /// <summary>The colour of <see cref="ColorRoomsWithoutRealVnum"/> (<c>RealCol</c>, gray).</summary>
    public CmudColor RealVnumColor { get; set; } = new(8421504);

    /// <summary>
    /// Interface › Hint (<c>RoomHint</c>): the room tooltip; <c>&lt;name&gt;</c>, <c>&lt;id&gt;</c>, <c>&lt;vnum&gt;</c>,
    /// <c>&lt;x&gt;</c>, <c>&lt;y&gt;</c>, <c>\n</c>, @vars, %funcs (<see cref="RoomHintTemplate"/>). Empty: azMUD's own tooltip.
    /// </summary>
    public string RoomHint { get; set; } = "";
    /// <summary>Appearance › Set Map Font: the font of room names and labels (<c>FontName</c>).</summary>
    public string FontName { get; set; } = "Segoe UI";

    /// <summary>The map font's size in points (<c>FontSize</c>).</summary>
    public int FontSize { get; set; } = 9;

    /// <summary>
    /// The map font's style (<c>FontStyle</c>): Delphi's <c>TFontStyles</c> as a number (INFERRED: 1 bold, 2 italic,
    /// 4 underline, 8 strikeout; every sample has 0).
    /// </summary>
    public int FontStyle { get; set; }

    /// <summary>Flag of <see cref="FontStyle"/>: bold.</summary>
    public const int FontBold = 1;

    /// <summary>Flag of <see cref="FontStyle"/>: italic.</summary>
    public const int FontItalic = 2;

    /// <summary>The map font's colour (<c>FontCol</c>, black).</summary>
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
    /// <summary>The start location (<c>StartRoom</c>, a room key; 0 = none).</summary>
    public int StartRoom { get; set; }

    /// <summary>Start at <see cref="StartRoom"/> when the map is opened (<c>DoStart</c>).</summary>
    public bool DoStart { get; set; }

    /// <summary>The recall location (<c>RecallRoom</c>, a room key; 0 = none): where <c>#RECALL</c> goes.</summary>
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
        SendDoorCommands = OpenDoors,
        DoorCommandsInSpeedwalk = SaveDoorPath,
        DefaultDoorName = DefaultDoor,
        DoorCommandOnly = SendDoorDir,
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
        p.OpenDoors = B("Options.OpenDoors", p.OpenDoors);
        p.SaveDoorPath = B("Options.SaveDoorPath", p.SaveDoorPath);
        p.DefaultDoor = S("Options.DefDoor", p.DefaultDoor);
        p.SendDoorDir = B("Options.SendDoorDir", p.SendDoorDir);
        p.ConnectStub = B("Options.ConnectStub", p.ConnectStub);
        p.AlwaysConnect = B("Options.AlwaysConnect", p.AlwaysConnect);
        p.AutoConnect = B("Options.AutoConnect", p.AutoConnect);
        p.AutoConnectKeypad = B("Options.AutoConnectKeypad", p.AutoConnectKeypad);
        p.ShowGrid = B("Options.ShowGrid", p.ShowGrid);
        p.Snap = B("Options.Snap", p.Snap);
        p.DragSelect = B("Options.DragSelect", p.DragSelect);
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
        p.MaxSteps = Math.Max(0, I("Options.MaxSteps", p.MaxSteps));
        p.DoubleSpeed = B("Options.DoubleSpeed", p.DoubleSpeed);
        p.WarnWalk = B("Options.WarnWalk", p.WarnWalk);
        p.WarnWalkSteps = Math.Max(1, I("Options.WarnWalkSteps", p.WarnWalkSteps));
        p.WalkRefresh = B("Options.WalkRefresh", p.WalkRefresh);
        p.PromptStepSafe = B("Options.PromptStepSafe", p.PromptStepSafe);
        p.PromptStepSlow = B("Options.PromptStepSlow", p.PromptStepSlow);
        p.BlankPrompt = B("Options.BlankPrompt", p.BlankPrompt);
        p.AutoDiag = B("Options.AutoDiag", p.AutoDiag);
        p.ShowOutput = B("Options.ShowOutput", p.ShowOutput);
        p.DrawPaused = B("Options.DrawPaused", p.DrawPaused);
        p.TrackWindow = B("Options.TrackWindow", p.TrackWindow);
        p.ColorRoomsWithoutRealVnum = B("Options.ColorvNum", p.ColorRoomsWithoutRealVnum);
        p.RealVnumColor = C("Options.RealCol", p.RealVnumColor);
        p.RoomHint = S("Options.RoomHint", p.RoomHint);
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
        p.DoStart = B("Startup.DoStart", p.DoStart);
        p.RecallRoom = I("Startup.RecallRoom", p.RecallRoom);
        return p;
    }

    // ------------------------------------------------------------------ writing the .ini

    /// <summary>
    /// The modelled keys as cMUD writes them (<c>Section.Key</c> → text: booleans 0/1, colours as <c>TColor</c> numbers).
    /// </summary>
    public IReadOnlyDictionary<string, string> IniValues()
    {
        static string B(bool b) => b ? "1" : "0";
        static string I(int n) => n.ToString(CultureInfo.InvariantCulture);
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Options.AutoDoor"] = B(AutoDoor),
            ["Options.OpenDoors"] = B(OpenDoors),
            ["Options.SaveDoorPath"] = B(SaveDoorPath),
            ["Options.DefDoor"] = DefaultDoor,
            ["Options.SendDoorDir"] = B(SendDoorDir),
            ["Options.ConnectStub"] = B(ConnectStub),
            ["Options.AlwaysConnect"] = B(AlwaysConnect),
            ["Options.AutoConnect"] = B(AutoConnect),
            ["Options.AutoConnectKeypad"] = B(AutoConnectKeypad),
            ["Options.ShowGrid"] = B(ShowGrid),
            ["Options.Snap"] = B(Snap),
            ["Options.DragSelect"] = B(DragSelect),
            ["Options.GridInc"] = I(GridInc),
            ["Options.GridIncY"] = I(GridIncY),
            ["Options.UseRoomName"] = B(UseRoomName),
            ["Options.ShowRoomNum"] = B(ShowRoomNum),
            ["Options.ShowTested"] = B(ShowTested),
            ["Options.DrawDoNotEnter"] = B(DrawDoNotEnter),
            ["Options.FillAbove"] = B(FillAbove),
            ["Options.FillBelow"] = B(FillBelow),
            ["Options.AutoCenter"] = B(AutoCenter),
            ["Options.ShowPath"] = B(ShowPath),
            ["Options.LookCommand"] = LookCommand,
            ["Options.MapSpeed"] = I(MapSpeed),
            ["Options.ParseMode"] = I(ParseMode),
            ["Options.MaxSteps"] = I(MaxSteps),
            ["Options.DoubleSpeed"] = B(DoubleSpeed),
            ["Options.WarnWalk"] = B(WarnWalk),
            ["Options.WarnWalkSteps"] = I(WarnWalkSteps),
            ["Options.WalkRefresh"] = B(WalkRefresh),
            ["Options.PromptStepSafe"] = B(PromptStepSafe),
            ["Options.PromptStepSlow"] = B(PromptStepSlow),
            ["Options.BlankPrompt"] = B(BlankPrompt),
            ["Options.AutoDiag"] = B(AutoDiag),
            ["Options.ShowOutput"] = B(ShowOutput),
            ["Options.DrawPaused"] = B(DrawPaused),
            ["Options.TrackWindow"] = B(TrackWindow),
            ["Options.ColorvNum"] = B(ColorRoomsWithoutRealVnum),
            ["Options.RealCol"] = I(RealVnumColor.Value),
            ["Options.RoomHint"] = RoomHint,
            ["Options.FontName"] = FontName,
            ["Options.FontSize"] = I(FontSize),
            ["Options.FontStyle"] = I(FontStyle),
            ["Options.FontCol"] = I(FontColor.Value),
            ["Colors.Color"] = I(Background.Value),
            ["Colors.RoomCol"] = I(RoomColor.Value),
            ["Colors.LineCol"] = I(LineColor.Value),
            ["Colors.SelectCol"] = I(SelectColor.Value),
            ["Colors.AboveCol"] = I(AboveColor.Value),
            ["Colors.BelowCol"] = I(BelowColor.Value),
            ["Colors.GridCol"] = I(GridColor.Value),
            ["Colors.HighlightColor"] = I(HighlightColor.Value),
            ["Colors.DimColor"] = I(DimColor.Value),
            ["Colors.MapHue"] = I(MapHue),
            ["Startup.StartRoom"] = I(StartRoom),
            ["Startup.DoStart"] = B(DoStart),
            ["Startup.RecallRoom"] = I(RecallRoom),
        };
    }

    /// <summary>The keys whose values differ from <paramref name="original"/>'s (what an edit changed).</summary>
    public IReadOnlyDictionary<string, string> ChangesFrom(MapPreferences original)
    {
        var before = original.IniValues();
        return IniValues().Where(kv => !before.TryGetValue(kv.Key, out var old) || old != kv.Value)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Writes the keys changed since <paramref name="original"/> into the <c>.ini</c> at <paramref name="iniPath"/>,
    /// keeping every other line (unknown keys, comments, order); the file is created when missing. Only changed keys are
    /// written, so a map whose <c>.ini</c> never set a colour keeps following the theme. Returns the number of keys written.
    /// </summary>
    public int SaveChanges(string iniPath, MapPreferences original)
    {
        var changes = ChangesFrom(original);
        if (changes.Count == 0) return 0;
        var text = File.Exists(iniPath) ? File.ReadAllText(iniPath) : "";
        File.WriteAllText(iniPath, UpdateIni(text, changes));
        foreach (var (key, value) in changes) Raw[key] = value;
        return changes.Count;
    }

    /// <summary>
    /// Sets <c>Section.Key</c> values in INI text: an existing key is replaced in place, a new one is added at the end of
    /// its section, and a missing section is added at the end. Lines are joined with CRLF, as cMUD writes them.
    /// </summary>
    public static string UpdateIni(string text, IReadOnlyDictionary<string, string> values)
    {
        var lines = text.Length == 0 ? [] : text.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
        var pending = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
        var section = "";
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Length > 1 && line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                continue;
            }
            var eq = line.IndexOf('=');
            if (eq <= 0 || line[0] == ';') continue;
            var name = line[..eq].Trim();
            if (pending.Remove(section + "." + name, out var value)) lines[i] = name + "=" + value;
        }
        foreach (var group in pending.GroupBy(kv => kv.Key[..Math.Max(0, kv.Key.IndexOf('.'))], StringComparer.OrdinalIgnoreCase))
        {
            var entries = group.Select(kv => kv.Key[(kv.Key.IndexOf('.') + 1)..] + "=" + kv.Value).ToList();
            var at = SectionEnd(lines, group.Key);
            if (at >= 0)
            {
                lines.InsertRange(at, entries);
                continue;
            }
            if (lines.Count > 0 && lines[^1].Trim().Length > 0) lines.Add("");
            lines.Add($"[{group.Key}]");
            lines.AddRange(entries);
        }
        return string.Join("\r\n", lines) + "\r\n";
    }

    /// <summary>The index after the last non-blank line of section <paramref name="name"/>, or -1 when it is missing.</summary>
    private static int SectionEnd(List<string> lines, string name)
    {
        var inSection = false;
        var end = -1;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Trim();
            if (line.Length > 1 && line[0] == '[' && line[^1] == ']')
            {
                if (inSection) break;
                inSection = string.Equals(line[1..^1].Trim(), name, StringComparison.OrdinalIgnoreCase);
                if (inSection) end = i + 1;
                continue;
            }
            if (inSection && line.Length > 0) end = i + 1;
        }
        return end;
    }
}
