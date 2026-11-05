using AzMud.Mapper.Model;

namespace AzMud.Mapper.Editing;

/// <summary>
/// Map editing operations with a simple undo/redo stack. Every operation is expressed as <see cref="IMapEdit"/>s so it can
/// be undone; <see cref="Group"/> merges several operations into one undo step.
/// </summary>
public sealed class MapEditor
{
    private readonly List<IMapEdit> _undo = new();
    private readonly List<IMapEdit> _redo = new();
    private readonly Stack<List<IMapEdit>> _groups = new();
    private readonly Stack<string> _groupNames = new();

    public MapEditor(MapDatabase database) => Database = database;

    public MapDatabase Database { get; }

    /// <summary>Maximum number of undo steps kept.</summary>
    public int MaxUndo { get; set; } = 500;

    /// <summary>When false, operations are applied but not recorded (e.g. bulk automapping).</summary>
    public bool RecordUndo { get; set; } = true;

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string? UndoDescription => _undo.Count > 0 ? _undo[^1].Description : null;
    public string? RedoDescription => _redo.Count > 0 ? _redo[^1].Description : null;

    /// <summary>Raised when the undo/redo state changes.</summary>
    public event EventHandler? UndoStateChanged;

    /// <summary>
    /// The edit lock (the App's Edit map switch, <c>%maplocked</c>): while it returns false nothing may change the map
    /// through this editor, so <see cref="Execute"/> throws <see cref="MapLockedException"/> and <see cref="Undo"/> and
    /// <see cref="Redo"/> do nothing. Null (a standalone editor): always writable.
    /// </summary>
    public Func<bool>? WriteGuard { get; set; }

    /// <summary>True when the map may be changed (<see cref="WriteGuard"/>).</summary>
    public bool CanWrite => WriteGuard?.Invoke() ?? true;

    /// <summary>Throws <see cref="MapLockedException"/> when the map is locked (<see cref="CanWrite"/> false).</summary>
    public void EnsureWritable()
    {
        if (!CanWrite) throw new MapLockedException();
    }

    /// <summary>Applies an edit and records it for undo. Throws <see cref="MapLockedException"/> while the map is locked.</summary>
    public void Execute(IMapEdit edit)
    {
        EnsureWritable();
        using (Database.BeginBatch()) edit.Apply(Database);
        Record(edit);
    }

