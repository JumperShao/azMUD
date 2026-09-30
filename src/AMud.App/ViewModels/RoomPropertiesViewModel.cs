using System.Globalization;
using AMud.Mapper.Model;
using AMud.Mapper.Services;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>A link of the room on the Exits page: its direction and destination, and the fields that can be edited.</summary>
public sealed partial class RoomExitItem : ViewModelBase
{
    public RoomExitItem(MapExit exit, MapDatabase db)
    {
        Exit = exit;
        var dir = exit.Direction is MapDir.Other or MapDir.None ? (exit.Command.Length > 0 ? exit.Command : "other") : exit.Direction.LongName();
        DirectionText = dir;
        var to = db.GetRoom(exit.ToId);
        ToText = exit.IsStub ? "(unexplored)"
            : exit.IsLoop ? "(this room)"
            : $"{(to is { Name.Length: > 0 } r ? r.Name : "room " + exit.ToId)}{(to is not null && to.ZoneId != db.GetRoom(exit.FromId)?.ZoneId ? $" · {to.Zone?.Name}" : "")}";
        WayText = exit.IsStub ? "" : exit.IsOneWay ? "one way" : "two way";
        DoorText = exit.Kind is { IsLocked: true } ? "locked door" : exit.Kind is { IsDoor: true } ? "door" : "";
        Command = exit.Command;
        DoorName = exit.DoorName;
    }

    public MapExit Exit { get; }

    public string DirectionText { get; }

    public string ToText { get; }

    public string WayText { get; }

    public string DoorText { get; }

    public string Summary => string.Join(" · ", new[] { WayText, DoorText }.Where(t => t.Length > 0));

    /// <summary>cMUD's "Other Com": the command that crosses the link (overrides the direction).</summary>
    [ObservableProperty] public partial string Command { get; set; }

    /// <summary>The door name (<c>%1</c> of the open-door command); a name makes the link a door.</summary>
    [ObservableProperty] public partial string DoorName { get; set; }
}

