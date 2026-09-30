using System.Globalization;
using AMud.Mapper.Model;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace AMud.Mapper.UI;

/// <summary>What to draw: a level of a zone at a given scale and centre, plus highlights.</summary>
public sealed class MapRenderState
{
    public required ZoneGeometry Geometry { get; init; }
    public int Level { get; init; }

    /// <summary>Pixels per map unit.</summary>
    public double Scale { get; init; } = 0.1;

    /// <summary>Map coordinates shown at the centre of the viewport.</summary>
    public Point Center { get; init; }

    public int CurrentRoomId { get; init; } = -1;
    public IReadOnlyCollection<int> SelectedRoomIds { get; init; } = [];
    public int HoverRoomId { get; init; } = -1;

    /// <summary>Rooms of a speedwalk path to highlight (cMUD ShowPath).</summary>
    public IReadOnlyCollection<int> PathRoomIds { get; init; } = [];

    public required MapRenderSettings Settings { get; init; }

    /// <summary>Edit mode: the grid is always drawn (rooms snap to it).</summary>
    public bool EditMode { get; init; }

    public IReadOnlyCollection<int> SelectedExitIds { get; init; } = [];
    public IReadOnlyCollection<int> SelectedLabelIds { get; init; } = [];

    /// <summary>A drag in progress (moved rooms, a link being drawn, a selection box).</summary>
    public MapInteraction? Interaction { get; init; }
}

/// <summary>
/// Draws a <see cref="ZoneGeometry"/> level onto an Avalonia <see cref="DrawingContext"/>. Only items intersecting the
/// viewport are drawn. Used by <see cref="MapView"/> and <see cref="MapImageExporter"/>.
/// </summary>
public sealed class MapRenderer
{
    private readonly Dictionary<(string, string, double, int, uint), FormattedText> _textCache = new();
    private readonly Dictionary<uint, IBrush> _brushes = new();

    /// <summary>Converts map coordinates to viewport pixels.</summary>
    public static Point ToScreen(Point map, MapRenderState s, Size viewport) =>
        new((map.X - s.Center.X) * s.Scale + viewport.Width / 2, (map.Y - s.Center.Y) * s.Scale + viewport.Height / 2);

    /// <summary>Converts viewport pixels to map coordinates.</summary>
    public static Point ToMap(Point screen, MapRenderState s, Size viewport) =>
        new((screen.X - viewport.Width / 2) / s.Scale + s.Center.X, (screen.Y - viewport.Height / 2) / s.Scale + s.Center.Y);

