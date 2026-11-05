using System.Text;
using System.Text.Json;

namespace AzMud.Client.Telnet;

public enum MsdpValueKind
{
    String,
    Array,
    Table,
}

/// <summary>
/// A value received over MSDP: a string, an array of values or a table of named values.
/// Convertible to JSON so that scripts can treat MSDP and GMCP data uniformly.
/// </summary>
public sealed class MsdpValue
{
    private static readonly IReadOnlyList<MsdpValue> NoItems = Array.Empty<MsdpValue>();
    private static readonly IReadOnlyDictionary<string, MsdpValue> NoEntries = new Dictionary<string, MsdpValue>();

    private MsdpValue(MsdpValueKind kind, string? text, IReadOnlyList<MsdpValue>? items, IReadOnlyDictionary<string, MsdpValue>? table)
    {
        Kind = kind;
        String = text ?? "";
        Items = items ?? NoItems;
        Table = table ?? NoEntries;
    }

    public MsdpValueKind Kind { get; }

    /// <summary>The string value (empty for arrays and tables).</summary>
    public string String { get; }

    /// <summary>Array elements (empty unless <see cref="Kind"/> is <see cref="MsdpValueKind.Array"/>).</summary>
    public IReadOnlyList<MsdpValue> Items { get; }

    /// <summary>Table entries, in received order (empty unless <see cref="Kind"/> is <see cref="MsdpValueKind.Table"/>).</summary>
    public IReadOnlyDictionary<string, MsdpValue> Table { get; }

    public static MsdpValue FromString(string value) => new(MsdpValueKind.String, value, null, null);

    public static MsdpValue FromArray(IEnumerable<MsdpValue> items) => new(MsdpValueKind.Array, null, items.ToList(), null);

    public static MsdpValue FromTable(IEnumerable<KeyValuePair<string, MsdpValue>> entries)
    {
        var table = new OrderedDictionary<string, MsdpValue>(StringComparer.Ordinal);
        foreach (var (k, v) in entries) table[k] = v;
        return new MsdpValue(MsdpValueKind.Table, null, null, table);
    }

    /// <summary>Indexer for tables: returns the named entry or null.</summary>
    public MsdpValue? this[string key] => Table.TryGetValue(key, out var v) ? v : null;

    public string ToJson()
    {
        using var ms = new MemoryStream();
        using (var writer = new Utf8JsonWriter(ms))
            WriteTo(writer);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    public void WriteTo(Utf8JsonWriter writer)
    {
        switch (Kind)
        {
            case MsdpValueKind.String:
                writer.WriteStringValue(String);
                break;
            case MsdpValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in Items) item.WriteTo(writer);
                writer.WriteEndArray();
                break;
            case MsdpValueKind.Table:
                writer.WriteStartObject();
                foreach (var (key, value) in Table)
                {
                    writer.WritePropertyName(key);
                    value.WriteTo(writer);
                }
                writer.WriteEndObject();
                break;
        }
    }

    public override string ToString() => Kind == MsdpValueKind.String ? String : ToJson();
}

/// <summary>Encodes and decodes MSDP (Mud Server Data Protocol) subnegotiation payloads.</summary>
public static class MsdpCodec
{
    public const byte Var = 1;
    public const byte Val = 2;
    public const byte TableOpen = 3;
    public const byte TableClose = 4;
    public const byte ArrayOpen = 5;
    public const byte ArrayClose = 6;

    private const int MaxDepth = 64;

    /// <summary>
    /// Parses a payload of one or more <c>MSDP_VAR name MSDP_VAL value</c> pairs. A variable followed by
    /// several <c>MSDP_VAL</c>s becomes an array. Malformed input is parsed leniently.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, MsdpValue>> Parse(ReadOnlySpan<byte> payload, Encoding? encoding = null)
    {
        var reader = new Reader(payload, encoding ?? Encoding.UTF8);
        return reader.ReadPairs(untilClose: false, depth: 0);
    }

    /// <summary>Encodes <c>MSDP_VAR variable (MSDP_VAL value)*</c>.</summary>
    public static byte[] Encode(string variable, IEnumerable<string> values, Encoding? encoding = null)
    {
        encoding ??= Encoding.UTF8;
        var bytes = new List<byte> { Var };
        bytes.AddRange(encoding.GetBytes(variable));
        var any = false;
        foreach (var v in values)
        {
            any = true;
            bytes.Add(Val);
            bytes.AddRange(encoding.GetBytes(v));
        }
        if (!any) bytes.Add(Val);
        return bytes.ToArray();
    }

