using System.Collections.ObjectModel;
using System.Globalization;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A portal in the Portals dialog: its command, destination room, cost, type and whether pathing uses it.</summary>
public sealed partial class PortalRow : ObservableObject
{
    public PortalRow(MapPortal? portal, string command, int toId, int cost, bool enabled, string roomText, PortalType? type = null)
    {
        Portal = portal;
        ToId = toId;
        RoomText = roomText;
        Command = command;
        Cost = cost;
        Enabled = enabled;
        Type = type ?? MapPortal.TypeOf(0, command);
    }

    /// <summary>The types offered: Portal (blocked by No Portal rooms) and Recall (blocked by No Recall rooms).</summary>
    public static IReadOnlyList<PortalType> Types { get; } = [PortalType.Portal, PortalType.Recall];

    /// <summary>The map's portal (null for a portal added in the dialog).</summary>
    public MapPortal? Portal { get; }

    public int ToId { get; }

    /// <summary>The destination: name and vnum.</summary>
    public string RoomText { get; }

    /// <summary>The command sent to the MUD to use the portal (cMUD: the portal's name).</summary>
    [ObservableProperty] public partial string Command { get; set; }

    [ObservableProperty] public partial decimal? Cost { get; set; }

    [ObservableProperty] public partial bool Enabled { get; set; }

    /// <summary>
    /// The portal's type (azMUD's bit in <c>PortalTbl.Flags</c>, <see cref="MapPortal.PortalType"/>): a Portal is not used
    /// from No Portal rooms, a Recall not from No Recall rooms.
    /// </summary>
    [ObservableProperty] public partial PortalType Type { get; set; }
}

/// <summary>
/// Edit › Portals: the map's portals (<c>PortalTbl</c>, cMUD's <c>#PORTAL</c>): commands such as a recall spell that lead
/// from anywhere to one room, used by the pathfinder. Rename, change the cost and the type (Portal or Recall: which rooms
/// block it, No Portal or No Recall), switch them on and off (<c>%portalenabled</c>), remove them, or add one to the
/// selected (or current) room. OK applies everything as one undo step; Cancel changes nothing.
/// </summary>
public sealed partial class PortalsViewModel : ViewModelBase
{
    private readonly MapService _map;
    private readonly List<PortalRow> _removed = [];

    public PortalsViewModel(MapService map, int targetRoomId)
    {
        _map = map;
        TargetRoomId = map.Database.GetRoom(targetRoomId) is null ? -1 : targetRoomId;
        foreach (var p in map.Database.Portals.OrderBy(p => p.Command, StringComparer.CurrentCultureIgnoreCase))
            Rows.Add(new PortalRow(p, p.Command, p.ToId, p.Cost, p.Enabled, RoomText(map, p.ToId), p.PortalType));
        TargetText = TargetRoomId >= 0 ? "Add a portal to " + RoomText(map, TargetRoomId) : "Select a room on the map to add a portal to it.";
    }

    public string Title => "Portals";

    public ObservableCollection<PortalRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    public partial PortalRow? Selected { get; set; }

    /// <summary>The room a new portal leads to (the selected room, else the current one); -1 = none.</summary>
    public int TargetRoomId { get; }

    public bool CanAddPortal => TargetRoomId >= 0;

    public string TargetText { get; }

    /// <summary>The command of the portal to add.</summary>
    [ObservableProperty] public partial string NewCommand { get; set; } = "";

    public bool HasNoPortals => Rows.Count == 0;

    [ObservableProperty] public partial string? Error { get; set; }

    public bool Accepted { get; private set; }

    public event Action<bool>? CloseRequested;

    /// <summary>Adds a portal with <see cref="NewCommand"/> to <see cref="TargetRoomId"/>.</summary>
    [RelayCommand]
    private void Add()
    {
        Error = null;
        var command = NewCommand.Trim();
        if (TargetRoomId < 0 || command.Length == 0)
        {
            Error = TargetRoomId < 0 ? "Select a room on the map first." : "Type the portal's command (what is sent to the MUD).";
            return;
        }
        var row = new PortalRow(null, command, TargetRoomId, 1, true, RoomText(_map, TargetRoomId));
        Rows.Add(row);
        Selected = row;
        NewCommand = "";
        OnPropertyChanged(nameof(HasNoPortals));
    }

