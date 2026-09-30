using System.Globalization;
using AMud.Mapper.Model;
using AMud.Mapper.Services;
using AMud.Mapper.Walking;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>The mapper's dialogs, shown by the view layer (<c>Views/WindowService.Mapper.cs</c>).</summary>
public interface IMapperDialogs
{
    /// <summary>Asks for a line of text (label text, door name, zone name); null = cancelled.</summary>
    Task<string?> PromptTextAsync(string title, string caption, string? initial);

    /// <summary>Shows the Zone Properties dialog; true if the changes were applied.</summary>
    Task<bool> ShowZonePropertiesAsync(ZonePropertiesViewModel zone);

    /// <summary>Shows the Mapper Preferences dialog; true if it was confirmed (the result is in <see cref="MapperPreferencesViewModel.Result"/>).</summary>
    Task<bool> ShowMapperPreferencesAsync(MapperPreferencesViewModel preferences);

    /// <summary>Shows the Move dialog (rooms to another level, optionally shifted); true if the rooms were moved.</summary>
    Task<bool> ShowMoveRoomsAsync(MoveRoomsViewModel move);
}

/// <summary>
/// The Move dialog: moves rooms (the selection, with its selected labels) to another level and optionally shifts them
/// east/south, as one undo step. Links to rooms left on the old level become cross-level links.
/// </summary>
public sealed partial class MoveRoomsViewModel : ViewModelBase
{
    private readonly MapService _map;

    public MoveRoomsViewModel(MapService map, IReadOnlyList<int> roomIds, IReadOnlyList<int> labelIds, int zoneId, int currentLevel)
    {
        _map = map;
        RoomIds = roomIds.Where(id => map.Database.GetRoom(id) is not null).ToList();
        LabelIds = labelIds;
        var levels = RoomIds.Select(id => map.Database.GetRoom(id)!.Z).Distinct().Order().ToList();
        Level = levels.Count == 1 ? levels[0] : currentLevel;
        var zone = map.Database.Zones.Get(zoneId);
        GridX = zone?.GridXInc > 0 ? zone.GridXInc : MapZone.DefaultRoomSize;
        GridY = zone?.GridYInc > 0 ? zone.GridYInc : MapZone.DefaultRoomSize;
        var zoneLevels = map.Database.RoomsInZone(zoneId).Select(r => r.Z).Distinct().Order();
        LevelsText = "Levels in this zone: " + string.Join(", ", zoneLevels.Select(z => z.ToString("+0;-0;0", CultureInfo.InvariantCulture)));
        var from = levels.Count == 1 ? $"level {levels[0].ToString("+0;-0;0", CultureInfo.InvariantCulture)}" : $"{levels.Count} levels";
        Summary = RoomIds.Count == 1
            ? $"{RoomName(map.Database.GetRoom(RoomIds[0])!)} · on {from}"
            : $"{RoomIds.Count} rooms{(LabelIds.Count > 0 ? $" and {LabelIds.Count} labels" : "")} · on {from}";
    }

    public IReadOnlyList<int> RoomIds { get; }

    public IReadOnlyList<int> LabelIds { get; }

    public string Title => RoomIds.Count == 1 ? "Move Room" : $"Move {RoomIds.Count} Rooms";

    public string Summary { get; }

    public string LevelsText { get; }

    /// <summary>The zone's grid spacing (the offsets' step).</summary>
    public decimal GridX { get; }

    public decimal GridY { get; }

    /// <summary>The level (Z) the rooms go to.</summary>
    [ObservableProperty] public partial decimal? Level { get; set; }

    /// <summary>Shift east (negative: west), in map units.</summary>
    [ObservableProperty] public partial decimal? OffsetX { get; set; } = 0;

    /// <summary>Shift south (negative: north), in map units.</summary>
    [ObservableProperty] public partial decimal? OffsetY { get; set; } = 0;

    [ObservableProperty] public partial string? Error { get; set; }

    public bool Accepted { get; private set; }

    public event Action<bool>? CloseRequested;

