using AzMud.Mapper.Storage;

namespace AzMud.Mapper.Model;

/// <summary>A text label or drawn object on the map (<c>DrawTbl</c>).</summary>
public sealed class MapLabel : MapRecord
{
    private int _x, _y, _z, _dx, _dy, _metaId = -1, _styleId, _zoneId = -1, _flags, _userId;
    private string _name = "", _hint = "";
    private string? _modified;

    /// <summary>Top-left X (<c>X</c>).</summary>
    public int X { get => _x; set => Set(ref _x, value); }

    /// <summary>Top-left Y (<c>Y</c>).</summary>
    public int Y { get => _y; set => Set(ref _y, value); }

    /// <summary>Level (<c>Z</c>).</summary>
    public int Z { get => _z; set => Set(ref _z, value); }

    /// <summary>Box width, 0 = auto size (<c>Dx</c>).</summary>
    public int Width { get => _dx; set => Set(ref _dx, value); }

    /// <summary>Box height, 0 = auto size (<c>Dy</c>).</summary>
    public int Height { get => _dy; set => Set(ref _dy, value); }

    /// <summary>Label text (<c>Name</c>).</summary>
    public string Text { get => _name; set => Set(ref _name, value ?? ""); }

    public string Hint { get => _hint; set => Set(ref _hint, value ?? ""); }
    public int MetaId { get => _metaId; set => Set(ref _metaId, value); }

    /// <summary>Font style → StyleTbl (<c>StyleID</c>).</summary>
    public int StyleId { get => _styleId; set => Set(ref _styleId, value); }

    public int ZoneId { get => _zoneId; set => Set(ref _zoneId, value); }
    public int Flags { get => _flags; set => Set(ref _flags, value); }
    public int UserId { get => _userId; set => Set(ref _userId, value); }
    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    public override string ToString() => $"label #{Id} '{Text}' zone {ZoneId} ({X},{Y},{Z})";

    internal MapLabel Clone()
    {
        var c = (MapLabel)MemberwiseClone();
        c.Table = null;
        c.CopyExtrasFrom(this);
        return c;
    }
}

/// <summary>Extra geometry (<c>MetaTbl</c>), mainly link bend points in <see cref="DrawData"/>.</summary>
public sealed class MapMeta : MapRecord
{
    private int _x, _y, _z, _dx, _dy, _ref, _uid1, _uid2, _iconId = -1, _zoneId = -1, _color = CmudColor.NoneValue, _flags, _parentId = -1, _userId;
    private string _label = "";
    private MapBlob? _drawData;
    private bool _hasData;
    private string? _modified;

    public int X { get => _x; set => Set(ref _x, value); }
    public int Y { get => _y; set => Set(ref _y, value); }
    public int Z { get => _z; set => Set(ref _z, value); }
    public int Dx { get => _dx; set => Set(ref _dx, value); }
    public int Dy { get => _dy; set => Set(ref _dy, value); }
    public string Label { get => _label; set => Set(ref _label, value ?? ""); }

    /// <summary>Raw <c>DrawData</c> (decoded from ZeosLib's <c>%0</c> escaping).</summary>
    public MapBlob? DrawData { get => _drawData; set => Set(ref _drawData, value); }

    public bool HasData { get => _hasData; set => Set(ref _hasData, value); }
    public int Ref { get => _ref; set => Set(ref _ref, value); }
    public int Uid1 { get => _uid1; set => Set(ref _uid1, value); }
    public int Uid2 { get => _uid2; set => Set(ref _uid2, value); }
    public int IconId { get => _iconId; set => Set(ref _iconId, value); }
    public int ZoneId { get => _zoneId; set => Set(ref _zoneId, value); }
    public CmudColor Color { get => new(_color); set => Set(ref _color, value.Value); }
    public int Flags { get => _flags; set => Set(ref _flags, value); }
    public int ParentId { get => _parentId; set => Set(ref _parentId, value); }
    public int UserId { get => _userId; set => Set(ref _userId, value); }
    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    /// <summary>
    /// Bend points decoded from <see cref="DrawData"/>: little-endian int32s <c>[a][b] (X,Y)*</c> (docs §9), in order
    /// from the <c>FromID</c> room of the link that owns the row (see <see cref="MapExit.Bends"/>).
    /// </summary>
    public IReadOnlyList<(int X, int Y)> Points
    {
        get
        {
            var data = _drawData?.Data;
            if (data is null || data.Length < 16) return [];
            var list = new List<(int, int)>();
            for (var i = 8; i + 8 <= data.Length; i += 8)
                list.Add((BitConverter.ToInt32(data, i), BitConverter.ToInt32(data, i + 4)));
            return list;
        }
    }

