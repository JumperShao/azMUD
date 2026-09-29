namespace AMud.Core.Model;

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

    /// <summary>Character name / password for auto-login; stored by the persistence layer (optionally encrypted).</summary>
    public string? Character { get; set; }

    /// <summary>Password for auto-login / MXP &lt;PASSWORD&gt;. The persistence layer decides how it is stored.</summary>
    public string? Password { get; set; }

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
