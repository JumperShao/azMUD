using AMud.Mapper.Model;
using Avalonia.Media;

namespace AMud.Mapper.UI;

/// <summary>
/// Visual settings for the map, mirroring cMUD's map preferences (<c>*.ini</c> <c>[Colors]</c> and display options).
/// Build them from a map's ini with <see cref="FromPreferences"/> so a user's cMUD colours carry over.
/// </summary>
public sealed class MapRenderSettings
{
    /// <summary>Map background when the zone has no colour (cMUD default: window colour, white).</summary>
    public Color Background { get; set; } = Colors.White;

    /// <summary>Default room fill (cMUD <c>RoomCol</c>: silver).</summary>
    public Color RoomColor { get; set; } = Color.FromRgb(192, 192, 192);

    /// <summary>Room border.</summary>
    public Color RoomBorderColor { get; set; } = Colors.Black;

    /// <summary>Link colour (cMUD <c>LineCol</c>: black).</summary>
    public Color LineColor { get; set; } = Colors.Black;

    /// <summary>Selection colour (cMUD <c>SelectCol</c>: red).</summary>
    public Color SelectColor { get; set; } = Colors.Red;

    /// <summary>Location marker colour (cMUD's default location marker is blue).</summary>
    public Color CurrentRoomColor { get; set; } = Color.FromRgb(0, 0, 255);

    /// <summary>Shading for rooms on the level below (cMUD <c>BelowCol</c>).</summary>
    public Color BelowColor { get; set; } = Color.FromRgb(192, 192, 192);

    /// <summary>Shading for rooms on the level above (cMUD <c>AboveCol</c>).</summary>
    public Color AboveColor { get; set; } = Color.FromRgb(192, 192, 192);

    /// <summary>Background grid colour (cMUD <c>GridCol</c>).</summary>
    public Color GridColor { get; set; } = Color.FromRgb(192, 192, 192);

    /// <summary>Speedwalk path highlight.</summary>
    public Color PathColor { get; set; } = Color.FromRgb(255, 128, 0);

    /// <summary>Default label/room-label text colour (cMUD <c>FontCol</c>).</summary>
    public Color TextColor { get; set; } = Colors.Black;

    /// <summary>Font for room labels and styles without a font (cMUD <c>FontName</c>).</summary>
    public string FontFamily { get; set; } = "Segoe UI, Arial, Helvetica, sans-serif";

    /// <summary>Label size in points at <see cref="ReferenceScale"/> (cMUD <c>FontSize</c>).</summary>
    public double FontSize { get; set; } = 9;

    /// <summary>Draw the background grid (cMUD <c>ShowGrid</c>).</summary>
    public bool ShowGrid { get; set; }

    /// <summary>Shade the rooms of the level below (cMUD <c>FillBelow</c>, on by default).</summary>
    public bool FillBelow { get; set; } = true;

    /// <summary>Shade the rooms of the level above (cMUD <c>FillAbove</c>).</summary>
    public bool FillAbove { get; set; }

    /// <summary>Mark Do-Not-Enter rooms (cMUD <c>DrawDoNotEnter</c>).</summary>
    public bool DrawDoNotEnter { get; set; } = true;

    /// <summary>Draw untested links dashed (cMUD <c>ShowTested</c>).</summary>
    public bool ShowTested { get; set; }

    /// <summary>Show vnums inside rooms (cMUD <c>ShowRoomNum</c>).</summary>
    public bool ShowRoomNumbers { get; set; }

    /// <summary>Label rooms with their name instead of the short name (cMUD <c>UseRoomName</c>).</summary>
    public bool UseRoomName { get; set; }

    /// <summary>Show the destination zone name next to zone-link stubs (cMUD default: on).</summary>
    public bool ShowZoneLinkLabels { get; set; } = true;

    /// <summary>
    /// Pixels per map unit at which label font sizes equal their point size (cMUD's 100% zoom). Rooms are 120 units,
    /// so 0.1 draws 12-pixel rooms on a 24-pixel grid.
    /// </summary>
    public double ReferenceScale { get; set; } = 0.1;

    /// <summary>Settings from cMUD map preferences.</summary>
    public static MapRenderSettings FromPreferences(MapPreferences p)
    {
        var s = new MapRenderSettings
        {
            ShowGrid = p.ShowGrid,
            FillBelow = p.FillBelow,
            FillAbove = p.FillAbove,
            DrawDoNotEnter = p.DrawDoNotEnter,
            ShowTested = p.ShowTested,
            ShowRoomNumbers = p.ShowRoomNum,
            UseRoomName = p.UseRoomName,
            FontSize = p.FontSize > 0 ? p.FontSize : 9,
        };
        if (!string.IsNullOrWhiteSpace(p.FontName)) s.FontFamily = p.FontName + ", Arial, Helvetica, sans-serif";
        if (!p.Background.IsNone) s.Background = ToColor(p.Background);
        if (!p.RoomColor.IsNone) s.RoomColor = ToColor(p.RoomColor);
        if (!p.LineColor.IsNone) s.LineColor = ToColor(p.LineColor);
        if (!p.SelectColor.IsNone) s.SelectColor = ToColor(p.SelectColor);
        if (!p.BelowColor.IsNone) s.BelowColor = ToColor(p.BelowColor);
        if (!p.AboveColor.IsNone) s.AboveColor = ToColor(p.AboveColor);
        if (!p.GridColor.IsNone) s.GridColor = ToColor(p.GridColor);
        if (!p.FontColor.IsNone) s.TextColor = ToColor(p.FontColor);
        return s;
    }

    /// <summary>Converts a cMUD TColor (BGR) to an Avalonia colour.</summary>
    public static Color ToColor(CmudColor c) => Color.FromRgb(c.R, c.G, c.B);
}
