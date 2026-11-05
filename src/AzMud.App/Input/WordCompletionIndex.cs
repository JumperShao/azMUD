namespace AzMud.App.Input;

/// <summary>Words seen recently in MUD output, for Tab completion on the command line (most recent first).</summary>
public sealed class WordCompletionIndex(int capacity = 4000, int minLength = 3)
{
    private readonly Dictionary<string, (string Word, long Stamp)> _words = new(StringComparer.OrdinalIgnoreCase);
    private long _stamp;

    public int Count => _words.Count;

    /// <summary>
    /// Notes the words of a line of output. Called for every line of a flood, so a word seen before (spelt the same) is
    /// looked up and stamped without making a string of it.
    /// </summary>
    public void AddText(string text)
    {
        var lookup = _words.GetAlternateLookup<ReadOnlySpan<char>>();
        var start = -1;
        for (var i = 0; i <= text.Length; i++)
        {
            var isWordChar = i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] is '_' or '\'' or '-');
            if (isWordChar)
            {
                if (start < 0) start = i;
                continue;
            }
            if (start >= 0)
            {
                var word = text.AsSpan(start, i - start).Trim("'-");
                if (word.Length >= minLength && char.IsLetter(word[0]))
                {
                    if (lookup.TryGetValue(word, out var seen) && word.SequenceEqual(seen.Word)) lookup[word] = (seen.Word, ++_stamp);
                    else
                    {
                        var added = word.ToString();
                        _words[added] = (added, ++_stamp);
                    }
                }
                start = -1;
            }
        }
        if (_words.Count > capacity * 5 / 4) Prune();
    }

    /// <summary>Candidates starting with <paramref name="prefix"/>, most recently seen first.</summary>
    public IReadOnlyList<string> Complete(string prefix, int max = 50)
    {
        if (prefix.Length == 0) return [];
        return _words.Values
            .Where(w => w.Word.Length > prefix.Length && w.Word.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(w => w.Stamp)
            .Take(max)
            .Select(w => w.Word)
            .ToList();
    }

    private void Prune()
    {
        foreach (var old in _words.Values.OrderBy(w => w.Stamp).Take(_words.Count - capacity).ToList())
            _words.Remove(old.Word);
    }
}
