using System.Globalization;

namespace AzMud.ZScript.Runtime;

/// <summary>The dynamic type of a <see cref="ZValue"/>.</summary>
public enum ZValueKind
{
    /// <summary>No value (an undefined variable, a missing argument). Behaves as the empty string.</summary>
    Null,
    String,
    /// <summary>64-bit signed integer (cMUD integers are 64-bit).</summary>
    Integer,
    /// <summary>Double precision float.</summary>
    Float,
    /// <summary>String list (<c>a|b|c</c>).</summary>
    List,
    /// <summary>Database variable / table (<c>key=value|key2=value2</c>).</summary>
    Record,
    /// <summary>A reference to a script object (cMUD's COM objects: SQL connections and queries, URLs).</summary>
    Object,
}

/// <summary>
/// A zScript value. cMUD values are "auto-typed": a string that looks like a number behaves as a number in
/// arithmetic, a string containing <c>|</c> behaves as a string list in list functions, and so on. This struct
/// keeps the value's natural representation and converts on demand following those rules.
/// </summary>
public readonly struct ZValue : IEquatable<ZValue>
{
    private readonly object? _ref;
    private readonly long _int;
    private readonly double _float;

    private ZValue(ZValueKind kind, object? reference, long i, double f)
    {
        Kind = kind;
        _ref = reference;
        _int = i;
        _float = f;
    }

    /// <summary>The value's natural kind.</summary>
    public ZValueKind Kind { get; }

    /// <summary>The null value (empty string semantics).</summary>
    public static ZValue Null => default;

    /// <summary>The empty string.</summary>
    public static ZValue Empty { get; } = new(ZValueKind.String, "", 0, 0);

    /// <summary>Integer 1 (true).</summary>
    public static ZValue True { get; } = new(ZValueKind.Integer, null, 1, 0);

    /// <summary>Integer 0 (false).</summary>
    public static ZValue False { get; } = new(ZValueKind.Integer, null, 0, 0);

    public static ZValue FromString(string? s) => s is null ? Null : new ZValue(ZValueKind.String, s, 0, 0);

    public static ZValue FromInteger(long i) => new(ZValueKind.Integer, null, i, 0);

    public static ZValue FromFloat(double d) => new(ZValueKind.Float, null, 0, d);

    public static ZValue FromBool(bool b) => b ? True : False;

    public static ZValue FromList(ZList list) => new(ZValueKind.List, list, 0, 0);

    public static ZValue FromRecord(ZRecord record) => new(ZValueKind.Record, record, 0, 0);

    /// <summary>A reference to a script object (<c>%sql</c>, <c>%sqldb</c>, <c>%url</c>...).</summary>
    public static ZValue FromObject(ScriptObject obj) => new(ZValueKind.Object, obj, 0, 0);

    /// <summary>The script object this value refers to, or null.</summary>
    public ScriptObject? AsObject() => Kind == ZValueKind.Object ? (ScriptObject)_ref! : null;

    public static implicit operator ZValue(string? s) => FromString(s);
    public static implicit operator ZValue(long i) => FromInteger(i);
    public static implicit operator ZValue(int i) => FromInteger(i);
    public static implicit operator ZValue(double d) => FromFloat(d);
    public static implicit operator ZValue(bool b) => FromBool(b);

    /// <summary>True for null and the empty string (cMUD's "null" value, see <c>%null</c>).</summary>
    public bool IsEmpty => Kind switch
    {
        ZValueKind.Null => true,
        ZValueKind.String => ((string)_ref!).Length == 0,
        ZValueKind.List => ((ZList)_ref!).Count == 0,
        ZValueKind.Record => ((ZRecord)_ref!).Count == 0,
        _ => false,
    };

    /// <summary>True if the value is, or can be read as, a number.</summary>
    public bool IsNumeric => Kind switch
    {
        ZValueKind.Integer or ZValueKind.Float => true,
        ZValueKind.String => ZNumber.TryParse((string)_ref!, out _),
        _ => false,
    };

    /// <summary>True if the value is, or reads as, an integer (not a float).</summary>
    public bool IsInteger => Kind switch
    {
        ZValueKind.Integer => true,
        ZValueKind.String => ZNumber.TryParse((string)_ref!, out var n) && !n.IsFloat,
        _ => false,
    };

    /// <summary>True if the value is, or reads as, a floating point number.</summary>
    public bool IsFloat => Kind switch
    {
        ZValueKind.Float => true,
        ZValueKind.String => ZNumber.TryParse((string)_ref!, out var n) && n.IsFloat,
        _ => false,
    };

    /// <summary>Returns the numeric interpretation, or false if the value is not numeric.</summary>
    public bool TryGetNumber(out ZNumber number)
    {
        switch (Kind)
        {
            case ZValueKind.Integer:
                number = new ZNumber(_int);
                return true;
            case ZValueKind.Float:
                number = new ZNumber(_float);
                return true;
            case ZValueKind.String:
                return ZNumber.TryParse((string)_ref!, out number);
            default:
                number = default;
                return false;
        }
    }

    /// <summary>The value as a number; non-numeric values are 0.</summary>
    public ZNumber AsNumber() => TryGetNumber(out var n) ? n : new ZNumber(0);

    /// <summary>The value as a 64-bit integer (floats are truncated, non-numeric values are 0).</summary>
    public long AsInteger()
    {
        var n = AsNumber();
        return n.IsFloat ? ZNumber.Truncate(n.Float) : n.Integer;
    }

    /// <summary>The value as an <see cref="int"/>, clamped to its range.</summary>
    public int AsInt32() => (int)Math.Clamp(AsInteger(), int.MinValue, int.MaxValue);

    public double AsDouble() => AsNumber().AsDouble;

    /// <summary>
    /// cMUD truthiness: 0 (as a number or numeric text) and the empty string are false; any other value is true. Text such
    /// as "false" held in a variable is true (cMUD's documented rule is only "0 and the empty string are false"). The
    /// whole 64-bit integer is tested: cMUD 3.34 tests only the low 32 bits (<c>#IF (4294967296)</c> is false there), a
    /// bug azMUD does not copy.
    /// </summary>
    public bool AsBool()
    {
        switch (Kind)
        {
            case ZValueKind.Null:
                return false;
            case ZValueKind.Integer:
                return _int != 0;
            case ZValueKind.Float:
                return _float != 0;
            case ZValueKind.List:
            case ZValueKind.Record:
                return !IsEmpty;
            case ZValueKind.Object:
                return true;
            default:
                var s = (string)_ref!;
                if (s.Length == 0) return false;
                if (ZNumber.TryParse(s, out var n)) return n.IsFloat ? n.Float != 0 : n.Integer != 0;
                return true;
        }
    }

    /// <summary>
    /// The value's string form (lists and records use the cMUD <c>|</c> string format). An array (<c>%array</c>) is a COM
    /// object in cMUD 3.34 and reads as <c>&lt;Array&gt;</c>; <see cref="ArrayItems"/> holds its items.
    /// </summary>
    public string AsString() => Kind switch
    {
        ZValueKind.Null => "",
        ZValueKind.String => (string)_ref!,
        ZValueKind.Integer => _int.ToString(CultureInfo.InvariantCulture),
        ZValueKind.Float => ZNumber.FormatFloat(_float),
        ZValueKind.List when ((ZList)_ref!).IsArray => ArrayDisplay,
        ZValueKind.List => ZFormat.FormatList((ZList)_ref!),
        ZValueKind.Record => ZFormat.FormatRecord((ZRecord)_ref!),
        ZValueKind.Object => ((ScriptObject)_ref!).ToString(),
        _ => "",
    };

    /// <summary>How cMUD 3.34 shows an array value.</summary>
    public const string ArrayDisplay = "<Array>";

    /// <summary>The items of an array (<c>%array</c>, <c>%arrset</c>), or null when the value is not one.</summary>
    public ZList? ArrayItems => Kind == ZValueKind.List && ((ZList)_ref!).IsArray ? (ZList)_ref! : null;

    /// <summary>
    /// The value as a string list. Strings are parsed (<c>a|b|c</c>); a record gives its values. An array is one item,
    /// <c>&lt;Array&gt;</c>, as in cMUD 3.34 (<c>%numitems(%array(a,b,c))</c> is 1).
    /// </summary>
    public ZList AsList() => Kind switch
    {
        ZValueKind.List when ((ZList)_ref!).IsArray => new ZList([FromString(ArrayDisplay)]),
        ZValueKind.List => (ZList)_ref!,
        ZValueKind.Record => new ZList(((ZRecord)_ref!).Values),
        ZValueKind.Null => new ZList(),
        _ => ZFormat.ParseList(AsString()),
    };

    /// <summary>The value as a record. Strings are parsed (<c>k=v|k2=v2</c>).</summary>
    public ZRecord AsRecord() => Kind switch
    {
        ZValueKind.Record => (ZRecord)_ref!,
        ZValueKind.Null => new ZRecord(),
        ZValueKind.List => ZFormat.ListToRecord((ZList)_ref!),
        _ => ZFormat.ParseRecord(AsString()),
    };

    /// <summary>True if the value is a record, or a string in record format.</summary>
    public bool LooksLikeRecord => Kind switch
    {
        ZValueKind.Record => true,
        ZValueKind.String => ZFormat.LooksLikeRecord((string)_ref!),
        _ => false,
    };

    /// <summary>True if the value is a list, or a string containing a top-level <c>|</c>.</summary>
    public bool LooksLikeList => Kind switch
    {
        ZValueKind.List => true,
        ZValueKind.String => ZFormat.HasTopLevelSeparator((string)_ref!),
        _ => false,
    };

    public bool Equals(ZValue other) =>
        Kind == other.Kind && (Kind == ZValueKind.Object ? ReferenceEquals(_ref, other._ref) : AsString() == other.AsString());

    public override bool Equals(object? obj) => obj is ZValue v && Equals(v);

    public override int GetHashCode() => HashCode.Combine(Kind, AsString());

    public static bool operator ==(ZValue a, ZValue b) => a.Equals(b);
    public static bool operator !=(ZValue a, ZValue b) => !a.Equals(b);

    public override string ToString() => AsString();
}

