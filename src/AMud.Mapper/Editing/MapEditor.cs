using AMud.Mapper.Model;

namespace AMud.Mapper.Editing;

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

    /// <summary>Applies an edit and records it for undo.</summary>
    public void Execute(IMapEdit edit)
    {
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
        if (_undo.Count == 0 || _groups.Count > 0) return false;
        var e = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        using (Database.BeginBatch()) e.Revert(Database);
        _redo.Add(e);
        UndoStateChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0 || _groups.Count > 0) return false;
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
    /// (self-loops with no reverse and no arrival direction). Its notes are removed too.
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
        Execute(new RemoveRecordEdit<MapRoom>(Database.Rooms, room, "Remove room"));
    }

    /// <summary>
    /// Merges rooms into <paramref name="intoId"/> (cMUD Edit › Merge, <c>#MERGE</c>): the kept room keeps its own name
    /// and description; the links and notes of the merged rooms move to it, links into them are retargeted, stubs and
    /// links duplicated by the kept room are dropped, links between the merged rooms disappear, and the merged rooms are
    /// deleted. One undo step. Returns the number of rooms merged.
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
        if (reverse is not null)
        {
            if (bothHalves) Execute(new RemoveRecordEdit<MapExit>(Database.Exits, reverse, "Remove exit"));
            else SetProperty(reverse, nameof(MapExit.ReverseId), -1);
        }
        Execute(new RemoveRecordEdit<MapExit>(Database.Exits, exit, "Remove exit"));
    }

    /// <summary>Makes a link one-way from this half: the reverse half is removed.</summary>
    public void MakeOneWay(int exitId)
    {
        var exit = Database.Exits.Get(exitId);
        if (exit is null) return;
        using var g = Group("One way");
        if (Database.Exits.Get(exit.ReverseId) is { } rev && rev.FromId == exit.ToId)
            Execute(new RemoveRecordEdit<MapExit>(Database.Exits, rev, "Remove exit"));
        SetProperty(exit, nameof(MapExit.ReverseId), -1);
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
