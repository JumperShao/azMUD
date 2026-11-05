using System.Collections.ObjectModel;
using System.Globalization;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A room type in the Room Types dialog (a draft of its <c>KindTbl</c> row).</summary>
public sealed partial class RoomKindRow : ObservableObject
{
    public RoomKindRow(MapRoomKind? kind, int number, string name, int rooms)
    {
        Kind = kind;
        Rooms = rooms;
        NumberText = number.ToString(CultureInfo.InvariantCulture);
        Name = name;
        if (kind is null) return;
        Description = kind.Description;
        ColorText = kind.Color.ToHex() ?? "";
    }

    /// <summary>The map's type (null for a type added in the dialog).</summary>
    public MapRoomKind? Kind { get; }

    /// <summary>How many rooms have the type.</summary>
    public int Rooms { get; }

    public string RoomsText => Rooms == 1 ? "1 room" : $"{Rooms} rooms";

    /// <summary>Type 0 is every room's default: it keeps its number and cannot be removed.</summary>
    public bool IsDefault => Kind?.Id == 0;

    public bool CanRenumber => !IsDefault;

    /// <summary>The number <c>%roomkind</c> sets (scripts set types by number, a GMCP terrain list by position).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string NumberText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string Name { get; set; }

    [ObservableProperty] public partial string Description { get; set; } = "";

    /// <summary>The fill colour of the type's rooms (rooms with a colour of their own keep it); empty: none.</summary>
    [ObservableProperty] public partial string ColorText { get; set; } = "";

    /// <summary>"64 · shop" in the list.</summary>
    public string Title => $"{NumberText.Trim()} · {Name}";

    public int? Number => int.TryParse(NumberText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    public override string ToString() => Title;
}

/// <summary>
/// Edit › Room Types: the map's room types (<c>KindTbl</c>, <c>docs/formats/cmud-map-dbm.md</c> §7): each type's number
/// (what <c>%roomkind</c> sets; a script's GMCP terrain list sets types by position), name, description and the colour its
/// rooms are filled with. Room Properties' Appearance page and the room menu pick a room's type. cMUD has no editor for
/// them (its help: "Custom room types can be defined using zMapper"); azMUD has this dialog, next to Link Kinds, and the
/// <c>#ROOMKIND</c> commands and <c>%roomkind…</c> functions. Removing a type makes its rooms type 0; a new number moves
/// the type's rooms with it. OK applies everything as one undo step; Cancel changes nothing.
/// </summary>
public sealed partial class RoomKindsViewModel : ViewModelBase
{
    private readonly MapService _map;
    private readonly List<RoomKindRow> _removed = [];

    public RoomKindsViewModel(MapService map)
    {
        _map = map;
        var counts = map.Database.Rooms.GroupBy(r => r.KindId).ToDictionary(g => g.Key, g => g.Count());
        foreach (var k in map.Database.RoomKinds.OrderBy(k => k.Id))
            Rows.Add(new RoomKindRow(k, k.Id, k.Name, counts.GetValueOrDefault(k.Id)));
        Selected = Rows.FirstOrDefault();
    }

    public string Title => "Room Types";

    public ObservableCollection<RoomKindRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial RoomKindRow? Selected { get; set; }

    public bool HasSelection => Selected is not null;

    [ObservableProperty] public partial string? Error { get; set; }

    public bool Accepted { get; private set; }

    public event Action<bool>? CloseRequested;

    /// <summary>Adds a type numbered after the highest one (so a list keeps its order) and selects it.</summary>
    [RelayCommand]
    private void Add()
    {
        var name = "New Type";
        for (var n = 2; Rows.Any(r => string.Equals(r.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)); n++) name = $"New Type {n}";
        var number = Math.Max(1, Rows.Select(r => r.Number ?? 0).DefaultIfEmpty(0).Max() + 1);
        var row = new RoomKindRow(null, number, name, 0);
        Rows.Add(row);
        Selected = row;
    }

    private bool CanRemove() => Selected is { IsDefault: false };

    /// <summary>Removes the selected type (not type 0); its rooms become type 0 on OK.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        if (Selected is not { IsDefault: false } row) return;
        var index = Rows.IndexOf(row);
        Rows.Remove(row);
        if (row.Kind is not null) _removed.Add(row);
        Selected = Rows.Count > 0 ? Rows[Math.Clamp(index, 0, Rows.Count - 1)] : null;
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
        if (Validate() is { } problem)
        {
            (Error, Selected) = problem;
            return false;
        }
        Error = null;
        var editor = _map.Editor;
        var db = _map.Database;
        using (editor.Group("Room types"))
        {
            foreach (var row in _removed)
                if (row.Kind is { } k && db.RoomKinds.Contains(k.Id)) editor.RemoveRoomKind(k.Id);

            // New numbers: through numbers nothing uses first, so that two types can swap theirs.
            var moving = Rows.Where(r => r.Kind is { } k && k.Id != r.Number).ToList();
            var parked = new Dictionary<RoomKindRow, int>();
            var spare = Math.Max(db.RoomKinds.MaxId, Rows.Max(r => r.Number ?? 0)) + 1;
            foreach (var row in moving)
            {
                editor.RenumberRoomKind(row.Kind!.Id, spare);
                parked[row] = spare++;
            }
            foreach (var (row, temp) in parked) editor.RenumberRoomKind(temp, row.Number!.Value);

            foreach (var row in Rows)
            {
                var kind = row.Kind is null
                    ? editor.AddRoomKind(row.Name.Trim(), row.Number)
                    : db.RoomKinds.Get(row.Number!.Value)!;
                editor.SetProperty(kind, nameof(MapRoomKind.Name), row.Name.Trim());
                editor.SetProperty(kind, nameof(MapRoomKind.Description), row.Description);
                editor.SetProperty(kind, nameof(MapRoomKind.Color), Colour(row.ColorText));
            }
        }
        return true;
    }

    private (string, RoomKindRow)? Validate()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var numbers = new HashSet<int>();
        foreach (var row in Rows)
        {
            if (row.Name.Trim().Length == 0) return ("Every room type needs a name.", row);
            if (!names.Add(row.Name.Trim())) return ($"Two room types are called “{row.Name.Trim()}”: %roomkind sets a type by its name too.", row);
            if (row.Number is not { } n) return ($"{row.Name}: “{row.NumberText.Trim()}” is not a number.", row);
            if (row.IsDefault ? n != 0 : n < 1) return (row.IsDefault ? "Type 0 is the default type and keeps its number." : $"{row.Name}: numbers start at 1 (0 is the default type).", row);
            if (!numbers.Add(n)) return ($"Two room types have the number {n}.", row);
            if (row.ColorText.Trim().Length > 0 && !CmudColor.TryParse(row.ColorText.Trim(), out _))
                return ($"{row.Name}: unknown colour “{row.ColorText.Trim()}” (use #RRGGBB, a colour name or a number; empty: none).", row);
        }
        return null;
    }

    private static CmudColor Colour(string text) => text.Trim().Length > 0 && CmudColor.TryParse(text.Trim(), out var c) ? c : CmudColor.None;
}