    [RelayCommand]
    private void Ok()
    {
        if (!Apply()) return;
        Accepted = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    /// <summary>Validates and moves the rooms (one undo step). Returns false and sets <see cref="Error"/> on invalid input.</summary>
    public bool Apply()
    {
        Error = null;
        if (RoomIds.Count == 0)
        {
            Error = "There are no rooms to move.";
            return false;
        }
        if (Level is not { } level || level != Math.Round(level) || Math.Abs(level) > 1000)
        {
            Error = "The level must be a whole number between -1000 and 1000.";
            return false;
        }
        var dx = (int)Math.Round(OffsetX ?? 0);
        var dy = (int)Math.Round(OffsetY ?? 0);
        _map.Editor.MoveObjectsToLevel(RoomIds, LabelIds, (int)level, dx, dy);
        return true;
    }

    private static string RoomName(MapRoom room) => room.Name.Length > 0 ? room.Name : "Room " + room.Id;
}

/// <summary>
/// Zone Properties: name, parent zone, background colour and grid (spacing and colour). <see cref="Apply"/> writes them
/// through the map editor as one undo step.
/// </summary>
public sealed partial class ZonePropertiesViewModel : ViewModelBase
{
    private readonly MapService _map;

    public ZonePropertiesViewModel(MapService map, MapZone zone)
    {
        _map = map;
        Zone = zone;
        Name = zone.Name;
        BackgroundText = zone.Color.ToHex() ?? "";
        GridX = zone.GridXInc > 0 ? zone.GridXInc : MapZone.DefaultRoomSize;
        GridY = zone.GridYInc > 0 ? zone.GridYInc : MapZone.DefaultRoomSize;
        GridColorText = zone.GridColor.Value is 0 || zone.GridColor.IsNone ? "" : zone.GridColor.ToHex() ?? "";
        var descendants = Descendants(map.Database, zone.Id);
        Parents = [new ZoneChoice(null), .. map.Database.Zones.Where(z => z.Id != zone.Id && !descendants.Contains(z.Id))
            .OrderBy(z => z.Name, StringComparer.CurrentCultureIgnoreCase).Select(z => new ZoneChoice(z))];
        Parent = Parents.FirstOrDefault(p => p.Zone?.Id == zone.ParentId) ?? Parents[0];
        RoomCount = map.Database.RoomsInZone(zone.Id).Count;
    }

    public MapZone Zone { get; }

    public string Title => $"Zone {Zone.Id} — {Zone.Name}";

    public int RoomCount { get; }

    public string Summary => $"Zone {Zone.Id} · {RoomCount} rooms";

