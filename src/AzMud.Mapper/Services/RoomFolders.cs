using System.Globalization;
using AzMud.Core.Model;
using AzMud.Mapper.Model;

namespace AzMud.Mapper.Services;

/// <summary>
/// cMUD 3 room scripts: every room with a script has a class folder inside the map object (a
/// <see cref="ClassObjectType.Map"/> folder of the profile). Entering a room enables its folder, which runs the folder's
/// OnEnable script and switches on the settings inside it; leaving the room disables it again (OnDisable). Help, "New
/// Mapper" (KB 3042): "When you enter a room, the corresponding Room folder is enabled, causing the OnEnable script to
/// run ... When you exit a room, the Room folder is disabled and the optional OnDisable script is executed."
/// </summary>
/// <remarks>
/// <para>Older maps keep their script in the map database (<see cref="MapRoom.Script"/>, zMUD / cMUD 2). As cMUD 3
/// does when it opens such a map ("Your previous Room Script will be copied into the OnEnable script for the new room
/// folder"), <see cref="ConvertLegacyScripts"/> creates the room folder with the legacy <c>All</c> script as its OnEnable
/// script. The map's column is left alone, so the file still works in older clients.</para>
/// <para>How cMUD names a room folder is not documented (no sample package has one). azMUD identifies it by
/// <see cref="RoomExtension"/> (the room key), or else by a folder name that is the room key.</para>
/// <para>The folder's scripts run through <c>notifyChanged</c> (the session's <c>NotifySettingsChanged</c>, which runs
/// OnEnable/OnDisable when a class's effective state changes), so disabling the map object or a folder above it stops
/// them, as in cMUD 3.03 ("Disabling a parent class to a Room class now prevents onEnable and onDisable scripts from
/// running").</para>
/// </remarks>
public sealed class RoomFolders(Profile profile, Action<SettingItem?> notifyChanged)
{
    /// <summary>Extension of a room folder that holds its room key (<see cref="MapRoom.Key"/>).</summary>
    public const string RoomExtension = "mapper.room";

    public Profile Profile { get; } = profile;

    /// <summary>The profile's map objects (<see cref="ClassObjectType.Map"/> folders), in tree order.</summary>
    public static IEnumerable<ClassFolder> MapObjects(Profile profile) =>
        profile.All<ClassFolder>().Where(f => f.ObjectType == ClassObjectType.Map);

    /// <summary>The room folders of every map object (their direct child classes that name a room).</summary>
    public static IEnumerable<(ClassFolder Folder, int RoomId)> All(Profile profile)
    {
        foreach (var map in MapObjects(profile))
            foreach (var folder in map.Children.OfType<ClassFolder>())
                if (RoomOf(folder) is { } id) yield return (folder, id);
    }

    /// <summary>The room key a folder inside a map object stands for, or null (always null for a zone folder).</summary>
    public static int? RoomOf(ClassFolder folder)
    {
        if (folder.GetExtension(ZoneFolders.ZoneExtension) is not null) return null;
        var text = folder.GetExtension(RoomExtension) ?? folder.Name;
        return int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id >= 0 ? id : null;
    }

    /// <summary>The folder of room <paramref name="roomId"/>, or null when the room has none.</summary>
    public static ClassFolder? Find(Profile profile, int roomId) =>
        roomId < 0 ? null : All(profile).Where(r => r.RoomId == roomId).Select(r => r.Folder).FirstOrDefault();

    /// <summary>
    /// The map object of <paramref name="profile"/> (its first <see cref="ClassObjectType.Map"/> folder), created at the
    /// top of the profile when there is none, named after the map file as cMUD names it ("AardMap Map"). Callers that
    /// create it should tell the session the settings changed.
    /// </summary>
    public static ClassFolder GetOrCreateMapObject(Profile profile, MapDatabase map) =>
        MapObjects(profile).FirstOrDefault() ?? profile.Root.Add(new ClassFolder
        {
            Name = (map.FilePath is { } file ? Path.GetFileNameWithoutExtension(file) : "Map") + " Map",
            ObjectType = ClassObjectType.Map,
        });

    /// <summary>
    /// The folder of <paramref name="room"/> (the Room Properties "Room Script": its OnEnable script), created when the
    /// room has none: inside the map object (created when missing), named by the room key with
    /// <see cref="RoomExtension"/> set, commented with the room name, and disabled (it is enabled on the next entry into
    /// the room, or by <see cref="Execute"/>). The caller notifies the session (the settings tree changed).
    /// </summary>
    public static ClassFolder GetOrCreate(Profile profile, MapDatabase map, MapRoom room)
    {
        if (Find(profile, room.Id) is { } existing) return existing;
        return CreateFolder(GetOrCreateMapObject(profile, map), room, "");
    }

