using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.ZScript.Patterns;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// The engine's pattern compiler: translates and caches trigger patterns (<see cref="CompiledPattern"/>: the regex,
/// the <c>@variables</c> it embeds and its <c>&amp;var</c> captures). Cache entries are dropped when a variable they
/// embed changes (<see cref="OnVariableChanged"/>) or the directions change (<c>%t</c>).
/// </summary>
internal sealed class PatternService : IPatternEnvironment
{
    private readonly ZScriptEngine _engine;
    private readonly PatternCompiler _compiler;
    private readonly Dictionary<(string, bool, bool), Entry> _cache = new();
    private readonly HashSet<string> _dependencyNames = new(StringComparer.OrdinalIgnoreCase);

    private sealed record Entry(CompiledPattern Compiled, bool UsesDirections);

    public PatternService(ZScriptEngine engine)
    {
        _engine = engine;
        _compiler = new PatternCompiler(this);
    }

    public PatternCompiler Compiler => _compiler;

    /// <summary>Drops the cached patterns that embed <c>@name</c> (compared by the last path segment).</summary>
    public void OnVariableChanged(string name)
    {
        // Variables are assigned all the time: most of them are not embedded in any pattern.
        if (!_dependencyNames.Contains(name)) return;
        RemoveWhere(e => e.Compiled.VariableDependencies.Any(v => string.Equals(LastSegment(v), name, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Drops every cached pattern that embeds a variable (class changes can change what they resolve to).</summary>
    public void OnVariablesChanged() => RemoveWhere(e => e.Compiled.VariableDependencies.Count > 0);

    /// <summary>Drops the cached patterns that use <c>%t</c>.</summary>
    public void OnDirectionsChanged() => RemoveWhere(e => e.UsesDirections);

    private void RemoveWhere(Func<Entry, bool> predicate)
    {
        if (_cache.Count == 0) return;
        List<(string, bool, bool)>? remove = null;
        foreach (var (key, entry) in _cache)
            if (predicate(entry)) (remove ??= new()).Add(key);
        if (remove is null) return;
        foreach (var key in remove) _cache.Remove(key);
    }

    internal static string LastSegment(string path)
    {
        var slash = path.LastIndexOf('/');
        var name = slash >= 0 ? path[(slash + 1)..] : path;
        var dot = name.IndexOf('.');
        return dot > 0 ? name[..dot] : name;
    }

    public Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive) =>
        Get(pattern, type == TriggerPatternType.Regex, caseSensitive).Regex;

    public CompiledPattern CompilePattern(string pattern, TriggerPatternType type, bool caseSensitive) =>
        Get(pattern, type == TriggerPatternType.Regex, caseSensitive);

    public Regex CompileZMud(string pattern, bool caseSensitive) => Get(pattern, regexMode: false, caseSensitive).Regex;

    public Regex CompileRegex(string pattern, bool caseSensitive) => Get(pattern, regexMode: true, caseSensitive).Regex;

    private CompiledPattern Get(string pattern, bool regexMode, bool caseSensitive)
    {
        var key = (pattern, regexMode, caseSensitive);
        if (_cache.TryGetValue(key, out var hit)) return hit.Compiled;
        var t = regexMode ? _compiler.TranslateRegex(pattern) : _compiler.Translate(pattern);
        var options = RegexOptions.CultureInvariant | (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
        var regex = new Regex(t.Regex, options, PatternCompiler.MatchTimeout);
        var captures = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in t.CaptureVariables) captures[PatternCompiler.EncodeCaptureVariable(path)] = path;
        var compiled = new CompiledPattern(regex)
        {
            VariableDependencies = t.Variables.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            VariableCaptures = captures,
        };
        if (_cache.Count > 5000)
        {
            _cache.Clear();
            _dependencyNames.Clear();
        }
        foreach (var v in compiled.VariableDependencies) _dependencyNames.Add(LastSegment(v));
        _cache[key] = new Entry(compiled, t.UsesDirections);
        return compiled;
    }

    // ------------------------------------------------------------------ IPatternEnvironment

    public IReadOnlyList<string>? GetVariableItems(string name)
    {
        if (_engine.Host is null) return null;
        var v = _engine.Variables.Find(name, null);
        if (v is null) return null;
        // Expanded-string and expression variables are matched by their current (expanded) value.
        var value = v.Type is VariableType.ExpandedString or VariableType.Expression
            ? ZValue.FromString(_engine.Expand("@" + name))
            : _engine.Variables.Read(v);
        if (value.Kind == ZValueKind.Record || value.LooksLikeRecord) return value.AsRecord().Keys.ToList();
        if (value.Kind == ZValueKind.List || value.LooksLikeList) return value.AsList().Strings.ToList();
        var s = value.AsString();
        return s.Length == 0 ? [] : [s];
    }

    public string CallFunction(string call) => _engine.Expand("%" + call.TrimStart('%'));

    public IEnumerable<string> DirectionCommands => _engine.Directions.AllCommands;
}
