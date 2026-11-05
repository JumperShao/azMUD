using System.Globalization;
using AzMud.App.Mapping;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A link of the Room Properties pane's exit list: the direction (or the link's command) and where it leads.</summary>
public sealed record RoomPaneExit(string Direction, string Destination, bool IsDoor, int ToRoomId)
{
    public string Text => Destination.Length > 0 ? $"{Direction} → {Destination}" : Direction;
}

/// <summary>
/// The dockable Room Properties pane (cMUD 3: "The Room Properties window was redesigned to make it function better as a
/// docked window. The main tab of the properties now includes a graphical compass that can be clicked on to move around
/// the game"): it follows the session's current room and shows its Description page (name, short name, description,
/// notes, the key and zone) with the room's exits, and a compass whose buttons send the moves to the MUD
/// (<see cref="SessionMapper.SendMove"/>; offline they move along the map's links). The rose centres the map on the
/// room; More… opens the full Room Properties window.
/// <para>As in the Room Properties window, the fields are a draft: Apply writes them as one undo step, Revert drops them
/// (azMUD's explicit Save/Cancel; cMUD writes each change at once). While there are changes not applied the pane stays on
/// their room (<see cref="IsHeld"/>) and follows the current room again after Apply or Revert.</para>
/// </summary>
public sealed partial class RoomPaneViewModel : ViewModelBase
{
    private SessionMapper? _mapper;
    private MapService? _map;
    private MapRoom? _room;
    private bool _loading;
    private (string Name, string ShortName, string Description, string Notes) _loaded = ("", "", "", "");

    /// <summary>The map panel centres the map on a room (the rose).</summary>
    public Action<int>? CenterOnRoom { get; set; }

    /// <summary>Opens the full Room Properties window for a room (More…).</summary>
    public Func<int, Task<bool>>? ShowProperties { get; set; }

    /// <summary>Shows <paramref name="mapper"/>'s current room (and follows it as maps are opened or closed); null detaches.</summary>
    public void Attach(SessionMapper? mapper)
    {
        if (ReferenceEquals(mapper, _mapper)) return;
        if (_mapper is not null)
        {
            _mapper.MapChanged -= OnMapChanged;
            if (_mapper.Client is { } old)
            {
                old.Connected -= OnConnectionChanged;
                old.Disconnected -= OnConnectionChanged;
            }
        }
        _mapper = mapper;
        if (mapper is not null)
        {
            mapper.MapChanged += OnMapChanged;
            if (mapper.Client is { } client)
            {
                client.Connected += OnConnectionChanged;
                client.Disconnected += OnConnectionChanged;
            }
        }
        SetMap(mapper?.Map);
    }

    /// <summary>The session's mapper, or null.</summary>
    public SessionMapper? Mapper => _mapper;