    /// <summary>Renders the state into a viewport of the given size.</summary>
    public void Render(DrawingContext ctx, MapRenderState s, Size viewport)
    {
        var zone = s.Geometry.Zone;
        var settings = s.Settings.ForZone(zone);
        var bg = zone is not null && !zone.Color.IsNone ? MapRenderSettings.ToColor(zone.Color) : settings.Background;
        ctx.FillRectangle(Brush(bg), new Rect(viewport));

        var visible = new Rect(ToMap(new Point(0, 0), s, viewport), ToMap(new Point(viewport.Width, viewport.Height), s, viewport));
        var margin = 200 / Math.Max(s.Scale, 0.0001) * 0.1;
        var cull = visible.Inflate(Math.Max(margin, 240));

        if (settings.ShowGrid || s.EditMode) DrawGrid(ctx, s, viewport, visible, zone, settings);

        // Shadows of adjacent levels (cMUD FillBelow / FillAbove).
        if (settings.FillBelow && s.Geometry.GetLevel(s.Level - 1) is { } below) DrawShadow(ctx, s, viewport, below, cull, settings.BelowColor);
        if (settings.FillAbove && s.Geometry.GetLevel(s.Level + 1) is { } above) DrawShadow(ctx, s, viewport, above, cull, settings.AboveColor);

        var level = s.Geometry.GetLevel(s.Level);
        if (level is null) return;

        var linePx = Math.Clamp(s.Scale * 10, 1, 2.5);
        var defaultLinePen = new Pen(Brush(settings.LineColor), linePx);
        var dashedPen = new Pen(Brush(settings.LineColor), linePx) { DashStyle = new DashStyle([3, 3], 0) };
        var pathSet = s.PathRoomIds.Count > 0 ? s.PathRoomIds as ISet<int> ?? s.PathRoomIds.ToHashSet() : null;

        // Links first, rooms on top. Link labels that would overlap an earlier one are skipped (zone edges of
        // continuous maps otherwise print the neighbour zone's name on every room).
        var labelRects = new List<Rect>();
        foreach (var link in level.Links)
        {
            if (!link.Bounds.Intersects(cull)) continue;
            var pen = link.Untested && settings.ShowTested ? dashedPen
                : link.Color is { } c ? new Pen(Brush(c), linePx) : defaultLinePen;
            if (pathSet is not null && pathSet.Contains(link.Exit.FromId) && pathSet.Contains(link.Exit.ToId))
                pen = new Pen(Brush(settings.PathColor), linePx * 2);
            var pts = link.Points;
            if (s.SelectedExitIds.Count > 0 && (s.SelectedExitIds.Contains(link.Exit.Id) || link.Exit.ReverseId >= 0 && s.SelectedExitIds.Contains(link.Exit.ReverseId)))
                pen = new Pen(Brush(settings.SelectColor), linePx * 2.5);
            for (var i = 0; i + 1 < pts.Length; i++)
                ctx.DrawLine(pen, ToScreen(pts[i], s, viewport), ToScreen(pts[i + 1], s, viewport));
            if (link.OneWay && pts.Length >= 2) DrawArrow(ctx, pen, ToScreen(pts[^2], s, viewport), ToScreen(pts[^1], s, viewport), s.Scale);
            foreach (var (at, fill, _) in link.Doors) DrawDoor(ctx, defaultLinePen, ToScreen(at, s, viewport), fill, s.Scale);
            if (link.Label is { Length: > 0 } label && (link.TargetZoneId is null || settings.ShowZoneLinkLabels))
            {
                var end = ToScreen(pts[^1], s, viewport);
                var text = Text(label, settings.FontFamily, FontSizePx(settings.FontSize * 0.85, s), FontStyle.Normal, FontWeight.Normal, settings.TextColor);
                var dir = link.Exit.Direction.Delta();
                var pos = new Point(end.X + (dir.Dx < 0 ? -text.Width - 2 : dir.Dx > 0 ? 2 : -text.Width / 2),
                                    end.Y + (dir.Dy < 0 ? -text.Height : dir.Dy > 0 ? 0 : -text.Height / 2));
                var rect = new Rect(pos, new Size(text.Width, text.Height));
                if (labelRects.Any(r => r.Intersects(rect))) continue;
                labelRects.Add(rect);
                ctx.DrawText(text, pos);
            }
        }

        var borderPen = new Pen(Brush(settings.RoomBorderColor), Math.Clamp(s.Scale * 8, 0.75, 2));
        var currentPen = new Pen(Brush(settings.CurrentRoomColor), Math.Clamp(s.Scale * 30, 2, 5));
        var selectPen = new Pen(Brush(settings.SelectColor), Math.Clamp(s.Scale * 20, 1.5, 4));
        var hoverPen = new Pen(Brush(Color.FromArgb(160, settings.SelectColor.R, settings.SelectColor.G, settings.SelectColor.B)), 1);
        RoomVisual? current = null;
        foreach (var room in level.Rooms)
        {
            if (!room.Bounds.Intersects(cull)) continue;
            var r = ToScreen(room.Bounds, s, viewport);
            ctx.DrawRectangle(Brush(room.Fill), borderPen, r);
            if (pathSet is not null && pathSet.Contains(room.Room.Id))
                ctx.DrawRectangle(null, new Pen(Brush(settings.PathColor), 2), r.Inflate(1));
            DrawMarkers(ctx, room, r, s, settings);
            foreach (var loop in room.Loops) DrawLoop(ctx, defaultLinePen, r, loop);
            if (room.Label is { Length: > 0 }) DrawRoomLabel(ctx, room, r, s, settings);
            if (settings.ShowRoomNumbers && r.Width > 18)
            {
                var num = Text(room.Room.Vnum.ToString(CultureInfo.InvariantCulture), settings.FontFamily, Math.Max(6, r.Height * 0.35), FontStyle.Normal, FontWeight.Normal, settings.TextColor);
                ctx.DrawText(num, new Point(r.Center.X - num.Width / 2, r.Center.Y - num.Height / 2));
            }
            if (s.SelectedRoomIds.Contains(room.Room.Id)) ctx.DrawRectangle(null, selectPen, r.Inflate(1));
            else if (room.Room.Id == s.HoverRoomId) ctx.DrawRectangle(null, hoverPen, r.Inflate(1.5));
            if (room.Room.Id == s.CurrentRoomId) current = room;
        }

        foreach (var label in level.Labels)
        {
            var p = ToScreen(label.Position, s, viewport);
            if (p.X > viewport.Width + 50 || p.Y > viewport.Height + 50) continue;
            var st = label.Style;
            var color = st is not null && !st.Color.IsNone ? MapRenderSettings.ToColor(st.Color) : settings.TextColor;
            var family = st is not null && st.FontName.Length > 0 ? st.FontName + ", " + settings.FontFamily : settings.FontFamily;
            var text = Text(label.Label.Text, family, FontSizePx(st?.FontSize > 0 ? st.FontSize : settings.FontSize, s),
                st?.IsItalic == true ? FontStyle.Italic : FontStyle.Normal, st?.IsBold == true ? FontWeight.Bold : FontWeight.Normal, color);
            if (p.X + text.Width < -50 || p.Y + text.Height < -50) continue;
            if (st is not null && !st.Color2.IsNone)
                ctx.FillRectangle(Brush(MapRenderSettings.ToColor(st.Color2)), new Rect(p, new Size(text.Width, text.Height)));
            ctx.DrawText(text, p);
            if (s.SelectedLabelIds.Contains(label.Label.Id))
                ctx.DrawRectangle(null, selectPen, new Rect(p, new Size(text.Width, text.Height)).Inflate(2));
        }

        if (s.Interaction is { } interaction) DrawInteraction(ctx, s, viewport, level, interaction, settings);

        // Location marker last so it is never hidden.
        if (current is not null)
        {
            var r = ToScreen(current.Bounds, s, viewport);
            ctx.DrawRectangle(null, currentPen, r.Inflate(currentPen.Thickness / 2 + 1));
            var dot = Math.Max(3, Math.Min(r.Width, r.Height) * 0.28);
            ctx.DrawEllipse(Brush(settings.CurrentRoomColor), null, r.Center, dot, dot);
        }
    }