/// <summary>A choice of the room label's position (cMUD's Appearance page).</summary>
public sealed record LabelPositionChoice(MapDir Direction, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Room Properties, cMUD's pages: Text (name, description, notes and the room script), Exits (each link's command and
/// door name), Appearance (colour, kind, label position), Other (vnum, short name, cost, Do Not Enter, the reload flags
/// and Force Entry) and Contents (the cross-link to the Database module, <c>%roomcontents</c>). <see cref="Apply"/>
/// writes the map changes through the map editor as one undo step; the room script is the room folder's OnEnable in the
/// session's settings (cMUD 3), so it is not part of the map's undo.
/// </summary>
public sealed partial class RoomPropertiesViewModel : ViewModelBase
{
    private readonly MapService _map;
    private readonly AMud.App.Mapping.SessionMapper? _scripts;
    private readonly string _script;

    public RoomPropertiesViewModel(MapService map, MapRoom room, AMud.App.Mapping.SessionMapper? scripts = null)
    {
        _map = map;
        _scripts = scripts;
        Room = room;
        Description = room.Description.Replace("\r\n", "\n");
        RoomScript = _script = scripts?.GetRoomScript(room.Id) ?? "";
        ReloadName = room.ReloadName;
        ReloadDescription = room.ReloadDescription;
        ReloadExits = room.ReloadExits;
        ForceEntry = room.ForceEntry;
        LabelPosition = LabelPositions.FirstOrDefault(c => c.Direction == room.LabelDir) ?? LabelPositions[0];
        Exits = map.Database.ExitsFrom(room.Id).Select(x => new RoomExitItem(x, map.Database)).ToList();
        Name = room.Name;
        ShortName = room.ShortName;
        Vnum = room.Vnum.ToString(CultureInfo.InvariantCulture);
        ColorText = room.Color.ToHex() ?? "";
        DoNotEnter = room.DoNotEnter;
        Cost = room.DoNotEnter ? "0" : room.Cost.ToString(CultureInfo.InvariantCulture);
        Notes = room.NoteText.Replace("\r\n", "\n");
        Contents = room.Content;
        Kinds = map.Database.RoomKinds.OrderBy(k => k.Id).ToList();
        Kind = Kinds.FirstOrDefault(k => k.Id == room.KindId);
    }

    /// <summary>The map's room kinds (the kind picker).</summary>
    public IReadOnlyList<MapRoomKind> Kinds { get; }

    /// <summary>The room's kind (its default colour comes from the kind).</summary>
    [ObservableProperty] public partial MapRoomKind? Kind { get; set; }

    /// <summary>The colour picker's swatches (cMUD's standard colours, and "Default").</summary>
    public IReadOnlyList<RoomColorChoice> Swatches => RoomColorChoice.Standard;

    [RelayCommand]
    private void PickColor(RoomColorChoice? choice)
    {
        if (choice is not null) ColorText = choice.Color.ToHex() ?? "";
    }

    public MapRoom Room { get; }

    public string Title => $"Room {Room.Id} — {(Room.Name.Length > 0 ? Room.Name : "unnamed")}";

    public string ZoneText => Room.Zone?.Name ?? "";

    public string KeyText => $"Key {Room.Id} · {Room.X}, {Room.Y}, level {Room.Z}";

    [ObservableProperty] public partial string Name { get; set; }
    [ObservableProperty] public partial string ShortName { get; set; }
    [ObservableProperty] public partial string Vnum { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ColorPreview))]
    public partial string ColorText { get; set; }

    [ObservableProperty] public partial string Cost { get; set; }
    [ObservableProperty] public partial string Notes { get; set; }

    /// <summary>The room description, as captured (CRLF in the map).</summary>
    [ObservableProperty] public partial string Description { get; set; }

    /// <summary>
    /// The room script: run when the character enters the room (the OnEnable script of the room's folder in the map
    /// object, cMUD 3). Settings made in the folder are active only in the room.
    /// </summary>
    [ObservableProperty] public partial string RoomScript { get; set; }

    /// <summary>The room script can be edited (a session's mapper; a standalone map has no settings).</summary>
    public bool CanEditScript => _scripts is not null;

    /// <summary>Reload the name, description or exits the next time the room is entered in Map mode (then cleared).</summary>
    [ObservableProperty] public partial bool ReloadName { get; set; }
    [ObservableProperty] public partial bool ReloadDescription { get; set; }
    [ObservableProperty] public partial bool ReloadExits { get; set; }

    /// <summary>cMUD's Force Entry: moving into the room is confirmed without waiting for the MUD's room text.</summary>
    [ObservableProperty] public partial bool ForceEntry { get; set; }

    /// <summary>Where the room's label (its short name, else its name) is drawn; None: no label.</summary>
    public static IReadOnlyList<LabelPositionChoice> LabelPositions { get; } =
    [
        new(MapDir.None, "No label"), new(MapDir.North, "North"), new(MapDir.NorthEast, "North-east"), new(MapDir.East, "East"),
        new(MapDir.SouthEast, "South-east"), new(MapDir.South, "South"), new(MapDir.SouthWest, "South-west"), new(MapDir.West, "West"),
        new(MapDir.NorthWest, "North-west"),
    ];

    [ObservableProperty] public partial LabelPositionChoice LabelPosition { get; set; }

    /// <summary>The room's links (the Exits page).</summary>
    public IReadOnlyList<RoomExitItem> Exits { get; }

    public bool HasExits => Exits.Count > 0;

    /// <summary>
    /// The room's Contents, verbatim: Database-module record references separated by <c>|</c> (<c>1eq|3mo</c>: record 1 of
    /// the eq database, record 3 of the mo database).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContentItems), nameof(HasContentItems))]
    public partial string Contents { get; set; }

    /// <summary>What <see cref="Contents"/> refers to, one line per reference.</summary>
    public IReadOnlyList<string> ContentItems => RoomContents.Parse(Contents).Select(i => i.Description).ToList();

    public bool HasContentItems => ContentItems.Count > 0;
    [ObservableProperty] public partial bool DoNotEnter { get; set; }
    [ObservableProperty] public partial string? Error { get; set; }

    /// <summary>Swatch for the colour field (transparent when blank or invalid).</summary>
    public IBrush ColorPreview => ColorText.Trim().Length > 0 && CmudColor.TryParse(ColorText, out var c) && !c.IsNone
        ? new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B))
        : Brushes.Transparent;

    /// <summary>True once the dialog was confirmed and applied.</summary>
    public bool Accepted { get; private set; }

    /// <summary>Raised to close the dialog (argument: accepted).</summary>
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
        if (!int.TryParse(Vnum.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var vnum))
        {
            Error = "The vnum must be a whole number.";
            return false;
        }
        var cost = 0;
        if (!DoNotEnter && Cost.Trim().Length > 0 && !int.TryParse(Cost.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out cost))
        {
            Error = "The cost must be a whole number.";
            return false;
        }
        var color = CmudColor.None;
        if (ColorText.Trim().Length > 0 && !CmudColor.TryParse(ColorText.Trim(), out color))
        {
            Error = "Unknown colour: use #RRGGBB, a colour name or a number.";
            return false;
        }

        var editor = _map.Editor;
        var room = Room;
        using (editor.Group("Room properties"))
        {
            if (room.Name != Name) editor.SetProperty(room, nameof(MapRoom.Name), Name);
            if (room.ShortName != ShortName) editor.SetProperty(room, nameof(MapRoom.ShortName), ShortName);
            if (room.Vnum != vnum) editor.SetProperty(room, nameof(MapRoom.Vnum), vnum);
            if (room.Color.Value != color.Value && !(room.Color.IsNone && color.IsNone)) editor.SetRoomColor(room.Id, color);
            var newCost = DoNotEnter ? MapRoom.DoNotEnterCost : cost;
            if (room.Cost != newCost) editor.SetProperty(room, nameof(MapRoom.Cost), newCost);
            var notes = Notes.Replace("\r\n", "\n").Replace("\n", "\r\n");
            if (room.NoteText != notes) editor.SetRoomNote(room.Id, notes);
            if (Kind is { } kind && room.KindId != kind.Id) editor.SetRoomKind(room.Id, kind.Id);
            // Stored as typed (not trimmed or reordered); an unchanged value is not written, so NULL stays NULL.
            if (!string.Equals(room.Content, Contents ?? "", StringComparison.Ordinal)) editor.SetProperty(room, nameof(MapRoom.Content), Contents ?? "");
            var description = Description.Replace("\r\n", "\n").Replace("\n", "\r\n");
            if (room.Description.Replace("\r\n", "\n") != Description.Replace("\r\n", "\n")) editor.SetProperty(room, nameof(MapRoom.Description), description);
            if (room.ReloadName != ReloadName) editor.SetProperty(room, nameof(MapRoom.ReloadName), ReloadName);
            if (room.ReloadDescription != ReloadDescription) editor.SetProperty(room, nameof(MapRoom.ReloadDescription), ReloadDescription);
            if (room.ReloadExits != ReloadExits) editor.SetProperty(room, nameof(MapRoom.ReloadExits), ReloadExits);
            if (room.ForceEntry != ForceEntry) editor.SetProperty(room, nameof(MapRoom.ForceEntry), ForceEntry);
            if (room.LabelDir != LabelPosition.Direction) editor.SetProperty(room, nameof(MapRoom.LabelDir), LabelPosition.Direction);
            foreach (var item in Exits)
            {
                var exit = item.Exit;
                if (exit.Command != item.Command.Trim()) editor.SetProperty(exit, nameof(MapExit.Command), item.Command.Trim());
                var door = item.DoorName.Trim();
                if (exit.DoorName == door) continue;
                // As the link menu's Door Name: both halves, and a name makes the link a door.
                foreach (var half in new[] { exit, exit.Reverse }.OfType<MapExit>())
                {
                    if (half.KindId == 0 && door.Length > 0) editor.SetProperty(half, nameof(MapExit.KindId), 1);
                    editor.SetProperty(half, nameof(MapExit.DoorName), door);
                }
            }
        }
        if (_scripts is not null && RoomScript != _script) _scripts.SetRoomScript(room.Id, RoomScript.Replace("\r\n", "\n"));
        return true;
    }
}
