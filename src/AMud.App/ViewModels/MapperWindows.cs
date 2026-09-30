using System.Collections.ObjectModel;
using System.Globalization;
using AMud.Mapper.Model;
using AMud.Mapper.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>A portal in the Portals dialog: its command, destination room, cost and whether pathing uses it.</summary>
public sealed partial class PortalRow : ObservableObject
{
    public PortalRow(MapPortal? portal, string command, int toId, int cost, bool enabled, string roomText)
    {
        Portal = portal;
        ToId = toId;
        RoomText = roomText;
        Command = command;
        Cost = cost;
        Enabled = enabled;
    }

    /// <summary>The map's portal (null for a portal added in the dialog).</summary>
    public MapPortal? Portal { get; }

    public int ToId { get; }

    /// <summary>The destination: name and vnum.</summary>
    public string RoomText { get; }

    /// <summary>The command sent to the MUD to use the portal (cMUD: the portal's name).</summary>
    [ObservableProperty] public partial string Command { get; set; }

    [ObservableProperty] public partial decimal? Cost { get; set; }

    [ObservableProperty] public partial bool Enabled { get; set; }
}

/// <summary>
/// Edit › Portals: the map's portals (<c>PortalTbl</c>, cMUD's <c>#PORTAL</c>): commands such as a recall spell that lead
/// from anywhere to one room, used by the pathfinder. Rename, change the cost, switch them on and off
/// (<c>%portalenabled</c>), remove them, or add one to the selected (or current) room. OK applies everything as one undo
/// step; Cancel changes nothing.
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
            Rows.Add(new PortalRow(p, p.Command, p.ToId, p.Cost, p.Enabled, RoomText(map, p.ToId)));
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
        var row = new PortalRow(null, command, TargetRoomId, 0, true, RoomText(_map, TargetRoomId));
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
            }
        }
        return true;
    }

    private static string RoomText(MapService map, int roomId) =>
        map.Database.GetRoom(roomId) is { } r
            ? $"{(r.Name.Length > 0 ? r.Name : "Room " + r.Id)} (vnum {r.Vnum})"
            : $"missing room {roomId}";
}

/// <summary>A room of the spreadsheet view.</summary>
public sealed record RoomRow(MapRoom Room, string Zone, int Exits)
{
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
}

/// <summary>
/// View › Spreadsheet view: the rooms as a table (the displayed zone, or every zone), sorted by any column (click its
/// header) and filtered by text. Double-click a room (or Properties…) for its Room Properties; Show on Map centres the map
/// on it. cMUD edits the cells in place; here a room is edited in Room Properties (one undo step), and the list follows.
/// </summary>
public sealed partial class RoomListViewModel : ViewModelBase
{
    private readonly MapService _map;
    private readonly int _zoneId;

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

    public string Summary => Rows.Count == 1 ? "1 room" : $"{Rows.Count} rooms";

    /// <summary>Opens a room's Room Properties (set by the mapper panel).</summary>
    public Func<int, Task<bool>>? EditRoom { get; set; }

    /// <summary>Centres the map on a room and selects it (set by the mapper panel).</summary>
    public Action<int>? ShowRoom { get; set; }

    public event Action? CloseRequested;

    partial void OnAllZonesChanged(bool value) => Refresh();

    partial void OnFilterChanged(string value) => Refresh();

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

    /// <summary>Reads the rooms again (after an edit).</summary>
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
        var rows = rooms.Select(r => new RoomRow(r, db.Zones.Get(r.ZoneId)?.Name ?? "", db.ExitsFrom(r.Id).Count)).ToList();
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

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();
}
