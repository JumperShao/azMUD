using System.Globalization;
using AzMud.App.Mapping;
using AzMud.App.Preferences;
using AzMud.App.Services;
using AzMud.Client.Ansi;
using AzMud.Client.Logging;
using AzMud.Core.Mapping;
using AzMud.Core.Text;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.UI;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MapWalkMode = AzMud.Mapper.Walking.WalkMode;

namespace AzMud.App.ViewModels;

/// <summary>
/// The commands of the map panel's menu bar, laid out as cMUD's AutoMapper window menus (File, Edit, View, Zone, Actions,
/// Config, Help; <c>Views/MapPanel.axaml</c>). Most reuse the toolbar and context-menu features; the rest are here: Save
/// As, Exit, the toolbars, grid, snap and drag-select options, Normal Size, Centre on selected room, the spreadsheet
/// view, Map Preferences (Map Properties, Configuration Settings), Portals, zone New/Rename/Delete/Refresh, Keyboard
/// Creation, the speedwalk mode, recall and start locations, Look and Find, the configuration wizard (New Configuration,
/// Reconfigure), the mapper configuration's import and export, and the help topics.
/// </summary>
/// <remarks>
/// Nothing here sends a MUD-specific command: Look and Find send the map's look command (cMUD's generic <c>look</c>
/// default, <c>%look</c> changes it), and Recall only moves the map marker (cMUD's <c>#RECALL</c>); the MUD's own recall
/// command is the user's (an alias, or a portal the pathfinder uses).
/// </remarks>
public sealed partial class MapperViewModel
{
    /// <summary><see cref="AzMud.Core.Model.Profile.Options"/> key of the hidden toolbars (View › Toolbars), comma-separated.</summary>
    public const string ToolbarsOptionKey = "azmud.mapper.toolbars";

    private static readonly IReadOnlyList<FileFilter> MapFileFilters = [new("cMUD map", "*.dbm"), new("All files", "*")];
    private static readonly IReadOnlyList<FileFilter> ConfigTextFilters = [new("Text", "*.txt"), new("All files", "*")];
    private static readonly IReadOnlyList<FileFilter> ZfgFilters = [new("cMUD mapper configuration", "*.zfg"), new("All files", "*")];

    /// <summary>Closes the map panel (File › Exit; set by the session tab).</summary>
    public Action? CloseWindow { get; set; }

    /// <summary>Opens a help topic (Help menu; set by the session tab).</summary>
    public Func<string, bool>? ShowHelp { get; set; }

    /// <summary>Asks for a file to open (title, filters); set by the session tab.</summary>
    public Func<string, IReadOnlyList<FileFilter>, Task<string?>>? PickFile { get; set; }

    /// <summary>The clipboard (Config › Import/Export from and to the clipboard); set by the session tab.</summary>
    public Func<IClipboardService?>? Clipboard { get; set; }

    /// <summary>Saves the session's profile now (Config › Save config, after Save As and imports); set by the session tab.</summary>
    public Action? SaveProfile { get; set; }

    /// <summary>Edit › Find Room: the view focuses the search box.</summary>
    public event EventHandler? FindRoomRequested;

    /// <summary>The room a menu command applies to: the selected room (the first of a selection), else the current room; -1 = none.</summary>
    public int TargetRoomId =>
        View.SelectedRoomId >= 0 ? View.SelectedRoomId
        : View.SelectedRoomIds.Count > 0 ? View.SelectedRoomIds.First()
        : _map?.Database.GetRoom(View.CurrentRoomId) is not null ? View.CurrentRoomId : -1;

    private bool RequireMap()
    {
        if (_map is not null) return true;
        ActionText = "Open a map first (File › Open or New).";
        return false;
    }

    /// <summary>A map is open and may be changed (Edit map on); otherwise the status says why nothing happens.</summary>
    private bool RequireEditable()
    {
        if (!RequireMap()) return false;
        if (CanEditMap) return true;
        ActionText = AzMud.Mapper.Editing.MapLockedException.DefaultMessage;
        return false;
    }

    private void RefreshMenuState()
    {
        OnPropertyChanged(nameof(IsModeOff));
        OnPropertyChanged(nameof(IsModeFollow));
        OnPropertyChanged(nameof(IsModeMap));
        OnPropertyChanged(nameof(IsWalkFast));
        OnPropertyChanged(nameof(IsWalkSafe));
        OnPropertyChanged(nameof(IsWalkSlow));
        OnPropertyChanged(nameof(ShowGrid));
        OnPropertyChanged(nameof(SnapToGrid));
        OnPropertyChanged(nameof(DragSelect));
        OnPropertyChanged(nameof(HasStartLocation));
    }

    // ================================================================== File

    /// <summary>
    /// File › Save As: the map (with its <c>.ini</c>) copied to a new file, which this session then uses; other sessions
    /// sharing the old file keep it.
    /// </summary>
    [RelayCommand]
    public async Task<bool> SaveMapAsAsync()
    {
        if (!RequireMap() || _mapper is null || PickSaveFile is null) return false;
        var name = Path.GetFileName(_map!.Database.FilePath) is { Length: > 0 } file ? file : "map.dbm";
        var path = await PickSaveFile("Save Map As", name, MapFileFilters);
        if (path is null) return false;
        if (!path.EndsWith(".dbm", StringComparison.OrdinalIgnoreCase)) path += ".dbm";
        if (!await _mapper.SaveAsAsync(path)) return false;
        SaveProfile?.Invoke(); // the profile's map file changed
        ActionText = $"Map saved as {path}.";
        return true;
    }

    /// <summary>File › Print: the shown zone and level to the system print dialog (<see cref="PrintMapAsync"/>).</summary>
    [RelayCommand]
    private Task PrintMap() => PrintMapAsync();

