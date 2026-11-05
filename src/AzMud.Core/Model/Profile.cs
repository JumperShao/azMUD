namespace AzMud.Core.Model;

/// <summary>
/// A session profile: connection details plus the tree of settings (the equivalent of a zMUD .mud file
/// or a cMUD session package).
/// </summary>
public sealed class Profile
{
    public string Name { get; set; } = "New Session";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 23;

    /// <summary>Wrap the connection in TLS.</summary>
    public bool UseTls { get; set; }

    /// <summary>Accept self-signed / invalid TLS certificates (many MUDs use them).</summary>
    public bool AllowInvalidCertificates { get; set; }

    /// <summary>Text encoding name used for the connection (e.g. "utf-8", "iso-8859-1").</summary>
    public string Encoding { get; set; } = "utf-8";

    /// <summary>Path of the map database associated with this profile, if any.</summary>
    public string? MapFile { get; set; }

    /// <summary>Character name for auto-login / MXP &lt;USER&gt; / <c>%char</c>.</summary>
    public string? Character { get; set; }

    /// <summary>
    /// Password for auto-login / MXP &lt;PASSWORD&gt; / <c>#PW</c>. Persistence does not store it unless
    /// <see cref="SavePassword"/> is set; the desktop app then keeps it in the platform's credential store (the macOS
    /// Keychain, the Windows Credential Manager, the Secret Service), never in the profile file.
    /// </summary>
    public string? Password { get; set; }

    /// <summary>The user opted in to saving <see cref="Password"/> (in the platform's credential store).</summary>
    public bool SavePassword { get; set; }

    /// <summary>Session icon (cMUD session <c>config</c> 51, e.g. <c>cmudicon</c>, or an image file path).</summary>
    public string? SessionIcon { get; set; }

    /// <summary>MUD colour-code translation (e.g. Aardwolf's <c>@R</c> codes); cMUD session <c>config</c> 141-155/164/168.</summary>
    public ColorCodeOptions ColorCodes { get; set; } = new();

    /// <summary>zMUD command characters, configurable as in zMUD preferences.</summary>
    public ScriptSyntaxOptions Syntax { get; set; } = new();

    public ClassFolder Root { get; } = new() { IsRoot = true, Name = "" };

