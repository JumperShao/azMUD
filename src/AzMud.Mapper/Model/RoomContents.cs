using System.Globalization;
using System.Text.RegularExpressions;

namespace AzMud.Mapper.Model;

/// <summary>
/// One reference of a room's Contents (<see cref="MapRoom.Content"/>, <c>%roomcontents</c>): a record of the Database
/// module, written <c>&lt;record number&gt;&lt;two-letter database code&gt;</c> (<c>20eq</c>: record 20 of the database whose
/// file name starts with "eq"). A reference with no code means the current database. <see cref="Record"/> is null for an
/// item that is not in that form; it is kept as it is.
/// </summary>
public sealed record RoomContentItem(string Raw, int? Record, string? Database)
{
    /// <summary>A description for the Room Properties dialog.</summary>
    public string Description => Record is not { } record ? $"\"{Raw}\" (not a record reference)"
        : Database is { } code ? $"record {record} of the {code} database"
        : $"record {record} of the current database";
}

/// <summary>
/// The Contents cross-link between a room and the Database module (docs/formats/cmud-map-dbm.md §14.2): a string list of
/// record references separated by <c>|</c> in <c>ObjectTbl.Content</c>. The value is read and written verbatim; this only
/// reads it for display, never validating, trimming or reordering what is stored.
/// </summary>
public static partial class RoomContents
{
    [GeneratedRegex(@"^(\d+)([A-Za-z]{2})?$", RegexOptions.CultureInvariant)]
    private static partial Regex Reference();

    /// <summary>The references of a Contents value, in order (empty items are skipped).</summary>
    public static IReadOnlyList<RoomContentItem> Parse(string? content)
    {
        if (string.IsNullOrEmpty(content)) return [];
        var items = new List<RoomContentItem>();
        foreach (var raw in content.Split('|'))
        {
            if (raw.Length == 0) continue;
            var m = Reference().Match(raw.Trim());
            items.Add(m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var record)
                ? new RoomContentItem(raw, record, m.Groups[2].Success ? m.Groups[2].Value.ToLowerInvariant() : null)
                : new RoomContentItem(raw, null, null));
        }
        return items;
    }
}
