using System.Globalization;
using AzMud.Core.Model;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Services;

/// <summary>
/// cMUD 3 zone scripts: a class folder per zone inside the map object, beside the room folders
/// (<see cref="RoomFolders"/>). Entering a zone enables its folder (OnEnable, and the settings inside it switch on);
/// leaving the zone disables it (OnDisable). cMUD 3.10 version history: "Removed Zone Script UI from the Map
/// Properties", "Added Zone Script command to Zone menu to open Settings editor to edit/create scripts for the current
/// zone", "Added onZoneEnter event with %1 as new zone and %2 as previous zone".
/// </summary>
/// <remarks>
/// <para>How cMUD names a zone folder is not documented (no sample package has one). azMUD creates it named after the
/// zone with <see cref="ZoneExtension"/> holding the zone id, and identifies a zone folder by that extension, or else
/// (for folders made elsewhere) by a folder name equal to the zone name when the folder is not a room folder: no
/// <see cref="RoomFolders.RoomExtension"/> and a name that is not a number.</para>
/// <para>On a move that changes zone the host runs, in this order: leave the room (<see cref="RoomFolders.Leave"/>),
/// leave the zone and enter the new one (<see cref="OnZoneChanged"/>), raise <c>onZoneEnter</c> (%1 new zone, %2
/// previous zone), then enter the room (<see cref="RoomFolders.Enter"/>) and raise the room events. The session's
/// <c>notifyChanged</c> runs OnEnable/OnDisable, as for room folders.</para>
/// </remarks>
public sealed class ZoneFolders(Profile profile, Action<SettingItem?> notifyChanged, MapDatabase? map = null)
{
    /// <summary>Extension of a zone folder that holds its zone id (<see cref="MapZone"/> <c>ZoneId</c>).</summary>
    public const string ZoneExtension = "mapper.zone";

    public Profile Profile { get; } = profile;

    /// <summary>The map whose zone names identify folders without <see cref="ZoneExtension"/> (optional).</summary>
    public MapDatabase? Map { get; set; } = map;

    /// <summary>The zone folders of every map object (their direct child classes that name a zone).</summary>
    public static IEnumerable<(ClassFolder Folder, int ZoneId)> All(Profile profile, MapDatabase? map = null)
    {
        foreach (var mapObject in RoomFolders.MapObjects(profile))
            foreach (var folder in mapObject.Children.OfType<ClassFolder>())
                if (ZoneOf(folder, map) is { } id) yield return (folder, id);
    }

    /// <summary>
    /// The zone id a folder inside a map object stands for: its <see cref="ZoneExtension"/>, or (with
    /// <paramref name="map"/>) the zone whose name equals the folder name, for a folder that is not a room folder.
    /// </summary>
    public static int? ZoneOf(ClassFolder folder, MapDatabase? map = null)
    {
        if (folder.GetExtension(ZoneExtension) is { } ext)
            return int.TryParse(ext.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id >= 0 ? id : null;
        if (map is null || folder.GetExtension(RoomFolders.RoomExtension) is not null) return null;
        var name = folder.Name.Trim();
        if (name.Length == 0 || int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return null;
        return map.Zones.FirstOrDefault(z => z.Name.Trim().Equals(name, StringComparison.OrdinalIgnoreCase))?.Id;
    }

    /// <summary>The folder of zone <paramref name="zoneId"/>, or null when the zone has none.</summary>
    public static ClassFolder? Find(Profile profile, int zoneId, MapDatabase? map = null) =>
        zoneId < 0 ? null : All(profile, map).Where(z => z.ZoneId == zoneId).Select(z => z.Folder).FirstOrDefault();

    /// <summary>
    /// The folder of <paramref name="zone"/> (the Zone menu's Zone Script command opens it in the settings editor),
    /// created when the zone has none: inside the map object (created when missing, as
    /// <see cref="RoomFolders.GetOrCreateMapObject"/> does), named after the zone, with <see cref="ZoneExtension"/> set,
    /// disabled. The caller notifies the session (the settings tree changed).
    /// </summary>
    public static ClassFolder GetOrCreate(Profile profile, MapDatabase map, MapZone zone)
    {
        if (Find(profile, zone.Id, map) is { } existing) return existing;
        return CreateFolder(RoomFolders.GetOrCreateMapObject(profile, map), zone, "");
    }

    private static ClassFolder CreateFolder(ClassFolder mapObject, MapZone zone, string script)
    {
        var folder = mapObject.Add(new ClassFolder
        {
            Name = zone.Name.Trim().Length > 0 ? zone.Name.Trim() : "Zone " + zone.Id.ToString(CultureInfo.InvariantCulture),
            Enabled = false,
            OnEnableScript = script,
        });
        folder.SetExtension(ZoneExtension, zone.Id.ToString(CultureInfo.InvariantCulture));
        return folder;
    }

    /// <summary>
    /// Creates a zone folder for every zone of <paramref name="map"/> with a legacy entry script (the <c>All</c> section
    /// of <see cref="MapZone.Script"/>, same encoding as room scripts: <see cref="MapScripts"/>) and no folder yet:
    /// disabled, with the script as its OnEnable script. The column is left alone. Returns the number of folders created.
    /// </summary>
    public int ConvertLegacyScripts(MapDatabase map)
    {
        var existing = All(Profile, map).Select(z => z.ZoneId).ToHashSet();
        ClassFolder? mapObject = null;
        var created = 0;
        foreach (var zone in map.Zones.OrderBy(z => z.Id))
        {
            if (existing.Contains(zone.Id) || MapScripts.EntryScript(zone.Script) is not { Length: > 0 } script) continue;
            mapObject ??= RoomFolders.GetOrCreateMapObject(Profile, map);
            CreateFolder(mapObject, zone, script);
            created++;
        }
        if (mapObject is not null) notifyChanged(null);
        return created;
    }

    /// <summary>
    /// The map was opened in zone <paramref name="currentZoneId"/>: every other zone folder is disabled (quietly, as
    /// <see cref="RoomFolders.Reset"/> does) and the states are recorded.
    /// </summary>
    public void Reset(int currentZoneId)
    {
        foreach (var (folder, id) in All(Profile, Map).ToList())
        {
            if (id != currentZoneId) folder.SetEnabledTree(false);
            notifyChanged(folder);
        }
    }

    /// <summary>
    /// The character moved from zone <paramref name="previousZoneId"/> to <paramref name="newZoneId"/>: the folder of
    /// the zone left is disabled (OnDisable; any other zone folder still enabled too), then the new zone's folder is
    /// enabled (OnEnable). Nothing happens when the zone did not change. Returns true when the new zone has a folder.
    /// </summary>
    public bool OnZoneChanged(int previousZoneId, int newZoneId)
    {
        var folders = All(Profile, Map).ToList();
        if (previousZoneId == newZoneId) return folders.Any(z => z.ZoneId == newZoneId);
        foreach (var (left, _) in folders.Where(z => z.ZoneId != newZoneId && z.Folder.Enabled).OrderBy(z => z.ZoneId == previousZoneId ? 0 : 1))
        {
            left.SetEnabledTree(false);
            notifyChanged(left);
        }
        if (folders.FirstOrDefault(z => z.ZoneId == newZoneId).Folder is not { } entered) return false;
        if (!entered.Enabled)
        {
            entered.SetEnabledTree(true);
            notifyChanged(entered);
        }
        return true;
    }
}
