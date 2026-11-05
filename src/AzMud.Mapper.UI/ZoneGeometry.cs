using AzMud.Mapper.Model;
using Avalonia;
using Avalonia.Media;

namespace AzMud.Mapper.UI;

/// <summary>Kind of per-room marker drawn inside or next to the room box.</summary>
[Flags]
public enum RoomMarkers
{
    None = 0,
    /// <summary>An exit up (triangle in the top half).</summary>
    Up = 1,
    /// <summary>An exit down (triangle in the bottom half).</summary>
    Down = 2,
    /// <summary>A non-standard ("Other") exit: small solid circle at the lower right (cMUD).</summary>
    Other = 4,
    /// <summary>Do-Not-Enter room.</summary>
    DoNotEnter = 8,
    /// <summary>An unexplored up/down stub.</summary>
    UpStub = 16,
    DownStub = 32,
}

/// <summary>A room as drawn: box in map units plus markers.</summary>
public sealed class RoomVisual
{
    public required MapRoom Room { get; init; }
    public required Rect Bounds { get; init; }
    public required Color Fill { get; init; }
    public RoomMarkers Markers { get; set; }
    /// <summary>Label text and side (<see cref="MapRoom.LabelDir"/>), or null.</summary>
    public string? Label { get; init; }
    public MapDir LabelDir { get; init; } = MapDir.None;
    public MapStyle? LabelStyle { get; init; }
    // Most rooms have no loops or "other" links: the lists are only created for those that do (a large zone has
    // thousands of rooms, and its geometry is rebuilt when one of them is edited).
    private List<MapDir>? _loops;
    private List<(MapDir Side, MapExit Exit)>? _otherSides;
    private List<MapExit>? _otherExits;

    /// <summary>Sides on which a self-loop is drawn as a small circle.</summary>
    public IReadOnlyList<MapDir> Loops => (IReadOnlyList<MapDir>?)_loops ?? [];

    /// <summary>
    /// cMUD's "other" links with a side: an exit with a direction and a command of its own (north = "enter underbrush"),
    /// drawn as a circle on that side of the room instead of a line.
    /// </summary>
    public IReadOnlyList<(MapDir Side, MapExit Exit)> OtherSides => (IReadOnlyList<(MapDir, MapExit)>?)_otherSides ?? [];

    /// <summary>The "other" links without a direction (the dot at the lower right).</summary>
    public IReadOnlyList<MapExit> OtherExits => (IReadOnlyList<MapExit>?)_otherExits ?? [];

    internal void AddLoop(MapDir side) => (_loops ??= new List<MapDir>(1)).Add(side);

    internal void AddOtherSide(MapDir side, MapExit exit) => (_otherSides ??= new List<(MapDir, MapExit)>(1)).Add((side, exit));

    internal void AddOtherExit(MapExit exit) => (_otherExits ??= new List<MapExit>(1)).Add(exit);
}

/// <summary>
/// The line style of a link kind (<c>ExitKindTbl.Style</c>). INFERRED to be Delphi's <c>TPenStyle</c> (cMUD is written in
/// Delphi; every sample map has 0): 0 solid, 1 dashes, 2 dots, 3 dash-dot, 4 dash-dot-dot, 5 clear (not drawn). Other
/// values draw solid.
/// </summary>
public enum LinkLineStyle
{
    Solid = 0,
    Dash = 1,
    Dot = 2,
    DashDot = 3,
    DashDotDot = 4,
    Clear = 5,
}

/// <summary>A link (both halves of a pair) or a stub, in map units.</summary>
public sealed class LinkVisual
{
    public required MapExit Exit { get; init; }
    public required Point[] Points { get; init; }
    public required Rect Bounds { get; init; }

    /// <summary>The link kind's colour (<c>ExitKindTbl.Color</c>), or null for the map's line colour.</summary>
    public Color? Color { get; init; }

    /// <summary>The link kind's line style (<c>ExitKindTbl.Style</c>).</summary>
    public LinkLineStyle Style { get; init; }

    /// <summary>
    /// The link kind's inner line (<c>ExitKindTbl.InnerWidth</c>, pixels at 100%; 0 = none), drawn along the middle of a
    /// wider line in <see cref="InnerColor"/>: a double line, such as a road (INFERRED from the column names).
    /// </summary>
    public int InnerWidth { get; init; }

