using System.Collections.ObjectModel;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A link kind in the Link Kinds dialog (a draft of its <c>ExitKindTbl</c> row).</summary>
public sealed partial class LinkKindRow : ObservableObject
{
    public LinkKindRow(MapExitKind? kind, string name, int links)
    {
        Kind = kind;
        Links = links;
        Name = name;
        if (kind is null) return;
        Description = kind.Description;
        Script = kind.Script;
        IsDoor = kind.IsDoor;
        IsLocked = kind.IsLocked;
        Style = LinkKindsViewModel.Styles.FirstOrDefault(s => s.Value == kind.Style) ?? LinkKindsViewModel.Styles[0];
        ColorText = kind.Color.ToHex() ?? "";
        InnerWidth = kind.InnerWidth;
        InnerColorText = kind.InnerColor.ToHex() ?? "";
        FillColorText = kind.FillColor.ToHex() ?? "";
        DoorColorText = kind.DoorColor.ToHex() ?? "";
    }

    /// <summary>The map's kind (null for a kind added in the dialog).</summary>
    public MapExitKind? Kind { get; }

    /// <summary>The kind's id, or "new".</summary>
    public string IdText => Kind?.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "new";

    /// <summary>How many links (halves) use the kind.</summary>
    public int Links { get; }

    public string LinksText => Links == 1 ? "1 link" : $"{Links} links";

    /// <summary>Normal Exit (kind 0) is every link's default and cannot be removed.</summary>
    public bool CanRemove => Kind?.Id != 0;

    [ObservableProperty] public partial string Name { get; set; }

    [ObservableProperty] public partial string Description { get; set; } = "";

    /// <summary>The commands sent before a walk crosses a link of this kind (<c>%1</c> the direction, <c>%2</c> the door name).</summary>
    [ObservableProperty] public partial string Script { get; set; } = "";

    [ObservableProperty] public partial bool IsDoor { get; set; }

    [ObservableProperty] public partial bool IsLocked { get; set; }

    [ObservableProperty] public partial LinkStyleChoice Style { get; set; } = LinkKindsViewModel.Styles[0];

    [ObservableProperty] public partial string ColorText { get; set; } = "";

    [ObservableProperty] public partial decimal? InnerWidth { get; set; } = 0;

    [ObservableProperty] public partial string InnerColorText { get; set; } = "";

    [ObservableProperty] public partial string FillColorText { get; set; } = "";

    [ObservableProperty] public partial string DoorColorText { get; set; } = "";

    /// <summary>The <c>Flags</c> the row stands for (the bits it does not show are kept).</summary>
    public int Flags(int current) =>
        (current & ~(MapExitKind.DoorFlag | MapExitKind.LockedFlag)) | (IsDoor || IsLocked ? MapExitKind.DoorFlag : 0) | (IsLocked ? MapExitKind.LockedFlag : 0);

    public override string ToString() => Name;
}

/// <summary>A line style of a link kind (<c>ExitKindTbl.Style</c>, read as a Delphi pen style; INFERRED).</summary>
public sealed record LinkStyleChoice(int Value, string Text)
{
    public override string ToString() => Text;
}

/// <summary>
/// Edit › Link Kinds: the map's custom exit types (<c>ExitKindTbl</c>, <c>docs/formats/cmud-map-dbm.md</c> §6): each kind's
/// name, door and locked switches, the door script walks send before crossing its links, and how its links are drawn (the
/// line style and colour, an inner line, the door marker's colours). Room Properties' Exits page and the link menu pick a
/// link's kind. cMUD 3 made custom kinds in zMapper (its help: "Custom room types can be defined using zMapper"); azMUD
/// has this dialog instead, next to Portals in the map's Edit menu. Removing a kind makes its links Normal Exit links.
/// OK applies everything as one undo step; Cancel changes nothing.
/// </summary>
public sealed partial class LinkKindsViewModel : ViewModelBase
{
    private readonly MapService _map;
    private readonly List<LinkKindRow> _removed = [];

