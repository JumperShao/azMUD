using System.Globalization;
using AzMud.Mapper.Model;
using AzMud.Mapper.Tracking;
using static AzMud.App.Preferences.PreferenceValues;

namespace AzMud.App.Preferences;

/// <summary>Where a Map Preferences option is saved.</summary>
public enum MapPreferenceStore
{
    /// <summary>The map's <c>.ini</c> next to the <c>.dbm</c> (<see cref="MapPreferences"/>): every session that uses the map.</summary>
    Ini,

    /// <summary>The displayed zone, in the map database (its grid spacing).</summary>
    Zone,

    /// <summary>A link kind of the map database (the door strings are the Door and Locked Door kinds' scripts).</summary>
    LinkKind,

    /// <summary>The session's profile (a <see cref="PreferenceCatalog"/> preference, <c>%pref</c>).</summary>
    Session,
}

/// <summary>
/// A block of options on a Map Preferences tab: cMUD's, in its order and with its gaps between them, or azMUD's own
/// (<see cref="IsAzMud"/>, after cMUD's). <see cref="Title"/> may name the zone as <c>{zone}</c>.
/// </summary>
public sealed record MapPreferenceGroup(string? Title, bool IsAzMud, params string[] Ids);

/// <summary>A Map Preferences tab: its category and page, and its options in groups.</summary>
public sealed record MapPreferenceTab(string Category, string Page, params MapPreferenceGroup[] Groups)
{
    public string Path => $"{Category}/{Page}";
}

/// <summary>An option of the map's <c>.ini</c>: its definition (the editor, the default) and how its value is read and written.</summary>
public sealed record MapIniOption(PreferenceDefinition Definition, Func<MapPreferences, string> Get, Action<MapPreferences, string> Set);

/// <summary>
/// The layout of Map Preferences (<c>docs/reference/cmud-map-preferences-ui.md</c>), cMUD's mapper window: its
/// categories and tabs in cMUD's order, with azMUD's own tabs (Room data, Failed moves) after cMUD's in their category,
/// and on each tab cMUD's options azMUD has, then azMUD's own. An option is the map's (<see cref="IniOptions"/>, the
/// zone's grid, <see cref="ZoneOptions"/>) or the session's (a <see cref="PreferenceCatalog"/> preference marked
/// <see cref="PreferenceDefinition.MapPreference"/>, or cMUD's Slow walking options, which are on both windows). cMUD's
/// options azMUD does not implement are left out until they are.
/// </summary>
public static class MapPreferenceCatalog
{
    public const string RoomDataPage = "Room data";
    public const string FailedMovesPage = "Failed moves";

    /// <summary>Where the GMCP room data is (Protocols › GMCP room data in the Preferences window opens it).</summary>
    public const string RoomDataPath = "Configuration/" + RoomDataPage;

    /// <summary>Config › Configuration Settings opens this tab (cMUD's help: "the section for the Room Name configuration").</summary>
    public const string ConfigurationPath = "Configuration/Room Name";

    /// <summary>Edit › Map Properties opens this category.</summary>
    public const string AppearancePath = "Appearance";

    /// <summary>The ids of the displayed zone's grid spacing (<c>ZoneTbl.GridXInc</c>, <c>GridYInc</c>).</summary>
    public const string GridXId = "GridXInc", GridYId = "GridYInc";

    /// <summary>
    /// The ids of the door strings (Strings and Doors): the scripts of the map's Door and Locked Door link kinds
    /// (<see cref="MapDatabase.DoorKind"/>), saved in the map database (<c>ExitKindTbl.Script</c>), not the <c>.ini</c>.
    /// </summary>
    public const string DoorStringId = "DoorString", LockedDoorStringId = "LockedDoorString";

    /// <summary>The categories and their tabs, in order.</summary>
    public static IReadOnlyList<(string Category, string[] Pages)> Layout { get; } =
    [
        ("Appearance", ["General", "Colors"]),
        ("Configuration", ["Room Name", "Room Description", "Room Exits", "MUD Prompt", RoomDataPage, FailedMovesPage]),
        ("Interface", ["Interface"]),
        ("Strings and Doors", ["Strings and Doors"]),
        ("Speedwalking", ["Speedwalking"]),
    ];

