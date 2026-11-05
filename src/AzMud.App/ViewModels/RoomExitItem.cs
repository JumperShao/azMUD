using System.Globalization;
using AzMud.Mapper.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzMud.App.ViewModels;

/// <summary>
/// A link of the room on the Exits page (cMUD's link list and Link Properties): one half of a link, owned by the room.
/// Room Properties writes a change to the map as it is made (<see cref="RoomPropertiesViewModel.Commit"/>; a typed name,
/// label or door name shortly after the last keystroke). A new link (<see cref="Exit"/> null) is an unexplored stub in
/// <see cref="Direction"/>, created when it is written.
/// </summary>
public sealed partial class RoomExitItem : ViewModelBase
{
    private readonly MapDatabase _db;
    private readonly IReadOnlyList<MapExitKind> _kinds;

    /// <summary>An existing link half.</summary>
    public RoomExitItem(MapExit exit, MapDatabase db, IReadOnlyList<MapExitKind> kinds)
    {
        _db = db;
        _kinds = kinds;
        Exit = exit;
        FromId = exit.FromId;
        Direction = exit.Direction;
        ArrivalDirection = exit.ArrivalDirection;
        IsOneWay = exit.IsOneWay;
        KindId = exit.KindId;
        Command = exit.Command;
        Label = exit.Label;
        DoorName = exit.DoorName;
        DrawLink = (exit.Flags & ExitFlags.DrawLink) != 0;
        Tested = exit.Tested;
    }

    /// <summary>A new link: an unexplored stub leaving <paramref name="roomId"/> in <paramref name="direction"/>.</summary>
    public RoomExitItem(int roomId, MapDir direction, MapDatabase db, IReadOnlyList<MapExitKind> kinds)
    {
        _db = db;
        _kinds = kinds;
        FromId = roomId;
        Direction = direction;
        ArrivalDirection = MapDir.None;
        IsOneWay = true;
        Command = "";
        Label = "";
        DoorName = "";
        DrawLink = true;
    }

    /// <summary>The map's link kinds (the Kind list).</summary>
    public IReadOnlyList<MapExitKind> Kinds => _kinds;

    /// <summary>The link half, or null for a link added in the window and not written yet.</summary>
    public MapExit? Exit { get; }

    public bool IsNew => Exit is null;

    public int FromId { get; }

    /// <summary>An unexplored exit (a new link is one until it is walked).</summary>
    public bool IsStub => Exit?.IsStub ?? true;

    /// <summary>One-way and two-way apply to links between two rooms (not stubs or loops).</summary>
    public bool CanChangeWay => Exit is { IsStub: false, IsLoop: false };

    /// <summary>The destination room, or null for a stub.</summary>
    public MapRoom? Destination => Exit is { IsStub: false } x ? _db.GetRoom(x.ToId) : null;

    /// <summary>The list's To column: the destination's key ("–" for an unexplored exit).</summary>
    public string ToKeyText => Destination is { } to ? to.Id.ToString(CultureInfo.InvariantCulture) : "–";

    /// <summary>The destination's name, as the link list and the From/To lines show it.</summary>
    public string ToText
    {
        get
        {
            if (Exit is null) return "(new, unexplored)";
            if (Exit.IsStub) return "(unexplored)";
            if (Exit.IsLoop) return "(this room)";
            var to = _db.GetRoom(Exit.ToId);
            var name = to is { Name.Length: > 0 } r ? r.Name : "room " + Exit.ToId.ToString(CultureInfo.InvariantCulture);
            return to is not null && to.ZoneId != _db.GetRoom(Exit.FromId)?.ZoneId ? $"{name} · {to.Zone?.Name}" : name;
        }
    }

    /// <summary>The direction's long name, or the command of an "other" exit.</summary>
    public string DirectionText => Direction is MapDir.Other or MapDir.None ? (Command.Length > 0 ? Command : "other") : Direction.LongName();

    /// <summary>The list's Dir column (cMUD's short names).</summary>
    public string DirText => Direction == MapDir.None ? "–" : Direction.ShortName();