    /// <summary>Drag previews: moved rooms and labels as outlines at their new place, a link being drawn, a selection box.</summary>
    private void DrawInteraction(DrawingContext ctx, MapRenderState s, Size viewport, LevelGeometry level, MapInteraction i, MapRenderSettings settings)
    {
        var select = settings.SelectColor;
        var ghostPen = new Pen(Brush(select), 1.5) { DashStyle = new DashStyle([3, 2], 0) };
        var ghostFill = Brush(Color.FromArgb(70, select.R, select.G, select.B));
        if (i.DraggedRoomIds.Count > 0)
        {
            var ids = i.DraggedRoomIds as ISet<int> ?? i.DraggedRoomIds.ToHashSet();
            foreach (var room in level.Rooms)
            {
                if (!ids.Contains(room.Room.Id)) continue;
                var moved = new Rect(room.Bounds.X + i.DragOffset.X, room.Bounds.Y + i.DragOffset.Y, room.Bounds.Width, room.Bounds.Height);
                ctx.DrawRectangle(ghostFill, ghostPen, ToScreen(moved, s, viewport));
            }
        }
        if (i.DraggedLabelIds.Count > 0)
        {
            foreach (var label in level.Labels)
            {
                if (!i.DraggedLabelIds.Contains(label.Label.Id)) continue;
                var p = ToScreen(new Point(label.Position.X + i.DragOffset.X, label.Position.Y + i.DragOffset.Y), s, viewport);
                var text = Text(label.Label.Text, settings.FontFamily, FontSizePx(label.Style?.FontSize > 0 ? label.Style.FontSize : settings.FontSize, s),
                    FontStyle.Normal, FontWeight.Normal, select);
                ctx.DrawText(text, p);
            }
        }
        if (i.LinkPreview is { } link)
        {
            var pen = new Pen(Brush(select), 2) { DashStyle = new DashStyle([4, 3], 0) };
            ctx.DrawLine(pen, ToScreen(link.From, s, viewport), ToScreen(link.To, s, viewport));
        }
        if (i.SelectionBox is { } box)
        {
            var r = new Rect(ToScreen(box.TopLeft, s, viewport), ToScreen(box.BottomRight, s, viewport)).Normalize();
            ctx.DrawRectangle(Brush(Color.FromArgb(40, select.R, select.G, select.B)), new Pen(Brush(select), 1), r);
        }
    }