    /// <summary>The inner line's colour (<c>ExitKindTbl.InnerColor</c>), or null for the map's background.</summary>
    public Color? InnerColor { get; init; }
    /// <summary>Arrowhead at the last point (one-way link).</summary>
    public bool OneWay { get; init; }
    /// <summary>Drawn dashed when untested links are shown (cMUD ShowTested).</summary>
    public bool Untested { get; init; }
    /// <summary>A stub (broken link, zone link, link to another level, or unexplored exit).</summary>
    public bool IsStub { get; init; }
    /// <summary>Text drawn at the stub end (Link Label, or destination zone name for zone links).</summary>
    public string? Label { get; init; }
    /// <summary>Destination zone for zone links (double-click opens it).</summary>
    public int? TargetZoneId { get; init; }
    private List<(Point At, Color Fill, bool Locked, Color? Border)>? _doors;

    /// <summary>Door markers: position, fill (<c>ExitKindTbl.FillColor</c>) and border (<c>DoorColor</c>; null = the line colour).</summary>
    public IReadOnlyList<(Point At, Color Fill, bool Locked, Color? Border)> Doors =>
        (IReadOnlyList<(Point, Color, bool, Color?)>?)_doors ?? [];

    internal void AddDoor(Point at, Color fill, bool locked, Color? border) =>
        (_doors ??= new List<(Point, Color, bool, Color?)>(1)).Add((at, fill, locked, border));
}

/// <summary>A DrawTbl label.</summary>
public sealed class LabelVisual
{
    public required MapLabel Label { get; init; }
    public required Point Position { get; init; }
    public MapStyle? Style { get; init; }
}

/// <summary>Everything drawn on one level of a zone, precomputed in map units.</summary>
public sealed class LevelGeometry
{
    public int Level { get; init; }
    public List<RoomVisual> Rooms { get; } = new();
    public List<LinkVisual> Links { get; } = new();
    public List<LabelVisual> Labels { get; } = new();
    public Rect Bounds { get; set; }
}

/// <summary>
/// Precomputed drawing geometry of one zone (all levels), built from the map the way cMUD draws it: rooms as boxes at
/// their centre coordinates, compass links from room edge to room edge (with MetaTbl bends), up/down/other markers,
/// stubs for unexplored, broken, cross-level and zone links, one-way arrows and door markers.
/// </summary>
public sealed class ZoneGeometry
{
    /// <summary>
    /// A stub's length as a share of the gap between two adjacent rooms' edges: under half, so the stubs of two
    /// neighbouring rooms that face each other never meet and read as a link unless the rooms are actually linked.
    /// </summary>
    public const double StubShare = 0.4;

    private readonly Dictionary<int, LevelGeometry> _levels = new();
    private readonly Dictionary<int, RoomVisual> _byRoom = new();

    private ZoneGeometry(MapZone? zone, int zoneId, long revision)
    {
        Zone = zone;
        ZoneId = zoneId;
        Revision = revision;
        // Rooms sit SpacingX/SpacingY apart, so the gap between neighbours' edges is the spacing less the room size.
        var roomW = zone?.RoomWidth ?? MapZone.DefaultRoomSize;
        var roomH = zone?.RoomHeight ?? MapZone.DefaultRoomSize;
        StubX = StubShare * ((zone?.SpacingX ?? roomW * 2) - roomW);
        StubY = StubShare * ((zone?.SpacingY ?? roomH * 2) - roomH);
    }

    /// <summary>Horizontal and vertical reach of this zone's stubs in map units (diagonal stubs use both).</summary>
    public double StubX { get; }
    public double StubY { get; }

    public MapZone? Zone { get; }
    public int ZoneId { get; }

    /// <summary>
    /// The zone's draw revision (<see cref="MapDatabase.ZoneRevision"/>) this geometry was built from: it stays current
    /// while that is unchanged, whatever else changes in the map.
    /// </summary>
    public long Revision { get; }

    /// <summary>Levels that contain rooms or labels, ascending.</summary>
    public IReadOnlyList<int> Levels => _levels.Keys.Order().ToList();

    public LevelGeometry? GetLevel(int z) => _levels.GetValueOrDefault(z);

    public RoomVisual? GetRoom(int roomId) => _byRoom.GetValueOrDefault(roomId);