    private void OnMapChanged(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(_mapper?.Map, _map)) SetMap(_mapper?.Map);
    }

    private void SetMap(MapService? map)
    {
        if (_map is not null)
        {
            _map.Tracker.CurrentRoomChanged -= OnRoomChanged;
            _map.Database.Changed -= OnDatabaseChanged;
        }
        _map = map;
        if (map is not null)
        {
            map.Tracker.CurrentRoomChanged += OnRoomChanged;
            map.Database.Changed += OnDatabaseChanged;
        }
        Load(map?.Database.GetRoom(map.CurrentRoomId), force: true);
    }

    private void OnRoomChanged(object? sender, RoomChangedEventArgs e) => Follow();

    /// <summary>The map changed (another session, an undo, the map panel): the fields are read again unless they have a draft.</summary>
    private void OnDatabaseChanged(object? sender, MapChangedEventArgs e)
    {
        if (_room is null || _loading) return;
        if (_room.IsDeleted || _map?.Database.GetRoom(_room.Id) is null)
        {
            Load(_map?.Database.GetRoom(_map.CurrentRoomId), force: true);
            return;
        }
        if (!HasChanges) Load(_room, force: true);
        else RefreshExits();
    }

    /// <summary>Shows the current room, unless the shown room has changes not applied.</summary>
    private void Follow()
    {
        var current = _map?.Database.GetRoom(_map.CurrentRoomId);
        if (HasChanges && current != _room)
        {
            IsHeld = true;
            return;
        }
        Load(current, force: false);
    }

    private void Load(MapRoom? room, bool force)
    {
        if (!force && room == _room && !IsHeld) return;
        _loading = true;
        try
        {
            _room = room;
            IsHeld = false;
            Name = room?.Name ?? "";
            ShortName = room?.ShortName ?? "";
            Description = room?.Description.Replace("\r\n", "\n") ?? "";
            Notes = room?.NoteText.Replace("\r\n", "\n") ?? "";
            _loaded = (Name, ShortName, Description, Notes);
        }
        finally
        {
            _loading = false;
        }
        RefreshExits();
        OnPropertyChanged(nameof(Room));
        OnPropertyChanged(nameof(HasRoom));
        OnPropertyChanged(nameof(HasNoRoom));
        OnPropertyChanged(nameof(KeyText));
        OnPropertyChanged(nameof(ZoneText));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(ReadOnlyText));
        ApplyCommand.NotifyCanExecuteChanged();
        RevertCommand.NotifyCanExecuteChanged();
        ShowPropertiesCommand.NotifyCanExecuteChanged();
        CenterCommand.NotifyCanExecuteChanged();
    }

    // ------------------------------------------------------------------ the room

    /// <summary>The room shown: the current room, or the room with the draft while <see cref="IsHeld"/>.</summary>
    public MapRoom? Room => _room;

    public bool HasRoom => _room is not null;

    public bool HasNoRoom => _room is null;

    public string EmptyText => _map is null ? "No map is open." : "Location unknown: the current room is not on the map.";

    /// <summary>The room key (cMUD shows it under the compass).</summary>
    public string KeyText => _room?.Id.ToString(CultureInfo.InvariantCulture) ?? "";

    public string ZoneText => _room?.Zone?.Name ?? "";

    [ObservableProperty] public partial string Name { get; set; } = "";

    [ObservableProperty] public partial string ShortName { get; set; } = "";

    [ObservableProperty] public partial string Description { get; set; } = "";

    [ObservableProperty] public partial string Notes { get; set; } = "";

    partial void OnNameChanged(string value) => Edited();
    partial void OnShortNameChanged(string value) => Edited();
    partial void OnDescriptionChanged(string value) => Edited();
    partial void OnNotesChanged(string value) => Edited();

    private void Edited()
    {
        if (_loading) return;
        OnPropertyChanged(nameof(HasChanges));
        ApplyCommand.NotifyCanExecuteChanged();
        RevertCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The pane stays on its room because of changes not applied, while the character is elsewhere.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeldText))]
    public partial bool IsHeld { get; private set; }

    public string HeldText => IsHeld ? "Changes not applied: Apply or Revert to follow the current room again." : "";

    /// <summary>
    /// True when a field was edited since the room was shown (an edit made elsewhere meanwhile, by the map panel or another
    /// session on the map, does not count: the fields are then read again).
    /// </summary>
    public bool HasChanges => _room is not null && (Name, ShortName, Description, Notes) != _loaded;

    /// <summary>The fields edited, written over the room's current values (another session's edit to the others is kept).</summary>
    private List<Action<AzMud.Mapper.Editing.MapEditor>> Edits(MapRoom room)
    {
        var edits = new List<Action<AzMud.Mapper.Editing.MapEditor>>();
        if (Name != _loaded.Name) edits.Add(e => e.SetProperty(room, nameof(MapRoom.Name), Name));
        if (ShortName != _loaded.ShortName) edits.Add(e => e.SetProperty(room, nameof(MapRoom.ShortName), ShortName));
        var desc = Description.Replace("\r\n", "\n").Replace("\n", "\r\n");
        if (Description != _loaded.Description) edits.Add(e => e.SetProperty(room, nameof(MapRoom.Description), desc));
        var notes = Notes.Replace("\r\n", "\n").Replace("\n", "\r\n");
        if (Notes != _loaded.Notes) edits.Add(e => e.SetRoomNote(room.Id, notes));
        return edits;
    }

    /// <summary>The fields can be changed: the map is unlocked (Edit map on, the master switch for every change).</summary>
    public bool CanEdit => _map?.Editor.CanWrite == true;

    /// <summary>Why the fields are read only (Edit map off), or null.</summary>
    public string? ReadOnlyText => _room is not null && !CanEdit ? "Read only: turn on Edit map to change the room." : null;

    /// <summary>The map was locked or unlocked (the map panel says so).</summary>
    public void RefreshEditState()
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(ReadOnlyText));
        ApplyCommand.NotifyCanExecuteChanged();
    }

    private bool CanApply() => HasChanges && CanEdit;

    /// <summary>Writes the draft (one undo step), then follows the current room again.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        if (_room is not { } room || _map is null || !CanEdit) return;
        var edits = Edits(room);
        if (edits.Count > 0)
        {
            _loading = true;
            try
            {
                using (_map.Editor.Group("Room properties"))
                    foreach (var edit in edits) edit(_map.Editor);
            }
            finally
            {
                _loading = false;
            }
        }
        Load(_map.Database.GetRoom(_map.CurrentRoomId) ?? room, force: true);
    }

    /// <summary>Drops the draft and follows the current room again.</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))]
    private void Revert() => Load(_map?.Database.GetRoom(_map.CurrentRoomId) ?? _room, force: true);

    // ------------------------------------------------------------------ exits

    [ObservableProperty] public partial IReadOnlyList<RoomPaneExit> Exits { get; private set; } = [];

    public bool HasExits => Exits.Count > 0;

    partial void OnExitsChanged(IReadOnlyList<RoomPaneExit> value) => OnPropertyChanged(nameof(HasExits));

    private void RefreshExits()
    {
        if (_room is null || _map is null)
        {
            Exits = [];
        }
        else
        {
            var db = _map.Database;
            Exits = db.ExitsFrom(_room.Id).OrderBy(x => x.Direction).ThenBy(x => x.Id)
                .Select(x => new RoomPaneExit(
                    x.Command.Length > 0 ? x.Command : x.Direction.LongName(),
                    x.IsStub ? "(unexplored)" : db.GetRoom(x.ToId) is { } to ? (to.Name.Length > 0 ? to.Name : "Room " + to.Id) : "",
                    x.KindId > 0 && db.ExitKinds.Get(x.KindId) is { IsDoor: true }, x.IsStub ? -1 : x.ToId))
                .ToList();
        }
        GoCommand.NotifyCanExecuteChanged();
    }

    // ------------------------------------------------------------------ the compass

    /// <summary>The room has a link that way (the compass shows the arrow lit).</summary>
    public bool HasLink(MapDir direction) =>
        _room is not null && _map?.Database.ExitsFrom(_room.Id).Any(x => x.Direction == direction && !x.IsStub) == true;

    /// <summary>
    /// A compass button: sends the move to the MUD (connected: any direction, as cMUD's compass does; the tracker follows
    /// what the MUD answers), or moves along the map's link offline.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanGo))]
    private void Go(MapDir direction)
    {
        if (_mapper is null) return;
        _mapper.SendMove(direction);
    }

    private bool CanGo(MapDir direction) =>
        _mapper?.Map is not null && (_mapper.Client is { IsConnected: true } || HasLink(direction));

    /// <summary>The compass rose: centres the map on the room.</summary>
    [RelayCommand(CanExecute = nameof(HasRoom))]
    private void Center()
    {
        if (_room is not null) CenterOnRoom?.Invoke(_room.Id);
    }

    /// <summary>More…: the room's full Room Properties (every page).</summary>
    [RelayCommand(CanExecute = nameof(HasRoom))]
    private async Task ShowPropertiesAsync()
    {
        if (_room is null || ShowProperties is null) return;
        await ShowProperties(_room.Id); // its changes reach the pane through the map (OnDatabaseChanged)
    }

    /// <summary>The compass's enabled state follows the connection.</summary>
    private void OnConnectionChanged(object? sender, EventArgs e) => GoCommand.NotifyCanExecuteChanged();
}