    private bool HasSelection() => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Remove()
    {
        if (Selected is not { } row) return;
        Rows.Remove(row);
        if (row.Portal is not null) _removed.Add(row);
        Selected = null;
        OnPropertyChanged(nameof(HasNoPortals));
    }

    [RelayCommand]
    private void Ok()
    {
        if (!Apply()) return;
        Accepted = true;
        CloseRequested?.Invoke(true);
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(false);

    /// <summary>Validates the rows and applies them (one undo step). False (and <see cref="Error"/>) on invalid input.</summary>
    public bool Apply()
    {
        Error = null;
        if (Rows.FirstOrDefault(r => r.Command.Trim().Length == 0) is not null)
        {
            Error = "Every portal needs a command.";
            return false;
        }
        var duplicate = Rows.GroupBy(r => r.Command.Trim(), StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            Error = $"There are two portals called “{duplicate.Key}”.";
            return false;
        }
        var editor = _map.Editor;
        using (editor.Group("Portals"))
        {
            foreach (var row in _removed)
                if (row.Portal is { } p && _map.Database.Portals.Contains(p.Id)) editor.RemovePortal(p.Command);
            // The existing portals first (a new portal may take the name one of them had).
            foreach (var row in Rows.OrderBy(r => r.Portal is null))
            {
                var cost = (int)Math.Clamp(Math.Round(row.Cost ?? 0), 0, int.MaxValue);
                var portal = row.Portal ?? editor.SetPortal(row.Command.Trim(), row.ToId, cost);
                editor.SetProperty(portal, nameof(MapPortal.Command), row.Command.Trim());
                editor.SetProperty(portal, nameof(MapPortal.Cost), cost);
                editor.SetProperty(portal, nameof(MapPortal.Enabled), row.Enabled);
                // The type bit only where the command alone would not give the type (cMUD's maps keep their Flags 0).
                if (MapPortal.TypeOf(portal.Flags, portal.Command) != row.Type)
                    editor.SetProperty(portal, nameof(MapPortal.Flags), MapPortal.WithType(portal.Flags, row.Type, portal.Command));
            }
        }
        return true;
    }

    private static string RoomText(MapService map, int roomId) =>
        map.Database.GetRoom(roomId) is { } r
            ? $"{(r.Name.Length > 0 ? r.Name : "Room " + r.Id)} (vnum {r.Vnum})"
            : $"missing room {roomId}";
}

/// <summary>The cells of the spreadsheet view that can be edited.</summary>
public enum RoomField
{
    Vnum,
    Name,
    ShortName,
    Level,
    Position,
}

/// <summary>
/// A room of the spreadsheet view. The plain properties are the room as stored (sorting and filtering use them); the
/// <c>…Cell</c> properties are what the cells show and edit: the room's value, or the edit not saved yet
/// (<see cref="RoomListViewModel.SaveChanges"/>).
/// </summary>
public sealed class RoomRow : ObservableObject
{
    private readonly RoomListViewModel? _owner;

    public RoomRow(MapRoom room, string zone, int exits, RoomListViewModel? owner = null)
    {
        Room = room;
        Zone = zone;
        Exits = exits;
        _owner = owner;
    }

    public MapRoom Room { get; }
    public string Zone { get; }
    public int Exits { get; }

    public int Key => Room.Id;
    public int Vnum => Room.Vnum;
    public string Name => Room.Name.Length > 0 ? Room.Name : "(unnamed)";
    public string ShortName => Room.ShortName;
    public int Level => Room.Z;
    public int X => Room.X;
    public int Y => Room.Y;
    public int Cost => Room.Cost;
    public string KeyText => Key.ToString(CultureInfo.InvariantCulture);
    public string VnumText => Vnum.ToString(CultureInfo.InvariantCulture);
    public string LevelText => Level.ToString("+0;-0;0", CultureInfo.InvariantCulture);
    public string PositionText => string.Create(CultureInfo.InvariantCulture, $"{X}, {Y}");
    public string ExitsText => Exits.ToString(CultureInfo.InvariantCulture);

    /// <summary>The cells can be edited (Map mode or Edit map; see <see cref="RoomListViewModel.CanEdit"/>).</summary>
    public bool CanEdit => _owner?.CanEdit == true;

    /// <summary>The cells are read only.</summary>
    public bool IsReadOnly => !CanEdit;