    public IReadOnlyList<ZoneChoice> Parents { get; }

    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial ZoneChoice Parent { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BackgroundPreview))]
    public partial string BackgroundText { get; set; }

    [ObservableProperty] public partial decimal? GridX { get; set; }
    [ObservableProperty] public partial decimal? GridY { get; set; }
    [ObservableProperty] public partial string GridColorText { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    public IBrush BackgroundPreview => Preview(BackgroundText);

    public bool Accepted { get; private set; }

    public event Action<bool>? CloseRequested;

    [RelayCommand]
    private void Ok()
    {
        if (!Apply()) return;
        Accepted = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    /// <summary>Validates and applies the fields (one undo step). Returns false and sets <see cref="Error"/> on invalid input.</summary>
    public bool Apply()
    {
        Error = null;
        if (Name.Trim().Length == 0)
        {
            Error = "The zone needs a name.";
            return false;
        }
        if (!TryColor(BackgroundText, out var background) || !TryColor(GridColorText, out var grid))
        {
            Error = "Unknown colour: use #RRGGBB, a colour name or leave it empty.";
            return false;
        }
        var gx = (int)Math.Clamp(GridX ?? MapZone.DefaultRoomSize, 10, 10_000);
        var gy = (int)Math.Clamp(GridY ?? MapZone.DefaultRoomSize, 10, 10_000);
        var editor = _map.Editor;
        using (editor.Group("Zone properties"))
        {
            editor.SetProperty(Zone, nameof(MapZone.Name), Name.Trim());
            if (Zone.Color.Value != background.Value && !(Zone.Color.IsNone && background.IsNone)) editor.SetProperty(Zone, nameof(MapZone.Color), background);
            editor.SetProperty(Zone, nameof(MapZone.GridXInc), gx);
            editor.SetProperty(Zone, nameof(MapZone.GridYInc), gy);
            var gridValue = grid.IsNone ? new CmudColor(0) : grid;
            editor.SetProperty(Zone, nameof(MapZone.GridColor), gridValue);
            editor.SetProperty(Zone, nameof(MapZone.ParentId), Parent.Zone?.Id ?? -1);
        }
        return true;
    }

    private static bool TryColor(string text, out CmudColor color)
    {
        color = CmudColor.None;
        return text.Trim().Length == 0 || CmudColor.TryParse(text.Trim(), out color);
    }

    internal static IBrush Preview(string text) => text.Trim().Length > 0 && CmudColor.TryParse(text.Trim(), out var c) && !c.IsNone
        ? new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B))
        : Brushes.Transparent;

    private static HashSet<int> Descendants(MapDatabase db, int zoneId)
    {
        var result = new HashSet<int>();
        var stack = new Stack<int>([zoneId]);
        while (stack.Count > 0)
        {
            var id = stack.Pop();
            foreach (var child in db.Zones.Where(z => z.ParentId == id))
                if (result.Add(child.Id)) stack.Push(child.Id);
        }
        return result;
    }
}

/// <summary>A zone in a picker ("(none)" when <see cref="Zone"/> is null).</summary>
public sealed record ZoneChoice(MapZone? Zone)
{
    public string Name => Zone?.Name ?? "(none)";

    public override string ToString() => Name;
}

/// <summary>
/// Mapper Preferences (per profile): how rooms are captured (cMUD's mapper configuration: room name, description,
/// exits and prompt), the messages that cancel a move, the walk mode and whether the map uses cMUD's colours.
/// </summary>
public sealed partial class MapperPreferencesViewModel : ViewModelBase
{
    private readonly Func<string?>? _lastNameColor;

    public MapperPreferencesViewModel(MapperSettings current, Func<string?>? lastNameColor = null, string? profileName = null)
    {
        _lastNameColor = lastNameColor;
        Title = profileName is { Length: > 0 } ? $"Mapper Preferences — {profileName}" : "Mapper Preferences";
        CaptureMethod = current.CaptureMethod;
        CaptureName = current.CaptureName;
        NameColor = current.NameColor;
        NameLine = current.NameLine;
        NamePattern = current.NamePattern;
        NameAfterPrompt = current.NameAfterPrompt;
        NameEndsWithPeriod = current.NameEndsWithPeriod;
        NameProperCase = current.NameProperCase;
        VnumPattern = current.VnumPattern;
        CaptureDescription = current.CaptureDescription;
        ExitPattern = current.ExitPattern;
        ExitsBeforeDescription = current.ExitsBeforeDescription;
        PromptPattern = current.PromptPattern;
        PromptChar = current.PromptChar;
        AutoPromptDetect = current.AutoPromptDetect;
        BlankLineEndsParagraph = current.BlankLineEndsParagraph;
        FailurePatterns = string.Join("\n", current.FailurePatterns);
        WalkMode = WalkModes.FirstOrDefault(w => w.Mode == current.WalkMode) ?? WalkModes[0];
        SlowWalkTimeout = current.SlowWalkTimeoutMs;
        TimeoutAbortsWalk = current.TimeoutAbortsWalk;
        UseCmudColors = current.UseCmudColors;
        GmcpRoomRequest = current.GmcpRoomRequest;
        Result = current.Clone();
    }

    public string Title { get; }

    public static IReadOnlyList<RoomCaptureMethod> Methods { get; } = Enum.GetValues<RoomCaptureMethod>();

