namespace AzMud.Mapper.Model;

/// <summary>Known bits of <c>ExitTbl.Flags</c> (docs §5.2, INFERRED).</summary>
[Flags]
public enum ExitFlags
{
    None = 0,
    /// <summary>"Draw Link": draw the full line. Cleared = broken link (stub at each end plus the label).</summary>
    DrawLink = 1,
    /// <summary>Set almost only on cross-zone and far links: drawn as a stub / zone link.</summary>
    ZoneStub = 2,
}

/// <summary>One half of a link: one row of <c>ExitTbl</c>, owned by <see cref="FromId"/>.</summary>
public sealed class MapExit : MapRecord
{
    private int _exitIdTo = -1, _fromId = -1, _toId = -1, _exitKindId;
    private string _name = "", _param = "", _label = "", _script = "";
    private int _x0, _y0, _z0, _x1, _y1, _z1, _distance, _color = CmudColor.NoneValue, _metaId = -1;
    private bool _drawRev, _tested = true;
    private int _dirType, _dirToType, _flags, _userId;
    private string? _modified;

    /// <summary>Id of the reverse half (the exit in <see cref="ToId"/> leading back), or -1 for one-way (<c>ExitIdTo</c>).</summary>
    public int ReverseId { get => _exitIdTo; set => Set(ref _exitIdTo, value); }

    /// <summary>Source room key (<c>FromID</c>).</summary>
    public int FromId
    {
        get => _fromId;
        set
        {
            var old = _fromId;
            if (Set(ref _fromId, value)) Database?.OnExitEndpointsChanged(this, old, _toId);
        }
    }

    /// <summary>Destination room key (<c>ToID</c>).</summary>
    public int ToId
    {
        get => _toId;
        set
        {
            var old = _toId;
            if (Set(ref _toId, value)) Database?.OnExitEndpointsChanged(this, _fromId, old);
        }
    }

    /// <summary>Link kind → <see cref="MapExitKind"/>: 0 normal, 1 door, 2 locked door (<c>ExitKindID</c>).</summary>
    public int KindId { get => _exitKindId; set => Set(ref _exitKindId, value); }

    /// <summary>Movement command override ("Other Com"; may hold several commands separated by ';') (<c>Name</c>).</summary>
    public string Command { get => _name; set => Set(ref _name, value ?? ""); }

    /// <summary>Door name substituted for <c>%1</c> in the exit kind script (<c>Param</c>).</summary>
    public string DoorName { get => _param; set => Set(ref _param, value ?? ""); }

    /// <summary>Label drawn next to broken links (<c>Label</c>).</summary>
    public string Label { get => _label; set => Set(ref _label, value ?? ""); }

    public int X0 { get => _x0; set => Set(ref _x0, value); }
    public int Y0 { get => _y0; set => Set(ref _y0, value); }
    public int Z0 { get => _z0; set => Set(ref _z0, value); }
    public int X1 { get => _x1; set => Set(ref _x1, value); }
    public int Y1 { get => _y1; set => Set(ref _y1, value); }
    public int Z1 { get => _z1; set => Set(ref _z1, value); }

    /// <summary>Extra speedwalk cost of the link (<c>Distance</c>; always 0 in known maps).</summary>
    public int Distance { get => _distance; set => Set(ref _distance, value); }

    /// <summary>Per-link script (<c>Script</c>).</summary>
    public string Script { get => _script; set => Set(ref _script, value ?? ""); }

    /// <summary>Link colour (<c>Color</c>, TColor).</summary>
    public CmudColor Color { get => new(_color); set => Set(ref _color, value.Value); }

    /// <summary>Bend points → MetaTbl (-1/0/NULL = straight) (<c>MetaID</c>).</summary>
    public int MetaId { get => _metaId; set => Set(ref _metaId, value); }

    /// <summary><c>DrawRev</c>.</summary>
    public bool DrawReverse { get => _drawRev; set => Set(ref _drawRev, value); }

    /// <summary>Direction leaving <see cref="FromId"/> (drawing side and default command) (<c>DirType</c>).</summary>
    public MapDir Direction { get => MapDirs.FromCode(_dirType); set => Set(ref _dirType, (int)value); }

