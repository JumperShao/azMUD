using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AzMud.Import.Cmud;

/// <summary>
/// The exact contents of an integer column in a cMUD package. cMUD often stores <c>''</c> (empty TEXT) instead of NULL or 0,
/// so the raw storage class is kept to allow byte-faithful export. Serialized to JSON as a number, a string (TEXT), or null.
/// </summary>
[JsonConverter(typeof(CmudIntJsonConverter))]
public readonly record struct CmudInt
{
    private CmudInt(long? value, string? text)
    {
        Value = value;
        Text = text;
    }

    /// <summary>The integer value, or null if the cell is NULL or TEXT.</summary>
    public long? Value { get; }

    /// <summary>Non-null when the cell is stored as TEXT (usually <c>''</c>).</summary>
    public string? Text { get; }

    /// <summary>True when the cell is SQL NULL.</summary>
    public bool IsNull => Value is null && Text is null;

    /// <summary>SQL NULL.</summary>
    public static CmudInt Null => default;

    /// <summary>Empty TEXT (<c>''</c>), cMUD's "unset" marker.</summary>
    public static CmudInt Empty { get; } = new(null, "");

    /// <summary>An integer cell.</summary>
    public static CmudInt Of(long value) => new(value, null);

    /// <summary>A TEXT cell.</summary>
    public static CmudInt OfText(string text) => new(null, text);

    /// <summary>The integer value, treating NULL and non-numeric TEXT as <paramref name="fallback"/>.</summary>
    public long Or(long fallback) =>
        Value ?? (Text is not null && long.TryParse(Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : fallback);

    /// <summary>Converts a value returned by a SQLite data reader.</summary>
    public static CmudInt FromDb(object? value) => value switch
    {
        null or DBNull => Null,
        long l => Of(l),
        int i => Of(i),
        double d when Math.Abs(d % 1) < double.Epsilon => Of((long)d),
        double d => OfText(d.ToString(CultureInfo.InvariantCulture)),
        string s => OfText(s),
        byte[] b => OfText(System.Text.Encoding.UTF8.GetString(b)),
        _ => OfText(Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""),
    };

    /// <summary>The value to bind as a SQLite parameter.</summary>
    public object ToDb() => Value is { } v ? v : Text is { } t ? t : DBNull.Value;

    /// <inheritdoc />
    public override string ToString() => Value?.ToString(CultureInfo.InvariantCulture) ?? (Text is null ? "NULL" : $"'{Text}'");
}

/// <summary>JSON converter for <see cref="CmudInt"/>: number, string (TEXT cell) or null.</summary>
public sealed class CmudIntJsonConverter : JsonConverter<CmudInt>
{
    /// <inheritdoc />
    public override bool HandleNull => true;

    /// <inheritdoc />
    public override CmudInt Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.Null => CmudInt.Null,
        JsonTokenType.Number => CmudInt.Of(reader.GetInt64()),
        JsonTokenType.String => CmudInt.OfText(reader.GetString() ?? ""),
        _ => throw new JsonException("Expected number, string or null for a cMUD integer cell."),
    };

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, CmudInt value, JsonSerializerOptions options)
    {
        if (value.Value is { } v) writer.WriteNumberValue(v);
        else if (value.Text is { } t) writer.WriteStringValue(t);
        else writer.WriteNullValue();
    }
}

/// <summary>One row of the cMUD <c>settings</c> table, exactly as stored.</summary>
public sealed class CmudRow
{
    /// <summary>Parent value meaning "no parent" (package-root objects): <c>0xFFFFF</c>.</summary>
    public const long NoParent = 1048575;