    /// <summary>File › Off / Follow / Map: the mapper mode.</summary>
    [RelayCommand]
    private void SetMode(string? mode)
    {
        if (Enum.TryParse<MapperMode>(mode, true, out var m)) Mode = m;
        RefreshMenuState();
    }

    /// <summary>File › Exit: closes the map panel (the map stays open for the session).</summary>
    [RelayCommand]
    private void Exit() => CloseWindow?.Invoke();

    // ================================================================== Edit

    /// <summary>Edit › Move (Ctrl-M): the Move dialog for the selection.</summary>
    [RelayCommand]
    private async Task MoveSelectionAsync()
    {
        if (!RequireEditable()) return;
        if (View.SelectedRoomIds.Count == 0)
        {
            ActionText = "Select the rooms to move first.";
            return;
        }
        await MoveRoomsAsync(View.SelectedRoomIds.First());
    }

    /// <summary>
    /// Edit › Move Rooms to Zone (cMUD's Ctrl-Z; azMUD keeps Ctrl/Cmd-Z for Undo): the selected rooms go to the zone picked
    /// from the list, or to a new zone (the list's first entry), as one undo step.
    /// </summary>
    [RelayCommand]
    public async Task<bool> MoveSelectionToZoneAsync()
    {
        if (!RequireEditable() || Dialogs is null) return false;
        if (View.SelectedRoomIds.Count == 0)
        {
            ActionText = "Select the rooms to move to another zone first.";
            return false;
        }
        var rooms = View.SelectedRoomIds.ToList();
        var zones = _zones.Where(z => rooms.Any(r => _map!.Database.GetRoom(r)?.ZoneId != z.Id)).ToList();
        var choices = new List<string> { "New Zone…" };
        choices.AddRange(zones.Select(z => z.Name.Length > 0 ? z.Name : $"Zone {z.Id}"));
        var picked = await Dialogs.PickAsync("Move Rooms to Zone", $"Move {(rooms.Count == 1 ? "the room" : $"{rooms.Count} rooms")} to:", choices);
        if (picked is not { } index || index < 0 || index >= choices.Count) return false;
        if (index == 0) return await MoveRoomsToNewZoneAsync(rooms[0]) is not null;
        MoveRoomsToZone(rooms[0], zones[index - 1].Id);
        return true;
    }

    /// <summary>Edit › Merge Rooms (Ctrl-G): the selection merged into its first room, or the rooms stacked on the selected (or current) room.</summary>
    [RelayCommand]
    private void MergeSelection()
    {
        if (!RequireEditable()) return;
        if (TargetRoomId is var room and >= 0) MergeRooms(room);
        else ActionText = "Select the rooms to merge first.";
    }

    /// <summary>
    /// Edit › Add Link: links the two selected rooms both ways, in the compass directions between them (cMUD's link tool;
    /// in azMUD a link is also drawn by dragging from a room's edge in edit mode).
    /// </summary>
    [RelayCommand]
    private void AddLink()
    {
        if (!RequireEditable()) return;
        if (View.SelectedRoomIds.Count != 2)
        {
            ActionText = "Select two rooms to link (Shift-click the second), or drag from a room's edge to another room in edit mode.";
            return;
        }
        var ids = View.SelectedRoomIds.ToList();
        ActionText = LinkRoomsBetween(ids[0], ids[1]) is not null ? "Rooms linked." : "The rooms could not be linked.";
    }

    /// <summary>Edit › Add Room: edit mode with the Room tool (click empty grid to add a room), cMUD's rectangle tool.</summary>
    [RelayCommand]
    private void AddRoomTool()
    {
        if (!RequireEditable()) return;
        Tool = MapEditTool.AddRoom;
        ActionText = "Click on the map where the new room goes.";
    }

