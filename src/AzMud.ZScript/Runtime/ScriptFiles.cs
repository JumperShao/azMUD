namespace AzMud.ZScript.Runtime;

/// <summary>
/// The ten file slots of <c>#FILE</c>: 1-5 are text files (read sequentially, written by appending), 6-10 are
/// record files (one record per line, read and written by record number). Files are confined to
/// <see cref="ZScriptOptions.DataDirectory"/>, and executable or package files are refused, as in cMUD.
/// </summary>
internal sealed class ScriptFiles
{
    private static readonly string[] ForbiddenExtensions = [".exe", ".dll", ".hlp", ".mud", ".pkg", ".com", ".bat", ".cmd"];

    private readonly ZScriptEngine _engine;
    private readonly Slot?[] _slots = new Slot?[11];

    public ScriptFiles(ZScriptEngine engine) => _engine = engine;

    /// <summary>0 after a successful I/O command, else an error code (<c>%ioresult</c>).</summary>
    public int IoResult { get; private set; }

    private sealed class Slot(string path)
    {
        public string Path { get; } = path;
        public int Position { get; set; }
    }

    /// <summary>Resolves a file name inside the data directory, or null if it is not allowed.</summary>
    public string? ResolvePath(string name) => ResolvePath(name, anyExtension: false);

    /// <summary>
    /// Resolves a file name inside the data directory, or null if it is outside. With <paramref name="anyExtension"/>
    /// package and program files are allowed too (#LOAD reads packages; the host decides what to do with them).
    /// </summary>
    public string? ResolvePath(string name, bool anyExtension)
    {
        name = name.Trim().Trim('"');
        if (name.Length == 0) return null;
        var root = Path.GetFullPath(_engine.Options.DataDirectory);
        var full = Path.GetFullPath(Path.Combine(root, name));
        if (!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal) && full != root) return null;
        if (!anyExtension && ForbiddenExtensions.Contains(Path.GetExtension(full).ToLowerInvariant())) return null;
        return full;
    }

    public bool Open(int slot, string name)
    {
        if (slot is < 1 or > 10 || ResolvePath(name) is not { } path) return Fail();
        _slots[slot] = new Slot(path);
        return Ok();
    }

    public void Close(int slot)
    {
        if (slot is >= 1 and <= 10) _slots[slot] = null;
    }

    /// <summary>The full path of an open slot, or null.</summary>
    public string? PathOf(int slot) => slot is >= 1 and <= 10 ? _slots[slot]?.Path : null;

    public IEnumerable<(int Slot, string Path)> OpenFiles() =>
        Enumerable.Range(1, 10).Where(i => _slots[i] is not null).Select(i => (i, _slots[i]!.Path));

    private bool Ok()
    {
        IoResult = 0;
        return true;
    }

    private bool Fail(int code = 1)
    {
        IoResult = code;
        return false;
    }

    private Slot? Get(int slot) => slot is >= 1 and <= 10 ? _slots[slot] : null;

    private static string[] Lines(Slot s) => File.Exists(s.Path) ? File.ReadAllLines(s.Path) : [];

    /// <summary>Reads a line (text files: 0 = next line) or record (record files: 1-based); null at the end or on error.</summary>
    public string? Read(int slot, int record)
    {
        if (Get(slot) is not { } s)
        {
            Fail();
            return null;
        }
        try
        {
            var lines = Lines(s);
            int index;
            if (record <= 0)
            {
                index = s.Position;
                s.Position++;
            }
            else
            {
                index = record - 1;
                // cMUD reopens the file and reads up to the record, so sequential reads go on after it.
                if (slot <= 5) s.Position = record;
            }
            if (index < 0 || index >= lines.Length)
            {
                Fail(-1);
                return null;
            }
            Ok();
            return lines[index];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail();
            return null;
        }
    }

    /// <summary>Writes a value: appended to text files; record files replace record <paramref name="record"/> (0 = append).</summary>
    public bool Write(int slot, string value, int record)
    {
        if (Get(slot) is not { } s) return Fail();
        try
        {
            if (slot <= 5 || record <= 0)
            {
                File.AppendAllText(s.Path, value + Environment.NewLine);
                // cMUD closes and reopens a text file to append, which rewinds sequential reading.
                if (slot <= 5) s.Position = 0;
                return Ok();
            }
            var lines = Lines(s).ToList();
            while (lines.Count < record) lines.Add("");
            lines[record - 1] = value;
            File.WriteAllLines(s.Path, lines);
            return Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail();
        }
    }

    /// <summary>
    /// %grep: the lines from the current read position to the end that match, then rewinds (cMUD's TypeFile). Record
    /// files are searched whole.
    /// </summary>
    public List<string> Grep(int slot, Func<string, bool> match)
    {
        if (Get(slot) is not { } s)
        {
            Fail();
            return [];
        }
        try
        {
            var lines = Lines(s);
            var start = slot <= 5 ? Math.Clamp(s.Position, 0, lines.Length) : 0;
            var hits = lines.Skip(start).Where(match).ToList();
            if (slot <= 5) s.Position = 0;
            Ok();
            return hits;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Fail();
            return [];
        }
    }

    public int Size(int slot)
    {
        if (Get(slot) is not { } s)
        {
            Fail();
            return 0;
        }
        Ok();
        return Lines(s).Length;
    }

    public IReadOnlyList<string> AllLines(int slot)
    {
        if (Get(slot) is not { } s)
        {
            Fail();
            return [];
        }
        Ok();
        return Lines(s);
    }

    /// <summary>Rewinds a file (#RESET filenum).</summary>
    public void Rewind(int slot)
    {
        if (Get(slot) is { } s) s.Position = 0;
    }

    public bool Erase(int slot)
    {
        if (Get(slot) is not { } s) return Fail();
        try
        {
            if (File.Exists(s.Path)) File.Delete(s.Path);
            _slots[slot] = null;
            return Ok();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail();
        }
    }
}