    /// <summary><c>id</c>: setting id, unique within the file.</summary>
    public long Id { get; set; }
    /// <summary><c>kind</c>: setting type (<see cref="CmudKind"/>).</summary>
    public CmudInt Kind { get; set; }
    /// <summary><c>subkind</c>: per-kind sub-type.</summary>
    public CmudInt Subkind { get; set; }
    /// <summary><c>valkind</c>: probably the script language (0 = zScript). Unverified.</summary>
    public CmudInt Valkind { get; set; }
    /// <summary><c>parent</c>: id of the containing class/module/window, <see cref="NoParent"/> for roots.</summary>
    public CmudInt Parent { get; set; }
    /// <summary><c>owner</c>: equal to parent in every sample.</summary>
    public CmudInt Owner { get; set; }
    /// <summary><c>pkgid</c>: id of the top-level object containing the setting.</summary>
    public CmudInt PkgId { get; set; }
    /// <summary><c>enabled</c>: -1 enabled, 0 disabled.</summary>
    public CmudInt Enabled { get; set; }
    /// <summary><c>priority</c>: execution/sort order.</summary>
    public CmudInt Priority { get; set; }
    /// <summary><c>flag</c>: 128 on package roots and stock package rows; meaning unknown.</summary>
    public CmudInt Flag { get; set; }
    /// <summary><c>opt</c>: per-kind option bitfield.</summary>
    public CmudInt Opt { get; set; }
    /// <summary><c>state</c>: probably the current trigger state.</summary>
    public CmudInt State { get; set; }
    /// <summary><c>userint</c>: kind-specific integer.</summary>
    public CmudInt UserInt { get; set; }
    /// <summary><c>name</c>: primary text (alias name, pattern, key name...).</summary>
    public string? Name { get; set; }
    /// <summary><c>idname</c>: lookup key (trigger ID or a copy of the name, max 64 chars).</summary>
    public string? IdName { get; set; }
    /// <summary><c>val</c>: primary value (script, variable value...).</summary>
    public string? Val { get; set; }
    /// <summary><c>userval</c>: secondary value (GUIDs, default values...).</summary>
    public string? UserVal { get; set; }
    /// <summary><c>comment</c>: notes.</summary>
    public string? Comment { get; set; }
    /// <summary><c>options</c>: <c>&lt;opt&gt;...&lt;/opt&gt;</c> XML fragment.</summary>
    public string? Options { get; set; }

    /// <summary>The kind as an enum value (may be outside the defined range).</summary>
    public CmudKind KindCode => (CmudKind)Kind.Or(-1);

    /// <summary>Creates a deep copy.</summary>
    public CmudRow Clone() => (CmudRow)MemberwiseClone();

    /// <summary>Column names in schema order.</summary>
    public static IReadOnlyList<string> ColumnNames { get; } =
    [
        "id", "kind", "subkind", "valkind", "parent", "owner", "pkgid", "enabled", "priority", "flag", "opt", "state",
        "userint", "name", "idname", "val", "userval", "comment", "options",
    ];

    /// <summary>Values in <see cref="ColumnNames"/> order, as SQLite parameter values.</summary>
    public object[] ToDbValues() =>
    [
        Id, Kind.ToDb(), Subkind.ToDb(), Valkind.ToDb(), Parent.ToDb(), Owner.ToDb(), PkgId.ToDb(), Enabled.ToDb(),
        Priority.ToDb(), Flag.ToDb(), Opt.ToDb(), State.ToDb(), UserInt.ToDb(),
        (object?)Name ?? DBNull.Value, (object?)IdName ?? DBNull.Value, (object?)Val ?? DBNull.Value,
        (object?)UserVal ?? DBNull.Value, (object?)Comment ?? DBNull.Value, (object?)Options ?? DBNull.Value,
    ];

    /// <summary>True when every column is identical (including the NULL / '' / 0 distinction).</summary>
    public bool ContentEquals(CmudRow other) =>
        Id == other.Id && Kind == other.Kind && Subkind == other.Subkind && Valkind == other.Valkind &&
        Parent == other.Parent && Owner == other.Owner && PkgId == other.PkgId && Enabled == other.Enabled &&
        Priority == other.Priority && Flag == other.Flag && Opt == other.Opt && State == other.State &&
        UserInt == other.UserInt && Name == other.Name && IdName == other.IdName && Val == other.Val &&
        UserVal == other.UserVal && Comment == other.Comment && Options == other.Options;