    public static IReadOnlyList<WalkModeChoice> WalkModes { get; } =
    [
        new(null, "Map default (MapSpeed)"), new(AMud.Mapper.Walking.WalkMode.Fast, "Fast"),
        new(AMud.Mapper.Walking.WalkMode.Safe, "Safe"), new(AMud.Mapper.Walking.WalkMode.Slow, "Slow"),
    ];

    [ObservableProperty] public partial RoomCaptureMethod CaptureMethod { get; set; }
    [ObservableProperty] public partial bool CaptureName { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameColorPreview))]
    public partial string NameColor { get; set; }

    [ObservableProperty] public partial decimal? NameLine { get; set; }
    [ObservableProperty] public partial string NamePattern { get; set; }
    [ObservableProperty] public partial bool NameAfterPrompt { get; set; }
    [ObservableProperty] public partial bool NameEndsWithPeriod { get; set; }
    [ObservableProperty] public partial bool NameProperCase { get; set; }
    [ObservableProperty] public partial string VnumPattern { get; set; }
    [ObservableProperty] public partial bool CaptureDescription { get; set; }
    [ObservableProperty] public partial string ExitPattern { get; set; }
    [ObservableProperty] public partial bool ExitsBeforeDescription { get; set; }
    [ObservableProperty] public partial string PromptPattern { get; set; }
    [ObservableProperty] public partial string PromptChar { get; set; }
    [ObservableProperty] public partial bool AutoPromptDetect { get; set; }
    [ObservableProperty] public partial bool BlankLineEndsParagraph { get; set; }

    /// <summary>One failure message pattern per line.</summary>
    [ObservableProperty] public partial string FailurePatterns { get; set; }

    [ObservableProperty] public partial WalkModeChoice WalkMode { get; set; }
    [ObservableProperty] public partial decimal? SlowWalkTimeout { get; set; }
    [ObservableProperty] public partial bool TimeoutAbortsWalk { get; set; }
    [ObservableProperty] public partial bool UseCmudColors { get; set; }

    /// <summary>The GMCP room request after login: empty = automatic (Aardwolf), "off" = never.</summary>
    [ObservableProperty] public partial string GmcpRoomRequest { get; set; }

    [ObservableProperty] public partial string? Error { get; set; }

    public IBrush NameColorPreview => NameColor.Trim().Length > 0 && MapperSettings.ParseHex(NameColor) is { } c
        ? new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B))
        : Brushes.Transparent;

    /// <summary>True when "use the colour of the last room name" has something to offer.</summary>
    public bool CanUseLastNameColor => _lastNameColor?.Invoke() is not null;

    /// <summary>The edited settings (valid once <see cref="Accepted"/>).</summary>
    public MapperSettings Result { get; private set; }

    public bool Accepted { get; private set; }

    public event Action<bool>? CloseRequested;

    [RelayCommand]
    private void UseLastNameColor()
    {
        if (_lastNameColor?.Invoke() is { } c) NameColor = c;
    }

    [RelayCommand]
    private void ResetFailurePatterns() => FailurePatterns = string.Join("\n", AMud.Mapper.Tracking.MoveFailureDetector.DefaultPatterns);

    [RelayCommand]
    private void ResetExitPattern() => ExitPattern = AMud.Mapper.Tracking.TextCaptureOptions.DefaultExitPattern;

    [RelayCommand]
    private void Ok()
    {
        if (!Validate()) return;
        Accepted = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    /// <summary>Checks the patterns and builds <see cref="Result"/>. Returns false and sets <see cref="Error"/> on invalid input.</summary>
    public bool Validate()
    {
        Error = null;
        foreach (var (label, pattern) in new[]
                 {
                     ("room name pattern", NamePattern), ("vnum pattern", VnumPattern), ("exit pattern", ExitPattern),
                     ("prompt pattern", PromptPattern),
                 })
        {
            if (MapperSettings.ValidatePattern(pattern) is { } error)
            {
                Error = $"The {label} is not a valid regular expression: {error}";
                return false;
            }
        }
        if (ExitPattern.Trim().Length == 0)
        {
            Error = "The exit pattern is required: the mapper finds rooms by their exit line.";
            return false;
        }
        Result = new MapperSettings
        {
            CaptureMethod = CaptureMethod,
            CaptureName = CaptureName,
            NameColor = NameColor.Trim(),
            NameLine = (int)Math.Clamp(NameLine ?? 0, 0, 50),
            NamePattern = NamePattern,
            NameAfterPrompt = NameAfterPrompt,
            NameEndsWithPeriod = NameEndsWithPeriod,
            NameProperCase = NameProperCase,
            VnumPattern = VnumPattern,
            CaptureDescription = CaptureDescription,
            ExitPattern = ExitPattern,
            ExitsBeforeDescription = ExitsBeforeDescription,
            PromptPattern = PromptPattern,
            PromptChar = PromptChar.Trim(),
            AutoPromptDetect = AutoPromptDetect,
            BlankLineEndsParagraph = BlankLineEndsParagraph,
            FailurePatterns = FailurePatterns.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(),
            WalkMode = WalkMode.Mode,
            SlowWalkTimeoutMs = (int)Math.Clamp(SlowWalkTimeout ?? 5000, 100, 600_000),
            TimeoutAbortsWalk = TimeoutAbortsWalk,
            UseCmudColors = UseCmudColors,
            GmcpRoomRequest = GmcpRoomRequest.Trim(),
        };
        return true;
    }
}

