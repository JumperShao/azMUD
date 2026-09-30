namespace AMud.ZScript.Runtime;

/// <summary>
/// The <c>%getglobal</c>/<c>%setglobal</c> values: shared by every engine of the application and, when
/// <see cref="ZScriptOptions.GlobalsFile"/> is set, kept in that file (an INI file with a <c>[User]</c> section, as
/// cMUD's CMUD.INI). The file is read once and written on every change.
/// </summary>
internal sealed class GlobalStore
{
    private static readonly Dictionary<string, GlobalStore> Stores = new(StringComparer.Ordinal);
    private static readonly object Lock = new();
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly string? _path;

    private GlobalStore(string? path)
    {
        _path = path;
        if (path is null || !File.Exists(path)) return;
        try
        {
            var inUser = false;
            foreach (var raw in File.ReadAllLines(path))
            {
                var line = raw.Trim();
                if (line.StartsWith('[')) inUser = line.Equals("[User]", StringComparison.OrdinalIgnoreCase);
                else if (inUser && line.IndexOf('=') is var eq and > 0) _values[line[..eq]] = Unescape(line[(eq + 1)..]);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Unreadable: start empty.
        }
    }

    /// <summary>The store of a file (null = in memory).</summary>
    public static GlobalStore For(string? path)
    {
        var key = path is null ? "" : Path.GetFullPath(path);
        lock (Lock)
        {
            if (!Stores.TryGetValue(key, out var store)) Stores[key] = store = new GlobalStore(path is null ? null : key);
            return store;
        }
    }

    public string? Get(string name)
    {
        lock (Lock) return _values.GetValueOrDefault(name.Trim());
    }

    public void Set(string name, string value)
    {
        lock (Lock)
        {
            _values[name.Trim()] = value;
            if (_path is null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllLines(_path, ["[User]", .. _values.Select(kv => $"{kv.Key}={Escape(kv.Value)}")]);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep the value in memory.
            }
        }
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");

    private static string Unescape(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length)
            {
                sb.Append(s[i]);
                continue;
            }
            var next = s[++i];
            sb.Append(next switch { 'n' => '\n', 'r' => '\r', _ => next });
        }
        return sb.ToString();
    }
}