    private static Rect ToScreen(Rect map, MapRenderState s, Size viewport)
    {
        var tl = ToScreen(map.TopLeft, s, viewport);
        return new Rect(tl.X, tl.Y, Math.Max(2, map.Width * s.Scale), Math.Max(2, map.Height * s.Scale));
    }

    private double FontSizePx(double points, MapRenderState s) =>
        Math.Max(1, points * 96.0 / 72.0 * s.Scale / s.Settings.ReferenceScale);

    private void DrawGrid(DrawingContext ctx, MapRenderState s, Size viewport, Rect visible, MapZone? zone, MapRenderSettings settings)
    {
        double incX = zone?.GridXInc > 0 ? zone.GridXInc : 120, incY = zone?.GridYInc > 0 ? zone.GridYInc : 120;
        double offX = (zone?.GridXOff ?? 0) + incX / 2, offY = (zone?.GridYOff ?? 0) + incY / 2;
        if (incX * s.Scale < 4) incX *= Math.Ceiling(4 / (incX * s.Scale));
        if (incY * s.Scale < 4) incY *= Math.Ceiling(4 / (incY * s.Scale));
        var gridColor = zone is not null && !zone.GridColor.IsNone && zone.GridColor.Value != 0
            ? MapRenderSettings.ToColor(zone.GridColor)
            : settings.GridColor;
        var pen = new Pen(Brush(gridColor), s.EditMode ? 1 : 0.5);
        for (var x = Math.Floor((visible.Left - offX) / incX) * incX + offX; x <= visible.Right; x += incX)
        {
            var sx = ToScreen(new Point(x, 0), s, viewport).X;
            ctx.DrawLine(pen, new Point(sx, 0), new Point(sx, viewport.Height));
        }
        for (var y = Math.Floor((visible.Top - offY) / incY) * incY + offY; y <= visible.Bottom; y += incY)
        {
            var sy = ToScreen(new Point(0, y), s, viewport).Y;
            ctx.DrawLine(pen, new Point(0, sy), new Point(viewport.Width, sy));
        }
    }

    private void DrawShadow(DrawingContext ctx, MapRenderState s, Size viewport, LevelGeometry level, Rect cull, Color color)
    {
        var brush = Brush(Color.FromArgb(110, color.R, color.G, color.B));
        foreach (var room in level.Rooms)
            if (room.Bounds.Intersects(cull)) ctx.FillRectangle(brush, ToScreen(room.Bounds, s, viewport));
    }

    private void DrawMarkers(DrawingContext ctx, RoomVisual room, Rect r, MapRenderState s, MapRenderSettings settings)
    {
        var m = room.Markers;
        if (m == RoomMarkers.None) return;
        var ink = Brush(settings.LineColor);
        var size = Math.Max(2.5, Math.Min(r.Width, r.Height) * 0.22);
        var cx = r.Center.X;
        if ((m & (RoomMarkers.Up | RoomMarkers.UpStub)) != 0)
        {
            var top = r.Top + r.Height * 0.12;
            var tri = Triangle(new Point(cx - size, top + size), new Point(cx + size, top + size), new Point(cx, top));
            ctx.DrawGeometry((m & RoomMarkers.Up) != 0 ? ink : null, new Pen(ink, 1), tri);
        }
        if ((m & (RoomMarkers.Down | RoomMarkers.DownStub)) != 0)
        {
            var bottom = r.Bottom - r.Height * 0.12;
            var tri = Triangle(new Point(cx - size, bottom - size), new Point(cx + size, bottom - size), new Point(cx, bottom));
            ctx.DrawGeometry((m & RoomMarkers.Down) != 0 ? ink : null, new Pen(ink, 1), tri);
        }
        if ((m & RoomMarkers.Other) != 0)
        {
            var rad = Math.Max(1.5, size * 0.6);
            ctx.DrawEllipse(ink, null, new Point(r.Right + rad * 0.2, r.Bottom + rad * 0.2), rad, rad);
        }
        if ((m & RoomMarkers.DoNotEnter) != 0 && settings.DrawDoNotEnter)
        {
            var pen = new Pen(Brushes.Red, Math.Max(1, r.Width * 0.08));
            var inset = r.Deflate(r.Width * 0.2);
            ctx.DrawLine(pen, inset.TopLeft, inset.BottomRight);
            ctx.DrawLine(pen, inset.TopRight, inset.BottomLeft);
        }
    }