    /// <summary>Free-form options (UI state, window layout, preferences) keyed by name.</summary>
    public Dictionary<string, string> Options { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<T> All<T>() where T : SettingItem => Root.Descendants().OfType<T>();

    /// <summary>Enabled settings of a type, ordered by priority then tree order.</summary>
    public IEnumerable<T> Active<T>() where T : SettingItem =>
        All<T>().Where(s => s.IsEffectivelyEnabled)
            .Select((s, i) => (s, i)).OrderBy(t => t.s.Priority).ThenBy(t => t.i).Select(t => t.s);

    public Variable? FindVariable(string name) =>
        All<Variable>().FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase));

    public Alias? FindAlias(string name) =>
        All<Alias>().FirstOrDefault(a => a.IsEffectivelyEnabled && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Finds an enabled user function (#FUNCTION) by name.</summary>
    public FunctionSetting? FindFunction(string name) =>
        Active<FunctionSetting>().FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));

    public ClassFolder? FindClassByName(string nameOrPath)
    {
        if (nameOrPath.IndexOfAny(['/', '\\', '|']) >= 0) return Root.ResolveClass(nameOrPath);
        return All<ClassFolder>().FirstOrDefault(c => string.Equals(c.Name, nameOrPath, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Gets or creates a variable (created in <paramref name="cls"/> or the root).</summary>
    public Variable GetOrCreateVariable(string name, ClassFolder? cls = null)
    {
        var v = FindVariable(name);
        if (v is not null) return v;
        return (cls ?? Root).Add(new Variable { Name = name });
    }

    /// <summary>
    /// Resolves a variable path as cMUD does for assignments from outside a script (e.g. trigger <c>&amp;var</c>
    /// captures): <c>//Pkg/Class/name</c> and <c>/Class/name</c> are absolute; <c>./name</c> and <c>../name</c> are
    /// relative to <paramref name="scope"/>; <c>Class/name</c> is relative to <paramref name="scope"/>, then the root.
    /// A plain name is looked up in <paramref name="scope"/> and its parents, then among all enabled variables.
    /// Returns null when not found and <paramref name="create"/> is false; otherwise creates the variable (and any missing
    /// classes) in the class the path names, or in <paramref name="scope"/> (the root when null).
    /// </summary>
    public Variable? ResolveVariable(string path, ClassFolder? scope = null, bool create = false)
    {
        scope ??= Root;
        path = path.Trim().TrimStart('@');
        ClassFolder? cls;
        string name;
        if (path.StartsWith('/'))
        {
            var rest = path.TrimStart('/');
            (cls, name) = Split(Root, rest, create);
        }
        else if (path.StartsWith("./", StringComparison.Ordinal) || path.StartsWith("../", StringComparison.Ordinal))
        {
            var c = scope;
            var rest = path;
            while (true)
            {
                if (rest.StartsWith("./", StringComparison.Ordinal)) rest = rest[2..];
                else if (rest.StartsWith("../", StringComparison.Ordinal))
                {
                    c = c.Parent ?? c;
                    rest = rest[3..];
                }
                else break;
            }
            (cls, name) = Split(c, rest, create);
        }
        else if (path.Contains('/'))
        {
            (cls, name) = Split(scope, path, create: false);
            if (cls is null) (cls, name) = Split(Root, path, create);
        }
        else
        {
            name = path;
            for (var c = scope; c is not null; c = c.Parent)
                if (Child(c, name) is { } v) return v;
            if (Active<Variable>().FirstOrDefault(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)) is { } global)
                return global;
            return create ? scope.Add(new Variable { Name = name }) : null;
        }
        if (cls is null || name.Length == 0) return null;
        return Child(cls, name) ?? (create ? cls.Add(new Variable { Name = name }) : null);

        static (ClassFolder?, string) Split(ClassFolder from, string p, bool create)
        {
            var slash = p.LastIndexOf('/');
            return slash < 0 ? (from, p) : (from.ResolveClass(p[..slash], create), p[(slash + 1)..]);
        }

        static Variable? Child(ClassFolder c, string n) =>
            c.Children.OfType<Variable>().FirstOrDefault(v => string.Equals(v.Name, n, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// Translation of in-band MUD colour codes (Aardwolf <c>@R</c>, <c>@x123</c>...) into colours. cMUD session preferences
/// 141-155 (the code letters), 164 (the prefix) and 168 (enabled).
/// </summary>
public sealed class ColorCodeOptions
{
    /// <summary>The standard code letters for colours 1..15 in DOS order (blue, green, cyan, red, magenta, yellow,
    /// white, then the bright versions starting with dark grey), as Aardwolf uses them.</summary>
    public static IReadOnlyList<string?> AardwolfCodes { get; } = ["b", "g", "c", "r", "m", "y", "w", "D", "B", "G", "C", "R", "M", "Y", "W"];

    public bool Enabled { get; set; }

    /// <summary>
    /// The prefix as cMUD stores it (Aardwolf: <c>@F</c>). The first character introduces a code; the doubled character
    /// (<c>@@</c>) is a literal one. cMUD's meaning of further characters is unknown; they are kept for export.
    /// </summary>
    public string Prefix { get; set; } = "@";

    /// <summary>
    /// Code letters for the 15 ANSI colours 1..15 (DOS order: 1 blue, 2 green, 3 cyan, 4 red, 5 magenta, 6 yellow,
    /// 7 white, 8 dark grey, 9..15 the bright colours). Null entries have no code. Empty means <see cref="AardwolfCodes"/>.
    /// </summary>
    public List<string?> Codes { get; set; } = new();

    /// <summary>The escape character (first character of <see cref="Prefix"/>), or null when none is set.</summary>
    public char? EscapeChar => string.IsNullOrEmpty(Prefix) ? null : Prefix[0];

    /// <summary>The effective code letters (<see cref="Codes"/>, or the Aardwolf defaults).</summary>
    public IReadOnlyList<string?> EffectiveCodes => Codes.Count > 0 ? Codes : AardwolfCodes!;

    /// <summary>True when every value is the default (translation off, <c>@</c>, default codes).</summary>
    public bool IsDefault => !Enabled && Prefix == "@" && Codes.Count == 0;
}

/// <summary>zMUD's configurable special characters.</summary>
public sealed class ScriptSyntaxOptions
{
    public char CommandChar { get; set; } = '#';
    public char SeparatorChar { get; set; } = ';';
    public char VariableChar { get; set; } = '@';
    public char SpeedwalkChar { get; set; } = '.';
    public char VerbatimChar { get; set; } = '~';
    public char QuoteChar { get; set; } = '"';
    public char EscapeChar { get; set; } = '~';
    public char ParamChar { get; set; } = '%';
    public char FunctionChar { get; set; } = '%';
    public char DirectChar { get; set; } = '`';
    public bool SpeedwalkEnabled { get; set; } = true;
    public bool ExpandVariables { get; set; } = true;
}