    /// <summary>Replaces <see cref="DrawData"/> with the given bend points (see <see cref="EncodePoints"/>) and sets <see cref="HasData"/>.</summary>
    public void SetPoints(IReadOnlyList<(int X, int Y)> points)
    {
        DrawData = EncodePoints(points, _drawData?.StoredAsText ?? true);
        HasData = true;
    }

    /// <summary>
    /// Encodes bend points the way cMUD 3 writes <c>DrawData</c>: int32 <c>0</c>, int32 byte length of the whole blob
    /// (<c>8 + 8n</c>: 16 for one point, 32 for three, as in the 2011 map), then the points as int32 pairs. Stored as
    /// ZeosLib-escaped TEXT unless <paramref name="storedAsText"/> is false.
    /// </summary>
    public static MapBlob EncodePoints(IReadOnlyList<(int X, int Y)> points, bool storedAsText = true)
    {
        var data = new byte[8 + points.Count * 8];
        BitConverter.TryWriteBytes(data.AsSpan(4), data.Length);
        for (var i = 0; i < points.Count; i++)
        {
            BitConverter.TryWriteBytes(data.AsSpan(8 + i * 8), points[i].X);
            BitConverter.TryWriteBytes(data.AsSpan(12 + i * 8), points[i].Y);
        }
        return new MapBlob(data, storedAsText);
    }
}

/// <summary>A text style (<c>StyleTbl</c>): label font and colours.</summary>
public sealed class MapStyle : MapRecord
{
    private string _name = "", _fontName = "";
    private int _parentId = -1, _fontSize = 10, _fontStyle, _color = CmudColor.NoneValue, _color2 = CmudColor.NoneValue, _flags, _userId;
    private string? _modified;

    public string Name { get => _name; set => Set(ref _name, value ?? ""); }
    public int ParentId { get => _parentId; set => Set(ref _parentId, value); }
    public string FontName { get => _fontName; set => Set(ref _fontName, value ?? ""); }

    /// <summary>Font size in points.</summary>
    public int FontSize { get => _fontSize; set => Set(ref _fontSize, value); }

    /// <summary>Delphi TFontStyles bits: 1 bold, 2 italic, 4 underline, 8 strikeout (INFERRED).</summary>
    public int FontStyle { get => _fontStyle; set => Set(ref _fontStyle, value); }

    /// <summary>Text colour.</summary>
    public CmudColor Color { get => new(_color); set => Set(ref _color, value.Value); }

    /// <summary>Background colour.</summary>
    public CmudColor Color2 { get => new(_color2); set => Set(ref _color2, value.Value); }

    public int Flags { get => _flags; set => Set(ref _flags, value); }
    public int UserId { get => _userId; set => Set(ref _userId, value); }
    public string? Modified { get => _modified; set => Set(ref _modified, value); }

    public bool IsBold => (_fontStyle & 1) != 0;
    public bool IsItalic => (_fontStyle & 2) != 0;
    public bool IsUnderline => (_fontStyle & 4) != 0;
}

/// <summary>A room icon image (<c>IconTbl</c>).</summary>
public sealed class MapIcon : MapRecord
{
    private MapBlob? _bitmap;
    private string _filename = "";
    private int _uid1, _uid2, _userId;
    private string? _modified;

    public MapBlob? Bitmap { get => _bitmap; set => Set(ref _bitmap, value); }
    public string Filename { get => _filename; set => Set(ref _filename, value ?? ""); }
    public int Uid1 { get => _uid1; set => Set(ref _uid1, value); }
    public int Uid2 { get => _uid2; set => Set(ref _uid2, value); }
    public int UserId { get => _userId; set => Set(ref _userId, value); }
    public string? Modified { get => _modified; set => Set(ref _modified, value); }
}
