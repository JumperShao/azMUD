using System.Globalization;
using AMud.Mapper.Model;
using AMud.Mapper.Services;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.ViewModels;

/// <summary>
/// The basic Room Properties dialog: name, short name, vnum, kind, colour, cost, notes, Do Not Enter and the Contents
/// cross-link to the Database module (cMUD's Contents page; <c>%roomcontents</c>). <see cref="Apply"/> writes the changes
/// through the map editor as one undo step.
/// </summary>
public sealed partial class RoomPropertiesViewModel : ViewModelBase
{
    private readonly MapService _map;

    public RoomPropertiesViewModel(MapService map, MapRoom room)
    {
        _map = map;
        Room = room;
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
        }
        return true;
    }
}