    private static StreamGeometry Triangle(Point a, Point b, Point c)
    {
        var g = new StreamGeometry();
        using var gc = g.Open();
        gc.BeginFigure(a, true);
        gc.LineTo(b);
        gc.LineTo(c);
        gc.EndFigure(true);
        return g;
    }

    private static void DrawLoop(DrawingContext ctx, IPen pen, Rect r, MapDir side)
    {
        var e = ZoneGeometry.Edge(r, side);
        var (dx, dy, _) = side.Delta();
        var rad = Math.Max(2, r.Width * 0.18);
        ctx.DrawEllipse(null, pen, new Point(e.X + dx * rad, e.Y + dy * rad), rad, rad);
    }

    private static void DrawArrow(DrawingContext ctx, IPen pen, Point from, Point to, double scale)
    {
        var len = Math.Clamp(scale * 45, 4, 12);
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var d = Math.Sqrt(dx * dx + dy * dy);
        if (d < 0.5) return;
        dx /= d;
        dy /= d;
        var back = new Point(to.X - dx * len, to.Y - dy * len);
        var left = new Point(back.X - dy * len * 0.5, back.Y + dx * len * 0.5);
        var right = new Point(back.X + dy * len * 0.5, back.Y - dx * len * 0.5);
        ctx.DrawGeometry(pen.Brush, null, Triangle(to, left, right));
    }

    private void DrawDoor(DrawingContext ctx, IPen pen, Point at, Color fill, double scale)
    {
        var half = Math.Clamp(scale * 18, 2, 6);
        ctx.DrawRectangle(Brush(fill), pen, new Rect(at.X - half, at.Y - half, half * 2, half * 2));
    }

    private void DrawRoomLabel(DrawingContext ctx, RoomVisual room, Rect r, MapRenderState s, MapRenderSettings settings)
    {
        var st = room.LabelStyle;
        var color = st is not null && !st.Color.IsNone ? MapRenderSettings.ToColor(st.Color) : settings.TextColor;
        var text = Text(room.Label!, settings.FontFamily, FontSizePx(settings.FontSize, s),
            st?.IsItalic == true ? FontStyle.Italic : FontStyle.Normal, st?.IsBold == true ? FontWeight.Bold : FontWeight.Normal, color);
        var (dx, dy, _) = room.LabelDir.Delta();
        var x = dx < 0 ? r.Left - text.Width - 2 : dx > 0 ? r.Right + 2 : r.Center.X - text.Width / 2;
        var y = dy < 0 ? r.Top - text.Height - 1 : dy > 0 ? r.Bottom + 1 : r.Center.Y - text.Height / 2;
        ctx.DrawText(text, new Point(x, y));
    }

    private FormattedText Text(string text, string family, double size, FontStyle style, FontWeight weight, Color color)
    {
        var key = (text, family, Math.Round(size, 1), (int)style * 1000 + (int)weight, color.ToUInt32());
        if (_textCache.TryGetValue(key, out var ft)) return ft;
        if (_textCache.Count > 4000) _textCache.Clear();
        ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily(family), style, weight), key.Item3, Brush(color));
        _textCache[key] = ft;
        return ft;
    }

    private IBrush Brush(Color c)
    {
        var key = c.ToUInt32();
        if (!_brushes.TryGetValue(key, out var b)) _brushes[key] = b = new ImmutableSolidColorBrush(c);
        return b;
    }
}
