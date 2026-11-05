using System.Globalization;
using AzMud.Mapper.Storage;

namespace AzMud.Mapper.Model;

/// <summary>
/// An in-memory cMUD map: every table of the cMUD 3 <c>.dbm</c> schema, indexes for fast lookups, id allocation through
/// <c>VersTbl</c> counters, and change tracking for incremental saves back to the same file.
/// </summary>
/// <remarks>
/// Not thread-safe: use it from one thread (the session/UI thread) or synchronise externally.
/// </remarks>
public sealed class MapDatabase
{
    private readonly Dictionary<int, List<MapExit>> _exitsFrom = new();
    private readonly Dictionary<int, List<MapExit>> _exitsTo = new();
    private readonly Dictionary<int, List<MapRoom>> _roomsByZone = new();
    private readonly Dictionary<int, List<MapRoom>> _roomsByVnum = new();
    private readonly Dictionary<int, List<MapNote>> _notesByRoom = new();
    private int _batchDepth;
    private bool _batchChanged;
    private bool _indexing = true;

    /// <summary>Creates an empty, detached map. Use <see cref="CreateNew"/> for a map with cMUD's seed rows.</summary>
    public MapDatabase()
    {
        Rooms = new MapTable<MapRoom>(this, "ObjectTbl");
        Exits = new MapTable<MapExit>(this, "ExitTbl");
        Zones = new MapTable<MapZone>(this, "ZoneTbl");
        RoomKinds = new MapTable<MapRoomKind>(this, "KindTbl");
        ExitKinds = new MapTable<MapExitKind>(this, "ExitKindTbl");
        Labels = new MapTable<MapLabel>(this, "DrawTbl");
        Metas = new MapTable<MapMeta>(this, "MetaTbl");
        Notes = new MapTable<MapNote>(this, "NoteTbl");
        Portals = new MapTable<MapPortal>(this, "PortalTbl");
        Styles = new MapTable<MapStyle>(this, "StyleTbl");
        Icons = new MapTable<MapIcon>(this, "IconTbl");
        Favorites = new MapTable<MapFavorite>(this, "FavTbl");
        DirectionRows = new MapTable<MapDirectionRow>(this, "DirTbl");
        var versions = new MapTable<MapVersionInfo>(this, "VersTbl");
        VersionTable = versions;
        Version = new MapVersionInfo { Id = 1 };
        versions.Load(Version);
    }

    /// <summary>Creates a new map with the rows cMUD puts in a fresh map (directions, link kinds, room kind, style, counters).</summary>
    public static MapDatabase CreateNew()
    {
        var db = new MapDatabase();
        CmudSchema.Seed(db);
        db.Version.Touch();
        db.IsNewFile = true;
        return db;
    }

    /// <summary>Loads a cMUD <c>.dbm</c> file.</summary>
    public static MapDatabase Load(string path) => CmudMapStore.Load(path);

    /// <summary>Rooms (<c>ObjectTbl</c>), including soft-deleted rows (<see cref="MapRoom.IsDeleted"/>).</summary>
    public MapTable<MapRoom> Rooms { get; }

    /// <summary>Exits (<c>ExitTbl</c>).</summary>
    public MapTable<MapExit> Exits { get; }

    /// <summary>Zones (<c>ZoneTbl</c>).</summary>
    public MapTable<MapZone> Zones { get; }

    /// <summary>Room kinds (<c>KindTbl</c>).</summary>
    public MapTable<MapRoomKind> RoomKinds { get; }

    /// <summary>Link kinds (<c>ExitKindTbl</c>).</summary>
    public MapTable<MapExitKind> ExitKinds { get; }

    /// <summary>Labels and drawings (<c>DrawTbl</c>).</summary>
    public MapTable<MapLabel> Labels { get; }

    /// <summary>Bend points and other geometry (<c>MetaTbl</c>).</summary>
    public MapTable<MapMeta> Metas { get; }

    /// <summary>Room notes (<c>NoteTbl</c>).</summary>
    public MapTable<MapNote> Notes { get; }

    /// <summary>Portals (<c>PortalTbl</c>).</summary>
    public MapTable<MapPortal> Portals { get; }

    /// <summary>Text styles (<c>StyleTbl</c>).</summary>
    public MapTable<MapStyle> Styles { get; }

    /// <summary>Icons (<c>IconTbl</c>).</summary>
    public MapTable<MapIcon> Icons { get; }

