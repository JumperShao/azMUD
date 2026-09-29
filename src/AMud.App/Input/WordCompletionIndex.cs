namespace AMud.App.Input;

/// <summary>Words seen recently in MUD output, for Tab completion on the command line (most recent first).</summary>
public sealed class WordCompletionIndex(int capacity = 4000, int minLength = 3)
{
    private readonly Dictionary<string, (string Word, long Stamp)> _words = new(StringComparer.OrdinalIgnoreCase);
    private long _stamp;

    public int Count => _words.Count;

    public void AddText(string text)
    {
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
                var word = text[start..i].Trim('\'', '-');
                if (word.Length >= minLength && char.IsLetter(word[0])) _words[word] = (word, ++_stamp);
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