    /// <inheritdoc />
    public override string ToString() => $"#{Id} kind={Kind} sub={Subkind} parent={Parent} name={Name}";
}

/// <summary>One row of the cMUD <c>config</c> table (a per-object preference that differs from the default).</summary>
public sealed class CmudConfigEntry
{
    /// <summary><c>pid</c>: row id.</summary>
    public long Pid { get; set; }
    /// <summary><c>id</c>: preference number (undocumented; see docs §2.3).</summary>
    public CmudInt PreferenceId { get; set; }
    /// <summary><c>parent</c>: settings id of the owning window/module (0 = session).</summary>
    public CmudInt Parent { get; set; }
    /// <summary><c>valint</c>.</summary>
    public CmudInt ValInt { get; set; }
    /// <summary><c>valstr</c>.</summary>
    public string? ValStr { get; set; }

    /// <summary>Creates a deep copy.</summary>
    public CmudConfigEntry Clone() => (CmudConfigEntry)MemberwiseClone();
}

/// <summary>One row of the cMUD <c>views</c> table (saved Package Editor views). Empty in every sample; kept verbatim.</summary>
public sealed class CmudViewRow
{
    /// <summary><c>id</c>.</summary>
    public long Id { get; set; }
    /// <summary><c>curid</c>.</summary>
    public CmudInt CurId { get; set; }
    /// <summary><c>root</c>.</summary>
    public CmudInt Root { get; set; }
    /// <summary><c>hint</c>.</summary>
    public string? Hint { get; set; }
    /// <summary><c>caption</c>.</summary>
    public string? Caption { get; set; }
    /// <summary><c>filter</c>.</summary>
    public string? Filter { get; set; }
    /// <summary><c>kindfilter</c>.</summary>
    public string? KindFilter { get; set; }
    /// <summary><c>filterfield</c>.</summary>
    public CmudInt FilterField { get; set; }
    /// <summary><c>flags</c>.</summary>
    public CmudInt Flags { get; set; }
    /// <summary><c>pkgview</c>.</summary>
    public CmudInt PkgView { get; set; }
    /// <summary><c>pkg</c>.</summary>
    public CmudInt Pkg { get; set; }

    /// <summary>Creates a deep copy.</summary>
    public CmudViewRow Clone() => (CmudViewRow)MemberwiseClone();
}

/// <summary>Package metadata from the <c>desc</c> table.</summary>
public sealed class CmudPackageInfo
{
    /// <summary>Package name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Free-text version (often empty).</summary>
    public string? Version { get; set; }
    /// <summary>Description text from <c>&lt;desc&gt;</c>.</summary>
    public string? Description { get; set; }
    /// <summary>Minimum cMUD version ×100 (<c>&lt;minvers&gt;</c>), e.g. 300.</summary>
    public int? MinVersion { get; set; }
    /// <summary>Maximum cMUD version ×100 (<c>&lt;maxvers&gt;</c>), e.g. 399.</summary>
    public int? MaxVersion { get; set; }
    /// <summary>The original <c>desc.desc</c> XML text, kept for byte-faithful export.</summary>
    public string? RawDesc { get; set; }
    /// <summary><c>desc.id</c>.</summary>
    public long RowId { get; set; }
    /// <summary><c>desc.pkgid</c> (e.g. -20 for the stock English Directions package).</summary>
    public CmudInt PkgId { get; set; }
    /// <summary><c>desc.flags</c>.</summary>
    public CmudInt Flags { get; set; }

    /// <summary>Creates a deep copy.</summary>
    public CmudPackageInfo Clone() => (CmudPackageInfo)MemberwiseClone();
}
