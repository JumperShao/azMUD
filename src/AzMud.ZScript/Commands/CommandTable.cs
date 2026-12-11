using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

/// <summary>
/// The table of all documented zScript commands (plus a few azMUD extensions) with cMUD's abbreviation rule:
/// a word resolves to command C if it is a prefix of C's name at least as long as C's minimum abbreviation.
/// When several commands match, an exact name wins, then an exact minimum abbreviation, then the first in table order.
/// </summary>
internal static partial class CommandTable
{
    private static readonly Dictionary<string, CommandInfo> _byName = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<CommandInfo> _ordered = new();
    private static readonly Dictionary<string, CommandInfo?> _resolveCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object _lock = new();

    static CommandTable()
    {
        foreach (var (name, abbrev, parameters, repeat) in Documented)
            Add(new CommandInfo(name, abbrev, ParseParams(parameters), repeat));

        // azMUD extensions (not in cMUD's table).
        Add(new CommandInfo("ELSE", "ELSE", [(ParamKind.Command, false)], '-') { IsExtension = true });
        Add(new CommandInfo("ELSEIF", "ELSEIF", [(ParamKind.Boolean, false), (ParamKind.Command, false)], '-') { IsExtension = true });
        Add(new CommandInfo("GMCP", "GMCP", [(ParamKind.String, false), (ParamKind.String, true)], '-') { IsExtension = true });
        Add(new CommandInfo("CLAUDE", "CLAUDE", [(ParamKind.String, true)], '-') { IsExtension = true });
        Add(new CommandInfo("RUN", "RUN", [(ParamKind.Name, false), (ParamKind.String, true)], '-') { IsExtension = true });
        Add(new CommandInfo("ROOMKIND", "ROOMKIND", [(ParamKind.String, true), (ParamKind.String, true), (ParamKind.Expression, true)], '-') { IsExtension = true });
        Add(new CommandInfo("UNROOMKIND", "UNROOMKIND", [(ParamKind.String, false)], '-') { IsExtension = true });
        Add(new CommandInfo("SHOWPIC", "SHOWPIC", [(ParamKind.String, true)], '-') { IsExtension = true });
        Add(new CommandInfo("INSERTPIC", "INSERTPIC", [(ParamKind.String, false)], '-') { IsExtension = true });
        Add(new CommandInfo("UNWAIT", "UNWAIT", [], '-') { IsExtension = true });
        Add(new CommandInfo("PKU_FULLME", "PKU_FULLME", [(ParamKind.String, false)], '-') { IsExtension = true });
        Add(new CommandInfo("RELOADLUA", "RELOADLUA", [(ParamKind.Expression, true)], '-') { IsExtension = true });
        // External C# plugins (AzMud.PluginApi): load/unload/inspect DLLs for this session.
        Add(new CommandInfo("CSLOAD", "CSLOAD", [(ParamKind.String, false), (ParamKind.String, true)], '-') { IsExtension = true });
        Add(new CommandInfo("CSUNLOAD", "CSUNLOAD", [(ParamKind.String, false)], '-') { IsExtension = true });
        Add(new CommandInfo("CSLIST", "CSLIST", [], '-') { IsExtension = true });

        CommandRegistrations.RegisterAll();
    }

    internal static IReadOnlyList<CommandInfo> All => _ordered;

    private static void Add(CommandInfo info)
    {
        _byName[info.Name] = info;
        _ordered.Add(info);
    }

    internal static IReadOnlyList<(ParamKind, bool)> ParseParams(string spec)
    {
        if (spec.Length == 0) return [];
        return spec.Split(',').Select(p =>
        {
            var optional = p.EndsWith('?');
            var kind = Enum.Parse<ParamKind>(optional ? p[..^1] : p);
            return (kind, optional);
        }).ToList();
    }

    /// <summary>Gets a command by its exact full name (no abbreviation).</summary>
    public static CommandInfo Get(string name) =>
        _byName.TryGetValue(name, out var c) ? c : throw new KeyNotFoundException("#" + name);

    /// <summary>Adds an extra exact name for a command (e.g. <c>ZAP</c> → <c>DISCONNECT</c>).</summary>
    public static void AddAlias(string alias, string name)
    {
        var info = Get(name);
        info.Aliases.Add(alias);
        _byName[alias] = info;
    }

    /// <summary>Resolves a typed command word (without the command character), or null.</summary>
    public static CommandInfo? Resolve(string word)
    {
        if (word.Length == 0) return null;
        lock (_lock)
        {
            if (_resolveCache.TryGetValue(word, out var cached)) return cached;
            var result = ResolveUncached(word);
            if (_resolveCache.Count > 4096) _resolveCache.Clear();
            _resolveCache[word] = result;
            return result;
        }
    }

    private static CommandInfo? ResolveUncached(string word)
    {
        if (_byName.TryGetValue(word, out var exact)) return exact;
        CommandInfo? first = null;
        foreach (var c in _ordered)
        {
            if (word.Length < c.MinAbbrev.Length || word.Length > c.Name.Length) continue;
            if (!c.Name.StartsWith(word, StringComparison.OrdinalIgnoreCase)) continue;
            if (string.Equals(c.MinAbbrev, word, StringComparison.OrdinalIgnoreCase)) return c;
            first ??= c;
        }
        return first;
    }
}