/// <summary>A numeric value: either a 64-bit integer or a double.</summary>
public readonly record struct ZNumber
{
    public ZNumber(long value)
    {
        Integer = value;
        Float = value;
        IsFloat = false;
    }

    public ZNumber(double value)
    {
        Float = value;
        Integer = 0;
        IsFloat = true;
    }

    public long Integer { get; }
    public double Float { get; }
    public bool IsFloat { get; }

    public double AsDouble => IsFloat ? Float : Integer;

    public ZValue ToValue() => IsFloat ? ZValue.FromFloat(Float) : ZValue.FromInteger(Integer);

    /// <summary>Truncates a double toward zero, saturating at the <see cref="long"/> range.</summary>
    public static long Truncate(double d)
    {
        if (double.IsNaN(d)) return 0;
        if (d >= long.MaxValue) return long.MaxValue;
        if (d <= long.MinValue) return long.MinValue;
        return (long)Math.Truncate(d);
    }

    /// <summary>
    /// Parses a zScript number: optional sign, digits, optional fraction and exponent. Leading zeros are decimal
    /// (<c>019</c> = 19). Surrounding whitespace is not allowed (use <c>%number</c> for lenient parsing).
    /// </summary>
    public static bool TryParse(string s, out ZNumber number)
    {
        number = default;
        if (s.Length == 0 || s.Length > 64) return false;
        var i = 0;
        if (s[0] is '+' or '-') i++;
        var digitsStart = i;
        while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
        var intDigits = i - digitsStart;
        var isFloat = false;
        if (i < s.Length && s[i] == '.')
        {
            isFloat = true;
            i++;
            var fracStart = i;
            while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
            if (intDigits == 0 && i == fracStart) return false;
        }
        else if (intDigits == 0)
        {
            return false;
        }
        if (i < s.Length && s[i] is 'e' or 'E' && (isFloat || intDigits > 0))
        {
            var save = i;
            i++;
            if (i < s.Length && s[i] is '+' or '-') i++;
            var expStart = i;
            while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
            if (i == expStart) i = save;
            else isFloat = true;
        }
        if (i != s.Length) return false;
        if (!isFloat)
        {
            if (long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l))
            {
                number = new ZNumber(l);
                return true;
            }
            isFloat = true; // overflow: fall back to a double
        }
        if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
        {
            number = new ZNumber(d);
            return true;
        }
        return false;
    }

    /// <summary>Formats a double the way cMUD (Delphi FloatToStr) does: up to 15 significant digits.</summary>
    public static string FormatFloat(double d)
    {
        if (double.IsNaN(d)) return "NAN";
        if (double.IsPositiveInfinity(d)) return "INF";
        if (double.IsNegativeInfinity(d)) return "-INF";
        return d.ToString("G15", CultureInfo.InvariantCulture);
    }

    public override string ToString() => IsFloat ? FormatFloat(Float) : Integer.ToString(CultureInfo.InvariantCulture);
}