    /// <summary>Favourites (<c>FavTbl</c>).</summary>
    public MapTable<MapFavorite> Favorites { get; }

    /// <summary>Direction definitions (<c>DirTbl</c>).</summary>
    public MapTable<MapDirectionRow> DirectionRows { get; }

    /// <summary>Schema version and id counters (<c>VersTbl</c>).</summary>
    public MapVersionInfo Version { get; internal set; }

    internal MapTable<MapVersionInfo> VersionTable { get; }

    /// <summary>File this map was loaded from / last saved to.</summary>
    public string? FilePath { get; internal set; }

    /// <summary>True until the map has been written to a file for the first time.</summary>
    public bool IsNewFile { get; internal set; }

    /// <summary>Text encoding used when writing text columns (default <see cref="MapTextEncoding.Ansi"/>, like cMUD).</summary>
    public MapTextEncoding TextEncoding
    {
        get => Conventions.TextEncoding;
        set => Conventions.TextEncoding = value;
    }

    internal StorageConventions Conventions { get; } = new();

    /// <summary>Incremented on every change. Caches (path graph, render geometry) compare it to detect staleness.</summary>
    public long Revision { get; private set; }

    /// <summary>Incremented on changes that affect connectivity (rooms added/removed, exits, portals, costs, No Portal / No Recall).</summary>
    public long GraphRevision { get; private set; }

    /// <summary>Raised after each change (or once per batch, with <see cref="MapChangeKind.Reset"/>).</summary>
    public event EventHandler<MapChangedEventArgs>? Changed;

    /// <summary>True when any table has unsaved changes.</summary>
    public bool HasChanges => AllTables.Any(t => t.HasChanges);

    internal IReadOnlyList<ITableInfo> AllTables =>
    [
        new TableInfo<MapRoom>(Rooms), new TableInfo<MapExit>(Exits), new TableInfo<MapZone>(Zones),
        new TableInfo<MapRoomKind>(RoomKinds), new TableInfo<MapExitKind>(ExitKinds), new TableInfo<MapLabel>(Labels),
        new TableInfo<MapMeta>(Metas), new TableInfo<MapNote>(Notes), new TableInfo<MapPortal>(Portals),
        new TableInfo<MapStyle>(Styles), new TableInfo<MapIcon>(Icons), new TableInfo<MapFavorite>(Favorites),
        new TableInfo<MapDirectionRow>(DirectionRows), new TableInfo<MapVersionInfo>(VersionTable),
    ];

    // ---------------------------------------------------------------- saving

    /// <summary>Writes pending changes back to <see cref="FilePath"/> (only rows that changed).</summary>
    public void Save()
    {
        if (FilePath is null) throw new InvalidOperationException("The map has no file path; use SaveAs.");
        CmudMapStore.Save(this, FilePath);
    }

    /// <summary>
    /// Saves to <paramref name="path"/>. If the map came from a file, that file is copied first (so tables and columns
    /// this version does not model are preserved) and pending changes are applied; otherwise a new file is created.
    /// </summary>
    public void SaveAs(string path) => CmudMapStore.SaveAs(this, path);

    // ---------------------------------------------------------------- batches & events

    /// <summary>Groups many changes: listeners get a single <see cref="MapChangeKind.Reset"/> when the batch ends.</summary>
    public IDisposable BeginBatch()
    {
        _batchDepth++;
        return new BatchScope(this);
    }

