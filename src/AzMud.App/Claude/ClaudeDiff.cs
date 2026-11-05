using AzMud.Core.Model;

namespace AzMud.App.Claude;

public enum DiffKind
{
    Same,
    Removed,
    Added,
}

/// <summary>A line of a script's before/after: kept, taken out or put in.</summary>
public sealed record DiffLine(DiffKind Kind, string Text)
{
    public string Marker => Kind switch { DiffKind.Removed => "−", DiffKind.Added => "+", _ => " " };
    public bool IsRemoved => Kind == DiffKind.Removed;
    public bool IsAdded => Kind == DiffKind.Added;
}

/// <summary>A field a change touches: its name, and what it was and will be ("" for none).</summary>
public sealed record FieldChange(string Field, string Before, string After);

/// <summary>What an update changes in a setting: the fields (name, pattern, options, class…) and the script, line by line.</summary>
public static class ClaudeDiff
{
    /// <summary>The fields that differ between <paramref name="before"/> and <paramref name="after"/> (the script apart).</summary>
    public static IReadOnlyList<FieldChange> Fields(SettingItem before, string beforeClass, SettingItem after, string afterClass)
    {
        var b = ClaudeContextSnapshot.Describe(before, beforeClass);
        var a = ClaudeContextSnapshot.Describe(after, afterClass);
        var changes = new List<FieldChange>();
        void Compare(string field, string? x, string? y)
        {
            if ((x ?? "") != (y ?? "")) changes.Add(new FieldChange(field, x ?? "", y ?? ""));
        }
        Compare("name", b.Name, a.Name);
        var keys = b.Fields.Select(f => f.Key).Concat(a.Fields.Select(f => f.Key)).Distinct().Where(k => k != "comment");
        foreach (var key in keys)
            Compare(key, b.Fields.FirstOrDefault(f => f.Key == key).Value, a.Fields.FirstOrDefault(f => f.Key == key).Value);
        Compare("language", b.Language, a.Language);
        Compare("enabled", b.Enabled ? "yes" : "no", a.Enabled ? "yes" : "no");
        Compare("priority", before.Priority.ToString(System.Globalization.CultureInfo.InvariantCulture), after.Priority.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Compare("class", beforeClass.Length == 0 ? "(top level)" : beforeClass, afterClass.Length == 0 ? "(top level)" : afterClass);
        // The pattern is the name of an unnamed trigger: shown once.
        if (changes.Any(c => c.Field == "pattern")) changes.RemoveAll(c => c.Field == "name" && after is Trigger { Name.Length: 0 } && before is Trigger { Name.Length: 0 });
        return changes;
    }

    /// <summary>The scripts' lines: kept, removed and added, in order (a longest-common-subsequence diff).</summary>
    public static IReadOnlyList<DiffLine> Lines(string before, string after)
    {
        var x = Split(before);
        var y = Split(after);
        // Long scripts: compare line by line only where they differ (the common start and end are kept as they are).
        var start = 0;
        while (start < x.Length && start < y.Length && x[start] == y[start]) start++;
        var endX = x.Length;
        var endY = y.Length;
        while (endX > start && endY > start && x[endX - 1] == y[endY - 1])
        {
            endX--;
            endY--;
        }
        var n = endX - start;
        var m = endY - start;
        var result = new List<DiffLine>();
        for (var i = 0; i < start; i++) result.Add(new DiffLine(DiffKind.Same, x[i]));
        if ((long)n * m > 4_000_000)
        {
            for (var i = start; i < endX; i++) result.Add(new DiffLine(DiffKind.Removed, x[i]));
            for (var j = start; j < endY; j++) result.Add(new DiffLine(DiffKind.Added, y[j]));
        }
        else
        {
            var lcs = new int[n + 1, m + 1];
            for (var i = n - 1; i >= 0; i--)
                for (var j = m - 1; j >= 0; j--)
                    lcs[i, j] = x[start + i] == y[start + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            int a = 0, c = 0;
            while (a < n || c < m)
            {
                if (a < n && c < m && x[start + a] == y[start + c])
                {
                    result.Add(new DiffLine(DiffKind.Same, x[start + a]));
                    a++;
                    c++;
                }
                else if (a < n && (c == m || lcs[a + 1, c] >= lcs[a, c + 1]))
                {
                    result.Add(new DiffLine(DiffKind.Removed, x[start + a])); // the old line first, then the new
                    a++;
                }
                else
                {
                    result.Add(new DiffLine(DiffKind.Added, y[start + c]));
                    c++;
                }
            }
        }
        for (var i = endX; i < x.Length; i++) result.Add(new DiffLine(DiffKind.Same, x[i]));
        return result;
    }

    private static string[] Split(string text) =>
        text.Length == 0 ? [] : text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
}