    /// <summary>The tabs that are azMUD's own ("Category/Page").</summary>
    public static IReadOnlySet<string> AzMudPages { get; } =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RoomDataPath, "Configuration/" + FailedMovesPage };

    private const string AzMud = "azMUD options";

    /// <summary>Every tab's options, in groups.</summary>
    public static IReadOnlyList<MapPreferenceTab> Tabs { get; } =
    [
        new("Appearance", "General",
            new(null, false, "ShowTested", "ShowRoomNum"), new(null, false, "DrawDoNotEnter"), new(null, false, "TrackWindow"),
            new(null, false, "ColorvNum", "RealCol"),
            new("Set Map Font", false, "FontName", "FontSize", "FontStyle", "FontCol"),
            new(AzMud, true, "UseRoomName", "ShowGrid")),
        new("Appearance", "Colors",
            new(null, false, "Color", "RoomCol", "LineCol", "BelowCol", "AboveCol", "SelectCol"),
            new(null, false, "FillBelow", "FillAbove"),
            new(AzMud, true, "GridCol", "MapCmudColors")),
        new("Configuration", "Room Name",
            new(null, false, "MapCaptureName", "MapNameLine", "MapVnumPattern"), new(null, false, "MapNameAfterPrompt"),
            new(null, false, "MapNamePeriod", "MapNameProperCase"),
            new(AzMud, true, "MapNameColor", "MapNamePattern")),
        new("Configuration", "Room Description",
            new MapPreferenceGroup(null, false, "MapCaptureDesc")),
        new("Configuration", "Room Exits",
            new(null, false, "MapExitsMultiline", "MapExitsInPrompt", "MapExitsInName"),
            new(null, false, "MapExitPattern"),
            new(AzMud, true, "MapExitsFirst")),
        new("Configuration", "MUD Prompt",
            new(null, false, "MapAutoPrompt"), new(null, false, "MapPromptChar", "MapPromptPattern", "PromptStepSafe", "PromptStepSlow", "BlankPrompt"),
            new(AzMud, true, "MapBlankLineEnds")),
        new("Configuration", RoomDataPage,
            new(null, true, "MapCapture"), new("GMCP room data", true, "GmcpRoomPackage"),
            new(null, true, "GmcpRoomMaxNum", "GmcpRoomNum", "GmcpRoomName", "GmcpRoomZone", "GmcpRoomTerrain", "GmcpRoomDesc", "GmcpRoomExits",
                "GmcpRoomFlags", "GmcpRoomX", "GmcpRoomY")),
        new("Configuration", FailedMovesPage,
            new MapPreferenceGroup(null, true, "MapFailures")),
        new("Interface", "Interface",
            new(null, false, "Snap", "ShowOutput"),
            new("Auto Connect", false, "AutoConnect", "AutoConnectKeypad", "ConnectStub"),
            new(null, false, "RoomHint"),
            new(AzMud, true, "DragSelect", "AlwaysConnect"),
            new("Grid of the zone {zone}", true, GridXId, GridYId)),
        new("Strings and Doors", "Strings and Doors",
            new(null, false, DoorStringId, LockedDoorStringId, "DefDoor", "SendDoorDir", "AutoDoor"),
            new(null, false, "LookCommand"),
            new(AzMud, true, "OpenDoors")),
        new("Speedwalking", "Speedwalking",
            new(null, false, "MapWalkMode"), new(null, false, "MapStepConfirm"),
            new(null, false, "DoubleSpeed", "WalkRefresh", "ShowPath", "SaveDoorPath", "WarnWalk", "MapUseVnum"), new(null, false, "MapSafeBurst"),
            new(AzMud, true, "SpeedwalkRun", "MapMazeStop", "WarnWalkSteps", "MapRecordVnums", "WalkTimeout", "AbortWalk")),
    ];

    /// <summary>The map's <c>.ini</c> options azMUD edits (the ones Edit › Map Properties had), with cMUD's labels.</summary>
    public static IReadOnlyList<MapIniOption> IniOptions { get; } = BuildIniOptions();

    /// <summary>The displayed zone's grid spacing (cMUD's View › Grid › X spacing and Y spacing, per zone in cMUD 3 maps).</summary>
    public static IReadOnlyList<PreferenceDefinition> ZoneOptions { get; } =
    [
        Spacing(GridXId, "Grid X spacing", "View › Grid › X spacing"),
        Spacing(GridYId, "Grid Y spacing", "View › Grid › Y spacing"),
    ];

    /// <summary>The door strings: the Door and Locked Door link kinds' scripts (cMUD's labels).</summary>
    public static IReadOnlyList<PreferenceDefinition> LinkKindOptions { get; } =
    [
        new(DoorStringId, "Strings and Doors", "Strings and Doors", "The door string", PreferenceKind.Text, "open %1")
        {
            Scope = PreferenceScope.Profile,
            Help = "The door string is sent to open doors during walking. Use %1 for the direction of the door, and %2 for the door name. " +
                   "It is the map's Door link kind's script (Edit › Link Kinds).",
            Keywords = "door string open door command script link kind ExitKindTbl",
            AllowEmpty = true,
        },
        new(LockedDoorStringId, "Strings and Doors", "Strings and Doors", "Command send to unlock and open locked door", PreferenceKind.Text, "unlock %1;open %1")
        {
            Scope = PreferenceScope.Profile,
            Help = "Sent to unlock and open a locked door during walking (%1 the direction, %2 the door name). " +
                   "It is the map's Locked Door link kind's script (Edit › Link Kinds).",
            Keywords = "locked door string unlock command script link kind ExitKindTbl",
            AllowEmpty = true,
        },
    ];

    /// <summary>The link kind a door string edits on <paramref name="db"/> (null: the map has no such kind).</summary>
    public static MapExitKind? DoorKindOf(string id, MapDatabase db) => db.DoorKind(locked: id == LockedDoorStringId);

    /// <summary>The <c>.ini</c> option with this id (its key), or null.</summary>
    public static MapIniOption? IniOption(string id) => IniOptions.FirstOrDefault(o => string.Equals(o.Definition.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>The tab an id is on.</summary>
    public static MapPreferenceTab? TabOf(string id) => Tabs.FirstOrDefault(t => t.Groups.Any(g => g.Ids.Contains(id, StringComparer.OrdinalIgnoreCase)));

    private static PreferenceDefinition Spacing(string id, string label, string cmud) =>
        new(id, "Interface", "Interface", label, PreferenceKind.Integer, Int(MapZone.DefaultRoomSize))
        {
            Scope = PreferenceScope.Profile,
            Min = 10, Max = 10_000, Step = 10, Unit = "units",
            Help = $"The zone's grid, in map units (rooms are {MapZone.DefaultRoomSize}): cMUD's {cmud}, which cMUD 3 maps keep per zone. Also in Zone Properties.",
            Keywords = "grid spacing zone " + id,
        };

    private static List<MapIniOption> BuildIniOptions()
    {
        var defaults = new MapPreferences();
        var list = new List<MapIniOption>();
        void Colour(string key, string category, string page, string label, Func<MapPreferences, CmudColor> get, Action<MapPreferences, CmudColor> set,
            string help, bool allowEmpty = false) => AddColour(list, defaults, key, category, page, label, get, set, help, allowEmpty);
        void Switch(string key, string category, string page, string label, Func<MapPreferences, bool> get, Action<MapPreferences, bool> set,
            string help = "", string formerly = "") =>
            list.Add(new MapIniOption(
                new PreferenceDefinition(key, category, page, label, PreferenceKind.Bool, Bool(get(defaults)))
                {
                    Scope = PreferenceScope.Profile,
                    Help = help,
                    Keywords = "map ini " + key + " " + formerly,
                },
                p => Bool(get(p)), (p, v) => set(p, v == "1")));

        Switch("ShowTested", "Appearance", "General", "Show untested links as gray", p => p.ShowTested, (p, v) => p.ShowTested = v,
            "Links never walked (tested) are drawn dashed.", "Show links that were never walked (tested)");
        Switch("ShowRoomNum", "Appearance", "General", "Show room numbers", p => p.ShowRoomNum, (p, v) => p.ShowRoomNum = v,
            "The rooms' numbers (vnums) on the map.", "Show room numbers (vnums)");
        Switch("DrawDoNotEnter", "Appearance", "General", "Draw X in Do Not Enter rooms", p => p.DrawDoNotEnter, (p, v) => p.DrawDoNotEnter = v,
            formerly: "Mark Do Not Enter rooms");
        Switch("TrackWindow", "Appearance", "General", "Track session window changes", p => p.TrackWindow, (p, v) => p.TrackWindow = v,
            "When several sessions share this map, the map follows the location of whichever session window is active. " +
            "The status bar's Select tracking location chooses one by hand.", "follow active session shared map tracker");
        Switch("UseRoomName", "Appearance", "General", "Show room names on the map", p => p.UseRoomName, (p, v) => p.UseRoomName = v);
        Switch("ShowGrid", "Appearance", "General", "Show the grid", p => p.ShowGrid, (p, v) => p.ShowGrid = v,
            "In edit mode too. Also View › Grid › Grid.");
        Switch("ColorvNum", "Appearance", "General", "Color rooms without Real vNum", p => p.ColorRoomsWithoutRealVnum, (p, v) => p.ColorRoomsWithoutRealVnum = v,
            "Rooms whose number the MUD has not given yet (GMCP, a vnum pattern) are drawn in the colour below, whatever their own " +
            "colour, so you can see which rooms still need a visit.", "real vnum gmcp");
        Colour("RealCol", "Appearance", "General", "Color of rooms without Real vNum", p => p.RealVnumColor, (p, v) => p.RealVnumColor = v,
            "The colour Color rooms without Real vNum uses (cMUD: grey).");
        list.Add(new MapIniOption(
            new PreferenceDefinition("FontName", "Appearance", "General", "Font", PreferenceKind.Font, defaults.FontName)
            {
                Scope = PreferenceScope.Profile,
                Help = "The font of room names, room numbers and labels without a style of their own (cMUD's Set Map Font). " +
                       "A font this computer does not have falls back to the system's.",
                Keywords = "map ini FontName font set map font",
            },
            p => p.FontName, (p, v) => p.FontName = v));
        list.Add(new MapIniOption(
            new PreferenceDefinition("FontSize", "Appearance", "General", "Size", PreferenceKind.Integer, Int(defaults.FontSize))
            {
                Scope = PreferenceScope.Profile,
                Min = 4, Max = 72, Unit = "pt",
                Help = "The size at 100% zoom; it grows and shrinks with the zoom.",
                Keywords = "map ini FontSize font size",
            },
            p => Int(Math.Clamp(p.FontSize, 4, 72)), (p, v) => p.FontSize = int.Parse(v, CultureInfo.InvariantCulture)));
        list.Add(new MapIniOption(
            new PreferenceDefinition("FontStyle", "Appearance", "General", "Font style", PreferenceKind.Choice, "0")
            {
                Scope = PreferenceScope.Profile,
                Choices = [new("0", "Regular"), new("1", "Bold"), new("2", "Italic"), new("3", "Bold italic")],
                Help = "Saved as the map's FontStyle, a number (1 bold, 2 italic, as Windows keeps a font's style). A label's own style adds to it.",
                Keywords = "map ini FontStyle font style bold italic",
            },
            p => Int(p.FontStyle & (MapPreferences.FontBold | MapPreferences.FontItalic)),
            // Underline and strikeout, which azMUD does not draw, are kept.
            (p, v) => p.FontStyle = (p.FontStyle & ~(MapPreferences.FontBold | MapPreferences.FontItalic)) | int.Parse(v, CultureInfo.InvariantCulture)));
        Colour("FontCol", "Appearance", "General", "Color", p => p.FontColor, (p, v) => p.FontColor = v,
            "The text colour. With the app theme, cMUD's default (black) follows the theme; any other colour is kept.");
        Colour("Color", "Appearance", "Colors", "Background color", p => p.Background, (p, v) => p.Background = v,
            "The map's background. Empty (cMUD's none): the window's, which in azMUD follows the app theme. A background of its own " +
            "draws the whole map in cMUD's colours.", allowEmpty: true);
        Colour("RoomCol", "Appearance", "Colors", "Room color", p => p.RoomColor, (p, v) => p.RoomColor = v,
            "Rooms with no colour of their own or of their room kind.");
        Colour("LineCol", "Appearance", "Colors", "Line color", p => p.LineColor, (p, v) => p.LineColor = v,
            "Links whose link kind has no colour of its own.");
        Colour("BelowCol", "Appearance", "Colors", "Level below color", p => p.BelowColor, (p, v) => p.BelowColor = v,
            "The rooms of the level below, with Solid below.");
        Colour("AboveCol", "Appearance", "Colors", "Level above color", p => p.AboveColor, (p, v) => p.AboveColor = v,
            "The rooms of the level above, with Solid above.");
        Colour("SelectCol", "Appearance", "Colors", "Selected color", p => p.SelectColor, (p, v) => p.SelectColor = v,
            "Selected rooms and links, and drag previews.");
        Colour("GridCol", "Appearance", "Colors", "Grid color", p => p.GridColor, (p, v) => p.GridColor = v,
            "The grid (Show the grid, and edit mode). The map's GridCol key, which cMUD's window has no control for; a zone's own " +
            "grid colour wins.");
        Switch("FillBelow", "Appearance", "Colors", "Solid below", p => p.FillBelow, (p, v) => p.FillBelow = v,
            "Shades the level below.", "Shade the level below");
        Switch("FillAbove", "Appearance", "Colors", "Solid above", p => p.FillAbove, (p, v) => p.FillAbove = v,
            "Shades the level above.", "Shade the level above");
        Switch("Snap", "Interface", "Interface", "Snap to grid", p => p.Snap, (p, v) => p.Snap = v,
            "Dragged rooms, new rooms and bends snap to the zone's grid. Also View › Grid › Snap to Grid.", "Snap rooms and bends to the grid");
        Switch("ConnectStub", "Interface", "Interface", "Only autoconnect stub exits", p => p.ConnectStub, (p, v) => p.ConnectStub = v,
            "When mapping, a move to where a room of the same name already is links to it, if its exit back is unexplored (a stub) or missing.",
            "Connect new rooms to unexplored exits");
        Switch("DragSelect", "Interface", "Interface", "Drag to select rooms", p => p.DragSelect, (p, v) => p.DragSelect = v,
            "Dragging on empty map space selects rooms; off, it scrolls the map. Also View › Drag to Select Rooms.",
            "Drag on empty space to select rooms (off: drag scrolls)");
        Switch("AlwaysConnect", "Interface", "Interface", "Always link to an existing room in that direction", p => p.AlwaysConnect, (p, v) => p.AlwaysConnect = v,
            "When mapping, a move to where a room already is links to it, whatever its name, rather than making a new room.");
        Switch("ShowOutput", "Interface", "Interface", "Output room info when offline", p => p.ShowOutput, (p, v) => p.ShowOutput = v,
            "Without a connection, moving on the map (Keyboard Creation, Set Current Position) shows the room's name, description and " +
            "exits in the session window.", "Show the room in the session window when offline");
        list.Add(new MapIniOption(
            new PreferenceDefinition("AutoConnect", "Interface", "Interface", "Auto Connect", PreferenceKind.Choice, AutoConnectValue(defaults.AutoConnectMode))
            {
                Scope = PreferenceScope.Profile,
                Choices = [new("All", "All directions"), new("NotDiagonals", "Not diagonals"), new("None", "None")],
                Help = "A room made in Map mode is linked to the rooms next to it on the grid: north, east, south and west (Not diagonals) " +
                       "or the eight compass directions (All directions), never up or down. Saved as the map's AutoConnect and AutoDiag keys.",
                Keywords = "map ini AutoConnect AutoDiag auto connect link neighbours diagonals",
            },
            p => AutoConnectValue(p.AutoConnectMode),
            (p, v) => p.AutoConnectMode = v switch { "All" => AutoConnectMode.AllDirections, "NotDiagonals" => AutoConnectMode.NotDiagonals, _ => AutoConnectMode.None }));
        Switch("AutoConnectKeypad", "Interface", "Interface", "Only autoconnect using keypad", p => p.AutoConnectKeypad, (p, v) => p.AutoConnectKeypad = v,
            "Auto Connect links only the rooms made with the keypad (Zone › Keyboard Creation), not the rooms mapped from the MUD. " +
            "cMUD's key for this is not known, so the map's .ini keeps it under azMUD's own key.");
        list.Add(new MapIniOption(
            new PreferenceDefinition("RoomHint", "Interface", "Interface", "Hint", PreferenceKind.Text, defaults.RoomHint)
            {
                Scope = PreferenceScope.Profile,
                AllowEmpty = true,
                Placeholder = @"<name>\n#<id>",
                Help = @"The room tooltip. Use @vars, %func, \n, <id>, <vnum>, <name>, <x>, <y> (cMUD's list). Empty: azMUD's own tooltip (name, key, vnum, zone).",
                Keywords = "map ini RoomHint hint tooltip template",
            },
            p => p.RoomHint, (p, v) => p.RoomHint = v));
        list.Add(new MapIniOption(
            new PreferenceDefinition("DefDoor", "Strings and Doors", "Strings and Doors", "Default door name if %2 is not defined", PreferenceKind.Text, defaults.DefaultDoor)
            {
                Scope = PreferenceScope.Profile,
                AllowEmpty = true,
                Help = "A door script's %2 (the door name) for a door link that has no name of its own; %1 is the direction. Empty: door.",
                Keywords = "map ini DefDoor default door name",
            },
            p => p.DefaultDoor, (p, v) => p.DefaultDoor = v));
        Switch("SendDoorDir", "Strings and Doors", "Strings and Doors", "Only send door command, do not send direction", p => p.SendDoorDir, (p, v) => p.SendDoorDir = v,
            "A walk through a door link sends the door command in place of the move, for door scripts that move you (open %1;%1). " +
            "The key (SendDoorDir) is matched to this option by its name and value, not by cMUD's documents.");
        list.Add(new MapIniOption(
            new PreferenceDefinition("LookCommand", "Strings and Doors", "Strings and Doors", "Look Command", PreferenceKind.Text, defaults.LookCommand)
            {
                Scope = PreferenceScope.Profile,
                AllowEmpty = true, // so the error below says what to do
                Validate = v => v.Length == 0 ? "The look command cannot be empty (cMUD's default is look)." : null,
                Help = "Sent by Actions › Look and Find location on MUD (%look, #LOOK).",
                Keywords = "map ini LookCommand look",
            },
            p => p.LookCommand, (p, v) => p.LookCommand = v));
        Switch("AutoDoor", "Strings and Doors", "Strings and Doors", "Auto Door creation", p => p.AutoDoor, (p, v) => p.AutoDoor = v,
            "An exit the MUD shows as closed, such as (north), is mapped as a door link (the map's AutoDoor key, as in cMUD).", "auto create doors");
        Switch("OpenDoors", "Strings and Doors", "Strings and Doors", "Open doors while walking", p => p.OpenDoors, (p, v) => p.OpenDoors = v,
            "Walks and typed moves send a door link's door string before going through, as cMUD always does (azMUD's own OpenDoors key).");
        Switch("SaveDoorPath", "Speedwalking", "Speedwalking", "Add door commands to Saved Paths", p => p.SaveDoorPath, (p, v) => p.SaveDoorPath = v,
            "The speedwalk paths the map makes (%pathfrom) include the door commands.", "Put the door commands in speedwalk paths");
        Switch("DoubleSpeed", "Speedwalking", "Speedwalking", "Speedwalk when double-click on room", p => p.DoubleSpeed, (p, v) => p.DoubleSpeed = v,
            "Off: a double-click only selects the room; Speedwalk to room in its menu still walks.", "double click walk");
        Switch("WalkRefresh", "Speedwalking", "Speedwalking", "Update map on each step", p => p.WalkRefresh, (p, v) => p.WalkRefresh = v,
            "On: while a Safe or Slow walk goes, the map scrolls with you at every step. Off: the marker moves, and the map scrolls to it " +
            "when the walk ends (a Fast walk jumps there at once either way). The key (WalkRefresh) is matched to this option by its name.",
            "scroll follow");
        Switch("ShowPath", "Speedwalking", "Speedwalking", "Highlight speedwalk path", p => p.ShowPath, (p, v) => p.ShowPath = v,
            "The rooms and links of the walk in progress are highlighted. #PATHHIGH highlights rooms either way.");
        Switch("WarnWalk", "Speedwalking", "Speedwalking", "Warn about long speedwalks", p => p.WarnWalk, (p, v) => p.WarnWalk = v,
            "A walk you start from the map with more steps than the limit below asks first (#WALK in scripts does not).");
        list.Add(new MapIniOption(
            new PreferenceDefinition("WarnWalkSteps", "Speedwalking", "Speedwalking", "A long speedwalk has more than", PreferenceKind.Integer, Int(defaults.WarnWalkSteps))
            {
                Scope = PreferenceScope.Profile,
                Min = 1, Max = 10_000, Unit = "steps",
                Help = "For Warn about long speedwalks. cMUD's limit is not known; azMUD keeps this in the map's .ini under its own key.",
                Keywords = "map ini WarnWalkSteps long walk warn",
            },
            p => Int(p.WarnWalkSteps), (p, v) => p.WarnWalkSteps = int.Parse(v, CultureInfo.InvariantCulture)));
        Switch("PromptStepSafe", "Configuration", "MUD Prompt", "Wait for prompt in SAFE speedwalking", p => p.PromptStepSafe, (p, v) => p.PromptStepSafe = v,
            "A Safe walk that sends its steps in bursts (Maximum steps in Safe mode) sends the next burst when the prompt follows " +
            "the last room, not at once. No prompt within the Slow walking timeout: the walk goes on.");
        Switch("PromptStepSlow", "Configuration", "MUD Prompt", "Wait for prompt in SLOW speedwalking", p => p.PromptStepSlow, (p, v) => p.PromptStepSlow = v,
            "A Slow walk sends the next step when the prompt follows the room, not as soon as the room is recognised. No prompt within " +
            "the Slow walking timeout: the walk goes on.");
        Switch("BlankPrompt", "Configuration", "MUD Prompt", "Allow blank line to trigger speedwalking as prompt", p => p.BlankPrompt, (p, v) => p.BlankPrompt = v,
            "For the two waits above, a blank line counts as the prompt (for MUDs without one).");
        return list;
    }

    /// <summary>A colour of the map's <c>.ini</c> (a <c>TColor</c> there, <c>#RRGGBB</c> in the editor; empty = cMUD's none).</summary>
    private static void AddColour(List<MapIniOption> list, MapPreferences defaults, string key, string category, string page, string label,
        Func<MapPreferences, CmudColor> get, Action<MapPreferences, CmudColor> set, string help, bool allowEmpty)
    {
        string Hex(CmudColor c) => c.ToHex() ?? (allowEmpty ? "" : get(defaults).ToHex() ?? "#000000");
        list.Add(new MapIniOption(
            new PreferenceDefinition(key, category, page, label, PreferenceKind.Color, Hex(get(defaults)))
            {
                Scope = PreferenceScope.Profile,
                AllowEmpty = allowEmpty,
                Placeholder = allowEmpty ? "the theme's" : null,
                Help = help,
                Keywords = "map ini colour color " + key,
            },
            p => Hex(get(p)),
            (p, v) => set(p, PreferenceValues.ParseColor(v) is { } c ? CmudColor.FromRgb(c.R, c.G, c.B) : CmudColor.None)));
    }

    private static string AutoConnectValue(AutoConnectMode mode) => mode switch
    {
        AutoConnectMode.AllDirections => "All",
        AutoConnectMode.NotDiagonals => "NotDiagonals",
        _ => "None",
    };

    /// <summary>A zone's spacing as the option's value (unset: the room size).</summary>
    internal static string SpacingValue(int increment) => (increment > 0 ? increment : MapZone.DefaultRoomSize).ToString(CultureInfo.InvariantCulture);
}
