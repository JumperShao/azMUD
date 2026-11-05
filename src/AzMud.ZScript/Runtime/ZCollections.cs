using System.Collections;

namespace AzMud.ZScript.Runtime;

/// <summary>A cMUD string list: an ordered list of values (items may themselves be lists or records).</summary>
public sealed class ZList : IReadOnlyList<ZValue>
{
    private readonly List<ZValue> _items;

    public ZList() => _items = new List<ZValue>();

    public ZList(IEnumerable<ZValue> items) => _items = new List<ZValue>(items);

    public ZList(IEnumerable<string> items) => _items = items.Select(ZValue.FromString).ToList();

    public int Count => _items.Count;

    /// <summary>
    /// A cMUD array (<c>%array</c>, variable type 6): stored and read like a string list, indexed from 0 by the
    /// <c>%arr*</c> functions, and shown as <c>&lt;Array: 1, "text"&gt;</c>.
    /// </summary>
    public bool IsArray { get; init; }

    /// <summary>The array display form: <c>&lt;Array: 1, "test", "hello"&gt;</c> (numbers bare, strings quoted).</summary>
    public string ArrayText() =>
        "<Array: " + string.Join(", ", _items.Select(i => i.IsNumeric ? i.AsString() : "\"" + i.AsString() + "\"")) + ">";

    public ZValue this[int index]
    {
        get => _items[index];
        set => _items[index] = value;
    }

    public void Add(ZValue item) => _items.Add(item);

    public void Insert(int index, ZValue item) => _items.Insert(index, item);

    public void RemoveAt(int index) => _items.RemoveAt(index);

    public void Clear() => _items.Clear();

    /// <summary>1-based index of the first item equal (case-insensitively) to <paramref name="item"/>, or 0.</summary>
    public int IndexOf(string item)
    {
        for (var i = 0; i < _items.Count; i++)
            if (string.Equals(_items[i].AsString(), item, StringComparison.OrdinalIgnoreCase)) return i + 1;
        return 0;
    }

    /// <summary>1-based index of the first item equal (case-sensitively) to <paramref name="item"/>, or 0.</summary>
    public int IndexOfExact(string item)
    {
        for (var i = 0; i < _items.Count; i++)
            if (_items[i].AsString() == item) return i + 1;
        return 0;
    }

    public ZList Clone() => new(_items) { IsArray = IsArray };

    public IEnumerable<string> Strings => _items.Select(i => i.AsString());

    public IEnumerator<ZValue> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => ZFormat.FormatList(this);
}

/// <summary>
/// A cMUD database variable (table): ordered key/value pairs with case-insensitive keys.
/// </summary>
public sealed class ZRecord : IEnumerable<KeyValuePair<string, ZValue>>
{
    private readonly List<KeyValuePair<string, ZValue>> _items = new();
    private readonly Dictionary<string, int> _index = new(StringComparer.OrdinalIgnoreCase);

    public ZRecord() { }

    public ZRecord(IEnumerable<KeyValuePair<string, ZValue>> items)
    {
        foreach (var (k, v) in items) this[k] = v;
    }

    public int Count => _items.Count;

    public IEnumerable<string> Keys => _items.Select(p => p.Key);

    public IEnumerable<ZValue> Values => _items.Select(p => p.Value);

    /// <summary>Gets (null if missing) or sets (adding at the end if new) the value of <paramref name="key"/>.</summary>
    public ZValue this[string key]
    {
        get => _index.TryGetValue(key, out var i) ? _items[i].Value : ZValue.Null;
        set
        {
            if (_index.TryGetValue(key, out var i)) _items[i] = new KeyValuePair<string, ZValue>(_items[i].Key, value);
            else
            {
                _index[key] = _items.Count;
                _items.Add(new KeyValuePair<string, ZValue>(key, value));
            }
        }
    }

    public bool ContainsKey(string key) => _index.ContainsKey(key);

    public bool TryGetValue(string key, out ZValue value)
    {
        if (_index.TryGetValue(key, out var i))
        {
            value = _items[i].Value;
            return true;
        }
        value = ZValue.Null;
        return false;
    }

    /// <summary>1-based position of <paramref name="key"/>, or 0.</summary>
    public int IndexOfKey(string key) => _index.TryGetValue(key, out var i) ? i + 1 : 0;

    /// <summary>The key/value pair at the 0-based <paramref name="index"/>.</summary>
    public KeyValuePair<string, ZValue> At(int index) => _items[index];

    public bool Remove(string key)
    {
        if (!_index.TryGetValue(key, out var i)) return false;
        _items.RemoveAt(i);
        _index.Clear();
        for (var j = 0; j < _items.Count; j++) _index[_items[j].Key] = j;
        return true;
    }

    public ZRecord Clone() => new(_items);

    /// <summary>SuperObject's key hash (over the lower-cased key), the order cMUD 3.34 keeps a table's keys in.</summary>
    public static uint SuperObjectHash(string key)
    {
        uint h = 0;
        foreach (var ch in key.ToLowerInvariant()) h = unchecked(h * 129 + ch + 0x9e370001);
        return h;
    }

    /// <summary>A copy with the keys in cMUD 3.34's order: SuperObject's hash, highest first.</summary>
    public ZRecord InHashOrder() => new(_items.OrderByDescending(p => SuperObjectHash(p.Key)));

    public IEnumerator<KeyValuePair<string, ZValue>> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public override string ToString() => ZFormat.FormatRecord(this);
}
