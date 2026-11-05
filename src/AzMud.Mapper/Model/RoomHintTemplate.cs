using System.Globalization;

namespace AzMud.Mapper.Model;

/// <summary>
/// cMUD's room hint template (Map Preferences › Interface › Hint, the map's <c>RoomHint</c>, e.g. <c>&lt;name&gt;\n#&lt;id&gt;</c>):
/// the tooltip of a room on the map. cMUD's label lists "Use @vars, %func, \n, &lt;id&gt;, &lt;vnum&gt;, &lt;name&gt;,
/// &lt;x&gt;, &lt;y&gt;," (the label is cut off after that, so there may be more placeholders).
/// </summary>
public static class RoomHintTemplate
{
    /// <summary>
    /// The hint for <paramref name="room"/>: <paramref name="expand"/> (the session's zScript expansion of @vars and
    /// %functions; null or a null result leaves them as they are) runs on the template first, so text from the room is
    /// never expanded; then <c>&lt;id&gt;</c> (the room key), <c>&lt;vnum&gt;</c>, <c>&lt;name&gt;</c>, <c>&lt;x&gt;</c>,
    /// <c>&lt;y&gt;</c> are replaced and <c>\n</c> starts a new line. Placeholders are matched ignoring case.
    /// </summary>
    public static string Format(string template, MapRoom room, Func<string, string?>? expand = null)
    {
        var text = template;
        if (expand is not null && (text.Contains('@') || text.Contains('%'))) text = expand(text) ?? text;
        static string N(int n) => n.ToString(CultureInfo.InvariantCulture);
        return text
            .Replace("<id>", N(room.Id), StringComparison.OrdinalIgnoreCase)
            .Replace("<vnum>", N(room.Vnum), StringComparison.OrdinalIgnoreCase)
            .Replace("<name>", room.Name, StringComparison.OrdinalIgnoreCase)
            .Replace("<x>", N(room.X), StringComparison.OrdinalIgnoreCase)
            .Replace("<y>", N(room.Y), StringComparison.OrdinalIgnoreCase)
            .Replace("\\n", "\n", StringComparison.Ordinal);
    }
}
