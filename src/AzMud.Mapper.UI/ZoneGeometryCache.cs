using System.Runtime.CompilerServices;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.UI;

/// <summary>
/// The zone geometries in use for each map, shared by every view of it: sessions on one shared map
/// (<c>SharedMapRegistry</c>) that show the same zone use one <see cref="ZoneGeometry"/> (and with it one set of the
/// renderer's level caches), instead of one each. A geometry is held weakly: it lives while a view shows it and is
/// dropped with the last one, so zones nobody looks at keep no memory. An entry is current while the zone's
/// <see cref="MapDatabase.ZoneRevision"/> is unchanged; any change that draws differently builds a new one.
/// </summary>
/// <remarks>
/// Geometries are immutable once built, so sharing them is safe. The table is locked, so a lookup from another
/// thread (an export) cannot corrupt it; the map itself is still used from one thread (<see cref="MapDatabase"/>).
/// </remarks>
public static class ZoneGeometryCache
{
    private static readonly ConditionalWeakTable<MapDatabase, Dictionary<Key, WeakReference<ZoneGeometry>>> Maps = new();

    /// <summary>What a geometry depends on besides the map: the zone and the settings <see cref="ZoneGeometry.Build"/> reads.</summary>
    private readonly record struct Key(int ZoneId, bool ColorRoomsWithoutRealVnum, uint RealVnumColor, uint RoomColor, bool UseRoomName)
    {
        public static Key Of(int zoneId, MapRenderSettings s) =>
            new(zoneId, s.ColorRoomsWithoutRealVnum, s.RealVnumColor.ToUInt32(), s.RoomColor.ToUInt32(), s.UseRoomName);
    }

    /// <summary>
    /// The geometry of zone <paramref name="zoneId"/> drawn with <paramref name="settings"/> (the zone's settings,
    /// <see cref="MapRenderSettings.ForZone"/>): the one another view already built, if it is still current, else a new one.
    /// </summary>
    public static ZoneGeometry Get(MapDatabase db, int zoneId, MapRenderSettings settings)
    {
        var entries = Maps.GetValue(db, _ => new Dictionary<Key, WeakReference<ZoneGeometry>>());
        var key = Key.Of(zoneId, settings);
        var revision = db.ZoneRevision(zoneId);
        lock (entries)
        {
            if (entries.TryGetValue(key, out var weak) && weak.TryGetTarget(out var shared) && shared.Revision == revision) return shared;
            var built = ZoneGeometry.Build(db, zoneId, settings);
            // Forget geometries no view holds any more (and stale ones), so the table does not grow with every zone visited.
            if (entries.Count > 8)
                foreach (var k in entries.Where(p => !p.Value.TryGetTarget(out _)).Select(p => p.Key).ToList()) entries.Remove(k);
            entries[key] = new WeakReference<ZoneGeometry>(built);
            return built;
        }
    }

    /// <summary>True when <paramref name="geometry"/> is still current for <paramref name="db"/> (its zone has not changed).</summary>
    public static bool IsCurrent(ZoneGeometry geometry, MapDatabase db) => geometry.Revision == db.ZoneRevision(geometry.ZoneId);
}