    public string VnumCell { get => Cell(RoomField.Vnum); set => SetCell(RoomField.Vnum, value); }
    public string NameCell { get => Cell(RoomField.Name); set => SetCell(RoomField.Name, value); }
    public string ShortNameCell { get => Cell(RoomField.ShortName); set => SetCell(RoomField.ShortName, value); }
    public string LevelCell { get => Cell(RoomField.Level); set => SetCell(RoomField.Level, value); }
    public string PositionCell { get => Cell(RoomField.Position); set => SetCell(RoomField.Position, value); }

    /// <summary>The row has edits not saved yet (shown in bold).</summary>
    public bool IsChanged => _owner?.HasEdits(Key) == true;

    public Avalonia.Media.FontWeight Weight => IsChanged ? Avalonia.Media.FontWeight.Bold : Avalonia.Media.FontWeight.Normal;

    /// <summary>The room's value of a cell, as the cell shows it.</summary>
    public string Stored(RoomField field) => field switch
    {
        RoomField.Vnum => VnumText,
        RoomField.Name => Room.Name,
        RoomField.ShortName => Room.ShortName,
        RoomField.Level => Room.Z.ToString(CultureInfo.InvariantCulture),
        _ => PositionText,
    };

    private string Cell(RoomField field) => _owner?.Draft(Key, field) ?? Stored(field);

    private void SetCell(RoomField field, string? value)
    {
        if (_owner is null || !_owner.SetDraft(this, field, value ?? "")) return;
        OnPropertyChanged(field switch
        {
            RoomField.Vnum => nameof(VnumCell),
            RoomField.Name => nameof(NameCell),
            RoomField.ShortName => nameof(ShortNameCell),
            RoomField.Level => nameof(LevelCell),
            _ => nameof(PositionCell),
        });
        OnPropertyChanged(nameof(IsChanged));
        OnPropertyChanged(nameof(Weight));
    }

    /// <summary>The cells' editability or values changed (the mapper's mode, a save, a revert).</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(VnumCell));
        OnPropertyChanged(nameof(NameCell));
        OnPropertyChanged(nameof(ShortNameCell));
        OnPropertyChanged(nameof(LevelCell));
        OnPropertyChanged(nameof(PositionCell));
        OnPropertyChanged(nameof(IsChanged));
        OnPropertyChanged(nameof(Weight));
    }
}

/// <summary>
/// View › Spreadsheet view: the rooms as a table (the displayed zone, or every zone), sorted by any column (click its
/// header) and filtered by text. Double-click a room (or Properties…) for its Room Properties; Show on Map centres the map
/// on it. As in cMUD, the cells (vnum, name, short name, level, position) are edited in place, but only while the map can
/// be edited (Map mode, or Edit map on; never by Follow mode's tracking) and only as drafts: Save Changes writes them all
/// as one undo step, Revert drops them, and closing with drafts asks first.
/// </summary>
public sealed partial class RoomListViewModel : ViewModelBase
{
    private readonly MapService _map;
    private readonly int _zoneId;
    private readonly Dictionary<int, Dictionary<RoomField, string>> _drafts = new();

    public RoomListViewModel(MapService map, int zoneId)
    {
        _map = map;
        _zoneId = zoneId;
        ZoneName = map.Database.Zones.Get(zoneId)?.Name ?? "";
        Refresh();
    }

    public string Title => AllZones || ZoneName.Length == 0 ? "Rooms" : $"Rooms — {ZoneName}";

    public string ZoneName { get; }