    /// <summary>Bounds of all levels.</summary>
    public Rect Bounds { get; private set; }

    /// <summary>Builds the geometry for a zone.</summary>
    public static ZoneGeometry Build(MapDatabase db, int zoneId, MapRenderSettings settings)
    {
        var zone = db.Zones.Get(zoneId);
        var g = new ZoneGeometry(zone, zoneId, db.ZoneRevision(zoneId));
        var roomW = zone?.RoomWidth ?? MapZone.DefaultRoomSize;
        var roomH = zone?.RoomHeight ?? MapZone.DefaultRoomSize;
        var defaultStyle = db.Styles.Get(0);

        // Rooms (stacked rooms at the same spot are drawn slightly offset, like cMUD).
        var stacks = new Dictionary<(int, int, int), int>();
        foreach (var room in db.RoomsInZone(zoneId).OrderBy(r => r.Id))
        {
            var key = (room.X, room.Y, room.Z);
            stacks.TryGetValue(key, out var depth);
            stacks[key] = depth + 1;
            var w = room.Width > 0 ? room.Width : roomW;
            var h = room.Height > 0 ? room.Height : roomH;
            var offset = depth * 16.0;
            var rect = new Rect(room.X - w / 2.0 + offset, room.Y - h / 2.0 + offset, w, h);
            var kind = db.RoomKinds.Get(room.KindId);
            // Color rooms without Real vNum (ColorvNum): the rooms whose number the MUD has not given yet stand out,
            // whatever their own colour.
            var fill = settings.ColorRoomsWithoutRealVnum && (room.Flags & RoomFlags.RealVnum) == 0 ? settings.RealVnumColor
                : !room.Color.IsNone ? MapRenderSettings.ToColor(room.Color)
                : kind is not null && !kind.Color.IsNone ? MapRenderSettings.ToColor(kind.Color)
                : settings.RoomColor;
            string? label = null;
            if (room.LabelDir != MapDir.None)
                label = settings.UseRoomName || room.ShortName.Length == 0 ? room.Name : room.ShortName;
            var visual = new RoomVisual
            {
                Room = room, Bounds = rect, Fill = fill, Label = label, LabelDir = room.LabelDir,
                LabelStyle = db.Styles.Get(room.StyleId) ?? defaultStyle,
                Markers = room.DoNotEnter ? RoomMarkers.DoNotEnter : RoomMarkers.None,
            };
            g._byRoom[room.Id] = visual;
            g.Level(room.Z).Rooms.Add(visual);
        }

        // Links.
        foreach (var visual in g._byRoom.Values)
        {
            var room = visual.Room;
            foreach (var exit in db.ExitsFrom(room.Id)) g.AddExit(db, visual, exit);
        }

        // Labels.
        foreach (var label in db.LabelsInZone(zoneId))
        {
            g.Level(label.Z).Labels.Add(new LabelVisual
            {
                Label = label, Position = new Point(label.X, label.Y), Style = db.Styles.Get(label.StyleId) ?? defaultStyle,
            });
        }

        foreach (var level in g._levels.Values)
        {
            Rect? b = null;
            foreach (var r in level.Rooms) b = b is null ? r.Bounds : b.Value.Union(r.Bounds);
            foreach (var l in level.Links) b = b is null ? l.Bounds : b.Value.Union(l.Bounds);
            foreach (var l in level.Labels) b = b is null ? new Rect(l.Position, new Size(Math.Max(1, l.Label.Width), Math.Max(1, l.Label.Height))) : b.Value.Union(new Rect(l.Position, new Size(Math.Max(1, l.Label.Width), Math.Max(1, l.Label.Height))));
            level.Bounds = b ?? default;
        }
        Rect? all = null;
        foreach (var level in g._levels.Values)
            if (level.Rooms.Count > 0) all = all is null ? level.Bounds : all.Value.Union(level.Bounds);
        g.Bounds = all ?? default;
        return g;
    }

    private LevelGeometry Level(int z)
    {
        if (!_levels.TryGetValue(z, out var level)) _levels[z] = level = new LevelGeometry { Level = z };
        return level;
    }