    /// <summary>Edit › Find Room (Ctrl-F), the toolbar's Search map for room: opens the search field over the map and focuses it.</summary>
    [RelayCommand]
    private void FindRoom()
    {
        IsSearchOpen = true;
        FindRoomRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Edit › Room Properties (Ctrl-P): the selected room's, else the current room's.</summary>
    [RelayCommand]
    private async Task RoomPropertiesAsync()
    {
        if (!RequireMap()) return;
        // A selected link (cMUD's link menu, Ctrl+P): its room's Exits page, on that link.
        if (View.SelectedRoomIds.Count == 0 && View.SelectedExitIds.Count == 1 && _map!.Database.Exits.Get(View.SelectedExitIds.First()) is { } exit)
        {
            await EditRoomAsync(exit.FromId, exit.Id);
            return;
        }
        if (!await EditSelectedOrCurrentRoomAsync() && TargetRoomId < 0) ActionText = "Select a room first.";
    }

    /// <summary>The link Relink Link waits to reattach (-1: none).</summary>
    public int RelinkExitId { get; private set; } = -1;

    /// <summary>
    /// Relink Link (cMUD's link menu, Ctrl+R): the next room clicked becomes the link's destination; a stub becomes a
    /// link to it. Escape cancels.
    /// </summary>
    [RelayCommand]
    public void StartRelink(int exitId)
    {
        if (_map?.Database.Exits.Get(exitId) is null || !RequireEditable()) return;
        RelinkExitId = exitId;
        ActionText = "Relink: click the room the link should lead to.";
    }

    /// <summary>Ctrl+R: relinks the selected link.</summary>
    [RelayCommand]
    private void RelinkSelection()
    {
        if (View.SelectedExitIds.Count == 1) StartRelink(View.SelectedExitIds.First());
        else ActionText = "Select a link to relink.";
    }

    /// <summary>A room was clicked: the link waiting for Relink Link now leads there. False when none was waiting.</summary>
    public bool FinishRelink(int roomId)
    {
        if (RelinkExitId < 0) return false;
        var exitId = RelinkExitId;
        RelinkExitId = -1;
        if (_map?.Database.Exits.Get(exitId) is not { } exit || View.Geometry is not { } g || g.GetRoom(roomId) is not { } to ||
            g.GetRoom(exit.FromId) is not { } from || roomId == exit.FromId)
        {
            ActionText = "Relink cancelled.";
            return false;
        }
        var toward = AzMud.Mapper.UI.MapViewModel.DirectionFromVector(from.Bounds.Center.X - to.Bounds.Center.X, from.Bounds.Center.Y - to.Bounds.Center.Y);
        var done = exit.IsStub
            ? View.LinkRooms(exit.FromId, exit.Direction, roomId, toward, twoWay: true) is not null
            : View.MoveLinkEndTo(exit.Id, atTarget: true, roomId, to.Bounds.Center);
        ActionText = done ? "Link relinked." : "The link could not be relinked.";
        return done;
    }

    /// <summary>Escape: Relink Link is cancelled.</summary>
    public void CancelRelink()
    {
        if (RelinkExitId < 0) return;
        RelinkExitId = -1;
        ActionText = "Relink cancelled.";
    }

    /// <summary>Edit › Portals: the map's portals.</summary>
    [RelayCommand]
    public async Task<bool> ShowPortalsAsync()
    {
        if (!RequireEditable() || Dialogs is null) return false;
        var portals = new PortalsViewModel(_map!, TargetRoomId);
        return await Dialogs.ShowPortalsAsync(portals);
    }

    /// <summary>
    /// Edit › Link Kinds: the map's custom exit types (<see cref="LinkKindsViewModel"/>); the map is redrawn in the kinds'
    /// looks when they are applied.
    /// </summary>
    [RelayCommand]
    public async Task<bool> ShowLinkKindsAsync()
    {
        if (!RequireEditable() || Dialogs is null) return false;
        var applied = await Dialogs.ShowLinkKindsAsync(new LinkKindsViewModel(_map!));
        if (applied) View.Invalidate();
        return applied;
    }

    /// <summary>
    /// Edit › Room Types: the map's room types (<see cref="RoomKindsViewModel"/>); the map is redrawn in the types' colours
    /// when they are applied.
    /// </summary>
    [RelayCommand]
    public async Task<bool> ShowRoomKindsAsync()
    {
        if (!RequireEditable() || Dialogs is null) return false;
        var applied = await Dialogs.ShowRoomKindsAsync(new RoomKindsViewModel(_map!));
        if (applied)
        {
            View.Invalidate();
            RefreshMenuState(); // the room menu's Kind list
        }
        return applied;
    }

    /// <summary>Edit › Map Properties (Ctrl-O): Map Preferences at Appearance (cMUD's one window for both).</summary>
    [RelayCommand]
    public async Task<bool> ShowMapPropertiesAsync() => RequireMap() && await ShowMapPreferencesAsync(MapPreferenceCatalog.AppearancePath);

    /// <summary>Config › Configuration Settings: Map Preferences at Configuration › Room Name, as in cMUD.</summary>
    [RelayCommand]
    public Task<bool> ShowConfigurationSettingsAsync() => ShowMapPreferencesAsync(MapPreferenceCatalog.ConfigurationPath);

    /// <summary>
    /// Map Preferences (<see cref="MapPreferencesViewModel"/>) for this map, its displayed zone and the session, at
    /// <paramref name="page"/> (null: Appearance, or Configuration without a map). True when something was stored (OK
    /// or Apply); the map is redrawn after each store.
    /// </summary>
    public async Task<bool> ShowMapPreferencesAsync(string? page)
    {
        if (Dialogs is null) return false;
        var context = SessionPreferences?.Invoke() ?? new PreferencesContext(new PreferenceService(new AppPreferences()), null, null);
        var preferences = new MapPreferencesViewModel(new MapPreferencesContext(_map, _map is null ? null : View.Zone, context), page);
        preferences.Applied += () =>
        {
            RefreshRenderSettings();
            View.Invalidate();
            RefreshMenuState();
            ActionText = "Map preferences saved.";
        };
        await Dialogs.ShowMapPreferencesAsync(preferences);
        return preferences.HasApplied;
    }

    /// <summary>The session's preferences, for Map Preferences' session options (set by the session tab).</summary>
    public Func<PreferencesContext>? SessionPreferences { get; set; }

    // ================================================================== View

    /// <summary>View › Toolbars › Main Toolbar: level, zoom, search, zone list, favourites and preferences.</summary>
    [ObservableProperty] public partial bool ShowMainToolbar { get; set; } = true;

    /// <summary>View › Toolbars › Draw: the Edit toggle and the drawing tools.</summary>
    [ObservableProperty] public partial bool ShowDrawToolbar { get; set; } = true;

    /// <summary>View › Toolbars › Tracking: centre, Follow, the mapper mode and the walk mode.</summary>
    [ObservableProperty] public partial bool ShowTrackingToolbar { get; set; } = true;

    /// <summary>View › Toolbars › Room Name: the current room's name in the status line.</summary>
    [ObservableProperty] public partial bool ShowRoomNameBar { get; set; } = true;

    /// <summary>View › Toolbars › Zone: the zone picker and the breadcrumb.</summary>
    [ObservableProperty] public partial bool ShowZoneToolbar { get; set; } = true;

    /// <summary>Some toolbar is shown (the toolbar strip is hidden without one).</summary>
    public bool HasToolbar => ShowMainToolbar || ShowDrawToolbar || ShowTrackingToolbar || ShowZoneToolbar;

    partial void OnShowMainToolbarChanged(bool value) => OnToolbarsChanged();
    partial void OnShowDrawToolbarChanged(bool value) => OnToolbarsChanged();
    partial void OnShowTrackingToolbarChanged(bool value) => OnToolbarsChanged();
    partial void OnShowRoomNameBarChanged(bool value)
    {
        OnToolbarsChanged();
        OnPropertyChanged(nameof(StatusLine));
    }
    partial void OnShowZoneToolbarChanged(bool value) => OnToolbarsChanged();

    private bool _loadingToolbars;

    private void OnToolbarsChanged()
    {
        OnPropertyChanged(nameof(HasToolbar));
        if (_loadingToolbars || _mapper is null) return;
        var hidden = new List<string>();
        if (!ShowMainToolbar) hidden.Add("Main");
        if (!ShowDrawToolbar) hidden.Add("Draw");
        if (!ShowTrackingToolbar) hidden.Add("Tracking");
        if (!ShowRoomNameBar) hidden.Add("RoomName");
        if (!ShowZoneToolbar) hidden.Add("Zone");
        if (hidden.Count == 0) _mapper.Profile.Options.Remove(ToolbarsOptionKey);
        else _mapper.Profile.Options[ToolbarsOptionKey] = string.Join(",", hidden);
    }

    /// <summary>Reads the hidden toolbars of the session's profile.</summary>
    private void LoadToolbars()
    {
        var hidden = _mapper?.Profile.Options.GetValueOrDefault(ToolbarsOptionKey) is { } text
            ? text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : [];
        _loadingToolbars = true;
        try
        {
            ShowMainToolbar = !hidden.Contains("Main");
            ShowDrawToolbar = !hidden.Contains("Draw");
            ShowTrackingToolbar = !hidden.Contains("Tracking");
            ShowRoomNameBar = !hidden.Contains("RoomName");
            ShowZoneToolbar = !hidden.Contains("Zone");
        }
        finally
        {
            _loadingToolbars = false;
        }
    }

    /// <summary>View › Toolbars › (Main Toolbar, Draw, Tracking, Room Name, Zone): shows or hides one (kept per session).</summary>
    [RelayCommand]
    private void ToggleToolbar(string? name)
    {
        switch (name)
        {
            case "Main": ShowMainToolbar = !ShowMainToolbar; break;
            case "Draw": ShowDrawToolbar = !ShowDrawToolbar; break;
            case "Tracking": ShowTrackingToolbar = !ShowTrackingToolbar; break;
            case "RoomName": ShowRoomNameBar = !ShowRoomNameBar; break;
            case "Zone": ShowZoneToolbar = !ShowZoneToolbar; break;
        }
    }

    /// <summary>View › Grid › Grid: the background grid (the map's <c>ShowGrid</c>), in edit mode too.</summary>
    public bool ShowGrid => _map?.Preferences.ShowGrid ?? false;

    /// <summary>View › Grid › Snap to Grid (the map's <c>Snap</c>).</summary>
    public bool SnapToGrid => _map?.Preferences.Snap ?? true;

    /// <summary>View › Drag to Select rooms (the map's <c>DragSelect</c>).</summary>
    public bool DragSelect => _map?.Preferences.DragSelect ?? true;

    [RelayCommand]
    private void ToggleGrid() => UpdatePreferences(p => p.ShowGrid = !p.ShowGrid);

    [RelayCommand]
    private void ToggleSnapToGrid() => UpdatePreferences(p => p.Snap = !p.Snap);

    [RelayCommand]
    private void ToggleDragSelect() => UpdatePreferences(p => p.DragSelect = !p.DragSelect);

    /// <summary>Changes the map's preferences and saves them to its <c>.ini</c> (what changed only).</summary>
    private bool UpdatePreferences(Action<MapPreferences> change)
    {
        if (!RequireMap()) return false;
        var p = _map!.Preferences.Clone();
        change(p);
        try
        {
            _map.SavePreferences(p);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ActionText = "The map properties could not be saved: " + ex.Message;
            return false;
        }
        RefreshRenderSettings();
        RefreshMenuState();
        return true;
    }

    /// <summary>
    /// View › Stay on Top: the map's floating window stays above azMUD's other windows (kept with the layout; set by the session
    /// tab as the layout changes).
    /// </summary>
    [ObservableProperty] public partial bool IsStayOnTop { get; set; }

    /// <summary>Turns Stay on Top on or off; a docked map floats first (set by the session tab).</summary>
    public Action? StayOnTopToggled { get; set; }

    /// <summary>View › Stay on Top.</summary>
    [RelayCommand]
    private void ToggleStayOnTop() => StayOnTopToggled?.Invoke();

    /// <summary>View › Normal Size: 100% zoom.</summary>
    [RelayCommand]
    private void NormalSize() => View.Scale = View.Settings.ReferenceScale;

    /// <summary>View › Center on selected room (Ctrl-Q): switches zone and level to it and stops following.</summary>
    [RelayCommand]
    private void CenterOnSelected()
    {
        if (!RequireMap()) return;
        var room = View.SelectedRoomId >= 0 ? View.SelectedRoomId : View.SelectedRoomIds.FirstOrDefault(-1);
        if (room < 0)
        {
            ActionText = "Select a room first.";
            return;
        }
        View.PauseFollow();
        View.CenterOnRoom(room);
    }

    /// <summary>
    /// View › Spreadsheet view: the rooms as a sortable table; double-click one for its properties. Its cells can be edited
    /// while the map can (<see cref="CanEditSpreadsheet"/>), as drafts saved by its Save Changes.
    /// </summary>
    [RelayCommand]
    public async Task<RoomListViewModel?> ShowSpreadsheetAsync()
    {
        if (!RequireMap() || Dialogs is null) return null;
        var dialogs = Dialogs;
        var list = new RoomListViewModel(_map!, View.ZoneId)
        {
            EditRoom = EditRoomAsync,
            ShowRoom = id =>
            {
                View.PauseFollow();
                View.CenterOnRoom(id);
                View.Select(id);
            },
            ConfirmDiscard = () => dialogs.ConfirmAsync("Spreadsheet view", "Discard the changes that were not saved?", "Discard"),
            CanEdit = CanEditSpreadsheet,
        };
        _roomLists.Add(list);
        try
        {
            await dialogs.ShowRoomListAsync(list);
        }
        finally
        {
            _roomLists.Remove(list);
        }
        return list;
    }

    private readonly List<RoomListViewModel> _roomLists = [];

    /// <summary>
    /// The spreadsheet view's cells can be edited: the mapper is in Map mode, or the map is unlocked (Edit map). Follow mode's
    /// tracking never writes the map; the spreadsheet writes only what is typed, on Save Changes.
    /// </summary>
    public bool CanEditSpreadsheet => CanEditMap;

    /// <summary>The open spreadsheet views follow the mapper's mode and Edit map.</summary>
    private void RefreshSpreadsheets()
    {
        foreach (var list in _roomLists) list.CanEdit = CanEditSpreadsheet;
    }

    // ================================================================== Zone

    /// <summary>Zone › New Zone: asks for a name, adds the zone (beside the displayed one) and shows it.</summary>
    [RelayCommand]
    public async Task<MapZone?> NewZoneAsync()
    {
        if (!RequireEditable() || Dialogs is null) return null;
        var name = await Dialogs.PromptTextAsync("New Zone", "Name of the new zone:", "");
        if (name is null || name.Trim().Length == 0) return null;
        var zone = _map!.Editor.AddZone(name.Trim(), View.Zone?.ParentId ?? -1);
        ShowZone(zone.Id);
        ActionText = $"Zone {zone.Name} added.";
        return zone;
    }

    /// <summary>Zone › Rename: the displayed zone's name (one undo step).</summary>
    [RelayCommand]
    public async Task<bool> RenameZoneAsync()
    {
        if (!RequireEditable() || View.Zone is not { } zone || Dialogs is null) return false;
        var name = await Dialogs.PromptTextAsync("Rename Zone", "New name of the zone:", zone.Name);
        if (name is null || name.Trim().Length == 0 || name.Trim() == zone.Name) return false;
        _map!.Editor.SetProperty(zone, nameof(MapZone.Name), name.Trim());
        RefreshZones();
        return true;
    }

    /// <summary>Zone › Delete Zone: after asking, the displayed zone with its rooms and labels (one undo step).</summary>
    [RelayCommand]
    public async Task<bool> DeleteZoneAsync()
    {
        if (!RequireEditable() || View.Zone is not { } zone || Dialogs is null) return false;
        var rooms = _map!.Database.RoomsInZone(zone.Id).Count;
        var question = $"Delete the zone {zone.Name} and its {(rooms == 1 ? "room" : $"{rooms} rooms")}? Links into it from other " +
                       "zones become unexplored exits. Edit › Undo brings it back.";
        if (!await Dialogs.ConfirmAsync("Delete Zone", question, "Delete Zone")) return false;
        if (_map.Database.GetRoom(_map.CurrentRoomId)?.ZoneId == zone.Id) _mapper?.Teleport(-1);
        View.ClearSelection();
        if (!_map.Editor.DeleteZone(zone.Id)) return false;
        var next = _map.Database.Zones.Get(zone.ParentId) ?? _map.Database.Zones.OrderBy(z => z.Name, StringComparer.CurrentCultureIgnoreCase).FirstOrDefault();
        if (next is not null) View.ShowZone(next.Id);
        RefreshZones();
        ActionText = $"Zone {zone.Name} deleted.";
        return true;
    }

    /// <summary>
    /// Zone › Keyboard Creation (cMUD: "the map will be put into Map mode. Now the keys on the keypad can be used to move
    /// around and create rooms as you go"): the keypad's eight compass keys move the current room along an existing link,
    /// or create a room linked in that direction (see <see cref="KeyboardMove"/>).
    /// </summary>
    [ObservableProperty] public partial bool KeyboardCreation { get; set; }

    partial void OnKeyboardCreationChanged(bool value)
    {
        if (value && _map is not null) Mode = MapperMode.Map;
        RefreshMenuState();
        ActionText = value ? "Keyboard creation: the keypad's direction keys move and create rooms (with the map focused)." : "";
    }

    [RelayCommand]
    private void ToggleKeyboardCreation()
    {
        if (!KeyboardCreation && !RequireEditable()) return;
        KeyboardCreation = !KeyboardCreation;
    }

    /// <summary>
    /// A keypad direction while <see cref="KeyboardCreation"/> is on: the current room moves along the link in
    /// <paramref name="dir"/>, or a new room is made there (linked both ways, placed as Map mode places rooms) and becomes
    /// the current room. Nothing is sent to the MUD. False when there is no current room.
    /// </summary>
    public bool KeyboardMove(MapDir dir)
    {
        if (!KeyboardCreation || _map is null) return false;
        if (!CanEditMap)
        {
            ActionText = AzMud.Mapper.Editing.MapLockedException.DefaultMessage;
            return false;
        }
        if (_map.Database.GetRoom(_map.CurrentRoomId) is not { } from)
        {
            ActionText = "Keyboard creation needs a current room: right-click a room › Set Current Position, or add one.";
            return false;
        }
        var exit = _map.Database.FindExit(from.Id, dir);
        if (exit is { IsStub: false } && _map.Database.GetRoom(exit.ToId) is { } to)
        {
            _mapper?.Teleport(to.Id);
            return true;
        }
        MapRoom? room;
        using (_map.Editor.Group("Keyboard creation"))
        {
            if (exit is { IsStub: true }) _map.Editor.Unlink(exit.Id);
            room = _map.MakeRoom(dir.ShortName());
            // Map Preferences › Interface › Auto Connect: the new room is linked to its neighbours too.
            if (room is not null) _map.Tracker.AutoConnect(room, from.Id);
        }
        if (room is null) return false;
        View.CenterOnCurrentRoom();
        return true;
    }

    /// <summary>Zone › Refresh: reads the zones again and redraws the map.</summary>
    [RelayCommand]
    private void Refresh()
    {
        RefreshZones();
        RefreshFavorites();
        RefreshLocations();
        RefreshRenderSettings();
        View.Invalidate();
    }

    // ================================================================== Actions

    /// <summary>Actions › Speedwalk Mode › Fast / Safe / Slow (per session, as the toolbar's walk mode).</summary>
    [RelayCommand]
    private void SetWalkMode(string? mode)
    {
        if (Enum.TryParse<MapWalkMode>(mode, true, out var m)) WalkMode = m;
        RefreshMenuState();
    }

    /// <summary>
    /// Actions › Recall (cMUD's <c>#RECALL</c>): the map marker goes to the recall location (else the start location).
    /// Nothing is sent to the MUD: send the MUD's recall command yourself (or make it a portal).
    /// </summary>
    [RelayCommand]
    private void Recall()
    {
        if (!RequireMap()) return;
        var room = _map!.RecallRoomId;
        if (room < 0)
        {
            ActionText = "The map has no recall location: select a room and choose Actions › Set recall location.";
            return;
        }
        Teleport(room);
        View.CenterOnCurrentRoom();
    }

    /// <summary>Actions › Set current position: the selected room becomes the current room (#TELEPORT).</summary>
    [RelayCommand]
    private void SetCurrentPosition()
    {
        if (!RequireMap()) return;
        var room = View.SelectedRoomId >= 0 ? View.SelectedRoomId : View.SelectedRoomIds.FirstOrDefault(-1);
        if (room < 0) ActionText = "Select the room you are in first.";
        else Teleport(room);
    }

    /// <summary>The map has a start location (Actions › Clear start location is enabled).</summary>
    public bool HasStartLocation => _map?.StartRoomId >= 0;

    /// <summary>Actions › Set recall location: the selected (or current) room is where Recall goes (the map's <c>RecallRoom</c>).</summary>
    [RelayCommand]
    private void SetRecallLocation()
    {
        if (!RequireMap()) return;
        if (TargetRoomId is var room and >= 0)
        {
            if (UpdatePreferences(p => p.RecallRoom = room)) ActionText = $"Recall location set to {RoomTitle(room)}.";
        }
        else ActionText = "Select a room first.";
    }

    /// <summary>
    /// Actions › Set start location: sessions opening the map start in the selected (or current) room (the map's
    /// <c>StartRoom</c> and <c>DoStart</c>) instead of where they last were.
    /// </summary>
    [RelayCommand]
    private void SetStartLocation()
    {
        if (!RequireMap()) return;
        if (TargetRoomId is var room and >= 0)
        {
            if (UpdatePreferences(p =>
                {
                    p.StartRoom = room;
                    p.DoStart = true;
                }))
                ActionText = $"Start location set to {RoomTitle(room)}.";
        }
        else ActionText = "Select a room first.";
    }

    /// <summary>Actions › Clear start location: sessions start where they last were again.</summary>
    [RelayCommand]
    private void ClearStartLocation()
    {
        if (!RequireMap()) return;
        if (UpdatePreferences(p =>
            {
                p.StartRoom = 0;
                p.DoStart = false;
            }))
            ActionText = "Start location cleared.";
    }

    /// <summary>Actions › Look (reload room info), cMUD's <c>#LOOK</c>: sends the look command and re-reads the current room.</summary>
    [RelayCommand]
    private void LookRoom()
    {
        if (RequireMap() && _mapper?.Look(MapLookMode.Reload) == true)
            ActionText = CanEditMap ? "Looking: the current room is read again from the MUD's answer."
                : "Looking: the map is locked, so the MUD's answer only finds where you are (turn on Edit map to reload the room).";
    }

    /// <summary>Actions › Find location on MUD, cMUD's <c>#FIND</c>: sends the look command and locates the room on the map.</summary>
    [RelayCommand]
    private void FindLocation()
    {
        if (RequireMap() && _mapper?.Look(MapLookMode.Find) == true) ActionText = "Finding your location from the MUD's room description.";
    }

    private string RoomTitle(int roomId) =>
        _map?.Database.GetRoom(roomId) is { } r ? (r.Name.Length > 0 ? r.Name : "room " + r.Id) : "room " + roomId;

    // ================================================================== Config

    /// <summary><see cref="AzMud.Core.Model.Profile.Options"/> key of the configuration wizard's last move command.</summary>
    public const string WizardCommandOptionKey = "azmud.mapper.wizard.command";

    /// <summary>The session's speedwalk run command (Preferences › Scripting › General Scripting › Speedwalk run command; the speedwalker's option).</summary>
    public const string RunCommandOptionKey = "pref.SpeedwalkRun";

    /// <summary>
    /// Finds a menu item of the map window by its captions (set by the map panel); null while no map panel is shown.
    /// </summary>
    public Func<IReadOnlyList<string>, bool>? MenuPathInvoker { get; set; }

    /// <summary>
    /// cMUD's <c>#MENU {mapper|file|map}</c>: runs the map window's menu item with those captions (case and "…" ignored).
    /// File › Off, Follow and Map (the mapper mode) work without the map window; other items need it open.
    /// </summary>
    public bool ExecuteMenuPath(IReadOnlyList<string> path)
    {
        static string Key(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var keys = path.Select(Key).ToList();
        if (keys is ["file", var mode])
        {
            MapperMode? m = mode switch { "off" => MapperMode.Off, "follow" => MapperMode.Follow, "map" => MapperMode.Map, _ => null };
            if (m is { } chosen && _mapper is not null)
            {
                Mode = chosen;
                return true;
            }
        }
        return MenuPathInvoker?.Invoke(path) ?? false;
    }

    /// <summary>Profile option set once the wizard has been offered on entering Map or edit mode.</summary>
    public const string WizardOfferedOptionKey = "azmud.mapper.wizard.offered";

    /// <summary>
    /// cMUD: entering Map mode (or editing the map) the first time on a session whose mapper has not been configured
    /// opens the configuration wizard. Offered once per session (Cancel keeps the settings as they are; Config ›
    /// New Configuration opens it again); a session with mapper settings of its own is not asked.
    /// </summary>
    private void OfferConfigWizard()
    {
        if (_mapper is not { } mapper || Dialogs is null) return;
        var options = mapper.Profile.Options;
        if (options.ContainsKey(WizardOfferedOptionKey) || options.ContainsKey(MapperSettings.KeyPrefix + "capture")) return;
        options[WizardOfferedOptionKey] = "1";
        SaveProfile?.Invoke();
        _ = RunConfigWizardAsync(reconfigure: false);
    }

    private static readonly IReadOnlyList<FileFilter> LogFileFilters =
        [new("Logs", "*.log", "*.txt", "*.ans", "*.htm", "*.html"), new("All files", "*")];

    /// <summary>
    /// Config › New Configuration: the configuration wizard (<see cref="MapperConfigWizardViewModel"/>) from the default
    /// text capture settings.
    /// </summary>
    [RelayCommand]
    public Task<bool> NewConfigurationAsync() => RunConfigWizardAsync(reconfigure: false);

    /// <summary>Config › Reconfigure (cMUD: "you can start the wizard by selecting Reconfigure"): the wizard with the current settings.</summary>
    [RelayCommand]
    public Task<bool> ReconfigureAsync() => RunConfigWizardAsync(reconfigure: true);

    /// <summary>
    /// Runs the configuration wizard for the session. Finish stores its settings in the session (as Map Preferences'
    /// Configuration tabs would) and saves the profile; Cancel changes nothing. Its only command to the MUD is the one
    /// move it sends when Send and Capture is pressed; without a connection it works on pasted text or a log file.
    /// </summary>
    public async Task<bool> RunConfigWizardAsync(bool reconfigure)
    {
        if (_mapper is not { } mapper)
        {
            ActionText = "Open a session or map first.";
            return false;
        }
        if (Dialogs is null) return false;
        var client = mapper.Client;
        var ansi = client?.Options.Ansi;
        var palette = ansi?.Palette ?? AnsiPalette.ZMud;
        var host = new MapperConfigWizardHost
        {
            IsConnected = () => mapper.Client is { IsConnected: true },
            Capture = client is null ? null : (command, timeout) => MapperConfigCapture.CaptureAsync(mapper, command, timeout),
            PickLogFile = PickFile is { } pick ? () => pick("Load Log File", LogFileFilters) : null,
            ReadLog = path => LogReader.ReadFile(path, ansi),
            ParseText = text => LogReader.Read(text, LogFormat.Ansi, ansi),
            ResolveColor = spec => CmudColors.TryParse(spec, palette, out var c) ? c : MapperSettings.ParseHex(spec),
            ColorName = color => ColorName(color, palette),
            Directions = _map?.Directions,
            LastCommand = mapper.Profile.Options.GetValueOrDefault(WizardCommandOptionKey),
            GmcpRooms = mapper.HasGmcpRoomData,
            LastGmcpRoom = () => mapper.LastGmcpRoom,
            CaptureMethod = mapper.Settings.CaptureMethod,
            RunCommand = mapper.Profile.Options.GetValueOrDefault(RunCommandOptionKey),
        };
        var wizard = new MapperConfigWizardViewModel(mapper.Settings, reconfigure, host);
        await Dialogs.ShowMapperConfigWizardAsync(wizard);
        if (!wizard.Accepted || wizard.Result is not { } settings)
        {
            ActionText = "Mapper configuration cancelled: nothing changed.";
            return false;
        }
        mapper.Settings = settings; // stored in the profile and applied
        if (wizard.UsedCommand is { } used) mapper.Profile.Options[WizardCommandOptionKey] = used;
        if (wizard.RunCommand.Trim() is { Length: > 0 } run) mapper.Profile.Options[RunCommandOptionKey] = run;
        else mapper.Profile.Options.Remove(RunCommandOptionKey);
        SaveProfile?.Invoke();
        RefreshMenuState();
        ActionText = "Mapper configured from the room text.";
        return true;
    }

    /// <summary>A colour's cMUD name in the palette (<c>yellow</c>, <c>bold yellow</c>), or null when the palette lacks it.</summary>
    private static string? ColorName(RgbColor color, AnsiPalette palette)
    {
        string[] names = ["black", "red", "green", "yellow", "blue", "magenta", "cyan", "white"];
        for (var i = 0; i < 16; i++)
            if (palette[i] is var p && p.R == color.R && p.G == color.G && p.B == color.B)
                return i < 8 ? names[i] : "bold " + names[i - 8];
        return null;
    }

    /// <summary>
    /// Config › Import config › From zfg file / from txt file / from clipboard: reads a mapper configuration (the room
    /// capture, failure messages and walking of <see cref="MapperSettings"/>, in azMUD's text form, see
    /// <see cref="MapperSettings.ToConfigText"/>) into the session's settings. A binary cMUD <c>.zfg</c> is read with
    /// <see cref="CmudMapperConfigFile"/> (docs/formats/cmud-other-files.md §1): of its partly decoded layout, the prompt
    /// trigger pattern is imported (a zScript pattern is converted to a regex, <see cref="ScriptAnalysis.CompilePattern"/>); a blank one (cMUD's defaults) or one in an
    /// unknown layout imports nothing. A text <c>.zfg</c> is read as azMUD's text, and its <c>[Options]</c> keys are applied
    /// to the open map as <c>#CONFIG</c> does.
    /// </summary>
    [RelayCommand]
    public async Task<bool> ImportConfigAsync(string? source)
    {
        if (_mapper is null)
        {
            ActionText = "Open a session or map first.";
            return false;
        }
        string? text;
        var zfg = string.Equals(source, "zfg", StringComparison.OrdinalIgnoreCase);
        if (string.Equals(source, "clipboard", StringComparison.OrdinalIgnoreCase)) text = Clipboard?.Invoke()?.GetText();
        else
        {
            if (PickFile is null) return false;
            var path = await PickFile(zfg ? "Import Mapper Configuration (.zfg)" : "Import Mapper Configuration", zfg ? ZfgFilters : ConfigTextFilters);
            if (path is null) return false;
            try
            {
                var bytes = await File.ReadAllBytesAsync(path);
                if (CmudMapperConfigFile.IsBinary(bytes)) return ImportBinaryConfig(Path.GetFileName(path), bytes);
                text = System.Text.Encoding.UTF8.GetString(bytes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                ActionText = "The configuration could not be read: " + ex.Message;
                return false;
            }
        }
        if (text is null || text.Trim().Length == 0)
        {
            ActionText = "There is no mapper configuration to import.";
            return false;
        }
        var settings = MapperSettings.FromConfigText(text, _mapper.Settings);
        var mapOptions = zfg && _map is not null && HasOptionKeys(text);
        if (settings is null && !mapOptions)
        {
            ActionText = "No mapper configuration was found in the text (an azMUD export has a [Mapper] section).";
            return false;
        }
        if (settings is not null) _mapper.Settings = settings; // stored in the profile and applied
        if (mapOptions) _map!.ApplyPreferences(MapPreferences.Parse(text, _map.Preferences, configFile: true));
        if (mapOptions) RefreshRenderSettings();
        SaveProfile?.Invoke();
        RefreshMenuState();
        ActionText = "Mapper configuration imported.";
        return true;
    }

    /// <summary>A binary cMUD <c>.zfg</c>: imports what its decoded layout holds (the prompt trigger pattern).</summary>
    private bool ImportBinaryConfig(string name, byte[] bytes)
    {
        var zfg = CmudMapperConfigFile.Parse(bytes);
        if (zfg is null || zfg.IsBlank)
        {
            ActionText = $"{name} is a blank cMUD configuration (cMUD's defaults): there is nothing to import.";
            return false;
        }
        if (!zfg.IsDecoded)
        {
            ActionText = $"{name} is a cMUD configuration in a layout azMUD does not know (version {zfg.Version}). Nothing was imported.";
            return false;
        }
        var imported = new List<string>();
        var settings = _mapper!.Settings.Clone();
        if (zfg.PromptPattern.Trim().Length > 0)
        {
            var (regex, error) = ScriptAnalysis.CompilePattern(zfg.PromptPattern, zfg.PromptIsRegex);
            if (regex is not null)
            {
                settings.PromptPattern = regex;
                imported.Add($"the prompt pattern {zfg.PromptPattern}");
            }
            else ActionText = $"The prompt pattern in {name} is not valid ({error}).";
        }
        if (imported.Count == 0)
        {
            ActionText = $"{name} holds nothing azMUD can use (exit keyword '{zfg.ExitKeyword}'; the other options are not decoded yet).";
            return false;
        }
        _mapper.Settings = settings; // stored in the profile and applied
        SaveProfile?.Invoke();
        RefreshMenuState();
        ActionText = $"Imported {string.Join(", ", imported)} from {name}.";
        return true;
    }

    private static bool HasOptionKeys(string text)
    {
        var section = "";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (line[0] == '[' && line[^1] == ']') section = line[1..^1].Trim();
            else if (line.IndexOf('=') > 0 && (section.Length == 0 || section.Equals("Options", StringComparison.OrdinalIgnoreCase) ||
                                               section.Equals("Config", StringComparison.OrdinalIgnoreCase)))
                return true;
        }
        return false;
    }

    /// <summary>Config › Export config › To txt file / To clipboard: the session's mapper configuration as text.</summary>
    [RelayCommand]
    public async Task<bool> ExportConfigAsync(string? target)
    {
        if (_mapper is null)
        {
            ActionText = "Open a session or map first.";
            return false;
        }
        var text = _mapper.Settings.ToConfigText();
        if (string.Equals(target, "clipboard", StringComparison.OrdinalIgnoreCase))
        {
            if (Clipboard?.Invoke() is not { } clipboard) return false;
            clipboard.SetText(text);
            ActionText = "Mapper configuration copied to the clipboard.";
            return true;
        }
        if (PickSaveFile is null) return false;
        var name = string.Join("_", _mapper.Profile.Name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        var path = await PickSaveFile("Export Mapper Configuration", (name.Length > 0 ? name : "mapper") + " mapper.txt", ConfigTextFilters);
        if (path is null) return false;
        try
        {
            await File.WriteAllTextAsync(path, text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ActionText = "The configuration could not be saved: " + ex.Message;
            return false;
        }
        ActionText = $"Mapper configuration saved to {path}.";
        return true;
    }

    /// <summary>
    /// Config › Save config: the mapper configuration lives in the session's profile (cMUD writes a <c>.zfg</c>), so this
    /// saves the profile now.
    /// </summary>
    [RelayCommand]
    private void SaveConfig()
    {
        if (_mapper is null) return;
        SaveProfile?.Invoke();
        ActionText = "Mapper configuration saved with the session.";
    }

    // ================================================================== Help

    /// <summary>Help › (Getting started, Editing the map, …): the mapper reference's topic.</summary>
    [RelayCommand]
    private void ShowHelpTopic(string? topic)
    {
        if (topic is { Length: > 0 }) ShowHelp?.Invoke(topic);
    }
}