    private static ClassFolder CreateFolder(ClassFolder mapObject, MapRoom room, string script)
    {
        var folder = mapObject.Add(new ClassFolder
        {
            Name = room.Id.ToString(CultureInfo.InvariantCulture),
            Enabled = false,
            OnEnableScript = script,
            Comment = room.Name.Length > 0 ? room.Name : null,
        });
        folder.SetExtension(RoomExtension, folder.Name);
        return folder;
    }

    /// <summary>
    /// Creates a room folder for every room of <paramref name="map"/> that has a legacy entry script (the <c>All</c>
    /// section of <see cref="MapRoom.Script"/>) and no folder yet: disabled, with the script as its OnEnable script. The
    /// map object is created when the profile has none (named after the map file, as cMUD names it: "AardMap Map").
    /// Returns the number of folders created.
    /// </summary>
    public int ConvertLegacyScripts(MapDatabase map)
    {
        var existing = All(Profile).Select(r => r.RoomId).ToHashSet();
        ClassFolder? mapObject = null;
        var created = 0;
        foreach (var room in map.Rooms.Where(r => !r.IsDeleted).OrderBy(r => r.Id))
        {
            if (existing.Contains(room.Id) || MapScripts.EntryScript(room.Script) is not { Length: > 0 } script) continue;
            mapObject ??= GetOrCreateMapObject(Profile, map);
            CreateFolder(mapObject, room, script);
            created++;
        }
        if (mapObject is not null) notifyChanged(null);
        return created;
    }

    /// <summary>
    /// The map was opened with the character in <paramref name="currentRoomId"/>: every other room folder is disabled
    /// (quietly: a folder the session has not seen yet runs no script) and the states are recorded, so that the next
    /// room change runs the right OnEnable and OnDisable scripts.
    /// </summary>
    public void Reset(int currentRoomId)
    {
        foreach (var (folder, id) in All(Profile).ToList())
        {
            if (id != currentRoomId) folder.SetEnabledTree(false);
            notifyChanged(folder);
        }
    }

    /// <summary>
    /// The character moved: the folder of the room left is disabled (OnDisable; any other room folder still enabled,
    /// e.g. by Execute Room Script, too), then the folder of <paramref name="currentRoomId"/> is enabled (OnEnable).
    /// Returns true when the new room has a folder.
    /// </summary>
    public bool Enter(int previousRoomId, int currentRoomId)
    {
        var folders = All(Profile).ToList();
        LeaveCore(folders, previousRoomId, currentRoomId);
        if (folders.FirstOrDefault(r => r.RoomId == currentRoomId).Folder is not { } entered) return false;
        if (!entered.Enabled)
        {
            entered.SetEnabledTree(true);
            notifyChanged(entered);
        }
        return true;
    }

    /// <summary>
    /// The first half of <see cref="Enter"/>: disables the folder of the room left (OnDisable) and any other room
    /// folder still enabled, except that of <paramref name="keepRoomId"/>. On a move that changes zone the host calls
    /// this, then <see cref="ZoneFolders.OnZoneChanged"/>, then <see cref="Enter"/>, so the room's OnDisable runs before
    /// the zone's scripts and the new room's OnEnable after them.
    /// </summary>
    public void Leave(int previousRoomId, int keepRoomId = -1) => LeaveCore(All(Profile).ToList(), previousRoomId, keepRoomId);

    private void LeaveCore(List<(ClassFolder Folder, int RoomId)> folders, int previousRoomId, int keepRoomId)
    {
        // The room left first, then any other.
        foreach (var (left, _) in folders.Where(r => r.RoomId != keepRoomId && r.Folder.Enabled).OrderBy(r => r.RoomId == previousRoomId ? 0 : 1))
        {
            left.SetEnabledTree(false);
            notifyChanged(left);
        }
    }

    /// <summary>
    /// "Execute Room Script": the room's folder is disabled, then enabled, so its OnEnable script runs again (cMUD 3
    /// version history: "Room class is disabled, then enabled"). Returns false when the room has no folder.
    /// </summary>
    public bool Execute(int roomId)
    {
        if (Find(Profile, roomId) is not { } folder) return false;
        if (folder.Enabled)
        {
            folder.SetEnabledTree(false);
            notifyChanged(folder);
        }
        folder.SetEnabledTree(true);
        notifyChanged(folder);
        return true;
    }
}
