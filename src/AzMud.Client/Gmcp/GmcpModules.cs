namespace AzMud.Client.Gmcp;

/// <summary>
/// GMCP package lists for Core.Supports (<c>"Char 1"</c>, <c>"Room 1"</c>): the standard default, parsing and merging.
/// Package names compare case-insensitively.
/// </summary>
public static class GmcpModules
{
    /// <summary>
    /// The packages azMUD announces unless the profile changes the list: the general packages listed by the GMCP
    /// standard (mudstandards.org), no game-specific ones (no <c>IRE.*</c>). <c>Core</c> is always enabled and not
    /// listed. Both <c>Comm</c> (cMUD's default, the mudstandards <c>comm</c> package) and IRE's <c>Comm.Channel</c> are
    /// announced; each dotted package is negotiated on its own. A server ignores packages it does not have.
    /// </summary>
    public static IReadOnlyList<string> Standard { get; } =
    [
        "Char 1", "Char.Items 1", "Char.Skills 1", "Comm 1", "Comm.Channel 1", "Room 1", "Group 1", "Client.Media 1",
    ];

    /// <summary>cMUD 3.x's default list (Preferences › Protocols › GMCP), for reference: <c>IRE.Composer</c> is IRE's.</summary>
    public static IReadOnlyList<string> CmudDefault { get; } = ["Core 1", "Char 1", "Room 1", "Comm 1", "IRE.Composer 1"];

    /// <summary>Splits <c>"Char.Skills 1"</c> into its name and version (null when none is given).</summary>
    public static (string Name, string? Version) Parse(string entry)
    {
        var text = entry.Trim();
        var space = text.LastIndexOfAny([' ', '\t']);
        if (space > 0 && text[(space + 1)..].Trim() is { Length: > 0 } version && char.IsAsciiDigit(version[0]))
            return (text[..space].Trim(), version);
        return (text, null);
    }

    /// <summary>The package name of an entry (<c>Char.Skills</c> for <c>"Char.Skills 1"</c>).</summary>
    public static string NameOf(string entry) => Parse(entry).Name;

    /// <summary>An entry with a version: <c>"Room"</c> becomes <c>"Room 1"</c>.</summary>
    public static string Normalize(string entry)
    {
        var (name, version) = Parse(entry);
        return name.Length == 0 ? "" : $"{name} {version ?? "1"}";
    }

    /// <summary>
    /// <paramref name="current"/> with <paramref name="add"/> added (replacing an entry for the same package, so its
    /// version can change) and the packages in <paramref name="remove"/> taken out (by name; a version there is
    /// ignored). Order is kept; new entries go at the end.
    /// </summary>
    public static List<string> Merge(IEnumerable<string> current, IEnumerable<string> add, IEnumerable<string> remove)
    {
        var list = new List<string>();
        void Put(string entry)
        {
            var normal = Normalize(entry);
            if (normal.Length == 0) return;
            var name = NameOf(normal);
            var at = list.FindIndex(e => NameOf(e).Equals(name, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) list[at] = normal;
            else list.Add(normal);
        }
        foreach (var e in current) Put(e);
        foreach (var e in add) Put(e);
        var removed = remove.Select(NameOf).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        list.RemoveAll(e => removed.Contains(NameOf(e)));
        return list;
    }

    /// <summary>True when <paramref name="modules"/> lists <paramref name="package"/> or a package containing it.</summary>
    public static bool Covers(IEnumerable<string> modules, string package) =>
        modules.Any(m => GmcpNames.IsWithin(package, NameOf(m)));
}
