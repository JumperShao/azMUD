namespace AzMud.App.Input;

/// <summary>
/// Command-line history with zMUD semantics: duplicates are moved to the end, Up/Down walk the list and the
/// text being typed is restored when walking past the newest entry. Prefix search finds older entries that
/// start with the text typed before navigation began (cMUD: "Enter the first few letters of a previous command and
/// press the Up-Arrow key").
/// </summary>
public sealed class CommandHistory(int capacity = 500)
{
    private readonly List<string> _items = [];
    private int _cursor = -1;          // -1 = not navigating; otherwise index into _items
    private string _draft = "";
    private string? _searchPrefix;

    public int Capacity { get; set; } = capacity;

    /// <summary>Shorter commands are not saved (cMUD's "Minimum command length to save"); 0 or 1 saves every command.</summary>
    public int MinLength { get; set; }

    public IReadOnlyList<string> Items => _items;

    /// <summary>Up/Down (or a prefix search) is walking the list; the text being typed is kept as the draft.</summary>
    public bool IsNavigating => _cursor >= 0;

    /// <summary>A prefix search (<see cref="SearchPrevious"/>) is walking the list.</summary>
    public bool IsSearching => _cursor >= 0 && _searchPrefix is not null;

    public void Add(string command)
    {
        ResetNavigation();
        if (string.IsNullOrWhiteSpace(command) || command.Length < MinLength) return;
        _items.Remove(command);
        _items.Add(command);
        if (_items.Count > Capacity) _items.RemoveRange(0, _items.Count - Capacity);
    }

    public void ResetNavigation()
    {
        _cursor = -1;
        _searchPrefix = null;
    }

    /// <summary>Older entry (Up). Returns null when there is nothing older.</summary>
    public string? Previous(string current)
    {
        if (_items.Count == 0) return null;
        if (_cursor < 0)
        {
            _draft = current;
            _cursor = _items.Count;
        }
        if (_cursor == 0) return null;
        return _items[--_cursor];
    }

    /// <summary>Newer entry (Down). Past the newest entry the draft text is restored.</summary>
    public string? Next()
    {
        if (_cursor < 0) return null;
        if (++_cursor >= _items.Count)
        {
            _cursor = -1;
            return _draft;
        }
        return _items[_cursor];
    }

    /// <summary>Older entry starting with the prefix typed before the search began (Ctrl/Cmd+Up).</summary>
    public string? SearchPrevious(string current)
    {
        if (_cursor < 0 || _searchPrefix is null)
        {
            _draft = current;
            _searchPrefix = current;
            _cursor = _items.Count;
        }
        for (var i = _cursor - 1; i >= 0; i--)
        {
            if (!_items[i].StartsWith(_searchPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            _cursor = i;
            return _items[i];
        }
        return null;
    }

    /// <summary>Newer entry matching the search prefix (Ctrl/Cmd+Down).</summary>
    public string? SearchNext()
    {
        if (_cursor < 0 || _searchPrefix is null) return null;
        for (var i = _cursor + 1; i < _items.Count; i++)
        {
            if (!_items[i].StartsWith(_searchPrefix, StringComparison.OrdinalIgnoreCase)) continue;
            _cursor = i;
            return _items[i];
        }
        _cursor = -1;
        _searchPrefix = null;
        return _draft;
    }
}