    /// <summary>The line styles: cMUD's <c>Style</c> as azMUD draws it (<c>LinkLineStyle</c>).</summary>
    public static IReadOnlyList<LinkStyleChoice> Styles { get; } =
    [
        new(0, "Solid"), new(1, "Dashes"), new(2, "Dots"), new(3, "Dash-dot"), new(4, "Dash-dot-dot"), new(5, "Not drawn"),
    ];

    public LinkKindsViewModel(MapService map)
    {
        _map = map;
        foreach (var k in map.Database.ExitKinds.OrderBy(k => k.Id))
            Rows.Add(new LinkKindRow(k, k.Name, map.Database.LinksOfKind(k.Id)));
        Selected = Rows.FirstOrDefault();
    }

    public string Title => "Link Kinds";

    public ObservableCollection<LinkKindRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    public partial LinkKindRow? Selected { get; set; }

    public bool HasSelection => Selected is not null;

    [ObservableProperty] public partial string? Error { get; set; }

    public bool Accepted { get; private set; }

    public event Action<bool>? CloseRequested;

    /// <summary>Adds a kind (a solid line, not a door) and selects it.</summary>
    [RelayCommand]
    private void Add()
    {
        var name = "New Kind";
        for (var n = 2; Rows.Any(r => string.Equals(r.Name.Trim(), name, StringComparison.OrdinalIgnoreCase)); n++) name = $"New Kind {n}";
        var row = new LinkKindRow(null, name, 0);
        Rows.Add(row);
        Selected = row;
    }

    private bool CanRemove() => Selected is { CanRemove: true };

    /// <summary>Removes the selected kind (not Normal Exit); its links become Normal Exit links on OK.</summary>
    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        if (Selected is not { CanRemove: true } row) return;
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
        Error = null;
        foreach (var row in Rows)
        {
            if (row.Name.Trim().Length == 0)
            {
                Error = "Every link kind needs a name.";
                Selected = row;
                return false;
            }
            foreach (var (text, what) in new[] { (row.ColorText, "line"), (row.InnerColorText, "inner line"), (row.FillColorText, "door fill"), (row.DoorColorText, "door border") })
                if (text.Trim().Length > 0 && !CmudColor.TryParse(text.Trim(), out _))
                {
                    Error = $"{row.Name}: unknown {what} colour “{text.Trim()}” (use #RRGGBB, a colour name or a number; empty: the map's).";
                    Selected = row;
                    return false;
                }
        }
        var editor = _map.Editor;
        using (editor.Group("Link kinds"))
        {
            foreach (var row in _removed)
                if (row.Kind is { } k && _map.Database.ExitKinds.Contains(k.Id)) editor.RemoveExitKind(k.Id);
            foreach (var row in Rows)
            {
                var kind = row.Kind ?? editor.AddExitKind(row.Name.Trim());
                void Set(string property, object value) => editor.SetProperty(kind, property, value);
                Set(nameof(MapExitKind.Name), row.Name.Trim());
                Set(nameof(MapExitKind.Description), row.Description);
                Set(nameof(MapExitKind.Script), row.Script.Trim());
                Set(nameof(MapExitKind.Flags), row.Flags(kind.Flags));
                Set(nameof(MapExitKind.Style), row.Style.Value);
                Set(nameof(MapExitKind.Color), Colour(row.ColorText));
                Set(nameof(MapExitKind.InnerWidth), (int)Math.Clamp(row.InnerWidth ?? 0, 0, 100));
                Set(nameof(MapExitKind.InnerColor), Colour(row.InnerColorText));
                Set(nameof(MapExitKind.FillColor), Colour(row.FillColorText));
                Set(nameof(MapExitKind.DoorColor), Colour(row.DoorColorText));
            }
        }
        return true;
    }

    private static CmudColor Colour(string text) => text.Trim().Length > 0 && CmudColor.TryParse(text.Trim(), out var c) ? c : CmudColor.None;
}