    private void AddExit(MapDatabase db, RoomVisual from, MapExit exit)
    {
        var dir = exit.Direction;
        if (exit.IsOther || dir == MapDir.Other)
        {
            // cMUD: an Other link is drawn as a small solid circle at the lower right of the room.
            if (dir == MapDir.Other || dir == MapDir.None)
            {
                from.Markers |= RoomMarkers.Other;
                from.AddOtherExit(exit);
                return;
            }
        }
        if (dir == MapDir.None) return;
        // A side with a command of its own that is not a direction: cMUD draws a circle on that side, no line.
        if (dir.IsCompass() && !exit.IsStub && !exit.IsLoop && exit.Command.Trim() is { Length: > 0 } command &&
            !MapDirs.TryParse(command, out _))
        {
            from.AddOtherSide(dir, exit);
            return;
        }

        var stub = exit.IsStub;
        if (dir == MapDir.Up)
        {
            from.Markers |= stub ? RoomMarkers.UpStub : RoomMarkers.Up;
            return;
        }
        if (dir == MapDir.Down)
        {
            from.Markers |= stub ? RoomMarkers.DownStub : RoomMarkers.Down;
            return;
        }

        var start = Edge(from.Bounds, dir);
        var kind = exit.Kind;
        Color? lineColor = kind is not null && !kind.Color.IsNone ? MapRenderSettings.ToColor(kind.Color) : null;
        var style = StyleOf(kind);
        var innerWidth = kind is { InnerWidth: > 0 } ? Math.Min(kind.InnerWidth, 20) : 0;
        Color? innerColor = kind is not null && !kind.InnerColor.IsNone ? MapRenderSettings.ToColor(kind.InnerColor) : null;

        if (exit.IsLoop)
        {
            from.AddLoop(dir);
            return;
        }

        var target = stub ? null : _byRoom.GetValueOrDefault(exit.ToId);
        var targetRoom = stub ? null : db.GetRoom(exit.ToId);
        var drawLink = (exit.Flags & ExitFlags.DrawLink) != 0 && (exit.Flags & ExitFlags.ZoneStub) == 0;
        var sameLevel = target is not null && target.Room.Z == from.Room.Z;

        if (stub || target is null || !sameLevel || !drawLink)
        {
            var (ux, uy) = Unit(dir);
            var end = new Point(start.X + ux * StubX, start.Y + uy * StubY);
            string? label = exit.Label.Length > 0 ? exit.Label : null;
            int? targetZone = null;
            if (targetRoom is not null && targetRoom.ZoneId != from.Room.ZoneId)
            {
                targetZone = targetRoom.ZoneId;
                label ??= db.Zones.Get(targetRoom.ZoneId)?.Name;
            }
            var visual = new LinkVisual
            {
                Exit = exit, Points = [start, end], Bounds = BoundsOf([start, end]), Color = lineColor, IsStub = true,
                Style = style, InnerWidth = innerWidth, InnerColor = innerColor,
                // Solid: a stub is too short for the untested dashes (their last dash showed as a speck past its end).
                Untested = false, Label = label, TargetZoneId = targetZone,
                OneWay = false,
            };
            AddDoor(visual, exit, start, end);
            Level(from.Room.Z).Links.Add(visual);
            return;
        }

        // A full link between two drawn rooms on this level. Pairs are drawn once (by the lower exit id).
        var reverse = exit.Reverse;
        if (reverse is not null && reverse.Id < exit.Id && IsDrawnAsLine(reverse, db)) return;

        var arrival = exit.ArrivalDirection.IsCompass() ? exit.ArrivalDirection
            : reverse is not null && reverse.Direction.IsCompass() ? reverse.Direction
            : dir.Reverse();
        var endPoint = Edge(target!.Bounds, arrival);
        // Bends are stored once for the pair (MetaTbl); MapExit.Bends orders them from this end. The editor relies on
        // Points[1..^1] being exactly exit.Bends.
        var bends = exit.Bends;
        var points = new Point[bends.Count + 2];
        points[0] = start;
        for (var i = 0; i < bends.Count; i++) points[i + 1] = new Point(bends[i].X, bends[i].Y);
        points[^1] = endPoint;
        var link = new LinkVisual
        {
            Exit = exit, Points = points, Bounds = BoundsOf(points), Color = lineColor,
            Style = style, InnerWidth = innerWidth, InnerColor = innerColor,
            OneWay = reverse is null, Untested = !exit.Tested && (reverse?.Tested ?? false) == false,
        };
        var bothDoors = exit.Kind is { IsDoor: true } && reverse?.Kind is { IsDoor: true };
        if (bothDoors)
        {
            // A two-sided door: one marker in the middle of the link.
            var mid = Midpoint(points);
            var doorKind = exit.Kind!.IsLocked || !reverse!.Kind!.IsLocked ? exit.Kind : reverse.Kind!;
            link.AddDoor(mid, DoorFill(doorKind), doorKind.IsLocked, DoorBorder(doorKind));
        }
        else
        {
            AddDoor(link, exit, points[0], points[1]);
            if (reverse is not null) AddDoor(link, reverse, points[^1], points[^2]);
        }
        Level(from.Room.Z).Links.Add(link);
    }