    /// <summary>The list's DirTo column: the side of the destination the link arrives at.</summary>
    public string DirToText => ArrivalDirection == MapDir.None ? "" : ArrivalDirection.ShortName();

    public string Summary => string.Join(" · ", new[]
    {
        IsStub ? "" : IsOneWay ? "one way" : "two way",
        IsLocked ? "locked door" : IsDoor ? "door" : "",
    }.Where(t => t.Length > 0));

    /// <summary>The direction the link leaves this room in (cMUD's From compass: how it is drawn and walked).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DirectionText), nameof(DirText))]
    public partial MapDir Direction { get; set; }

    /// <summary>The side of the destination the link arrives at (cMUD's To compass).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DirToText))]
    public partial MapDir ArrivalDirection { get; set; }

    /// <summary>cMUD's One-way: the link has no half leading back.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTwoWay), nameof(Summary))]
    public partial bool IsOneWay { get; set; }

    /// <summary>cMUD's Normal (the link's two halves).</summary>
    public bool IsTwoWay
    {
        get => !IsOneWay;
        set => IsOneWay = !value;
    }

    /// <summary>The link kind (<c>ExitKindID</c>): 0 normal, 1 door, 2 locked door in cMUD's default rows.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Kind), nameof(IsDoor), nameof(IsLocked), nameof(Summary))]
    public partial int KindId { get; set; }

    /// <summary>The link kind (the Kind list: the map's <c>ExitKindTbl</c>).</summary>
    public MapExitKind? Kind
    {
        get => _kinds.FirstOrDefault(k => k.Id == KindId);
        set
        {
            if (value is not null) KindId = value.Id;
        }
    }

    /// <summary>cMUD's Door button: the link is a door (a door kind), opened with the map's door command.</summary>
    public bool IsDoor
    {
        get => Kind is { } k ? k.IsDoor || k.IsLocked : KindId is 1 or 2;
        set
        {
            if (value == IsDoor) return;
            KindId = value ? DoorKindId(locked: false) : NormalKindId();
        }
    }

    /// <summary>cMUD's Door Locked (drawn as a locked door; it has no other function, as in cMUD).</summary>
    public bool IsLocked
    {
        get => Kind is { } k ? k.IsLocked : KindId == 2;
        set
        {
            if (value == IsLocked) return;
            KindId = value ? DoorKindId(locked: true) : DoorKindId(locked: false);
        }
    }

    private int DoorKindId(bool locked) =>
        _kinds.FirstOrDefault(k => locked ? k.IsLocked : k.IsDoor && !k.IsLocked)?.Id ?? (locked ? 2 : 1);

    private int NormalKindId() => _kinds.FirstOrDefault(k => !k.IsDoor && !k.IsLocked)?.Id ?? 0;

    /// <summary>cMUD's Name ("Other Com"): the command that crosses the link instead of its direction.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DirectionText))]
    public partial string Command { get; set; }

    /// <summary>The label drawn by a link whose line is not drawn (a "broken" link), on both halves.</summary>
    [ObservableProperty] public partial string Label { get; set; }

    /// <summary>The door name (<c>%1</c> of the open-door command); a name makes the link a door.</summary>
    [ObservableProperty] public partial string DoorName { get; set; }

    /// <summary>cMUD's Draw Link (<see cref="ExitFlags.DrawLink"/>): cleared, only a stub and the label are drawn at each end.</summary>
    [ObservableProperty] public partial bool DrawLink { get; set; }

    /// <summary>cMUD's Tested: the link was walked (untested links are drawn dashed).</summary>
    [ObservableProperty] public partial bool Tested { get; set; }

    /// <summary>True when the fields differ from the link half (not written yet).</summary>
    public bool IsChanged
    {
        get
        {
            if (Exit is not { } x) return true;
            return x.Direction != Direction || x.ArrivalDirection != ArrivalDirection || (CanChangeWay && x.IsOneWay != IsOneWay)
                   || x.KindId != KindId || x.Command != Command.Trim() || x.Label != Label || x.DoorName != DoorName.Trim()
                   || ((x.Flags & ExitFlags.DrawLink) != 0) != DrawLink || x.Tested != Tested;
        }
    }
}