    private void Record(IMapEdit edit)
    {
        if (!RecordUndo) return;
        if (_groups.Count > 0)
        {
            _groups.Peek().Add(edit);
            return;
        }
        _undo.Add(edit);
        if (_undo.Count > MaxUndo) _undo.RemoveAt(0);
        _redo.Clear();
        UndoStateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Starts a group: every operation until the returned scope is disposed becomes one undo step.</summary>
    public IDisposable Group(string description)
    {
        _groups.Push(new List<IMapEdit>());
        _groupNames.Push(description);
        var batch = Database.BeginBatch();
        return new GroupScope(this, batch);
    }

    private sealed class GroupScope(MapEditor editor, IDisposable batch) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done) return;
            _done = true;
            var edits = editor._groups.Pop();
            var name = editor._groupNames.Pop();
            batch.Dispose();
            // The outermost group keeps its name even for a single edit, so undo reads "Undo Move", not "Undo Set Y".
            if (edits.Count > 0) editor.Record(edits.Count == 1 && editor._groups.Count > 0 ? edits[0] : new CompositeEdit(name, edits));
        }
    }

    public bool Undo()
    {
        if (_undo.Count == 0 || _groups.Count > 0 || !CanWrite) return false;
        var e = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        using (Database.BeginBatch()) e.Revert(Database);
        _redo.Add(e);
        UndoStateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0 || _groups.Count > 0 || !CanWrite) return false;
        var e = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        using (Database.BeginBatch()) e.Apply(Database);
        _undo.Add(e);
        UndoStateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Clears undo and redo history.</summary>
    public void ClearHistory()
    {
        _undo.Clear();
        _redo.Clear();
        UndoStateChanged?.Invoke(this, EventArgs.Empty);
    }

    // ------------------------------------------------------------------ rooms

    /// <summary>Adds a room (cMUD defaults: RefNum = ObjId).</summary>
    public MapRoom AddRoom(int zoneId, int x, int y, int z, string name = "", string description = "", int? vnum = null)
    {
        var id = Database.AllocateId("ObjectTbl");
        var now = MapDatabase.Timestamp();
        var room = new MapRoom
        {
            Id = id, ZoneId = zoneId, X = x, Y = y, Z = z, Name = name, Description = description, Vnum = vnum ?? id, FKey = id,
            Modified = now, DateAdded = now, StyleId = -1, UserId = -1, ServerId = 0,
        };
        Execute(new AddRecordEdit<MapRoom>(Database.Rooms, room, "Add room"));
        return room;
    }

    /// <summary>
    /// Deletes a room the way cMUD does: its own exits are removed and links from other rooms "become unattached stubs"
    /// (self-loops with no reverse and no arrival direction). Its notes and favourites are removed too (the children of a
    /// removed favourite move up to its parent).
    /// </summary>
    public void DeleteRoom(int roomId)
    {
        var room = Database.Rooms.Get(roomId);
        if (room is null) return;
        using var g = Group("Delete room");
        foreach (var inbound in Database.ExitsTo(roomId).Where(e => e.FromId != roomId).ToList())
        {
            SetProperty(inbound, nameof(MapExit.ToId), inbound.FromId);
            SetProperty(inbound, nameof(MapExit.ReverseId), -1);
            SetProperty(inbound, nameof(MapExit.ArrivalDirection), MapDir.None);
            SetProperty(inbound, nameof(MapExit.Tested), false);
        }
        foreach (var exit in Database.ExitsFrom(roomId).ToList())
            Execute(new RemoveRecordEdit<MapExit>(Database.Exits, exit, "Remove exit"));
        foreach (var note in Database.Notes.Where(n => n.RoomId == roomId).ToList())
            Execute(new RemoveRecordEdit<MapNote>(Database.Notes, note, "Remove note"));
        foreach (var fav in Database.FavoritesFor(roomId))
            RemoveFavoriteCore(fav, withChildren: false);
        Execute(new RemoveRecordEdit<MapRoom>(Database.Rooms, room, "Remove room"));
    }

    /// <summary>
    /// Merges rooms into <paramref name="intoId"/> (cMUD Edit › Merge, <c>#MERGE</c>): the kept room keeps its own name
    /// and description; the links, notes and favourites of the merged rooms move to it, links into them are retargeted,
    /// stubs and links duplicated by the kept room are dropped, links between the merged rooms disappear, and the merged
    /// rooms are deleted. One undo step. Returns the number of rooms merged.
    /// </summary>
    public int MergeRooms(int intoId, IEnumerable<int> roomIds)
    {
        if (Database.GetRoom(intoId) is null) return 0;
        var ids = roomIds.Where(id => id != intoId && Database.GetRoom(id) is not null).Distinct().ToList();
        if (ids.Count == 0) return 0;
        using var g = Group("Merge rooms");
        var merged = ids.ToHashSet();
        foreach (var id in ids)
        {
            foreach (var inbound in Database.ExitsTo(id).Where(e => e.FromId != id).ToList())
                SetProperty(inbound, nameof(MapExit.ToId), intoId);
            foreach (var exit in Database.ExitsFrom(id).ToList())
            {
                var stub = exit.IsStub;
                var target = exit.ToId == id || merged.Contains(exit.ToId) ? intoId : exit.ToId;
                var duplicate = Database.ExitsFrom(intoId).FirstOrDefault(x => x.Id != exit.Id && x.Direction == exit.Direction &&
                                                                              x.Command.Equals(exit.Command, StringComparison.OrdinalIgnoreCase));
                if (duplicate is not null && (stub || !duplicate.IsStub && duplicate.ToId == target))
                {
                    RemoveExitKeepingPartner(exit, duplicate);
                    continue;
                }
                if (duplicate is { IsStub: true }) RemoveExitKeepingPartner(duplicate, exit);
                SetProperty(exit, nameof(MapExit.FromId), intoId);
                if (stub) SetProperty(exit, nameof(MapExit.ToId), intoId);
                else if (exit.ToId != target) SetProperty(exit, nameof(MapExit.ToId), target);
            }
            foreach (var note in Database.Notes.Where(n => n.RoomId == id).ToList())
                SetProperty(note, nameof(MapNote.RoomId), intoId);
            foreach (var fav in Database.FavoritesFor(id))
                SetProperty(fav, nameof(MapFavorite.RoomId), intoId);
            DeleteRoom(id);
        }
        // Links between the stacked rooms became links from the room to itself: drop them (stubs stay).
        foreach (var loop in Database.ExitsFrom(intoId).Where(e => e.ToId == intoId && !e.IsStub && e.Tested).ToList())
            if (Database.Exits.Get(loop.Id) is not null && Database.Exits.Get(loop.ReverseId) is { } rev && rev.FromId == intoId && rev.ToId == intoId)
            {
                Execute(new RemoveRecordEdit<MapExit>(Database.Exits, rev, "Remove exit"));
                Execute(new RemoveRecordEdit<MapExit>(Database.Exits, loop, "Remove exit"));
            }
        return ids.Count;
    }

    /// <summary>Removes <paramref name="exit"/>; an exit pointing back at it is re-paired with <paramref name="replacement"/>.</summary>
    private void RemoveExitKeepingPartner(MapExit exit, MapExit replacement)
    {
        foreach (var partner in Database.Exits.Where(e => e.ReverseId == exit.Id).ToList())
            SetProperty(partner, nameof(MapExit.ReverseId), partner.FromId == replacement.ToId ? replacement.Id : -1);
        Execute(new RemoveRecordEdit<MapExit>(Database.Exits, exit, "Remove exit"));
    }

    /// <summary>Moves rooms by a delta (map units for X/Y, levels for Z).</summary>
    public void MoveRooms(IEnumerable<int> roomIds, int dx, int dy, int dz = 0)
    {
        using var g = Group("Move rooms");
        foreach (var id in roomIds)
        {
            if (Database.Rooms.Get(id) is not { } r) continue;
            if (dx != 0) SetProperty(r, nameof(MapRoom.X), r.X + dx);
            if (dy != 0) SetProperty(r, nameof(MapRoom.Y), r.Y + dy);
            if (dz != 0) SetProperty(r, nameof(MapRoom.Z), r.Z + dz);
        }
    }

    /// <summary>Moves a room to an absolute position.</summary>
    public void MoveRoomTo(int roomId, int x, int y, int? z = null)
    {
        if (Database.Rooms.Get(roomId) is not { } r) return;
        using var g = Group("Move room");
        SetProperty(r, nameof(MapRoom.X), x);
        SetProperty(r, nameof(MapRoom.Y), y);
        if (z is { } zz) SetProperty(r, nameof(MapRoom.Z), zz);
    }

    /// <summary>"Move Rooms to Zone": links to rooms left behind become zone links automatically.</summary>
    public void MoveRoomsToZone(IEnumerable<int> roomIds, int zoneId)
    {
        using var g = Group("Move rooms to zone");
        var ids = roomIds.ToHashSet();
        foreach (var id in ids)
            if (Database.Rooms.Get(id) is { } r) SetProperty(r, nameof(MapRoom.ZoneId), zoneId);
        foreach (var id in ids)
        {
            foreach (var e in Database.ExitsFrom(id).Concat(Database.ExitsTo(id)).Distinct().ToList())
            {
                var from = Database.Rooms.Get(e.FromId);
                var to = Database.Rooms.Get(e.ToId);
                if (from is null || to is null || e.IsStub) continue;
                var flags = from.ZoneId != to.ZoneId ? e.Flags | ExitFlags.ZoneStub : e.Flags & ~ExitFlags.ZoneStub;
                SetProperty(e, nameof(MapExit.Flags), flags);
            }
        }
    }

    /// <summary>Sets any public settable property of a record (undoable). Returns false if the value is unchanged.</summary>
    public bool SetProperty(MapRecord record, string propertyName, object? value)
    {
        var edit = new PropertyEdit(record, propertyName, value);
        if (edit.IsNoOp) return false;
        Execute(edit);
        return true;
    }

    /// <summary>Sets a room's fill colour.</summary>
    public void SetRoomColor(int roomId, CmudColor color)
    {
        if (Database.Rooms.Get(roomId) is { } r) SetProperty(r, nameof(MapRoom.Color), color);
    }

    /// <summary>Sets a room's kind.</summary>
    public void SetRoomKind(int roomId, int kindId)
    {
        if (Database.Rooms.Get(roomId) is { } r) SetProperty(r, nameof(MapRoom.KindId), kindId);
    }

    /// <summary>Replaces the notes of a room with one note (empty text removes all notes), like <c>%roomnote(room,text)</c>.</summary>
    public void SetRoomNote(int roomId, string text)
    {
        using var g = Group("Set note");
        var notes = Database.Notes.Where(n => n.RoomId == roomId && !n.IsDeleted).OrderBy(n => n.Id).ToList();
        if (text.Length == 0)
        {
            foreach (var n in notes) Execute(new RemoveRecordEdit<MapNote>(Database.Notes, n, "Remove note"));
            return;
        }
        if (notes.Count == 0)
        {
            AddNote(roomId, text);
            return;
        }
        SetProperty(notes[0], nameof(MapNote.Text), text);
        foreach (var n in notes.Skip(1)) Execute(new RemoveRecordEdit<MapNote>(Database.Notes, n, "Remove note"));
    }

    /// <summary>Adds a note to a room.</summary>
    public MapNote AddNote(int roomId, string text)
    {
        var note = new MapNote { Id = Database.AllocateId("NoteTbl"), RoomId = roomId, Text = text, Modified = MapDatabase.Timestamp() };
        Execute(new AddRecordEdit<MapNote>(Database.Notes, note, "Add note"));
        return note;
    }

    // ------------------------------------------------------------------ links

    /// <summary>
    /// Links two rooms. Creates the forward half (<paramref name="fromId"/> → <paramref name="toId"/> leaving in
    /// <paramref name="direction"/>) and, when <paramref name="twoWay"/>, the reverse half, pairing them via ExitIdTo.
    /// An existing unexplored stub in the same direction is reused.
    /// </summary>
    public (MapExit Forward, MapExit? Back) LinkRooms(int fromId, MapDir direction, int toId, MapDir? arrival = null,
        bool twoWay = true, string command = "", string reverseCommand = "", bool tested = true)
    {
        using var g = Group("Link rooms");
        var arrive = arrival ?? (direction.IsStandard() ? direction.Reverse() : MapDir.None);
        var zoneLink = Database.Rooms.Get(fromId)?.ZoneId != Database.Rooms.Get(toId)?.ZoneId;

        var forward = ReuseStub(fromId, direction, command) ?? CreateExitRecord(fromId, fromId, direction, MapDir.None, command, tested);
        SetProperty(forward, nameof(MapExit.ToId), toId);
        SetProperty(forward, nameof(MapExit.ArrivalDirection), twoWay || arrive.IsStandard() ? arrive : MapDir.None);
        SetProperty(forward, nameof(MapExit.Tested), tested);
        SetProperty(forward, nameof(MapExit.Flags), zoneLink ? ExitFlags.DrawLink | ExitFlags.ZoneStub : ExitFlags.DrawLink);

        MapExit? back = null;
        if (twoWay && fromId != toId)
        {
            var backDir = arrive;
            back = ReuseStub(toId, backDir, reverseCommand)
                   ?? Database.ExitsFrom(toId).FirstOrDefault(e => e.ToId == fromId && e.ReverseId < 0 && e.Direction == backDir)
                   ?? CreateExitRecord(toId, toId, backDir, MapDir.None, reverseCommand, false);
            SetProperty(back, nameof(MapExit.ToId), fromId);
            SetProperty(back, nameof(MapExit.ArrivalDirection), direction);
            SetProperty(back, nameof(MapExit.ReverseId), forward.Id);
            SetProperty(back, nameof(MapExit.Flags), zoneLink ? ExitFlags.DrawLink | ExitFlags.ZoneStub : ExitFlags.DrawLink);
            SetProperty(forward, nameof(MapExit.ReverseId), back.Id);
        }
        else SetProperty(forward, nameof(MapExit.ReverseId), -1);
        return (forward, back);
    }

    /// <summary>Adds an unexplored stub exit (self-loop, untested, no reverse), as cMUD does for exits seen but not walked.</summary>
    public MapExit AddStub(int roomId, MapDir direction, string command = "") =>
        CreateExitRecord(roomId, roomId, direction, MapDir.None, command, tested: false);

    /// <summary>Adds a single exit half without pairing (e.g. <c>%roomportal</c>, which is one-way).</summary>
    public MapExit AddExit(int fromId, int toId, MapDir direction, MapDir arrival = MapDir.None, string command = "", bool tested = true)
    {
        var e = CreateExitRecord(fromId, toId, direction, arrival, command, tested);
        var zoneLink = Database.Rooms.Get(fromId)?.ZoneId != Database.Rooms.Get(toId)?.ZoneId;
        if (zoneLink) SetProperty(e, nameof(MapExit.Flags), ExitFlags.DrawLink | ExitFlags.ZoneStub);
        return e;
    }

    /// <summary>Deletes a link half, and (when <paramref name="bothHalves"/>) its reverse half.</summary>
    public void Unlink(int exitId, bool bothHalves = true)
    {
        var exit = Database.Exits.Get(exitId);
        if (exit is null) return;
        using var g = Group("Delete link");
        var reverse = Database.Exits.Get(exit.ReverseId);
        var metas = new[] { exit.MetaId, reverse?.MetaId ?? -1 };
        if (reverse is not null)
        {
            if (bothHalves) Execute(new RemoveRecordEdit<MapExit>(Database.Exits, reverse, "Remove exit"));
            else
            {
                // The bends stay with the remaining half (both halves share one MetaTbl row).
                var bends = reverse.FromId == exit.ToId ? reverse.Bends : [];
                if (reverse.MetaId <= 0 && exit.MetaId > 0 && bends.Count > 0) SetProperty(reverse, nameof(MapExit.MetaId), exit.MetaId);
                SetProperty(reverse, nameof(MapExit.ReverseId), -1);
                Execute(new RemoveRecordEdit<MapExit>(Database.Exits, exit, "Remove exit"));
                KeepBends(reverse, bends);
                RemoveUnreferencedMetas(metas);
                return;
            }
        }
        Execute(new RemoveRecordEdit<MapExit>(Database.Exits, exit, "Remove exit"));
        RemoveUnreferencedMetas(metas);
    }

    /// <summary>Makes a link one-way from this half: the reverse half is removed.</summary>
    public void MakeOneWay(int exitId)
    {
        var exit = Database.Exits.Get(exitId);
        if (exit is null) return;
        using var g = Group("One way");
        var bends = exit.Bends;
        if (Database.Exits.Get(exit.ReverseId) is { } rev && rev.FromId == exit.ToId)
        {
            // The bends stay with the remaining half (both halves share one MetaTbl row).
            if (exit.MetaId <= 0 && rev.MetaId > 0 && bends.Count > 0) SetProperty(exit, nameof(MapExit.MetaId), rev.MetaId);
            Execute(new RemoveRecordEdit<MapExit>(Database.Exits, rev, "Remove exit"));
            RemoveUnreferencedMetas([rev.MetaId]);
        }
        SetProperty(exit, nameof(MapExit.ReverseId), -1);
        KeepBends(exit, bends);
    }

    /// <summary>Marks a link half as a door (kind 1) or locked door (kind 2), optionally naming the door (<c>#DOOR</c>).</summary>
    public void SetDoor(int exitId, int kindId = 1, string? doorName = null)
    {
        var exit = Database.Exits.Get(exitId);
        if (exit is null) return;
        using var g = Group("Set door");
        SetProperty(exit, nameof(MapExit.KindId), kindId);
        if (doorName is not null) SetProperty(exit, nameof(MapExit.DoorName), doorName);
    }

    /// <summary>
    /// Makes a one-way link two-way again: adds (or pairs) the reverse half, which leaves the destination on the side the
    /// link arrives at. Returns the reverse half, or null for stubs, self-loops and links without a reverse direction.
    /// </summary>
    public MapExit? MakeTwoWay(int exitId)
    {
        var exit = Database.Exits.Get(exitId);
        if (exit is null || exit.IsStub || exit.IsLoop) return null;
        if (Database.Exits.Get(exit.ReverseId) is { } paired && paired.FromId == exit.ToId) return paired;
        var backDir = exit.ArrivalDirection.IsStandard() ? exit.ArrivalDirection : exit.Direction.Reverse();
        if (!backDir.IsStandard()) return null;
        using var g = Group("Two way");
        var back = Database.ExitsFrom(exit.ToId).FirstOrDefault(e => e.ToId == exit.FromId && e.ReverseId < 0 && !e.IsStub && e.Id != exit.Id)
                   ?? ReuseStub(exit.ToId, backDir, "")
                   ?? CreateExitRecord(exit.ToId, exit.ToId, backDir, MapDir.None, "", exit.Tested);
        SetProperty(back, nameof(MapExit.ToId), exit.FromId);
        SetProperty(back, nameof(MapExit.ArrivalDirection), exit.Direction);
        SetProperty(back, nameof(MapExit.ReverseId), exit.Id);
        SetProperty(back, nameof(MapExit.Flags), exit.Flags);
        SetProperty(exit, nameof(MapExit.ReverseId), back.Id);
        if (!exit.ArrivalDirection.IsStandard()) SetProperty(exit, nameof(MapExit.ArrivalDirection), backDir);
        return back;
    }

    // ------------------------------------------------------------------ link bends and ends

    /// <summary>The bend points of a link (<c>MetaTbl</c>), in order from the exit's <c>FromID</c>; empty when straight.</summary>
    public IReadOnlyList<(int X, int Y)> GetBends(int exitId) => Database.Exits.Get(exitId)?.Bends ?? [];

    /// <summary>
    /// Replaces the bend points of a link (both halves of a two-way link), given in order from the exit's
    /// <c>FromID</c>, as cMUD stores them: one <c>MetaTbl</c> row (<c>DrawData</c> = <see cref="MapMeta.EncodePoints"/>,
    /// <c>HasData = 'Y'</c>) whose id is the <c>MetaID</c> of both halves, ordered from the <c>FromID</c> of the lower
    /// half. No points straightens the link: <c>MetaID = -1</c> and the row is deleted. One undo step; false when
    /// nothing changed.
    /// </summary>
    public bool SetBends(int exitId, IReadOnlyList<(int X, int Y)> points)
    {
        if (Database.Exits.Get(exitId) is not { } exit || exit.Bends.SequenceEqual(points)) return false;
        using var g = Group(points.Count == 0 ? "Straighten link" : "Set bends");
        SetBendsCore(exit, points);
        return true;
    }

    /// <summary>Inserts a bend at <paramref name="index"/> (0 = next to the exit's <c>FromID</c>). Returns the index used, or -1.</summary>
    public int AddBend(int exitId, int index, int x, int y)
    {
        if (Database.Exits.Get(exitId) is not { } exit) return -1;
        var bends = exit.Bends.ToList();
        index = Math.Clamp(index, 0, bends.Count);
        bends.Insert(index, (x, y));
        using var g = Group("Add bend");
        SetBendsCore(exit, bends);
        return index;
    }

    /// <summary>Moves bend <paramref name="index"/> of a link (a drag: one undo step). False when out of range or unchanged.</summary>
    public bool MoveBend(int exitId, int index, int x, int y)
    {
        if (Database.Exits.Get(exitId) is not { } exit) return false;
        var bends = exit.Bends.ToList();
        if (index < 0 || index >= bends.Count || bends[index] == (x, y)) return false;
        bends[index] = (x, y);
        using var g = Group("Move bend");
        SetBendsCore(exit, bends);
        return true;
    }

    /// <summary>Removes bend <paramref name="index"/> of a link (the last one straightens it). False when out of range.</summary>
    public bool RemoveBend(int exitId, int index)
    {
        if (Database.Exits.Get(exitId) is not { } exit) return false;
        var bends = exit.Bends.ToList();
        if (index < 0 || index >= bends.Count) return false;
        bends.RemoveAt(index);
        using var g = Group("Remove bend");
        SetBendsCore(exit, bends);
        return true;
    }

    /// <summary>Removes every bend of a link ("Straighten Link"). False when it had none.</summary>
    public bool StraightenLink(int exitId) => SetBends(exitId, []);

    private void SetBendsCore(MapExit exit, IReadOnlyList<(int X, int Y)> points)
    {
        var reverse = exit.Reverse;
        var halves = reverse is null ? new[] { exit } : [exit, reverse];
        var old = halves.Select(h => h.MetaId).Where(id => id > 0).Distinct().ToList();
        var (meta, _) = exit.BendSource;
        // A row that other links use too (never seen in cMUD maps) is left to them: this link gets its own.
        if (meta is not null && Database.Exits.Any(e => e.MetaId == meta.Id && !halves.Contains(e))) meta = null;
        if (points.Count == 0)
        {
            foreach (var h in halves)
                if (h.MetaId > 0) SetProperty(h, nameof(MapExit.MetaId), -1);
            RemoveUnreferencedMetas(old);
            return;
        }
        var owner = reverse is not null && reverse.Id < exit.Id ? reverse : exit;
        var stored = ReferenceEquals(owner, exit) ? points : points.Reverse().ToList();
        if (meta is null)
        {
            meta = new MapMeta
            {
                Id = Database.AllocateId("MetaTbl"), DrawData = MapMeta.EncodePoints(stored), HasData = true,
                Modified = MapDatabase.Timestamp(),
            };
            Execute(new AddRecordEdit<MapMeta>(Database.Metas, meta, "Add bends"));
        }
        else
        {
            SetProperty(meta, nameof(MapMeta.DrawData), MapMeta.EncodePoints(stored, meta.DrawData?.StoredAsText ?? true));
            SetProperty(meta, nameof(MapMeta.HasData), true);
        }
        foreach (var h in halves) SetProperty(h, nameof(MapExit.MetaId), meta.Id);
        RemoveUnreferencedMetas(old);
    }

    /// <summary>After the other half of a link was removed, keeps the bends of <paramref name="exit"/> in the same order.</summary>
    private void KeepBends(MapExit exit, IReadOnlyList<(int X, int Y)> bends)
    {
        if (bends.Count > 0 && !exit.Bends.SequenceEqual(bends)) SetBendsCore(exit, bends);
    }

    /// <summary>Deletes the MetaTbl rows among <paramref name="metaIds"/> that no exit references any more.</summary>
    private void RemoveUnreferencedMetas(IEnumerable<int> metaIds)
    {
        foreach (var id in metaIds.Where(id => id > 0).Distinct().ToList())
            if (Database.Metas.Get(id) is { } meta && !Database.Exits.Any(e => e.MetaId == id))
                Execute(new RemoveRecordEdit<MapMeta>(Database.Metas, meta, "Remove bends"));
    }

    /// <summary>
    /// Moves the end of a link that is at room <paramref name="atRoomId"/> to room <paramref name="toRoomId"/> (dragging
    /// a link's end in the map). The link keeps its kind, door, command, tested flag and bends. For a two-way link the
    /// reverse half moves with it (it leaves, or arrives at, the new room), so the pair stays consistent. The end
    /// attaches on <paramref name="side"/>, or on the side it used before when null; an unexplored stub of the new room on
    /// that side is removed (the link replaces it). A link cannot be moved onto the room at its other end. One undo step.
    /// </summary>
    public bool MoveLinkEnd(int exitId, int atRoomId, int toRoomId, MapDir? side = null)
    {
        if (Database.Exits.Get(exitId) is not { } exit || exit.IsStub || exit.FromId == exit.ToId) return false;
        if (Database.GetRoom(toRoomId) is null) return false;
        var moveTo = atRoomId == exit.ToId;
        if (!moveTo && atRoomId != exit.FromId) return false;
        if (toRoomId == (moveTo ? exit.FromId : exit.ToId)) return false;
        var reverse = exit.Reverse;
        var oldSide = moveTo ? exit.ArrivalDirection : exit.Direction;
        if (toRoomId == atRoomId && (side is null || side == oldSide)) return false;
        using var g = Group("Move link end");
        if (moveTo)
        {
            SetProperty(exit, nameof(MapExit.ToId), toRoomId);
            if (side is { } arrive) SetProperty(exit, nameof(MapExit.ArrivalDirection), arrive);
            if (reverse is not null)
            {
                SetProperty(reverse, nameof(MapExit.FromId), toRoomId);
                if (side is { } leave) SetProperty(reverse, nameof(MapExit.Direction), leave);
                RemoveReplacedStub(toRoomId, reverse);
            }
        }
        else
        {
            SetProperty(exit, nameof(MapExit.FromId), toRoomId);
            if (side is { } leave) SetProperty(exit, nameof(MapExit.Direction), leave);
            if (reverse is not null)
            {
                SetProperty(reverse, nameof(MapExit.ToId), toRoomId);
                if (side is { } arrive) SetProperty(reverse, nameof(MapExit.ArrivalDirection), arrive);
            }
            RemoveReplacedStub(toRoomId, exit);
        }
        UpdateZoneLinkFlag(exit);
        if (reverse is not null) UpdateZoneLinkFlag(reverse);
        return true;
    }

    /// <summary>Removes an unexplored stub of <paramref name="roomId"/> in the direction (and command) of <paramref name="link"/>.</summary>
    private void RemoveReplacedStub(int roomId, MapExit link)
    {
        var stub = Database.ExitsFrom(roomId).FirstOrDefault(e => e.Id != link.Id && e.ToId == e.FromId && e.IsStub &&
                                                                  e.Direction == link.Direction &&
                                                                  e.Command.Equals(link.Command, StringComparison.OrdinalIgnoreCase));
        if (stub is not null) Execute(new RemoveRecordEdit<MapExit>(Database.Exits, stub, "Remove exit"));
    }

    /// <summary>Sets or clears the zone-link flag of a link half from the zones of its rooms.</summary>
    private void UpdateZoneLinkFlag(MapExit e)
    {
        if (e.IsStub || Database.GetRoom(e.FromId) is not { } from || Database.GetRoom(e.ToId) is not { } to) return;
        SetProperty(e, nameof(MapExit.Flags), from.ZoneId != to.ZoneId ? e.Flags | ExitFlags.ZoneStub : e.Flags & ~ExitFlags.ZoneStub);
    }

    // ------------------------------------------------------------------ cut, copy, paste

    /// <summary>
    /// Paste after Copy (the room menu): copies of <paramref name="roomIds"/> in zone <paramref name="zoneId"/>, shifted so
    /// the first room lands on (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) and the others keep their
    /// places around it, with the links between them (their kinds, door names and commands) copied too; links to rooms
    /// outside the copy are not. The copies keep the rooms' text, kind, colour, size, cost and flags, but not the MUD's
    /// room number (vnum 0 and no real-vnum flag: two rooms with one vnum would confuse the tracker). One undo step. Returns
    /// the new rooms (the first is the first room's copy). How cMUD copies rooms is not documented: INFERRED.
    /// </summary>
    public IReadOnlyList<MapRoom> CopyRooms(IReadOnlyList<int> roomIds, int zoneId, int x, int y, int z)
    {
        var rooms = roomIds.Distinct().Select(id => Database.GetRoom(id)).OfType<MapRoom>().ToList();
        if (rooms.Count == 0 || Database.Zones.Get(zoneId) is null) return [];
        using var g = Group(rooms.Count == 1 ? "Paste room" : "Paste rooms");
        var anchor = rooms[0];
        var copies = new Dictionary<int, MapRoom>();
        foreach (var r in rooms)
        {
            var c = AddRoom(zoneId, x + r.X - anchor.X, y + r.Y - anchor.Y, z + r.Z - anchor.Z, r.Name, r.Description, 0);
            SetProperty(c, nameof(MapRoom.ShortName), r.ShortName);
            SetProperty(c, nameof(MapRoom.KindId), r.KindId);
            SetProperty(c, nameof(MapRoom.Color), r.Color);
            SetProperty(c, nameof(MapRoom.Width), r.Width);
            SetProperty(c, nameof(MapRoom.Height), r.Height);
            SetProperty(c, nameof(MapRoom.Cost), r.Cost);
            SetProperty(c, nameof(MapRoom.LabelDir), r.LabelDir);
            SetProperty(c, nameof(MapRoom.Flags), r.Flags & ~RoomFlags.RealVnum);
            copies[r.Id] = c;
        }
        var exitCopies = new Dictionary<int, MapExit>();
        foreach (var r in rooms)
            foreach (var e in Database.ExitsFrom(r.Id).Where(e => !e.IsStub && copies.ContainsKey(e.ToId)).ToList())
            {
                var c = AddExit(copies[r.Id].Id, copies[e.ToId].Id, e.Direction, e.ArrivalDirection, e.Command, e.Tested);
                SetProperty(c, nameof(MapExit.KindId), e.KindId);
                SetProperty(c, nameof(MapExit.DoorName), e.DoorName);
                SetProperty(c, nameof(MapExit.Flags), e.Flags);
                exitCopies[e.Id] = c;
            }
        foreach (var (originalId, copy) in exitCopies)
            if (Database.Exits.Get(originalId) is { } original && exitCopies.TryGetValue(original.ReverseId, out var reverse))
                SetProperty(copy, nameof(MapExit.ReverseId), reverse.Id);
        return rooms.Select(r => copies[r.Id]).ToList();
    }

    /// <summary>
    /// Paste after Cut: moves <paramref name="roomIds"/> to zone <paramref name="zoneId"/> so the first room lands on
    /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), the others keeping their places around it; their
    /// links go with them. One undo step.
    /// </summary>
    public void PlaceRooms(IReadOnlyList<int> roomIds, int zoneId, int x, int y, int z)
    {
        var rooms = roomIds.Distinct().Select(id => Database.GetRoom(id)).OfType<MapRoom>().ToList();
        if (rooms.Count == 0 || Database.Zones.Get(zoneId) is null) return;
        using var g = Group(rooms.Count == 1 ? "Move room" : "Move rooms");
        var anchor = rooms[0];
        int dx = x - anchor.X, dy = y - anchor.Y, dz = z - anchor.Z;
        if (rooms.Any(r => r.ZoneId != zoneId)) MoveRoomsToZone(rooms.Select(r => r.Id).ToList(), zoneId);
        foreach (var r in rooms)
        {
            SetProperty(r, nameof(MapRoom.X), r.X + dx);
            SetProperty(r, nameof(MapRoom.Y), r.Y + dy);
            SetProperty(r, nameof(MapRoom.Z), r.Z + dz);
        }
    }

    // ------------------------------------------------------------------ levels

    /// <summary>
    /// Moves rooms (and labels) to level <paramref name="level"/> (Z), shifted by <paramref name="dx"/>/<paramref name="dy"/>
    /// map units: the mapper's Move dialog. Links to rooms left on the old level become cross-level links. One undo step.
    /// </summary>
    public void MoveObjectsToLevel(IEnumerable<int> roomIds, IEnumerable<int> labelIds, int level, int dx = 0, int dy = 0)
    {
        using var g = Group("Move to level");
        foreach (var id in roomIds.Distinct().ToList())
        {
            if (Database.Rooms.Get(id) is not { } r) continue;
            if (dx != 0) SetProperty(r, nameof(MapRoom.X), r.X + dx);
            if (dy != 0) SetProperty(r, nameof(MapRoom.Y), r.Y + dy);
            SetProperty(r, nameof(MapRoom.Z), level);
        }
        foreach (var id in labelIds.Distinct().ToList())
        {
            if (Database.Labels.Get(id) is not { } l) continue;
            if (dx != 0) SetProperty(l, nameof(MapLabel.X), l.X + dx);
            if (dy != 0) SetProperty(l, nameof(MapLabel.Y), l.Y + dy);
            SetProperty(l, nameof(MapLabel.Z), level);
        }
    }

    /// <summary>Moves rooms and labels by the same delta as one undo step (dragging a selection on the map).</summary>
    public void MoveObjects(IEnumerable<int> roomIds, IEnumerable<int> labelIds, int dx, int dy, int dz = 0)
    {
        if (dx == 0 && dy == 0 && dz == 0) return;
        using var g = Group("Move");
        MoveRooms(roomIds, dx, dy, dz);
        foreach (var id in labelIds)
        {
            if (Database.Labels.Get(id) is not { } l) continue;
            if (dx != 0) SetProperty(l, nameof(MapLabel.X), l.X + dx);
            if (dy != 0) SetProperty(l, nameof(MapLabel.Y), l.Y + dy);
            if (dz != 0) SetProperty(l, nameof(MapLabel.Z), l.Z + dz);
        }
    }

    // ------------------------------------------------------------------ zones, labels, portals

    /// <summary>Adds a zone.</summary>
    public MapZone AddZone(string name, int parentId = -1)
    {
        var zone = new MapZone
        {
            Id = Database.AllocateId("ZoneTbl"), Name = name, ParentId = parentId, DefSize = MapZone.DefaultRoomSize,
            DefSizeY = MapZone.DefaultRoomSize, XScale = 1, YScale = 1, Multiplier = 100, Modified = MapDatabase.Timestamp(),
        };
        Execute(new AddRecordEdit<MapZone>(Database.Zones, zone, "Add zone"));
        return zone;
    }

    /// <summary>
    /// Deletes a zone (cMUD's Zone › Delete Zone) with its rooms (each as <see cref="DeleteRoom"/> does: links into them from
    /// other zones become stubs) and labels; its child zones move up to its parent and portals restricted to it become
    /// usable everywhere. One undo step. Returns false when there is no such zone.
    /// </summary>
    public bool DeleteZone(int zoneId)
    {
        if (Database.Zones.Get(zoneId) is not { } zone) return false;
        using var g = Group("Delete zone");
        foreach (var room in Database.RoomsInZone(zoneId).ToList()) DeleteRoom(room.Id);
        foreach (var label in Database.LabelsInZone(zoneId).ToList())
            Execute(new RemoveRecordEdit<MapLabel>(Database.Labels, label, "Delete label"));
        foreach (var child in Database.Zones.Where(z => z.ParentId == zoneId).ToList())
            SetProperty(child, nameof(MapZone.ParentId), zone.ParentId);
        foreach (var portal in Database.Portals.Where(p => p.ZoneId == zoneId).ToList())
            SetProperty(portal, nameof(MapPortal.ZoneId), -1);
        Execute(new RemoveRecordEdit<MapZone>(Database.Zones, zone, "Remove zone"));
        return true;
    }

    /// <summary>Adds a text label.</summary>
    public MapLabel AddLabel(int zoneId, int x, int y, int z, string text, int styleId = 0)
    {
        var label = new MapLabel
        {
            Id = Database.AllocateId("DrawTbl"), ZoneId = zoneId, X = x, Y = y, Z = z, Text = text, StyleId = styleId,
            Modified = MapDatabase.Timestamp(),
        };
        Execute(new AddRecordEdit<MapLabel>(Database.Labels, label, "Add label"));
        return label;
    }

    /// <summary>Deletes a label.</summary>
    public void DeleteLabel(int labelId)
    {
        if (Database.Labels.Get(labelId) is { } l) Execute(new RemoveRecordEdit<MapLabel>(Database.Labels, l, "Delete label"));
    }

    /// <summary>Adds or retargets a portal (<c>#PORTAL name room</c>).</summary>
    public MapPortal SetPortal(string command, int toRoomId, int cost = 0, int zoneId = -1)
    {
        var existing = Database.Portals.FirstOrDefault(p => p.Command.Equals(command, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            SetProperty(existing, nameof(MapPortal.ToId), toRoomId);
            return existing;
        }
        var portal = new MapPortal
        {
            Id = Database.AllocateId("PortalTbl"), Command = command, ToId = toRoomId, Cost = cost, ZoneId = zoneId,
            Modified = MapDatabase.Timestamp(),
        };
        Execute(new AddRecordEdit<MapPortal>(Database.Portals, portal, "Add portal"));
        return portal;
    }

    /// <summary>Removes a portal (<c>#UNPORTAL</c>).</summary>
    public bool RemovePortal(string command)
    {
        var p = Database.Portals.FirstOrDefault(x => x.Command.Equals(command, StringComparison.OrdinalIgnoreCase));
        if (p is null) return false;
        Execute(new RemoveRecordEdit<MapPortal>(Database.Portals, p, "Remove portal"));
        return true;
    }

    // ------------------------------------------------------------------ link kinds

    /// <summary>
    /// Adds a link kind (<c>ExitKindTbl</c>, a custom exit type): a normal line by default; <paramref name="flags"/> as the
    /// table's (<see cref="MapExitKind.DoorFlag"/>, <see cref="MapExitKind.LockedFlag"/>). One undo step.
    /// </summary>
    public MapExitKind AddExitKind(string name, int flags = 0, string script = "")
    {
        var kind = new MapExitKind
        {
            Id = Database.AllocateId("ExitKindTbl"), Name = name, Flags = flags, Script = script, Modified = MapDatabase.Timestamp(),
        };
        Execute(new AddRecordEdit<MapExitKind>(Database.ExitKinds, kind, "Add link kind"));
        return kind;
    }

    /// <summary>
    /// Removes a link kind; the links of that kind become Normal Exit links (kind 0). Kind 0 itself cannot be removed.
    /// One undo step. Returns false when there is no such kind (or it is kind 0).
    /// </summary>
    public bool RemoveExitKind(int kindId)
    {
        if (kindId == 0 || Database.ExitKinds.Get(kindId) is not { } kind) return false;
        using var g = Group("Remove link kind");
        foreach (var exit in Database.Exits.Where(e => e.KindId == kindId).ToList()) SetProperty(exit, nameof(MapExit.KindId), 0);
        foreach (var child in Database.ExitKinds.Where(k => k.ParentId == kindId).ToList()) SetProperty(child, nameof(MapExitKind.ParentId), kind.ParentId);
        Execute(new RemoveRecordEdit<MapExitKind>(Database.ExitKinds, kind, "Remove link kind"));
        return true;
    }

    // ------------------------------------------------------------------ room types

    /// <summary>
    /// Adds a room type (<c>KindTbl</c>, cMUD's room kind): number <paramref name="id"/> when given (it must be free and 1
    /// or more: scripts and GMCP terrain lists set types by number), else the next free one. One undo step.
    /// </summary>
    public MapRoomKind AddRoomKind(string name, int? id = null, CmudColor? color = null, string description = "")
    {
        if (id is { } n && (n < 1 || Database.RoomKinds.Contains(n)))
            throw new ArgumentException(n < 1 ? "Room type numbers start at 1 (0 is the default type)." : $"Room type {n} already exists.", nameof(id));
        var kind = new MapRoomKind
        {
            Name = name, Description = description, Color = color ?? CmudColor.None, Modified = MapDatabase.Timestamp(),
        };
        kind.Id = id ?? Database.AllocateId("KindTbl");
        Execute(new AddRecordEdit<MapRoomKind>(Database.RoomKinds, kind, "Add room type"));
        return kind;
    }

    /// <summary>
    /// Removes a room type; its rooms become type 0 (the default) and its child types move to its parent. Type 0 itself
    /// cannot be removed. One undo step. False when there is no such type (or it is 0).
    /// </summary>
    public bool RemoveRoomKind(int kindId)
    {
        if (kindId == 0 || Database.RoomKinds.Get(kindId) is not { } kind) return false;
        using var g = Group("Remove room type");
        foreach (var room in Database.Rooms.Where(r => r.KindId == kindId).ToList()) SetProperty(room, nameof(MapRoom.KindId), 0);
        foreach (var child in Database.RoomKinds.Where(k => k.ParentId == kindId).ToList()) SetProperty(child, nameof(MapRoomKind.ParentId), kind.ParentId);
        Execute(new RemoveRecordEdit<MapRoomKind>(Database.RoomKinds, kind, "Remove room type"));
        return true;
    }

    /// <summary>
    /// Gives room type <paramref name="kindId"/> the number <paramref name="newId"/> (free, 1 or more), with its rooms and
    /// child types: for lining a map's types up with a script's list (the user's GMCP terrain list sets types by
    /// position). One undo step. False when there is no such type, it is type 0, or the number is taken.
    /// </summary>
    public bool RenumberRoomKind(int kindId, int newId)
    {
        if (kindId == newId) return Database.RoomKinds.Contains(kindId);
        if (kindId == 0 || newId < 1 || Database.RoomKinds.Contains(newId) || Database.RoomKinds.Get(kindId) is not { } old) return false;
        using var g = Group("Renumber room type");
        var copy = new MapRoomKind
        {
            Name = old.Name, Description = old.Description, IconId = old.IconId, Color = old.Color, MetaId = old.MetaId, Dx = old.Dx,
            Dy = old.Dy, Ref = old.Ref, Flags = old.Flags, Script = old.Script, UserId = old.UserId, StyleId = old.StyleId,
            ParentId = old.ParentId, DrawDefault = old.DrawDefault, Pen = old.Pen, Modified = MapDatabase.Timestamp(),
        };
        foreach (var (column, value) in old.ExtraColumns) copy.SetExtraColumn(column, value);
        copy.Id = newId;
        Execute(new AddRecordEdit<MapRoomKind>(Database.RoomKinds, copy, "Renumber room type"));
        foreach (var room in Database.Rooms.Where(r => r.KindId == kindId).ToList()) SetProperty(room, nameof(MapRoom.KindId), newId);
        foreach (var child in Database.RoomKinds.Where(k => k.ParentId == kindId).ToList()) SetProperty(child, nameof(MapRoomKind.ParentId), newId);
        Execute(new RemoveRecordEdit<MapRoomKind>(Database.RoomKinds, old, "Renumber room type"));
        return true;
    }

    // ------------------------------------------------------------------ favourites

    /// <summary>
    /// "Add To Favorites": adds room <paramref name="roomId"/> to the favourites (<c>FavTbl</c>, <c>KindID</c> 0) under
    /// <paramref name="parentId"/> (-1 = the top level; a missing parent means the top level too). A room can be a
    /// favourite more than once, as in cMUD's table. One undo step.
    /// </summary>
    public MapFavorite AddFavorite(int roomId, string name, int parentId = -1) =>
        AddFavoriteRow(name, roomId, MapFavorite.RoomKind, parentId, "Add favourite");

    /// <summary>Adds a favourites folder (a row with <c>ObjID</c> -1 and <c>KindID</c> -1). One undo step.</summary>
    public MapFavorite AddFavoriteFolder(string name, int parentId = -1) =>
        AddFavoriteRow(name, -1, MapFavorite.FolderKind, parentId, "Add favourite folder");

    private MapFavorite AddFavoriteRow(string name, int roomId, int kind, int parentId, string description)
    {
        var fav = new MapFavorite
        {
            Id = Database.AllocateId("FavTbl"), Name = name.Trim(), RoomId = roomId, KindId = kind,
            ParentId = Database.Favorites.Get(parentId) is not null ? parentId : -1,
        };
        Execute(new AddRecordEdit<MapFavorite>(Database.Favorites, fav, description));
        return fav;
    }

    /// <summary>Renames a favourite or folder (the list's Rename command). False when it does not exist or is unchanged.</summary>
    public bool RenameFavorite(int favoriteId, string name)
    {
        if (Database.Favorites.Get(favoriteId) is not { } fav) return false;
        using var g = Group("Rename favourite");
        return SetProperty(fav, nameof(MapFavorite.Name), name.Trim());
    }

    /// <summary>
    /// Moves a favourite or folder under <paramref name="parentId"/> (-1 = the top level): a drag and drop in the tree.
    /// Refused (false) when the parent does not exist or is the favourite itself or one of its descendants.
    /// </summary>
    public bool MoveFavorite(int favoriteId, int parentId)
    {
        if (Database.Favorites.Get(favoriteId) is not { } fav) return false;
        if (parentId >= 0)
        {
            if (Database.Favorites.Get(parentId) is null) return false;
            for (var p = Database.Favorites.Get(parentId); p is not null; p = Database.Favorites.Get(p.ParentId))
                if (p.Id == favoriteId) return false;
        }
        else parentId = -1;
        using var g = Group("Move favourite");
        return SetProperty(fav, nameof(MapFavorite.ParentId), parentId);
    }

    /// <summary>
    /// Removes a favourite or folder. Its children move up to its parent (nothing else is lost), unless
    /// <paramref name="withChildren"/> is set, which removes the whole branch. One undo step; false when it does not exist.
    /// </summary>
    public bool RemoveFavorite(int favoriteId, bool withChildren = false)
    {
        if (Database.Favorites.Get(favoriteId) is not { } fav) return false;
        using var g = Group(fav.IsFolder ? "Remove favourite folder" : "Remove favourite");
        RemoveFavoriteCore(fav, withChildren);
        return true;
    }

    private void RemoveFavoriteCore(MapFavorite fav, bool withChildren, HashSet<int>? removing = null)
    {
        if (Database.Favorites.Get(fav.Id) is null) return;
        removing ??= [];
        if (!removing.Add(fav.Id)) return; // a parent loop in the file
        foreach (var child in Database.Favorites.Where(f => f.ParentId == fav.Id && !removing.Contains(f.Id)).OrderBy(f => f.Id).ToList())
        {
            if (withChildren) RemoveFavoriteCore(child, withChildren: true, removing);
            else SetProperty(child, nameof(MapFavorite.ParentId), fav.ParentId == child.Id ? -1 : fav.ParentId);
        }
        Execute(new RemoveRecordEdit<MapFavorite>(Database.Favorites, fav, "Remove favourite"));
    }

    // ------------------------------------------------------------------ helpers

    private MapExit? ReuseStub(int roomId, MapDir dir, string command) =>
        Database.ExitsFrom(roomId).FirstOrDefault(e => e.IsStub && e.Direction == dir &&
                                                       (command.Length == 0 || e.Command.Equals(command, StringComparison.OrdinalIgnoreCase)));

    private MapExit CreateExitRecord(int fromId, int toId, MapDir dir, MapDir arrival, string command, bool tested)
    {
        var exit = new MapExit
        {
            Id = Database.AllocateId("ExitTbl"), FromId = fromId, ToId = toId, Direction = dir, ArrivalDirection = arrival,
            Command = command, Tested = tested, Flags = ExitFlags.DrawLink, Modified = MapDatabase.Timestamp(),
        };
        Execute(new AddRecordEdit<MapExit>(Database.Exits, exit, "Add exit"));
        return exit;
    }
}

/// <summary>An edit was refused because the map is locked (the App's Edit map switch is off, <c>%maplocked</c>).</summary>
public sealed class MapLockedException() : InvalidOperationException(DefaultMessage)
{
    /// <summary>What the user is told.</summary>
    public const string DefaultMessage = "The map is locked: turn on Edit map to change it.";
}