    private bool IsDrawnAsLine(MapExit reverse, MapDatabase db)
    {
        if (reverse.IsStub || !reverse.Direction.IsCompass() || reverse.IsLoop || reverse.IsOther) return false;
        if ((reverse.Flags & ExitFlags.DrawLink) == 0 || (reverse.Flags & ExitFlags.ZoneStub) != 0) return false;
        var from = _byRoom.GetValueOrDefault(reverse.FromId);
        var to = _byRoom.GetValueOrDefault(reverse.ToId);
        return from is not null && to is not null && from.Room.Z == to.Room.Z;
    }

    private static void AddDoor(LinkVisual link, MapExit exit, Point from, Point towards)
    {
        var kind = exit.Kind;
        if (kind is not { IsDoor: true }) return;
        // The door marker sits on the owning end of the link, a little away from the room edge.
        var d = Distance(from, towards);
        var t = d <= 0 ? 0 : Math.Min(0.5, 30 / d);
        var at = new Point(from.X + (towards.X - from.X) * t, from.Y + (towards.Y - from.Y) * t);
        link.AddDoor(at, DoorFill(kind), kind.IsLocked, DoorBorder(kind));
    }

    private static Color DoorFill(MapExitKind kind) =>
        !kind.FillColor.IsNone ? MapRenderSettings.ToColor(kind.FillColor) : (kind.IsLocked ? Colors.Black : Colors.White);

    /// <summary>The door marker's border: the kind's <c>DoorColor</c> (INFERRED from the name), or null for the line colour.</summary>
    private static Color? DoorBorder(MapExitKind kind) => kind.DoorColor.IsNone ? null : MapRenderSettings.ToColor(kind.DoorColor);

    /// <summary>A link kind's line style (<see cref="LinkLineStyle"/>; unknown values are solid).</summary>
    public static LinkLineStyle StyleOf(MapExitKind? kind) =>
        kind is { Style: >= (int)LinkLineStyle.Solid and <= (int)LinkLineStyle.Clear } ? (LinkLineStyle)kind.Style : LinkLineStyle.Solid;

    private static Point Midpoint(IReadOnlyList<Point> points)
    {
        var total = 0.0;
        for (var i = 0; i + 1 < points.Count; i++) total += Distance(points[i], points[i + 1]);
        var half = total / 2;
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var d = Distance(points[i], points[i + 1]);
            if (half <= d && d > 0)
            {
                var t = half / d;
                return new Point(points[i].X + (points[i + 1].X - points[i].X) * t, points[i].Y + (points[i + 1].Y - points[i].Y) * t);
            }
            half -= d;
        }
        return points[0];
    }

    /// <summary>Point on the edge (or corner, for diagonals) of a room box in a compass direction.</summary>
    public static Point Edge(Rect r, MapDir dir)
    {
        var (ux, uy) = Unit(dir);
        return new Point(r.Center.X + ux * r.Width / 2, r.Center.Y + uy * r.Height / 2);
    }

    private static (int X, int Y) Unit(MapDir dir)
    {
        var (dx, dy, _) = dir.Delta();
        return (dx, dy);
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static Rect BoundsOf(IReadOnlyList<Point> points)
    {
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        foreach (var p in points)
        {
            x0 = Math.Min(x0, p.X);
            y0 = Math.Min(y0, p.Y);
            x1 = Math.Max(x1, p.X);
            y1 = Math.Max(y1, p.Y);
        }
        return new Rect(x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0));
    }
}