    /// <summary>Side of the destination room the link attaches to (<c>DirToType</c>).</summary>
    public MapDir ArrivalDirection { get => MapDirs.FromCode(_dirToType); set => Set(ref _dirToType, (int)value); }

    internal int DirTypeRaw { get => _dirType; set => Set(ref _dirType, value, nameof(Direction)); }
    internal int DirToTypeRaw { get => _dirToType; set => Set(ref _dirToType, value, nameof(ArrivalDirection)); }

    /// <summary>The link was verified by walking it (<c>Tested</c>).</summary>
    public bool Tested { get => _tested; set => Set(ref _tested, value); }

    /// <summary>Flag bits (<c>Flags</c>).</summary>
    public ExitFlags Flags { get => (ExitFlags)_flags; set => Set(ref _flags, (int)value); }

    public int UserId { get => _userId; set => Set(ref _userId, value); }

    /// <summary><c>Modified</c> timestamp text.</summary>
    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    /// <summary>True for one-way links (no reverse half).</summary>
    public bool IsOneWay => _exitIdTo < 0;

    /// <summary>True for non-standard exits (DirType other, or none with a command; the converter bug).</summary>
    public bool IsOther => _dirType == (int)MapDir.Other || (_dirType == (int)MapDir.None && _name.Length > 0);

    /// <summary>
    /// True for an unexplored stub: a self-loop without reverse and no arrival direction, not yet tested,
    /// or a link whose destination room does not exist.
    /// </summary>
    public bool IsStub
    {
        get
        {
            if (_toId < 0) return true;
            if (_toId == _fromId) return _exitIdTo < 0 && _dirToType == (int)MapDir.None && !_tested;
            var db = Database;
            return db is not null && !db.Rooms.Contains(_toId);
        }
    }

    /// <summary>True for a tested link back to the same room (drawn as a small circle).</summary>
    public bool IsLoop => _toId == _fromId && !IsStub;

    /// <summary>The reverse half, if present and consistent.</summary>
    public MapExit? Reverse
    {
        get
        {
            if (_exitIdTo < 0) return null;
            var r = Database?.Exits.Get(_exitIdTo);
            return r is not null && r.FromId == _toId && r.ToId == _fromId ? r : null;
        }
    }

    /// <summary>
    /// The MetaTbl row holding this link's bend points (this half's <c>MetaID</c>, else the reverse half's), and whether
    /// its points run from the other end: a row is ordered from the <c>FromID</c> room of the half that owns it, which
    /// for a pair sharing one row (as cMUD stores them) is the half with the lower id. The one-way links with several
    /// bends in the 2011 sample map are ordered from their <c>FromID</c>.
    /// </summary>
    public (MapMeta? Meta, bool Reversed) BendSource
    {
        get
        {
            var db = Database;
            if (db is null) return (null, false);
            var reverse = Reverse;
            var meta = _metaId > 0 ? db.Metas.Get(_metaId) : null;
            if (meta is null)
                return reverse is { MetaId: > 0 } && db.Metas.Get(reverse.MetaId) is { } shared ? (shared, true) : (null, false);
            return (meta, reverse is not null && reverse.MetaId == _metaId && reverse.Id < Id);
        }
    }

    /// <summary>The link's bend points (<c>MetaTbl</c>), in order from <see cref="FromId"/> to <see cref="ToId"/>.</summary>
    public IReadOnlyList<(int X, int Y)> Bends
    {
        get
        {
            var (meta, reversed) = BendSource;
            if (meta is null) return [];
            var points = meta.Points;
            if (!reversed || points.Count < 2) return points;
            var list = points.ToList();
            list.Reverse();
            return list;
        }
    }

    /// <summary>The link kind record, if present.</summary>
    public MapExitKind? Kind => Database?.ExitKinds.Get(_exitKindId);

    public override string ToString() => $"exit #{Id} {FromId}->{ToId} {Direction}{(_name.Length > 0 ? " '" + _name + "'" : "")}";

    /// <summary>Returns a detached copy with all columns. Used by undo.</summary>
    public MapExit Clone()
    {
        var c = (MapExit)MemberwiseClone();
        c.Table = null;
        c.CopyExtrasFrom(this);
        return c;
    }
}
