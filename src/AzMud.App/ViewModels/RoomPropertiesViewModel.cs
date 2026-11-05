using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using AzMud.Mapper.Editing;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A page of Room Properties (cMUD 3's icon tabs down the right of the window).</summary>
public sealed record RoomPropertiesPage(string Name, string Tip)
{
    public override string ToString() => Name;
}

/// <summary>
/// Room Properties, cMUD 3's six pages: Description (name, short name, description, notes; the compass moves the window
/// to the neighbouring room), Exits (the room's links with cMUD's Link Properties), Appearance (room type, size, fill
/// colour, label position), Other (vnum, user values, cost, hint, the room flags, No Portal and No Recall), Contents (the Database module's
/// cross-link) and Script (the room folder's OnEnable script, edited in the settings editor).
/// <para>As in cMUD, each change is written to the map as it is made, through the map editor (no OK, Apply or Cancel; the
/// map's Undo takes a change back). A typed field (a name, the vnum, a link's command) is written
/// <see cref="CommitDelay"/> after the last keystroke, so that a word is one undo step, not one per letter; a pick (a
/// check box, the room type, a compass, a swatch, a link added or deleted) is written at once, as is anything still
/// pending before another room is shown and when the window closes. Each write is one undo step ("Room properties").
/// While a field is invalid (a vnum that is not a number) nothing is written and <see cref="Error"/> says why: the
/// fields are written together, so the others wait too; moving to another room or closing drops what could not be
/// written. While the map is locked (Edit map off) nothing is written and the window says so.</para>
/// <para>The window is not modal: the mapper keeps one open (<see cref="MapperViewModel.EditRoomAsync(int, int)"/>) and
/// shows the room selected on the map in it (<see cref="Show"/>). Changes made elsewhere (a room dragged, renamed by a
/// script, Undo) are shown at once, except in a field changed here and not written yet; the window closes when its room
/// is deleted.</para>
/// </summary>
public sealed partial class RoomPropertiesViewModel : ViewModelBase
{
    /// <summary>How long after the last keystroke a typed field is written.</summary>
    public static TimeSpan CommitDelay { get; } = TimeSpan.FromMilliseconds(350);

    /// <summary>The fields typed into: written <see cref="CommitDelay"/> after the last change.</summary>
    private static readonly HashSet<string> TypedFields =
    [
        nameof(Name), nameof(ShortName), nameof(Description), nameof(Notes), nameof(RoomWidth), nameof(RoomHeight), nameof(ColorText),
        nameof(Vnum), nameof(UserInt), nameof(Cost), nameof(UserString), nameof(RoomHint),
    ];

    /// <summary>The fields picked (check boxes, lists, compasses, the Contents buttons): written at once.</summary>
    private static readonly HashSet<string> PickedFields =
    [
        nameof(Kind), nameof(LabelPosition), nameof(DoNotEnter), nameof(ReloadName), nameof(ReloadDescription), nameof(ReloadExits),
        nameof(MudRoomNumber), nameof(ForceEntry), nameof(PauseWalk), nameof(Contents),
    ];

    /// <summary>A link's typed fields; its other fields (the compasses, the kind, the switches) are written at once.</summary>
    private static readonly HashSet<string> TypedExitFields = [nameof(RoomExitItem.Command), nameof(RoomExitItem.Label), nameof(RoomExitItem.DoorName)];

    private static readonly HashSet<string> PickedExitFields =
    [
        nameof(RoomExitItem.Direction), nameof(RoomExitItem.ArrivalDirection), nameof(RoomExitItem.IsOneWay), nameof(RoomExitItem.KindId),
        nameof(RoomExitItem.DrawLink), nameof(RoomExitItem.Tested),
    ];

    private readonly MapService _map;
    private readonly AzMud.App.Mapping.SessionMapper? _scripts;
    private readonly List<RoomExitItem> _deletedExits = [];
    private DispatcherTimer? _commitTimer;
    private bool _loading;
    private bool _committing;
    private bool _closed;
    private int _createdExitId = -1;

    /// <summary>The fields changed here and not written yet (<c>Exits</c>: a link, or the list of links).</summary>
    private readonly HashSet<string> _edited = [];

    public RoomPropertiesViewModel(MapService map, MapRoom room, AzMud.App.Mapping.SessionMapper? scripts = null)
    {
        _map = map;
        _scripts = scripts;
        Kinds = map.Database.RoomKinds.OrderBy(k => k.Id).ToList();
        ExitKinds = map.Database.ExitKinds.OrderBy(k => k.Id).ToList();
        MapName = (map.Database.FilePath is { } file ? Path.GetFileNameWithoutExtension(file) : "Map") + " Map";
        SelectedPage = Pages[0];
        Room = room;
        Load(room);
        map.Database.Changed += OnDatabaseChanged;
        map.LockedChanged += OnLockedChanged;
    }

    /// <summary>The map the room is in.</summary>
    public MapService Map => _map;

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

    partial void OnRoomChanged(MapRoom value) => OnPropertyChanged(nameof(FromText));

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

    /// <summary>Why the fields were not written (an invalid field, the map locked), shown in the status bar.</summary>
    [ObservableProperty] public partial string? Error { get; set; }

    /// <summary>Raised when another room is shown from the window (the compass, Go To Room), so that the map can select it.</summary>
    public event Action<int>? RoomShown;

    /// <summary>
    /// Shows the fields of <paramref name="room"/>, as the map has them (what was waiting to be written is dropped:
    /// <see cref="Show"/> and <see cref="NavigateTo"/> write it first).
    /// </summary>
    private void Load(MapRoom room)
    {
        _commitTimer?.Stop();
        _edited.Clear();
        HasPendingChanges = false;
        LoadFields(room);
    }

    /// <summary>
    /// Shows the fields of <paramref name="room"/>, except those changed here and not written yet (<see cref="_edited"/>:
    /// a change made elsewhere meanwhile is shown in the others, and the write that follows changes only those).
    /// </summary>
    private void LoadFields(MapRoom room)
    {
        var same = room.Id == Room.Id;
        _loading = true;
        try
        {
            Room = room;
            if (_edited.Count == 0) Error = null;
            // The same room's name may have changed (Room is the same object).
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(RoomTitle));
            OnPropertyChanged(nameof(FromText));
            // Description
            if (!_edited.Contains(nameof(Name))) Name = room.Name;
            if (!_edited.Contains(nameof(ShortName))) ShortName = room.ShortName;
            if (!_edited.Contains(nameof(Description))) Description = room.Description.Replace("\r\n", "\n");
            if (!_edited.Contains(nameof(Notes))) Notes = room.NoteText.Replace("\r\n", "\n");
            // Exits
            if (!_edited.Contains(nameof(Exits))) LoadExits(same);
            // Appearance
            if (!_edited.Contains(nameof(Kind))) Kind = Kinds.FirstOrDefault(k => k.Id == room.KindId);
            if (!_edited.Contains(nameof(RoomWidth))) RoomWidth = room.Width;
            if (!_edited.Contains(nameof(RoomHeight))) RoomHeight = room.Height;
            if (!_edited.Contains(nameof(ColorText))) ColorText = room.Color.ToHex() ?? "";
            if (!_edited.Contains(nameof(LabelPosition))) LabelPosition = room.LabelDir;
            // Other
            if (!_edited.Contains(nameof(Vnum))) Vnum = room.Vnum.ToString(CultureInfo.InvariantCulture);
            if (!_edited.Contains(nameof(UserInt))) UserInt = room.UserInt.ToString(CultureInfo.InvariantCulture);
            if (!_edited.Contains(nameof(DoNotEnter)) && !_edited.Contains(nameof(Cost)))
            {
                DoNotEnter = room.DoNotEnter;
                Cost = room.DoNotEnter ? "0" : room.Cost.ToString(CultureInfo.InvariantCulture);
            }
            if (!_edited.Contains(nameof(UserString))) UserString = room.UserString;
            if (!_edited.Contains(nameof(RoomHint))) RoomHint = room.Hint;
            if (!_edited.Contains(nameof(ReloadName))) ReloadName = room.ReloadName;
            if (!_edited.Contains(nameof(ReloadDescription))) ReloadDescription = room.ReloadDescription;
            if (!_edited.Contains(nameof(ReloadExits))) ReloadExits = room.ReloadExits;
            if (!_edited.Contains(nameof(MudRoomNumber))) MudRoomNumber = (room.Flags & RoomFlags.RealVnum) != 0;
            if (!_edited.Contains(nameof(ForceEntry))) ForceEntry = room.ForceEntry;
            if (!_edited.Contains(nameof(PauseWalk))) PauseWalk = room.PauseWalk;
            // Contents
            if (!_edited.Contains(nameof(Contents))) Contents = room.Content;
        }
        finally
        {
            _loading = false;
        }
        // Script
        RefreshScript();
        GoCommand.NotifyCanExecuteChanged();
        GoToCurrentRoomCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Lists the room's links. The same room again: the list is kept when it still matches the map (so that a link being
    /// typed into keeps its place and focus), else rebuilt with the link shown still selected (or the link just added).
    /// </summary>
    private void LoadExits(bool sameRoom)
    {
        var links = _map.Database.ExitsFrom(Room.Id).OrderBy(x => x.Id).ToList();
        if (sameRoom && _deletedExits.Count == 0 && Exits.Count == links.Count
            && Exits.Zip(links).All(p => p.First.Exit == p.Second && !p.First.IsChanged))
        {
            OnPropertyChanged(nameof(ToText));
            GoToLinkedRoomCommand.NotifyCanExecuteChanged();
            return;
        }
        var selected = _createdExitId >= 0 ? _createdExitId : sameRoom && SelectedExit?.Exit is { } shown ? shown.Id : -1;
        _createdExitId = -1;
        _deletedExits.Clear();
        foreach (var item in Exits) item.PropertyChanged -= OnExitEdited;
        Exits.Clear();
        foreach (var x in links)
        {
            var item = new RoomExitItem(x, _map.Database, ExitKinds);
            item.PropertyChanged += OnExitEdited;
            Exits.Add(item);
        }
        SelectedExit = Exits.FirstOrDefault(x => x.Exit?.Id == selected) ?? Exits.FirstOrDefault();
        OnPropertyChanged(nameof(HasExits));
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

    /// <summary>The compass: shows the neighbouring room in that direction.</summary>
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
    /// Shows another room's properties from the window (the compass, Go To Room), writing what is pending first, and
    /// raises <see cref="RoomShown"/> so that the map selects it.
    /// </summary>
    public void NavigateTo(int roomId)
    {
        if (roomId == Room.Id || _map.Database.GetRoom(roomId) is null) return;
        Show(roomId);
        RoomShown?.Invoke(roomId);
    }

    /// <summary>
    /// Shows a room's properties (the room selected on the map, Room Properties for another room): what is pending is
    /// written first (an invalid field is dropped). With <paramref name="exitId"/>, the Exits page with that link selected.
    /// Does not raise <see cref="RoomShown"/>: the map already shows the room.
    /// </summary>
    public void Show(int roomId, int exitId = -1)
    {
        if (_closed || _map.Database.GetRoom(roomId) is not { } room) return;
        if (room.Id != Room.Id)
        {
            Commit();
            Load(room);
        }
        if (exitId >= 0 && Exits.FirstOrDefault(x => x.Exit?.Id == exitId) is { } link)
        {
            SelectedPageIndex = 1; // Exits
            SelectedExit = link;
        }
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

    /// <summary>Adds an unexplored exit (written at once) in the first direction the room has no link in.</summary>
    [RelayCommand]
    private void AddLink()
    {
        var used = Exits.Select(x => x.Direction).ToHashSet();
        var direction = MapDirs.Standard.FirstOrDefault(d => !used.Contains(d), MapDir.Other);
        var item = new RoomExitItem(Room.Id, direction, _map.Database, ExitKinds);
        item.PropertyChanged += OnExitEdited;
        Exits.Add(item);
        SelectedExit = item;
        OnPropertyChanged(nameof(HasExits));
        Edited(nameof(Exits), now: true);
    }

    /// <summary>Deletes the selected link, both halves (written at once).</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedExit))]
    private void DeleteLink()
    {
        if (SelectedExit is not { } item) return;
        var index = Exits.IndexOf(item);
        item.PropertyChanged -= OnExitEdited;
        Exits.Remove(item);
        if (!item.IsNew) _deletedExits.Add(item);
        SelectedExit = Exits.Count == 0 ? null : Exits[Math.Min(index, Exits.Count - 1)];
        OnPropertyChanged(nameof(HasExits));
        Edited(nameof(Exits), now: true);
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

    /// <summary>A swatch: the colour is written at once.</summary>
    [RelayCommand]
    private void PickColor(RoomColorChoice? choice)
    {
        if (choice is null) return;
        ColorText = choice.Color.ToHex() ?? "";
        Commit();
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
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoPortal), nameof(NoRecall), nameof(Maze))]
    public partial string UserString { get; set; } = "";

    /// <summary>
    /// No Portal: paths do not use portal items (<see cref="PortalType.Portal"/> portals) from the room. A word in
    /// <see cref="UserString"/> (<see cref="RoomTravelFlags"/>), so ticking it adds <c>NoPortal</c> there and unticking
    /// removes it; written at once, like the other check boxes.
    /// </summary>
    public bool NoPortal
    {
        get => RoomTravelFlags.IsNoPortal(UserString);
        set => SetTravelFlag(PortalType.Portal, value);
    }

    /// <summary>No Recall: paths do not recall (<see cref="PortalType.Recall"/> portals: recall, home) from the room; as <see cref="NoPortal"/>.</summary>
    public bool NoRecall
    {
        get => RoomTravelFlags.IsNoRecall(UserString);
        set => SetTravelFlag(PortalType.Recall, value);
    }

    /// <summary>
    /// Maze: the room is part of a maze, whose way through the player finds by hand: paths avoid it when they can, and a
    /// walk through it stops there (Map Preferences › Speedwalking › Walks stop at a maze). A <c>Maze</c> word in
    /// <see cref="UserString"/>, as <see cref="NoPortal"/>.
    /// </summary>
    public bool Maze
    {
        get => RoomTravelFlags.IsMaze(UserString);
        set
        {
            if (_loading || _closed || RoomTravelFlags.IsMaze(UserString) == value) return;
            UserString = RoomTravelFlags.SetMaze(UserString, value);
            Edited(nameof(UserString), now: true); // a pick: written at once
        }
    }

    /// <summary>
    /// Asks (title, question) before a bracketed No Portal / No Recall word (<c>NoPortal(home)</c>) is removed: its
    /// command may be used by the player's scripts. Null: removed without asking.
    /// </summary>
    public Func<string, string, Task<bool>>? ConfirmClearFlag { get; set; }

    private void SetTravelFlag(PortalType type, bool on)
    {
        var recall = type == PortalType.Recall;
        var property = recall ? nameof(NoRecall) : nameof(NoPortal);
        if (_loading || _closed || RoomTravelFlags.Blocks(UserString, type) == on) return;
        if (!on && ConfirmClearFlag is { } confirm && RoomTravelFlags.BracketedTokens(UserString, recall) is { Count: > 0 } tokens)
        {
            // The box stays ticked until the player agrees.
            Dispatcher.UIThread.Post(() => OnPropertyChanged(property));
            _ = ConfirmAndClearAsync(type, tokens, confirm);
            return;
        }
        ApplyTravelFlag(type, on);
    }

    private async Task ConfirmAndClearAsync(PortalType type, IReadOnlyList<string> tokens, Func<string, string, Task<bool>> confirm)
    {
        var room = Room;
        if (!await confirm(MapperViewModel.TravelFlagName(type), MapperViewModel.ClearBracketedQuestion(type, tokens))) return;
        if (_closed || Room != room) return;
        ApplyTravelFlag(type, false);
    }

    private void ApplyTravelFlag(PortalType type, bool on)
    {
        UserString = type == PortalType.Recall ? RoomTravelFlags.SetNoRecall(UserString, on) : RoomTravelFlags.SetNoPortal(UserString, on);
        Edited(nameof(UserString), now: true); // a pick: written at once
    }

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

    /// <summary>cMUD's Pause when speedwalking: a walk that reaches the room pauses there until Resume or #STEP.</summary>
    [ObservableProperty] public partial bool PauseWalk { get; set; }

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
    /// cMUD's Edit Scripts for This Room: writes what is pending, closes the window and opens the room's folder in the
    /// settings editor.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEditScript))]
    private void EditScripts()
    {
        Commit();
        OpenScriptEditor = true;
        CloseRequested?.Invoke();
    }

    // ------------------------------------------------------------------ writing the fields

    /// <summary>
    /// The room can be changed: the map is unlocked (Edit map on, the master switch for every change). Otherwise the
    /// window shows the room read only, and a change typed says why it was not written.
    /// </summary>
    public bool CanEdit => _map.Editor.CanWrite;

    /// <summary>The window shows the room read only (<see cref="CanEdit"/> false).</summary>
    public bool IsReadOnly => !CanEdit;

    /// <summary>A field was changed here and is not written yet (waiting for <see cref="CommitDelay"/>, invalid, or the map locked).</summary>
    public bool HasPendingChanges { get; private set; }

    /// <summary>Raised to close the window (Edit Scripts, the room deleted, the map closed).</summary>
    public event Action? CloseRequested;

    /// <summary>Raised to bring the open window to the front (Room Properties asked for again).</summary>
    public event Action? ActivateRequested;

    /// <summary>Raised once the window has closed (after <see cref="WindowClosed"/> wrote what was pending).</summary>
    public event Action? Closed;

    /// <summary>The Close button.</summary>
    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();

    /// <summary>Asks the window to close (the mapper's map closed or changed).</summary>
    public void RequestClose() => CloseRequested?.Invoke();

    /// <summary>Asks the window to come to the front.</summary>
    public void Activate() => ActivateRequested?.Invoke();

    /// <summary>The window has closed: writes what is pending and stops listening to the map.</summary>
    public void WindowClosed()
    {
        if (_closed) return;
        Commit();
        _closed = true;
        _commitTimer?.Stop();
        _map.Database.Changed -= OnDatabaseChanged;
        _map.LockedChanged -= OnLockedChanged;
        Closed?.Invoke();
    }

    /// <summary>Notes a field of the room changed here: written at once (<paramref name="now"/>) or after <see cref="CommitDelay"/>.</summary>
    private void Edited(string field, bool now)
    {
        if (_loading || _closed) return;
        _edited.Add(field);
        HasPendingChanges = true;
        if (now)
        {
            Commit();
            return;
        }
        if (_commitTimer is null)
        {
            _commitTimer = new DispatcherTimer { Interval = CommitDelay };
            _commitTimer.Tick += (_, _) => Commit();
        }
        _commitTimer.Stop();
        _commitTimer.Start();
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is not { } name) return;
        if (TypedFields.Contains(name)) Edited(name, now: false);
        else if (PickedFields.Contains(name)) Edited(name, now: true);
    }

    private void OnExitEdited(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not { } name) return;
        if (TypedExitFields.Contains(name)) Edited(nameof(Exits), now: false);
        else if (PickedExitFields.Contains(name)) Edited(nameof(Exits), now: true);
    }

    /// <summary>
    /// Writes what was changed here now, as one undo step. Returns false and sets <see cref="Error"/> when a field is
    /// invalid or the map is locked (nothing is written; it stays pending).
    /// </summary>
    public bool Commit()
    {
        _commitTimer?.Stop();
        if (!HasPendingChanges || _closed) return true;
        if (_map.Database.GetRoom(Room.Id) is null)
        {
            HasPendingChanges = false; // the room was deleted
            _edited.Clear();
            return false;
        }
        Error = null;
        if (Collect(out var error) is not { } edits)
        {
            Error = error;
            return false;
        }
        if (edits.Count > 0)
        {
            if (!CanEdit)
            {
                Error = AzMud.Mapper.Editing.MapLockedException.DefaultMessage;
                return false;
            }
            var editor = _map.Editor;
            _committing = true;
            try
            {
                using (editor.Group("Room properties"))
                    foreach (var edit in edits) edit(editor);
            }
            finally
            {
                _committing = false;
            }
        }
        HasPendingChanges = false;
        _edited.Clear();
        // The fields are the map's now: only what follows from them is shown again (the title, the links' list), so that
        // the field being typed into is left alone.
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(RoomTitle));
        OnPropertyChanged(nameof(FromText));
        LoadExits(sameRoom: true);
        GoCommand.NotifyCanExecuteChanged();
        return true;
    }

    /// <summary>
    /// A change to the map made elsewhere (a script, the map, Undo): shown, except in the fields changed here and not
    /// written yet; the room deleted closes the window.
    /// </summary>
    private void OnDatabaseChanged(object? sender, MapChangedEventArgs e)
    {
        if (_committing || _closed) return;
        if (_map.Database.GetRoom(Room.Id) is not { } room)
        {
            _commitTimer?.Stop();
            HasPendingChanges = false;
            _edited.Clear();
            CloseRequested?.Invoke();
            return;
        }
        if (e.Record is MapRoom other && other.Id != room.Id) return;
        LoadFields(room);
    }

    private void OnLockedChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(CanEdit));
        OnPropertyChanged(nameof(IsReadOnly));
    }

    /// <summary>The edits that write the fields where they differ from the map, in order; null (with the reason) when a field is invalid.</summary>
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
        flags = With(flags, RoomFlags.PauseWalk, PauseWalk);
        if (room.Flags != flags) Set(room, nameof(MapRoom.Flags), flags);
        // Contents: stored as typed (not trimmed or reordered); an unchanged value is not written, so NULL stays NULL.
        if (!string.Equals(room.Content, Contents ?? "", StringComparison.Ordinal)) Set(room, nameof(MapRoom.Content), Contents ?? "");
        // Exits
        foreach (var item in _deletedExits) edits.Add(e => e.Unlink(item.Exit!.Id));
        foreach (var item in Exits.Where(x => x.IsChanged))
            edits.Add(e =>
            {
                var exit = ApplyExit(e, item);
                if (item.IsNew && item == SelectedExit) _createdExitId = exit.Id; // the link added stays selected
            });
        return edits;
    }

    /// <summary>
    /// Writes a link's fields; returns the link half (created for a new link). The direction and arrival side are this half's and set the other half's to match; the kind,
    /// door name, label and Draw Link are the link's (both halves, as the link menu sets them); the command and Tested are
    /// this half's.
    /// </summary>
    private static MapExit ApplyExit(MapEditor editor, RoomExitItem item)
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
        return exit;
    }

    private static RoomFlags With(RoomFlags flags, RoomFlags bit, bool on) => on ? flags | bit : flags & ~bit;

    private static ExitFlags With(ExitFlags flags, ExitFlags bit, bool on) => on ? flags | bit : flags & ~bit;

    private static bool TryInt(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
}
