using System.Collections.ObjectModel;
using System.Globalization;
using AMud.Mapper.Editing;
using AMud.Mapper.Model;
using AMud.Mapper.Services;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>A page of Room Properties (cMUD 3's icon tabs down the right of the window).</summary>
public sealed record RoomPropertiesPage(string Name, string Tip)
{
    public override string ToString() => Name;
}

/// <summary>
/// Room Properties, cMUD 3's six pages: Description (name, short name, description, notes; the compass moves the window
/// to the neighbouring room), Exits (the room's links with cMUD's Link Properties), Appearance (room type, size, fill
/// colour, label position), Other (vnum, user values, cost, hint, the room flags), Contents (the Database module's
/// cross-link) and Script (the room folder's OnEnable script, edited in the settings editor).
/// <para>Unlike cMUD, which writes each change as it is made, the fields are a draft: OK or Apply writes them through the
/// map editor as one undo step, Cancel drops what was not applied (aMUD's explicit Save/Cancel). Moving to another room
/// (the compass, the Exits page's Go To Room) asks first when the room has changes not applied.</para>
/// </summary>
public sealed partial class RoomPropertiesViewModel : ViewModelBase
{
    private readonly MapService _map;
    private readonly AMud.App.Mapping.SessionMapper? _scripts;
    private readonly List<RoomExitItem> _deletedExits = [];
    private Action? _pending;

    public RoomPropertiesViewModel(MapService map, MapRoom room, AMud.App.Mapping.SessionMapper? scripts = null)
    {
        _map = map;
        _scripts = scripts;
        Kinds = map.Database.RoomKinds.OrderBy(k => k.Id).ToList();
        ExitKinds = map.Database.ExitKinds.OrderBy(k => k.Id).ToList();
        MapName = (map.Database.FilePath is { } file ? Path.GetFileNameWithoutExtension(file) : "Map") + " Map";
        SelectedPage = Pages[0];
        Room = room;
        Load(room);
    }

    // ------------------------------------------------------------------ the window

    /// <summary>cMUD's pages, in cMUD's order.</summary>
    public static IReadOnlyList<RoomPropertiesPage> Pages { get; } =
    [
        new("Description", "Description: the room's name, description and notes"),
        new("Exits", "Exits: the room's links"),
        new("Appearance", "Appearance: room type, size, colour and label"),
        new("Other", "Other: vnum, user values, cost and the room's flags"),
        new("Contents", "Contents: the Database records in the room"),
        new("Script", "Script: the room's script"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedPageIndex), nameof(IsDescriptionPage), nameof(IsExitsPage), nameof(IsAppearancePage),
        nameof(IsOtherPage), nameof(IsContentsPage), nameof(IsScriptPage))]
    public partial RoomPropertiesPage SelectedPage { get; set; }

    public bool IsDescriptionPage => SelectedPageIndex == 0;
    public bool IsExitsPage => SelectedPageIndex == 1;
    public bool IsAppearancePage => SelectedPageIndex == 2;
    public bool IsOtherPage => SelectedPageIndex == 3;
    public bool IsContentsPage => SelectedPageIndex == 4;
    public bool IsScriptPage => SelectedPageIndex == 5;

    /// <summary>The page shown (0 Description … 5 Script).</summary>
    public int SelectedPageIndex
    {
        get => Pages.ToList().IndexOf(SelectedPage);
        set
        {
            if (value >= 0 && value < Pages.Count) SelectedPage = Pages[value];
        }
    }

    /// <summary>The room shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(RoomTitle), nameof(KeyText), nameof(ZoneText), nameof(ScriptKey))]
    public partial MapRoom Room { get; private set; }

    partial void OnRoomChanged(MapRoom value)
    {
        OnPropertyChanged(nameof(FromText));
        OnPropertyChanged(nameof(ConfirmText));
    }

    public string Title => $"Room Properties — {RoomTitle}";

    /// <summary>The room's name for the header ("unnamed room" when it has none).</summary>
    public string RoomTitle => Room.Name.Length > 0 ? Room.Name : "Unnamed room";

    /// <summary>The room key (cMUD shows it under the compass).</summary>
    public string KeyText => Room.Id.ToString(CultureInfo.InvariantCulture);

    public string ZoneText => Room.Zone?.Name ?? "";

    /// <summary>The status bar's map: the map object's name, as cMUD names it ("AardMap Map").</summary>
    public string MapName { get; }

    /// <summary>The status bar's hint: what the control under the pointer is for (set by the window).</summary>
    [ObservableProperty] public partial string StatusHint { get; set; } = "";

    /// <summary>Why OK or Apply was refused (an invalid field), shown in the status bar.</summary>
    [ObservableProperty] public partial string? Error { get; set; }

    /// <summary>Raised when another room is shown (the compass, Go To Room), so that the map can select it.</summary>
    public event Action<int>? RoomShown;

    /// <summary>Shows the fields of <paramref name="room"/> (the draft is dropped).</summary>
    private void Load(MapRoom room)
    {
        // The same room again (after Apply): the link shown stays selected.
        var selected = room == Room && SelectedExit?.Exit is { } shown ? shown.Id : -1;
        Room = room;
        Error = null;
        // Description
        Name = room.Name;
        ShortName = room.ShortName;
        Description = room.Description.Replace("\r\n", "\n");
        Notes = room.NoteText.Replace("\r\n", "\n");
        // Exits
        _deletedExits.Clear();
        Exits.Clear();
        foreach (var x in _map.Database.ExitsFrom(room.Id).OrderBy(x => x.Id)) Exits.Add(new RoomExitItem(x, _map.Database, ExitKinds));
        SelectedExit = Exits.FirstOrDefault(x => x.Exit?.Id == selected) ?? Exits.FirstOrDefault();
        OnPropertyChanged(nameof(HasExits));
        // Appearance
        Kind = Kinds.FirstOrDefault(k => k.Id == room.KindId);
        RoomWidth = room.Width;
        RoomHeight = room.Height;
        ColorText = room.Color.ToHex() ?? "";
        LabelPosition = room.LabelDir;
        // Other
        Vnum = room.Vnum.ToString(CultureInfo.InvariantCulture);
        UserInt = room.UserInt.ToString(CultureInfo.InvariantCulture);
        DoNotEnter = room.DoNotEnter;
        Cost = room.DoNotEnter ? "0" : room.Cost.ToString(CultureInfo.InvariantCulture);
        UserString = room.UserString;
        RoomHint = room.Hint;
        ReloadName = room.ReloadName;
        ReloadDescription = room.ReloadDescription;
        ReloadExits = room.ReloadExits;
        MudRoomNumber = (room.Flags & RoomFlags.RealVnum) != 0;
        ForceEntry = room.ForceEntry;
        // Contents
        Contents = room.Content;
        // Script
        RefreshScript();
        GoCommand.NotifyCanExecuteChanged();
        GoToCurrentRoomCommand.NotifyCanExecuteChanged();
    }

    // ------------------------------------------------------------------ Description

    [ObservableProperty] public partial string Name { get; set; } = "";

    /// <summary>The short name (<c>IDName</c>): the room's label and an ID for #WALK and <c>%roomid</c>.</summary>
    [ObservableProperty] public partial string ShortName { get; set; } = "";

    /// <summary>The room description, as captured (CRLF in the map).</summary>
    [ObservableProperty] public partial string Description { get; set; } = "";

    /// <summary>The room's notes (NoteTbl): what the room holds, who is there.</summary>
    [ObservableProperty] public partial string Notes { get; set; } = "";

    /// <summary>The room the link in <paramref name="direction"/> leads to, or null.</summary>
    public MapRoom? Neighbour(MapDir direction) =>
        _map.Database.ExitsFrom(Room.Id)
            .Where(x => x.Direction == direction && !x.IsStub && x.ToId != Room.Id)
            .Select(x => _map.Database.GetRoom(x.ToId))
            .FirstOrDefault(r => r is not null);

    /// <summary>The compass: shows the neighbouring room in that direction (asking first about changes not applied).</summary>
    [RelayCommand(CanExecute = nameof(CanGo))]
    private void Go(MapDir direction)
    {
        if (Neighbour(direction) is { } room) NavigateTo(room.Id);
    }

    private bool CanGo(MapDir direction) => Neighbour(direction) is not null;

    /// <summary>The compass rose: shows the room the character is in.</summary>
    [RelayCommand(CanExecute = nameof(CanGoToCurrentRoom))]
    private void GoToCurrentRoom() => NavigateTo(_map.CurrentRoomId);

    private bool CanGoToCurrentRoom() => _map.CurrentRoomId >= 0 && _map.CurrentRoomId != Room.Id && _map.Database.GetRoom(_map.CurrentRoomId) is not null;

    /// <summary>
    /// Shows another room's properties. With changes not applied, the window asks first (<see cref="IsConfirming"/>):
    /// Apply and go, Discard and go, or Stay.
    /// </summary>
    public void NavigateTo(int roomId)
    {
        if (roomId == Room.Id || _map.Database.GetRoom(roomId) is not { } room) return;
        Continue(() =>
        {
            Load(room);
            RoomShown?.Invoke(room.Id);
        });
    }

    // ------------------------------------------------------------------ Exits

    /// <summary>The map's link kinds (the Kind list).</summary>
    public IReadOnlyList<MapExitKind> ExitKinds { get; }

    /// <summary>The room's links (the Exits page's list).</summary>
    public ObservableCollection<RoomExitItem> Exits { get; } = [];

    public bool HasExits => Exits.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedExit), nameof(FromText), nameof(ToText))]
    [NotifyCanExecuteChangedFor(nameof(GoToLinkedRoomCommand), nameof(DeleteLinkCommand))]
    public partial RoomExitItem? SelectedExit { get; set; }

    public bool HasSelectedExit => SelectedExit is not null;

    /// <summary>cMUD's "From:" line: this room.</summary>
    public string FromText => $"{RoomTitle} ({KeyText})";

    /// <summary>cMUD's "To:" line: the selected link's destination.</summary>
    public string ToText => SelectedExit switch
    {
        null => "",
        { Destination: { } to } x => $"{x.ToText} ({to.Id.ToString(CultureInfo.InvariantCulture)})",
        { } x => x.ToText,
    };

    /// <summary>cMUD's Jump To Room (the green arrow): shows the selected link's destination.</summary>
    [RelayCommand(CanExecute = nameof(CanGoToLinkedRoom))]
    private void GoToLinkedRoom()
    {
        if (SelectedExit?.Destination is { } to) NavigateTo(to.Id);
    }

    private bool CanGoToLinkedRoom() => SelectedExit?.Destination is { } to && to.Id != Room.Id;

    /// <summary>Adds an unexplored exit (created on Apply) in the first direction the room has no link in.</summary>
    [RelayCommand]
    private void AddLink()
    {
        var used = Exits.Select(x => x.Direction).ToHashSet();
        var direction = MapDirs.Standard.FirstOrDefault(d => !used.Contains(d), MapDir.Other);
        var item = new RoomExitItem(Room.Id, direction, _map.Database, ExitKinds);
        Exits.Add(item);
        SelectedExit = item;
        OnPropertyChanged(nameof(HasExits));
    }

    /// <summary>Deletes the selected link, both halves (on Apply).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedExit))]
    private void DeleteLink()
    {
        if (SelectedExit is not { } item) return;
        var index = Exits.IndexOf(item);
        Exits.Remove(item);
        if (!item.IsNew) _deletedExits.Add(item);
        SelectedExit = Exits.Count == 0 ? null : Exits[Math.Min(index, Exits.Count - 1)];
        OnPropertyChanged(nameof(HasExits));
    }

    // ------------------------------------------------------------------ Appearance

    /// <summary>The map's room kinds (cMUD's Room Type).</summary>
    public IReadOnlyList<MapRoomKind> Kinds { get; }

    /// <summary>The room's kind (its default colour comes from the kind).</summary>
    [ObservableProperty] public partial MapRoomKind? Kind { get; set; }

    /// <summary>The room box's width (<c>Dx</c>); 0 = the zone's room size.</summary>
    [ObservableProperty] public partial decimal? RoomWidth { get; set; }

    /// <summary>The room box's height (<c>Dy</c>); 0 = the zone's room size.</summary>
    [ObservableProperty] public partial decimal? RoomHeight { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ColorPreview), nameof(HasNoColor))]
    public partial string ColorText { get; set; } = "";

    /// <summary>The colour picker's swatches (cMUD's standard colours, and "Default").</summary>
    public IReadOnlyList<RoomColorChoice> Swatches => RoomColorChoice.Standard;

    [RelayCommand]
    private void PickColor(RoomColorChoice? choice)
    {
        if (choice is not null) ColorText = choice.Color.ToHex() ?? "";
    }

    /// <summary>Swatch for the colour field (transparent when blank or invalid).</summary>
    public IBrush ColorPreview => ColorText.Trim().Length > 0 && CmudColor.TryParse(ColorText, out var c) && !c.IsNone
        ? new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B))
        : Brushes.Transparent;

    /// <summary>No fill colour of its own (the kind's): the swatch is crossed out.</summary>
    public bool HasNoColor => ColorPreview == Brushes.Transparent;

    /// <summary>Where the room's label (its short name, else its name) is drawn; <see cref="MapDir.None"/>: no label.</summary>
    [ObservableProperty] public partial MapDir LabelPosition { get; set; }

    // ------------------------------------------------------------------ Other

    [ObservableProperty] public partial string Vnum { get; set; } = "";

    /// <summary>The user number (<c>UserInt</c>, <c>%roomint</c>).</summary>
    [ObservableProperty] public partial string UserInt { get; set; } = "";

    [ObservableProperty] public partial string Cost { get; set; } = "";

    [ObservableProperty] public partial bool DoNotEnter { get; set; }

    /// <summary>The user text (<c>UserStr</c>, <c>%roomflags</c>).</summary>
    [ObservableProperty] public partial string UserString { get; set; } = "";

    /// <summary>The room's hint (<c>Hint</c>): its tooltip on the map.</summary>
    [ObservableProperty] public partial string RoomHint { get; set; } = "";

    /// <summary>Reload the name, description or exits the next time the room is entered in Map mode (then cleared).</summary>
    [ObservableProperty] public partial bool ReloadName { get; set; }
    [ObservableProperty] public partial bool ReloadDescription { get; set; }
    [ObservableProperty] public partial bool ReloadExits { get; set; }

    /// <summary>cMUD's MUD Room Number (<see cref="RoomFlags.RealVnum"/>, bit 1024): the vnum is the MUD's own room number.</summary>
    [ObservableProperty] public partial bool MudRoomNumber { get; set; }

    /// <summary>cMUD's Force Entry: moving into the room is confirmed without waiting for the MUD's room text.</summary>
    [ObservableProperty] public partial bool ForceEntry { get; set; }

    // ------------------------------------------------------------------ Contents

    /// <summary>
    /// The room's Contents, verbatim: Database-module record references separated by <c>|</c> (<c>1eq|3mo</c>: record 1 of
    /// the eq database, record 3 of the mo database). Delete and Move Up/Down rewrite it from the list.
    /// </summary>
    [ObservableProperty] public partial string Contents { get; set; } = "";

    partial void OnContentsChanged(string value)
    {
        ContentItems.Clear();
        foreach (var item in RoomContents.Parse(value)) ContentItems.Add(item);
        OnPropertyChanged(nameof(HasContentItems));
        SelectedContent = null;
    }

    /// <summary>The records <see cref="Contents"/> refers to, in order.</summary>
    public ObservableCollection<RoomContentItem> ContentItems { get; } = [];

    public bool HasContentItems => ContentItems.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteContentCommand), nameof(MoveContentUpCommand), nameof(MoveContentDownCommand))]
    public partial RoomContentItem? SelectedContent { get; set; }

    [RelayCommand(CanExecute = nameof(HasSelectedContent))]
    private void DeleteContent()
    {
        if (SelectedContent is not { } item) return;
        var list = ContentItems.ToList();
        var index = list.IndexOf(item);
        list.RemoveAt(index);
        Contents = string.Join("|", list.Select(i => i.Raw));
        if (ContentItems.Count > 0) SelectedContent = ContentItems[Math.Min(index, ContentItems.Count - 1)];
    }

    private bool HasSelectedContent() => SelectedContent is not null;

    [RelayCommand(CanExecute = nameof(CanMoveContentUp))]
    private void MoveContentUp() => MoveContent(-1);

    private bool CanMoveContentUp() => SelectedContent is { } item && ContentItems.IndexOf(item) > 0;

    [RelayCommand(CanExecute = nameof(CanMoveContentDown))]
    private void MoveContentDown() => MoveContent(1);

    private bool CanMoveContentDown() => SelectedContent is { } item && ContentItems.IndexOf(item) is var i && i >= 0 && i < ContentItems.Count - 1;

    private void MoveContent(int by)
    {
        if (SelectedContent is not { } item) return;
        var list = ContentItems.ToList();
        var index = list.IndexOf(item);
        list.RemoveAt(index);
        list.Insert(index + by, item);
        Contents = string.Join("|", list.Select(i => i.Raw));
        SelectedContent = ContentItems[index + by];
    }

    // ------------------------------------------------------------------ Script

    /// <summary>
    /// The room script (read-only here, as in cMUD 3): the OnEnable script of the room's folder in the map object, run when
    /// the character enters the room. Settings made in the folder are active only in the room.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasScript))]
    public partial string RoomScript { get; private set; } = "";

    public bool HasScript => RoomScript.Length > 0;

    /// <summary>The room folder's key (its name in the map object, the room key).</summary>
    public string ScriptKey => KeyText;

    /// <summary>The script can be edited (a session's mapper; a standalone map has no settings).</summary>
    public bool CanEditScript => _scripts is not null;

    /// <summary>Set by Edit Scripts for This Room: the window closed so that the settings editor opens at the room's folder.</summary>
    public bool OpenScriptEditor { get; private set; }

    /// <summary>Reads the room script again (the window does when it is activated).</summary>
    public void RefreshScript() => RoomScript = (_scripts?.GetRoomScript(Room.Id) ?? MapScripts.EntryScript(Room.Script)).Replace("\r\n", "\n");

    /// <summary>
    /// cMUD's Edit Scripts for This Room: closes the window (asking first about changes not applied) and opens the room's
    /// folder in the settings editor.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEditScript))]
    private void EditScripts() => Continue(() =>
    {
        OpenScriptEditor = true;
        CloseRequested?.Invoke(Accepted);
    });

    // ------------------------------------------------------------------ changes not applied

    /// <summary>The window asks what to do with the changes not applied (before showing another room, or closing for the script).</summary>
    [ObservableProperty] public partial bool IsConfirming { get; private set; }

    public string ConfirmText => $"{RoomTitle} has changes that are not applied.";

    private void Continue(Action action)
    {
        if (!HasChanges)
        {
            action();
            return;
        }
        _pending = action;
        OnPropertyChanged(nameof(ConfirmText));
        IsConfirming = true;
    }

    /// <summary>Applies the changes, then goes on.</summary>
    [RelayCommand]
    private void ConfirmApply()
    {
        if (!Apply()) return; // an invalid field: stay (the error is shown)
        IsConfirming = false;
        Run();
    }

    /// <summary>Drops the changes, then goes on.</summary>
    [RelayCommand]
    private void ConfirmDiscard()
    {
        IsConfirming = false;
        Run();
    }

    /// <summary>Stays on the room with its changes.</summary>
    [RelayCommand]
    private void ConfirmStay()
    {
        IsConfirming = false;
        _pending = null;
    }

    private void Run()
    {
        var action = _pending;
        _pending = null;
        action?.Invoke();
    }

    // ------------------------------------------------------------------ OK, Apply, Cancel

    /// <summary>True once changes were applied (OK or Apply).</summary>
    public bool Accepted { get; private set; }

    /// <summary>Raised to close the window (argument: something was applied).</summary>
    public event Action<bool>? CloseRequested;

    [RelayCommand]
    private void Ok()
    {
        if (!Apply()) return;
        CloseRequested?.Invoke(true);
    }

    /// <summary>
    /// The room can be changed: the map is unlocked (Edit map on, the master switch for every change). Otherwise the
    /// window shows the room read only: Apply is disabled and OK with changes says why nothing was written.
    /// </summary>
    public bool CanEdit => _map.Editor.CanWrite;

    /// <summary>The window shows the room read only (<see cref="CanEdit"/> false).</summary>
    public bool IsReadOnly => !CanEdit;

    /// <summary>Applies the changes (one undo step) and keeps the window open.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void ApplyChanges() => Apply();

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(Accepted);

    /// <summary>True when OK or Apply would change the map (or a field is invalid).</summary>
    public bool HasChanges => Collect(out _) is not { } edits || edits.Count > 0;

    /// <summary>Validates and applies the fields (one undo step). Returns false and sets <see cref="Error"/> on invalid input.</summary>
    public bool Apply()
    {
        Error = null;
        if (!CanEdit)
        {
            if (!HasChanges) return true; // nothing to write: OK just closes
            Error = AMud.Mapper.Editing.MapLockedException.DefaultMessage;
            return false;
        }
        if (Collect(out var error) is not { } edits)
        {
            Error = error;
            return false;
        }
        if (edits.Count > 0)
        {
            var editor = _map.Editor;
            using (editor.Group("Room properties"))
                foreach (var edit in edits) edit(editor);
        }
        Accepted = true;
        Load(Room);
        return true;
    }

    /// <summary>The edits that apply the draft, in order; null (with the reason) when a field is invalid.</summary>
    private List<Action<MapEditor>>? Collect(out string? error)
    {
        error = null;
        if (!TryInt(Vnum, out var vnum)) error = "The vnum must be a whole number.";
        else if (!TryInt(UserInt, out _)) error = "UserInt must be a whole number.";
        else if (!DoNotEnter && Cost.Trim().Length > 0 && !TryInt(Cost, out _)) error = "The cost must be a whole number.";
        else if (ColorText.Trim().Length > 0 && !CmudColor.TryParse(ColorText.Trim(), out _)) error = "Unknown colour: use #RRGGBB, a colour name or a number.";
        else if (RoomWidth is < 0 || RoomHeight is < 0) error = "The width and height cannot be negative (0 is the zone's size).";
        else if (Exits.FirstOrDefault(x => x.IsNew && x.Direction == MapDir.None) is not null) error = "A new link needs a direction.";
        if (error is not null) return null;

        TryInt(UserInt, out var userInt);
        var cost = 0;
        if (!DoNotEnter && Cost.Trim().Length > 0) TryInt(Cost, out cost);
        var color = CmudColor.None;
        if (ColorText.Trim().Length > 0) CmudColor.TryParse(ColorText.Trim(), out color);

        var room = Room;
        var edits = new List<Action<MapEditor>>();
        void Set(MapRecord record, string property, object? value) => edits.Add(e => e.SetProperty(record, property, value));

        // Description
        if (room.Name != Name) Set(room, nameof(MapRoom.Name), Name);
        if (room.ShortName != ShortName) Set(room, nameof(MapRoom.ShortName), ShortName);
        if (room.Description.Replace("\r\n", "\n") != Description.Replace("\r\n", "\n"))
            Set(room, nameof(MapRoom.Description), Description.Replace("\r\n", "\n").Replace("\n", "\r\n"));
        var notes = Notes.Replace("\r\n", "\n").Replace("\n", "\r\n");
        if (room.NoteText != notes) edits.Add(e => e.SetRoomNote(room.Id, notes));
        // Appearance
        if (Kind is { } kind && room.KindId != kind.Id) edits.Add(e => e.SetRoomKind(room.Id, kind.Id));
        var width = (int)(RoomWidth ?? 0);
        var height = (int)(RoomHeight ?? 0);
        if (room.Width != width) Set(room, nameof(MapRoom.Width), width);
        if (room.Height != height) Set(room, nameof(MapRoom.Height), height);
        if (room.Color.Value != color.Value && !(room.Color.IsNone && color.IsNone)) edits.Add(e => e.SetRoomColor(room.Id, color));
        if (room.LabelDir != LabelPosition) Set(room, nameof(MapRoom.LabelDir), LabelPosition);
        // Other
        if (room.Vnum != vnum) Set(room, nameof(MapRoom.Vnum), vnum);
        if (room.UserInt != userInt) Set(room, nameof(MapRoom.UserInt), userInt);
        var newCost = DoNotEnter ? MapRoom.DoNotEnterCost : cost;
        if (room.Cost != newCost) Set(room, nameof(MapRoom.Cost), newCost);
        if (room.UserString != UserString) Set(room, nameof(MapRoom.UserString), UserString);
        if (room.Hint != RoomHint) Set(room, nameof(MapRoom.Hint), RoomHint);
        // The flags in one write: each bit the page shows, the others kept.
        var flags = room.Flags;
        flags = With(flags, RoomFlags.ReloadName, ReloadName);
        flags = With(flags, RoomFlags.ReloadDescription, ReloadDescription);
        flags = With(flags, RoomFlags.ReloadExits, ReloadExits);
        flags = With(flags, RoomFlags.RealVnum, MudRoomNumber);
        flags = With(flags, RoomFlags.ForceEntry, ForceEntry);
        if (room.Flags != flags) Set(room, nameof(MapRoom.Flags), flags);
        // Contents: stored as typed (not trimmed or reordered); an unchanged value is not written, so NULL stays NULL.
        if (!string.Equals(room.Content, Contents ?? "", StringComparison.Ordinal)) Set(room, nameof(MapRoom.Content), Contents ?? "");
        // Exits
        foreach (var item in _deletedExits) edits.Add(e => e.Unlink(item.Exit!.Id));
        foreach (var item in Exits.Where(x => x.IsChanged)) edits.Add(e => ApplyExit(e, item));
        return edits;
    }

    /// <summary>
    /// Writes a link's draft. The direction and arrival side are this half's and set the other half's to match; the kind,
    /// door name, label and Draw Link are the link's (both halves, as the link menu sets them); the command and Tested are
    /// this half's.
    /// </summary>
    private void ApplyExit(MapEditor editor, RoomExitItem item)
    {
        var command = item.Command.Trim();
        var exit = item.Exit ?? editor.AddStub(item.FromId, item.Direction, command);
        if (item.CanChangeWay && item.IsOneWay && !exit.IsOneWay) editor.MakeOneWay(exit.Id);
        if (exit.Direction != item.Direction)
        {
            editor.SetProperty(exit, nameof(MapExit.Direction), item.Direction);
            if (exit.Reverse is { } back) editor.SetProperty(back, nameof(MapExit.ArrivalDirection), item.Direction);
        }
        if (exit.ArrivalDirection != item.ArrivalDirection && !exit.IsStub)
        {
            editor.SetProperty(exit, nameof(MapExit.ArrivalDirection), item.ArrivalDirection);
            if (exit.Reverse is { } back) editor.SetProperty(back, nameof(MapExit.Direction), item.ArrivalDirection);
        }
        if (item.CanChangeWay && !item.IsOneWay && exit.IsOneWay) editor.MakeTwoWay(exit.Id);
        editor.SetProperty(exit, nameof(MapExit.Command), command);
        editor.SetProperty(exit, nameof(MapExit.Tested), item.Tested);
        var door = item.DoorName.Trim();
        var kindId = item.KindId == 0 && door.Length > 0 && exit.DoorName != door ? 1 : item.KindId; // a name makes the link a door
        foreach (var half in new[] { exit, exit.Reverse }.OfType<MapExit>())
        {
            editor.SetProperty(half, nameof(MapExit.KindId), kindId);
            editor.SetProperty(half, nameof(MapExit.DoorName), door);
            editor.SetProperty(half, nameof(MapExit.Label), item.Label);
            editor.SetProperty(half, nameof(MapExit.Flags), With(half.Flags, ExitFlags.DrawLink, item.DrawLink));
        }
    }

    private static RoomFlags With(RoomFlags flags, RoomFlags bit, bool on) => on ? flags | bit : flags & ~bit;

    private static ExitFlags With(ExitFlags flags, ExitFlags bit, bool on) => on ? flags | bit : flags & ~bit;

    private static bool TryInt(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
}