    private sealed class BatchScope(MapDatabase db) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            if (--db._batchDepth == 0 && db._batchChanged)
            {
                db._batchChanged = false;
                db.Changed?.Invoke(db, new MapChangedEventArgs(MapChangeKind.Reset, null, null));
            }
        }
    }

    internal void RaiseChanged(MapChangeKind kind, MapRecord? record, string? property)
    {
        Revision++;
        if (IsGraphChange(record, property, kind))
        {
            GraphRevision++;
            NoteGraphChange(kind, record, property);
        }
        NoteDrawChange(kind, record, property);
        if (_batchDepth > 0)
        {
            _batchChanged = true;
            return;
        }
        Changed?.Invoke(this, new MapChangedEventArgs(kind, record, property));
    }

    private static bool IsGraphChange(MapRecord? record, string? property, MapChangeKind kind) => record switch
    {
        null => true,
        // Bookkeeping (the save stamps Modified on every row it writes) and drawing-only columns of a link.
        MapExit => kind != MapChangeKind.Modified || property is not (nameof(MapExit.Modified) or nameof(MapExit.Label)
            or nameof(MapExit.Color) or nameof(MapExit.MetaId) or nameof(MapExit.Tested) or nameof(MapExit.DrawReverse)
            or nameof(MapExit.ArrivalDirection) or nameof(MapExit.UserId) or nameof(MapExit.X0) or nameof(MapExit.Y0)
            or nameof(MapExit.Z0) or nameof(MapExit.X1) or nameof(MapExit.Y1) or nameof(MapExit.Z1)),
        MapPortal => kind != MapChangeKind.Modified || property != nameof(MapPortal.Modified),
        // The user string holds the No Portal and No Recall flags (RoomTravelFlags), which take portals away from the room.
        MapRoom => kind != MapChangeKind.Modified || property is nameof(MapRoom.Cost) or nameof(MapRoom.Enabled)
            or nameof(MapRoom.IsDeleted) or nameof(MapRoom.ZoneId) or nameof(MapRoom.UserString) or null,
        MapExitKind => kind != MapChangeKind.Modified || property != nameof(MapExitKind.Modified),
        _ => false,
    };

    // ---------------------------------------------------------------- graph changes (for the path graph)

    /// <summary>One change that bumped <see cref="GraphRevision"/> (to that revision).</summary>
    internal readonly record struct GraphChange(long Revision, MapChangeKind Kind, MapRecord? Record, string? Property);

    /// <summary>Most graph changes kept: beyond this the list is dropped, and the path graph is built afresh.</summary>
    internal const int MaxGraphChanges = 4096;

    private readonly List<GraphChange> _graphChanges = new();
    private long _graphChangesFrom;

    /// <summary>
    /// The changes since <paramref name="revision"/> of <see cref="GraphRevision"/> (oldest first), so that the path graph
    /// can be updated rather than rebuilt (<c>PathGraph.Update</c>); false when they are no longer all known.
    /// </summary>
    internal bool TryGetGraphChanges(long revision, out List<GraphChange> changes)
    {
        changes = new List<GraphChange>();
        if (revision < _graphChangesFrom) return false;
        foreach (var c in _graphChanges)
            if (c.Revision > revision) changes.Add(c);
        return true;
    }

    /// <summary>Forgets the graph changes up to <paramref name="revision"/> (the path graph is up to date with them).</summary>
    internal void ForgetGraphChanges(long revision)
    {
        _graphChanges.RemoveAll(c => c.Revision <= revision);
        _graphChangesFrom = Math.Max(_graphChangesFrom, revision);
    }

    private void NoteGraphChange(MapChangeKind kind, MapRecord? record, string? property)
    {
        if (_graphChanges.Count >= MaxGraphChanges)
        {
            // Too many to be worth replaying (a load, an import): the next path graph is built afresh.
            _graphChanges.Clear();
            _graphChangesFrom = GraphRevision;
            return;
        }
        _graphChanges.Add(new GraphChange(GraphRevision, kind, record, property));
    }

    // ---------------------------------------------------------------- draw revisions (per zone)

    private readonly Dictionary<int, long> _zoneDrawRevisions = new();
    private long _allZonesDrawRevision;

    /// <summary>
    /// The <see cref="Revision"/> of the last change that can alter how zone <paramref name="zoneId"/> is drawn: its rooms,
    /// their links (either end in the zone), its labels, or anything every zone draws with (zones, room and link kinds,
    /// styles, bends, a reset). Changes that draw nothing (descriptions, notes, hints, the <c>Modified</c> stamps a save
    /// writes, favourites, other zones' rooms) leave it alone, so a cached drawing of the zone stays valid through them
    /// (see <c>ZoneGeometry</c>). Moving the current room changes nothing in the map.
    /// </summary>
    public long ZoneRevision(int zoneId) =>
        Math.Max(_allZonesDrawRevision, _zoneDrawRevisions.TryGetValue(zoneId, out var r) ? r : 0);

    /// <summary>Records which zones' drawing a change can affect (<see cref="ZoneRevision"/>), at the current revision.</summary>
    private void NoteDrawChange(MapChangeKind kind, MapRecord? record, string? property)
    {
        if (kind == MapChangeKind.Modified && property is nameof(MapRoom.Modified) or nameof(MapRoom.DateAdded) or nameof(MapRoom.UserId)) return;
        switch (record)
        {
            case MapRoom room:
                if (kind == MapChangeKind.Modified)
                {
                    if (property is null or nameof(MapRoom.ZoneId) or nameof(MapRoom.IsDeleted))
                    {
                        // The zone a room is in, and whether it exists, show in other zones too (zone-link stubs).
                        AllZonesChanged();
                        return;
                    }
                    if (!IsDrawnRoomProperty(room, property)) return;
                    ZoneChanged(room.ZoneId);
                    return;
                }
                // Added or removed: its zone, and the zones whose links lead to it (stub or line, labelled with its zone).
                ZoneChanged(room.ZoneId);
                foreach (var e in ExitsTo(room.Id)) ZoneOfRoomChanged(e.FromId);
                return;
            case MapExit exit:
                if (kind == MapChangeKind.Modified && property is null or nameof(MapExit.FromId) or nameof(MapExit.ToId) or nameof(MapExit.Command) or nameof(MapExit.DoorName) or nameof(MapExit.Script) or nameof(MapExit.Distance))
                {
                    // Ends moved (the old ends are no longer known): every zone. Command, door name, script and cost
                    // are not drawn.
                    if (property is null or nameof(MapExit.FromId) or nameof(MapExit.ToId)) AllZonesChanged();
                    else if (property == nameof(MapExit.Command)) ExitEndsChanged(exit); // a command of its own draws a side circle
                    return;
                }
                ExitEndsChanged(exit);
                return;
            case MapLabel label:
                if (kind == MapChangeKind.Modified && property is null or nameof(MapLabel.ZoneId)) AllZonesChanged();
                else ZoneChanged(label.ZoneId);
                return;
            case MapZone:
                if (kind == MapChangeKind.Modified && property is nameof(MapZone.MinX) or nameof(MapZone.MinY) or nameof(MapZone.MinZ)
                    or nameof(MapZone.MaxX) or nameof(MapZone.MaxY) or nameof(MapZone.MaxZ) or nameof(MapZone.Description)
                    or nameof(MapZone.Script) or nameof(MapZone.ZoneFile)) return;
                AllZonesChanged();
                return;
            case MapNote or MapFavorite or MapPortal or MapDirectionRow or MapVersionInfo or MapIcon:
                return;
            default:
                // Kinds, styles, bends (MetaTbl), a reset: anything may look different.
                AllZonesChanged();
                return;
        }
    }

    /// <summary>The room columns that change its drawing (box, fill, markers, label).</summary>
    private static bool IsDrawnRoomProperty(MapRoom room, string? property) => property switch
    {
        nameof(MapRoom.X) or nameof(MapRoom.Y) or nameof(MapRoom.Z) or nameof(MapRoom.Width) or nameof(MapRoom.Height)
            or nameof(MapRoom.KindId) or nameof(MapRoom.Color) or nameof(MapRoom.Flags) or nameof(MapRoom.LabelDir)
            or nameof(MapRoom.StyleId) or nameof(MapRoom.Cost) => true,
        // The label text, when the room has a label.
        nameof(MapRoom.Name) or nameof(MapRoom.ShortName) => room.LabelDir != MapDir.None,
        nameof(MapRoom.Description) or nameof(MapRoom.Hint) or nameof(MapRoom.Script) or nameof(MapRoom.Param)
            or nameof(MapRoom.UserString) or nameof(MapRoom.UserInt) or nameof(MapRoom.Content) or nameof(MapRoom.Vnum)
            or nameof(MapRoom.FKey) or nameof(MapRoom.IconId) or nameof(MapRoom.MetaId) or nameof(MapRoom.Enabled)
            or nameof(MapRoom.ExitX) or nameof(MapRoom.ExitY) or nameof(MapRoom.ExitZ) or nameof(MapRoom.ServerId) => false,
        _ => true,
    };

    /// <summary>The zones of both ends of a link (a link is drawn from its own room, and pairs from either end).</summary>
    private void ExitEndsChanged(MapExit exit)
    {
        ZoneOfRoomChanged(exit.FromId);
        if (exit.ToId != exit.FromId) ZoneOfRoomChanged(exit.ToId);
    }

    /// <summary>Marks the zone of room <paramref name="roomId"/> changed (an unknown room is drawn nowhere).</summary>
    private void ZoneOfRoomChanged(int roomId)
    {
        if (roomId >= 0 && Rooms.Get(roomId) is { } room) ZoneChanged(room.ZoneId);
    }

    private void ZoneChanged(int zoneId) => _zoneDrawRevisions[zoneId] = Revision;

    private void AllZonesChanged() => _allZonesDrawRevision = Revision;

    // ---------------------------------------------------------------- id allocation

    /// <summary>Allocates the next free id for a table, honouring and bumping its <c>VersTbl</c> counter.</summary>
    public int AllocateId(string tableName)
    {
        var column = MapVersionInfo.CounterTables.FirstOrDefault(p => p.Value.Equals(tableName, StringComparison.OrdinalIgnoreCase)).Key
                     ?? throw new ArgumentException($"No id counter for table {tableName}.", nameof(tableName));
        var maxId = tableName.ToUpperInvariant() switch
        {
            "OBJECTTBL" => Rooms.MaxId,
            "EXITTBL" => Exits.MaxId,
            "ZONETBL" => Zones.MaxId,
            "KINDTBL" => RoomKinds.MaxId,
            "EXITKINDTBL" => ExitKinds.MaxId,
            "DRAWTBL" => Labels.MaxId,
            "METATBL" => Metas.MaxId,
            "NOTETBL" => Notes.MaxId,
            "PORTALTBL" => Portals.MaxId,
            "STYLETBL" => Styles.MaxId,
            "ICONTBL" => Icons.MaxId,
            "FAVTBL" => Favorites.MaxId,
            "DIRTBL" => DirectionRows.MaxId,
            _ => -1,
        };
        var id = Math.Max(Math.Max(Version.GetCounter(column), maxId + 1), 1);
        Version.SetCounter(column, id + 1);
        return id;
    }

    // ---------------------------------------------------------------- generic add/remove

    /// <summary>Adds a record to its table. If <paramref name="keepId"/> is false a new id is allocated.</summary>
    public T Add<T>(MapTable<T> table, T record, bool keepId = false) where T : MapRecord
    {
        if (!keepId) record.Id = AllocateId(table.Name);
        else
        {
            // Keep the VersTbl counter ahead of restored ids.
            var column = MapVersionInfo.CounterTables.FirstOrDefault(p => p.Value.Equals(table.Name, StringComparison.OrdinalIgnoreCase)).Key;
            if (column is not null && Version.GetCounter(column) <= record.Id) Version.SetCounter(column, record.Id + 1);
        }
        table.Insert(record);
        IndexAdd(record);
        RaiseChanged(MapChangeKind.Added, record, null);
        return record;
    }

    /// <summary>Removes a record from its table (no cascading; see <see cref="Editing.MapEditor"/> for cMUD-style deletes).</summary>
    public bool Remove<T>(MapTable<T> table, int id) where T : MapRecord
    {
        var record = table.Get(id);
        if (record is null) return false;
        IndexRemove(record);
        table.Delete(id);
        RaiseChanged(MapChangeKind.Removed, record, null);
        return true;
    }

    // ---------------------------------------------------------------- convenience creators

    /// <summary>Creates a room at the given position with cMUD's defaults for new rooms.</summary>
    public MapRoom CreateRoom(int zoneId, int x, int y, int z, string name = "", string description = "")
    {
        var now = Timestamp();
        var room = new MapRoom
        {
            ZoneId = zoneId, X = x, Y = y, Z = z, Name = name, Description = description,
            Modified = now, DateAdded = now, StyleId = -1, UserId = -1, ServerId = 0,
        };
        Add(Rooms, room);
        room.Vnum = room.Id; // cMUD auto-assigns RefNum = ObjId for rooms without a MUD vnum.
        room.FKey = room.Id;
        return room;
    }

    /// <summary>Creates one exit half. Use <see cref="Editing.MapEditor.LinkRooms"/> for two-way links.</summary>
    public MapExit CreateExit(int fromId, int toId, MapDir direction, MapDir arrival = MapDir.None, string command = "")
    {
        var exit = new MapExit
        {
            FromId = fromId, ToId = toId, Direction = direction, ArrivalDirection = arrival, Command = command,
            Flags = ExitFlags.DrawLink, Modified = Timestamp(),
        };
        if (fromId >= 0 && toId >= 0 && Rooms.Get(fromId) is { } f && Rooms.Get(toId) is { } t && f.ZoneId != t.ZoneId)
            exit.Flags |= ExitFlags.ZoneStub;
        return Add(Exits, exit);
    }

    /// <summary>Creates a zone with cMUD's defaults (120-unit rooms, 120 grid).</summary>
    public MapZone CreateZone(string name, int parentId = -1)
    {
        var zone = new MapZone
        {
            Name = name, ParentId = parentId, DefSize = MapZone.DefaultRoomSize, DefSizeY = MapZone.DefaultRoomSize,
            XScale = 1, YScale = 1, Multiplier = 100, Modified = Timestamp(),
        };
        return Add(Zones, zone);
    }

    /// <summary>Adds a note to a room.</summary>
    public MapNote CreateNote(int roomId, string text) =>
        Add(Notes, new MapNote { RoomId = roomId, Text = text, Modified = Timestamp() });

    /// <summary>Adds a text label.</summary>
    public MapLabel CreateLabel(int zoneId, int x, int y, int z, string text, int styleId = 0) =>
        Add(Labels, new MapLabel { ZoneId = zoneId, X = x, Y = y, Z = z, Text = text, StyleId = styleId, Modified = Timestamp() });

    /// <summary>Adds a portal.</summary>
    public MapPortal CreatePortal(string command, int toRoomId, int cost = 0, int zoneId = -1) =>
        Add(Portals, new MapPortal { Command = command, ToId = toRoomId, Cost = cost, ZoneId = zoneId, Modified = Timestamp() });

    /// <summary>cMUD timestamp format for "now".</summary>
    public static string Timestamp() => DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------- lookups

    /// <summary>Exits leaving a room.</summary>
    public IReadOnlyList<MapExit> ExitsFrom(int roomId) => _exitsFrom.TryGetValue(roomId, out var l) ? l : [];

    /// <summary>Exits arriving at a room.</summary>
    public IReadOnlyList<MapExit> ExitsTo(int roomId) => _exitsTo.TryGetValue(roomId, out var l) ? l : [];

    /// <summary>Non-deleted rooms of a zone.</summary>
    public IReadOnlyList<MapRoom> RoomsInZone(int zoneId) => _roomsByZone.TryGetValue(zoneId, out var l) ? l : [];

    /// <summary>Non-deleted rooms with a vnum (<c>RefNum</c>), in any zone.</summary>
    public IReadOnlyList<MapRoom> RoomsByVnum(int vnum) => _roomsByVnum.TryGetValue(vnum, out var l) ? l : [];

    /// <summary>Non-deleted notes of a room.</summary>
    public IEnumerable<MapNote> NotesFor(int roomId) =>
        _notesByRoom.TryGetValue(roomId, out var l) ? l.Where(n => !n.IsDeleted) : [];

    /// <summary>
    /// The favourites (<c>FavTbl</c>) in tree order: each row followed by its children (depth first), siblings by id (the
    /// order they were added). A row whose parent is missing, or that is part of a parent loop, is shown at the top level.
    /// </summary>
    public IReadOnlyList<(MapFavorite Favorite, int Depth)> FavoriteTree()
    {
        var children = new Dictionary<int, List<MapFavorite>>();
        var roots = new List<MapFavorite>();
        foreach (var f in Favorites.OrderBy(f => f.Id))
        {
            if (f.ParentId >= 0 && f.ParentId != f.Id && Favorites.Get(f.ParentId) is not null && !InFavoriteLoop(f))
                AddTo(children, f.ParentId, f, check: false);
            else roots.Add(f);
        }
        var list = new List<(MapFavorite, int)>(Favorites.Count);
        void Walk(MapFavorite f, int depth)
        {
            list.Add((f, depth));
            if (children.TryGetValue(f.Id, out var kids))
                foreach (var k in kids) Walk(k, depth + 1);
        }
        foreach (var r in roots) Walk(r, 0);
        return list;
    }

    /// <summary>The favourites directly under <paramref name="parentId"/> (-1 = the top level), by id.</summary>
    public IReadOnlyList<MapFavorite> FavoriteChildren(int parentId) =>
        FavoriteTree().Where(t => parentId < 0 ? t.Depth == 0 : t.Favorite.ParentId == parentId && t.Depth > 0)
            .Select(t => t.Favorite).ToList();

    /// <summary>The first favourite (lowest id) that names room <paramref name="roomId"/>, or null.</summary>
    public MapFavorite? FavoriteFor(int roomId) =>
        roomId < 0 ? null : Favorites.Where(f => f.RoomId == roomId).MinBy(f => f.Id);

    /// <summary>Every favourite that names room <paramref name="roomId"/>, by id.</summary>
    public IReadOnlyList<MapFavorite> FavoritesFor(int roomId) =>
        roomId < 0 ? [] : Favorites.Where(f => f.RoomId == roomId).OrderBy(f => f.Id).ToList();

    /// <summary>True when following the parents of <paramref name="favorite"/> leads back to it.</summary>
    internal bool InFavoriteLoop(MapFavorite favorite)
    {
        var seen = new HashSet<int> { favorite.Id };
        for (var p = Favorites.Get(favorite.ParentId); p is not null; p = Favorites.Get(p.ParentId))
            if (!seen.Add(p.Id)) return p.Id == favorite.Id;
        return false;
    }

    /// <summary>Labels drawn in a zone.</summary>
    public IEnumerable<MapLabel> LabelsInZone(int zoneId) => Labels.Where(l => l.ZoneId == zoneId);

    /// <summary>Returns the room with this key, if it exists and is not soft-deleted.</summary>
    public MapRoom? GetRoom(int id) => Rooms.Get(id) is { IsDeleted: false } r ? r : null;

    /// <summary>Finds a zone by name (case-insensitive) or numeric id.</summary>
    public MapZone? FindZone(string nameOrId)
    {
        if (int.TryParse(nameOrId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && Zones.Get(id) is { } byId) return byId;
        return Zones.FirstOrDefault(z => z.Name.Equals(nameOrId.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The first exit of <paramref name="roomId"/> in <paramref name="dir"/> (ignoring exits with a command override).</summary>
    public MapExit? FindExit(int roomId, MapDir dir) =>
        ExitsFrom(roomId).FirstOrDefault(e => e.Direction == dir && e.Command.Length == 0)
        ?? ExitsFrom(roomId).FirstOrDefault(e => e.Direction == dir);

    /// <summary>
    /// The map's Door link kind (<paramref name="locked"/>: its Locked Door kind): the first kind, by id, that is a door
    /// (and locked, or not). cMUD's Map Preferences › Strings and Doors edits these two kinds' scripts (the door strings).
    /// Null when the map has none.
    /// </summary>
    public MapExitKind? DoorKind(bool locked) =>
        ExitKinds.OrderBy(k => k.Id).FirstOrDefault(k => k.IsDoor && k.IsLocked == locked);

    /// <summary>How many links (exit halves) use link kind <paramref name="kindId"/>.</summary>
    public int LinksOfKind(int kindId) => Exits.Count(e => e.KindId == kindId);

    /// <summary>The first exit of <paramref name="roomId"/> whose command override equals <paramref name="command"/>.</summary>
    public MapExit? FindExitByCommand(int roomId, string command) =>
        ExitsFrom(roomId).FirstOrDefault(e => e.Command.Length > 0 && e.Command.Equals(command.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Rooms (not deleted) at an exact position.</summary>
    public IEnumerable<MapRoom> RoomsAt(int zoneId, int x, int y, int z) =>
        RoomsInZone(zoneId).Where(r => r.X == x && r.Y == y && r.Z == z);

    /// <summary>
    /// Recomputes the cached zone bounds (<c>MinX..MaxZ</c>) from rooms and labels, with one room size of margin, as
    /// cMUD stores them.
    /// </summary>
    public void RecomputeZoneBounds(MapZone zone)
    {
        var rooms = RoomsInZone(zone.Id);
        if (rooms.Count == 0) return;
        var margin = zone.RoomWidth;
        int minX = int.MaxValue, minY = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue, maxZ = int.MinValue;
        foreach (var r in rooms)
        {
            minX = Math.Min(minX, r.X);
            minY = Math.Min(minY, r.Y);
            minZ = Math.Min(minZ, r.Z);
            maxX = Math.Max(maxX, r.X);
            maxY = Math.Max(maxY, r.Y);
            maxZ = Math.Max(maxZ, r.Z);
        }
        foreach (var l in LabelsInZone(zone.Id))
        {
            minX = Math.Min(minX, l.X);
            minY = Math.Min(minY, l.Y);
            minZ = Math.Min(minZ, l.Z);
            maxX = Math.Max(maxX, l.X + l.Width);
            maxY = Math.Max(maxY, l.Y + l.Height);
            maxZ = Math.Max(maxZ, l.Z);
        }
        zone.MinX = minX - margin;
        zone.MinY = minY - margin;
        zone.MaxX = maxX + margin;
        zone.MaxY = maxY + margin;
        zone.MinZ = minZ;
        zone.MaxZ = maxZ;
    }

    // ---------------------------------------------------------------- index maintenance

    internal void SuspendIndexing() => _indexing = false;

    internal void RebuildIndexes()
    {
        _indexing = true;
        _exitsFrom.Clear();
        _exitsTo.Clear();
        _roomsByZone.Clear();
        _roomsByVnum.Clear();
        _notesByRoom.Clear();
        foreach (var r in Rooms)
        {
            if (r.IsDeleted) continue;
            AddTo(_roomsByZone, r.ZoneId, r, check: false);
            AddTo(_roomsByVnum, r.Vnum, r, check: false, capacity: 1);
        }
        foreach (var e in Exits)
        {
            AddTo(_exitsFrom, e.FromId, e, check: false);
            AddTo(_exitsTo, e.ToId, e, check: false);
        }
        foreach (var n in Notes) AddTo(_notesByRoom, n.RoomId, n, check: false, capacity: 1);
    }

    private void IndexAdd(MapRecord record)
    {
        if (!_indexing) return;
        switch (record)
        {
            case MapRoom r when !r.IsDeleted:
                AddTo(_roomsByZone, r.ZoneId, r);
                AddTo(_roomsByVnum, r.Vnum, r, capacity: 1);
                break;
            case MapExit e:
                AddTo(_exitsFrom, e.FromId, e);
                AddTo(_exitsTo, e.ToId, e);
                break;
            case MapNote n:
                AddTo(_notesByRoom, n.RoomId, n);
                break;
        }
    }

    private void IndexRemove(MapRecord record)
    {
        switch (record)
        {
            case MapRoom r:
                RemoveFrom(_roomsByZone, r.ZoneId, r);
                RemoveFrom(_roomsByVnum, r.Vnum, r);
                break;
            case MapExit e:
                RemoveFrom(_exitsFrom, e.FromId, e);
                RemoveFrom(_exitsTo, e.ToId, e);
                break;
            case MapNote n:
                RemoveFrom(_notesByRoom, n.RoomId, n);
                break;
        }
    }

    internal void OnRoomIndexChanged(MapRoom room, int oldZone)
    {
        if (!_indexing || room.Table is null) return;
        RemoveFrom(_roomsByZone, oldZone, room);
        RemoveFrom(_roomsByZone, room.ZoneId, room);
        RemoveFrom(_roomsByVnum, room.Vnum, room);
        if (!room.IsDeleted)
        {
            AddTo(_roomsByZone, room.ZoneId, room);
            AddTo(_roomsByVnum, room.Vnum, room, capacity: 1);
        }
    }

    internal void OnRoomVnumChanged(MapRoom room, int oldVnum)
    {
        if (!_indexing || room.Table is null) return;
        RemoveFrom(_roomsByVnum, oldVnum, room);
        if (!room.IsDeleted) AddTo(_roomsByVnum, room.Vnum, room, capacity: 1);
    }

    internal void OnExitEndpointsChanged(MapExit exit, int oldFrom, int oldTo)
    {
        if (!_indexing || exit.Table is null) return;
        RemoveFrom(_exitsFrom, oldFrom, exit);
        RemoveFrom(_exitsTo, oldTo, exit);
        AddTo(_exitsFrom, exit.FromId, exit);
        AddTo(_exitsTo, exit.ToId, exit);
    }

    internal void OnNoteRoomChanged(MapNote note, int oldRoom)
    {
        if (!_indexing || note.Table is null) return;
        RemoveFrom(_notesByRoom, oldRoom, note);
        AddTo(_notesByRoom, note.RoomId, note);
    }

    /// <summary>
    /// Adds to an index list. <paramref name="capacity"/> is the new list's: most keys of the vnum and note indexes have one
    /// entry (lists of 4 for each of a large map's rooms held ~0.7 MB of empty slots).
    /// </summary>
    private static void AddTo<T>(Dictionary<int, List<T>> index, int key, T item, bool check = true, int capacity = 4)
    {
        if (!index.TryGetValue(key, out var list)) index[key] = list = new List<T>(capacity);
        if (!check || !list.Contains(item)) list.Add(item);
    }

    private static void RemoveFrom<T>(Dictionary<int, List<T>> index, int key, T item)
    {
        if (!index.TryGetValue(key, out var list)) return;
        list.Remove(item);
        if (list.Count == 0) index.Remove(key);
    }
}

internal interface ITableInfo
{
    string Name { get; }
    bool HasChanges { get; }
}

internal sealed class TableInfo<T>(MapTable<T> table) : ITableInfo where T : MapRecord
{
    public string Name => table.Name;
    public bool HasChanges => table.HasChanges;
}
