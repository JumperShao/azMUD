using AzMud.Core.Text;
using Avalonia.Media;

namespace AzMud.Mapper.UI;

/// <summary>
/// A cMUD location marker (<c>#LOCATION name room color</c>, a Location object of the session): drawn on its room in its
/// colour, as a ring with a dot, beside the current-room marker (help, "New Mapper": "Each location can have a different
/// color and are shown on the same map").
/// </summary>
/// <param name="Name">The location's name (<c>:name</c> in room references).</param>
/// <param name="RoomId">The room key the marker is on.</param>
/// <param name="Color">The marker colour.</param>
public sealed record MapLocationMarker(string Name, int RoomId, Color Color)
{
    /// <summary>cMUD's default location colour (blue).</summary>
    public static readonly Color DefaultColor = Color.FromRgb(0, 0, 255);

    /// <summary>A marker from a Location setting's colour (<see cref="RgbColor.IsDefault"/> gives cMUD's blue).</summary>
    public static MapLocationMarker FromRgb(string name, int roomId, RgbColor color) =>
        new(name, roomId, color.IsDefault ? DefaultColor : Color.FromRgb(color.R, color.G, color.B));
}