/// <summary>A walk mode in a picker (null = the map's default).</summary>
public sealed record WalkModeChoice(WalkMode? Mode, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A room found by the map search.</summary>
public sealed record RoomSearchResult(MapRoom Room, string Name, string Detail);

/// <summary>A zone in the zone list, with its room count.</summary>
public sealed record ZoneListItem(MapZone Zone, int RoomCount)
{
    public string Name => Zone.Name.Length > 0 ? Zone.Name : $"Zone {Zone.Id}";

    public string Detail => RoomCount.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A room colour offered by the colour picker (cMUD's standard colours).</summary>
public sealed record RoomColorChoice(string Name, CmudColor Color)
{
    public IBrush Brush => Color.IsNone ? Brushes.Transparent : new SolidColorBrush(Avalonia.Media.Color.FromRgb(Color.R, Color.G, Color.B));

    /// <summary>The 16 standard colours plus "none" (the kind's / default colour).</summary>
    public static IReadOnlyList<RoomColorChoice> Standard { get; } =
    [
        new("Default", CmudColor.None),
        new("Red", CmudColor.FromRgb(0xFF, 0, 0)), new("Maroon", CmudColor.FromRgb(0x80, 0, 0)),
        new("Orange", CmudColor.FromRgb(0xFF, 0x80, 0)), new("Yellow", CmudColor.FromRgb(0xFF, 0xFF, 0)),
        new("Olive", CmudColor.FromRgb(0x80, 0x80, 0)), new("Lime", CmudColor.FromRgb(0, 0xFF, 0)),
        new("Green", CmudColor.FromRgb(0, 0x80, 0)), new("Aqua", CmudColor.FromRgb(0, 0xFF, 0xFF)),
        new("Teal", CmudColor.FromRgb(0, 0x80, 0x80)), new("Blue", CmudColor.FromRgb(0, 0, 0xFF)),
        new("Navy", CmudColor.FromRgb(0, 0, 0x80)), new("Fuchsia", CmudColor.FromRgb(0xFF, 0, 0xFF)),
        new("Purple", CmudColor.FromRgb(0x80, 0, 0x80)), new("White", CmudColor.FromRgb(0xFF, 0xFF, 0xFF)),
        new("Silver", CmudColor.FromRgb(0xC0, 0xC0, 0xC0)), new("Gray", CmudColor.FromRgb(0x80, 0x80, 0x80)),
        new("Black", CmudColor.FromRgb(0, 0, 0)),
    ];
}