    /// <summary>Encodes <c>MSDP_VAR variable MSDP_VAL value</c> where value may be a nested array/table.</summary>
    public static byte[] Encode(string variable, MsdpValue value, Encoding? encoding = null)
    {
        encoding ??= Encoding.UTF8;
        var bytes = new List<byte> { Var };
        bytes.AddRange(encoding.GetBytes(variable));
        bytes.Add(Val);
        EncodeValue(bytes, value, encoding);
        return bytes.ToArray();
    }

    private static void EncodeValue(List<byte> bytes, MsdpValue value, Encoding encoding)
    {
        switch (value.Kind)
        {
            case MsdpValueKind.String:
                bytes.AddRange(encoding.GetBytes(value.String));
                break;
            case MsdpValueKind.Array:
                bytes.Add(ArrayOpen);
                foreach (var item in value.Items)
                {
                    bytes.Add(Val);
                    EncodeValue(bytes, item, encoding);
                }
                bytes.Add(ArrayClose);
                break;
            case MsdpValueKind.Table:
                bytes.Add(TableOpen);
                foreach (var (k, v) in value.Table)
                {
                    bytes.Add(Var);
                    bytes.AddRange(encoding.GetBytes(k));
                    bytes.Add(Val);
                    EncodeValue(bytes, v, encoding);
                }
                bytes.Add(TableClose);
                break;
        }
    }

    private ref struct Reader(ReadOnlySpan<byte> data, Encoding encoding)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _pos;

        private readonly bool AtEnd => _pos >= _data.Length;
        private readonly byte Peek => _data[_pos];

        public List<KeyValuePair<string, MsdpValue>> ReadPairs(bool untilClose, int depth)
        {
            var pairs = new List<KeyValuePair<string, MsdpValue>>();
            while (!AtEnd)
            {
                var b = Peek;
                if (b == TableClose && untilClose) { _pos++; break; }
                if (b != Var) { _pos++; continue; } // skip garbage
                _pos++;
                var name = ReadText();
                var values = new List<MsdpValue>();
                while (!AtEnd && Peek == Val)
                {
                    _pos++;
                    values.Add(ReadValue(depth));
                }
                var value = values.Count switch
                {
                    0 => MsdpValue.FromString(""),
                    1 => values[0],
                    _ => MsdpValue.FromArray(values),
                };
                pairs.Add(new(name, value));
            }
            return pairs;
        }

        private MsdpValue ReadValue(int depth)
        {
            if (AtEnd) return MsdpValue.FromString("");
            if (depth < MaxDepth && Peek == TableOpen)
            {
                _pos++;
                return MsdpValue.FromTable(ReadPairs(untilClose: true, depth + 1));
            }
            if (depth < MaxDepth && Peek == ArrayOpen)
            {
                _pos++;
                var items = new List<MsdpValue>();
                while (!AtEnd)
                {
                    var b = Peek;
                    if (b == ArrayClose) { _pos++; break; }
                    _pos++;
                    if (b == Val) items.Add(ReadValue(depth + 1));
                }
                return MsdpValue.FromArray(items);
            }
            return MsdpValue.FromString(ReadText());
        }

        private string ReadText()
        {
            var start = _pos;
            while (!AtEnd && Peek > ArrayClose) _pos++;
            return encoding.GetString(_data[start.._pos]);
        }
    }
}

/// <summary>Decodes MSSP (Mud Server Status Protocol) payloads: <c>MSSP_VAR name (MSSP_VAL value)+</c>.</summary>
public static class MsspCodec
{
    public const byte Var = 1;
    public const byte Val = 2;

    /// <summary>Parses the payload into a case-insensitive dictionary; variables may carry several values.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Parse(ReadOnlySpan<byte> payload, Encoding? encoding = null)
    {
        encoding ??= Encoding.UTF8;
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        List<string>? current = null;
        var pos = 0;
        while (pos < payload.Length)
        {
            var marker = payload[pos++];
            var start = pos;
            while (pos < payload.Length && payload[pos] != Var && payload[pos] != Val) pos++;
            var text = encoding.GetString(payload[start..pos]);
            if (marker == Var)
            {
                if (!result.TryGetValue(text, out current)) result[text] = current = new List<string>();
            }
            else if (marker == Val)
            {
                current?.Add(text);
            }
        }
        return result.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value, StringComparer.OrdinalIgnoreCase);
    }
}
