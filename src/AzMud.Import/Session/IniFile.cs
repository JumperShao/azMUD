namespace AzMud.Import.Session;

/// <summary>Minimal Windows INI reader (sections, <c>key=value</c>, <c>;</c> comments), preserving order.</summary>
public sealed class IniFile
{
    /// <summary>Sections in file order; keys in file order.</summary>
    public List<(string Section, List<KeyValuePair<string, string>> Entries)> Sections { get; } = new();

    /// <summary>Parses INI text.</summary>
    public static IniFile Parse(string text)
    {
        var ini = new IniFile();
        List<KeyValuePair<string, string>>? current = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r').Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                current = new List<KeyValuePair<string, string>>();
                ini.Sections.Add((line[1..^1].Trim(), current));
                continue;
            }
            if (current is null)
            {
                current = new List<KeyValuePair<string, string>>();
                ini.Sections.Add(("", current));
            }
            var eq = line.IndexOf('=');
            current.Add(eq < 0 ? new(line, "") : new(line[..eq].Trim(), line[(eq + 1)..].Trim()));
        }
        return ini;
    }

    /// <summary>Reads and parses a file.</summary>
    public static IniFile Load(string path) => Parse(File.ReadAllText(path));

    /// <summary>Gets a value (case-insensitive section and key).</summary>
    public string? Get(string section, string key) =>
        Sections.Where(s => string.Equals(s.Section, section, StringComparison.OrdinalIgnoreCase))
            .SelectMany(s => s.Entries)
            .Where(kv => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
            .Select(kv => kv.Value)
            .FirstOrDefault();

    /// <summary>All entries flattened as <c>(section, key, value)</c>.</summary>
    public IEnumerable<(string Section, string Key, string Value)> All() =>
        Sections.SelectMany(s => s.Entries.Select(kv => (s.Section, kv.Key, kv.Value)));
}