    public ObservableCollection<RoomRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditCommand), nameof(ShowCommand))]
    public partial RoomRow? Selected { get; set; }

    /// <summary>Every zone's rooms, not only the displayed zone's.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial bool AllZones { get; set; }

    /// <summary>Shows the rooms whose name, short name, vnum or key contains this.</summary>
    [ObservableProperty] public partial string Filter { get; set; } = "";

    /// <summary>The column sorted by: Key, Vnum, Name, ShortName, Zone, Level, Position, Exits, Cost.</summary>
    [ObservableProperty] public partial string SortColumn { get; set; } = "Name";

    [ObservableProperty] public partial bool SortDescending { get; set; }

    /// <summary>
    /// The cells can be edited: the mapper is in Map mode or the map is unlocked (Edit map), as the map panel says. Off, the
    /// cells are read only and drafts already typed wait (they cannot be saved until editing is allowed again).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EditHint))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool CanEdit { get; set; }

    /// <summary>Why the cells are read only, or how edits are kept.</summary>
    public string EditHint => CanEdit
        ? HasChanges ? $"{ChangeCount} change{(ChangeCount == 1 ? "" : "s")} not saved: Save Changes writes them (one undo step)." : "Edit a cell, then Save Changes."
        : "Read only: switch the map to Map mode or Edit map to edit the cells.";

    /// <summary>Why the last save stored nothing, or null.</summary>
    [ObservableProperty] public partial string? Error { get; set; }

    public string Summary => Rows.Count == 1 ? "1 room" : $"{Rows.Count} rooms";

    /// <summary>Edits typed and not saved.</summary>
    public bool HasChanges => _drafts.Count > 0;

    /// <summary>The cells changed and not saved.</summary>
    public int ChangeCount => _drafts.Values.Sum(d => d.Count);

    /// <summary>Opens a room's Room Properties (set by the mapper panel).</summary>
    public Func<int, Task<bool>>? EditRoom { get; set; }

    /// <summary>Centres the map on a room and selects it (set by the mapper panel).</summary>
    public Action<int>? ShowRoom { get; set; }

    /// <summary>Asks whether to drop the edits not saved when the window closes (set by the mapper panel); null: they are dropped.</summary>
    public Func<Task<bool>>? ConfirmDiscard { get; set; }

    public event Action? CloseRequested;

    partial void OnAllZonesChanged(bool value) => Refresh();

    partial void OnFilterChanged(string value) => Refresh();

    partial void OnCanEditChanged(bool value)
    {
        foreach (var row in Rows) row.Refresh();
    }

    /// <summary>Sorts by <paramref name="column"/> (again: the other way round).</summary>
    [RelayCommand]
    private void SortBy(string? column)
    {
        if (column is null) return;
        if (column == SortColumn) SortDescending = !SortDescending;
        else
        {
            SortColumn = column;
            SortDescending = false;
        }
        Refresh();
    }

    /// <summary>Reads the rooms again (after an edit). Drafts not saved are kept.</summary>
    public void Refresh()
    {
        var keep = Selected?.Key;
        var db = _map.Database;
        var rooms = AllZones ? db.Rooms.Where(r => !r.IsDeleted) : db.RoomsInZone(_zoneId).Where(r => !r.IsDeleted);
        var q = Filter.Trim();
        if (q.Length > 0)
            rooms = rooms.Where(r => r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                     || r.ShortName.Contains(q, StringComparison.CurrentCultureIgnoreCase)
                                     || r.Vnum.ToString(CultureInfo.InvariantCulture) == q
                                     || r.Id.ToString(CultureInfo.InvariantCulture) == q);
        var rows = rooms.Select(r => new RoomRow(r, db.Zones.Get(r.ZoneId)?.Name ?? "", db.ExitsFrom(r.Id).Count, this)).ToList();
        IEnumerable<RoomRow> sorted = SortColumn switch
        {
            "Key" => rows.OrderBy(r => r.Key),
            "Vnum" => rows.OrderBy(r => r.Vnum).ThenBy(r => r.Key),
            "ShortName" => rows.OrderBy(r => r.ShortName, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Key),
            "Zone" => rows.OrderBy(r => r.Zone, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase),
            "Level" => rows.OrderBy(r => r.Level).ThenBy(r => r.Key),
            "Position" => rows.OrderBy(r => r.Y).ThenBy(r => r.X),
            "Exits" => rows.OrderBy(r => r.Exits).ThenBy(r => r.Key),
            "Cost" => rows.OrderBy(r => r.Cost).ThenBy(r => r.Key),
            _ => rows.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Key),
        };
        if (SortDescending) sorted = sorted.Reverse();
        Rows.Clear();
        foreach (var row in sorted) Rows.Add(row);
        Selected = keep is { } k ? Rows.FirstOrDefault(r => r.Key == k) : null;
        OnPropertyChanged(nameof(Summary));
    }

    // ------------------------------------------------------------------ editing the cells

    /// <summary>The draft of a cell, or null when it shows the room's value.</summary>
    public string? Draft(int roomId, RoomField field) =>
        _drafts.TryGetValue(roomId, out var cells) && cells.TryGetValue(field, out var v) ? v : null;

    /// <summary>True when a room has drafts.</summary>
    public bool HasEdits(int roomId) => _drafts.ContainsKey(roomId);

    /// <summary>
    /// Types <paramref name="value"/> into a cell (a draft until <see cref="SaveChanges"/>; the room's own value drops the draft).
    /// False when the cells are read only.
    /// </summary>
    public bool SetDraft(RoomRow row, RoomField field, string value)
    {
        if (!CanEdit) return false;
        Error = null;
        if (value == row.Stored(field))
        {
            if (_drafts.TryGetValue(row.Key, out var cells) && cells.Remove(field) && cells.Count == 0) _drafts.Remove(row.Key);
        }
        else
        {
            if (!_drafts.TryGetValue(row.Key, out var cells)) _drafts[row.Key] = cells = new Dictionary<RoomField, string>();
            cells[field] = value;
        }
        OnChangesChanged();
        return true;
    }

    private void OnChangesChanged()
    {
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(ChangeCount));
        OnPropertyChanged(nameof(EditHint));
        SaveCommand.NotifyCanExecuteChanged();
        RevertCommand.NotifyCanExecuteChanged();
    }

    private bool CanSave() => CanEdit && HasChanges;

    /// <summary>
    /// Save Changes: checks every draft (whole numbers for the vnum and level, "x, y" for the position) and writes them as
    /// one undo step. Nothing is written when one is wrong (<see cref="Error"/> says which), or while the cells are read only.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => SaveChanges();

    /// <summary>Save Changes (see <see cref="SaveCommand"/>); false when nothing was written.</summary>
    public bool SaveChanges()
    {
        Error = null;
        if (!CanEdit || !HasChanges) return false;
        var db = _map.Database;
        var edits = new List<(MapRoom Room, string Property, object Value)>();
        foreach (var (roomId, cells) in _drafts)
        {
            if (db.GetRoom(roomId) is not { IsDeleted: false } room) continue; // deleted meanwhile
            foreach (var (field, text) in cells)
            {
                var label = $"{(room.Name.Length > 0 ? room.Name : "Room " + room.Id)} ({room.Id})";
                switch (field)
                {
                    case RoomField.Vnum when int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var vnum):
                        edits.Add((room, nameof(MapRoom.Vnum), vnum));
                        break;
                    case RoomField.Level when int.TryParse(text.Trim().TrimStart('+'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var z):
                        edits.Add((room, nameof(MapRoom.Z), z));
                        break;
                    case RoomField.Position when ParsePosition(text) is var (x, y):
                        edits.Add((room, nameof(MapRoom.X), x));
                        edits.Add((room, nameof(MapRoom.Y), y));
                        break;
                    case RoomField.Name:
                        edits.Add((room, nameof(MapRoom.Name), text.Trim()));
                        break;
                    case RoomField.ShortName:
                        edits.Add((room, nameof(MapRoom.ShortName), text.Trim()));
                        break;
                    case RoomField.Position:
                        Error = $"{label}: the position must be two whole numbers, x and y (\"240, -120\").";
                        return false;
                    default:
                        Error = $"{label}: the {(field == RoomField.Vnum ? "vnum" : "level")} must be a whole number.";
                        return false;
                }
            }
        }
        using (_map.Editor.Group("Spreadsheet edits"))
            foreach (var (room, property, value) in edits) _map.Editor.SetProperty(room, property, value);
        _drafts.Clear();
        OnChangesChanged();
        Refresh();
        return true;
    }

    /// <summary>Revert: drops the edits not saved.</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Revert()
    {
        _drafts.Clear();
        Error = null;
        OnChangesChanged();
        foreach (var row in Rows) row.Refresh();
    }

    private static (int X, int Y)? ParsePosition(string text)
    {
        var parts = text.Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2
               && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x)
               && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y)
            ? (x, y) : null;
    }

    private bool HasSelection() => Selected is not null;

    /// <summary>Room Properties for the selected room (double-click); the list is read again afterwards.</summary>
    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task Edit()
    {
        if (Selected is not { } row || EditRoom is null) return;
        if (await EditRoom(row.Key)) Refresh();
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void Show()
    {
        if (Selected is { } row) ShowRoom?.Invoke(row.Key);
    }

    /// <summary>Closes the view; with edits not saved it asks first (<see cref="ConfirmDiscard"/>). False when it stays open.</summary>
    [RelayCommand]
    private Task Close() => TryCloseAsync();

    /// <summary>Close (see <see cref="CloseCommand"/>); false when it stays open.</summary>
    public async Task<bool> TryCloseAsync()
    {
        if (HasChanges && ConfirmDiscard is { } confirm && !await confirm()) return false;
        _drafts.Clear();
        OnChangesChanged();
        CloseRequested?.Invoke();
        return true;
    }
}
