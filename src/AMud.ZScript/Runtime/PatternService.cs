using System.Text.RegularExpressions;
using AMud.Core.Model;
using AMud.ZScript.Patterns;

namespace AMud.ZScript.Runtime;

/// <summary>
/// The engine's pattern compiler: translates and caches trigger patterns and tracks which variables patterns
/// depend on, so that the host's compiled-trigger cache is flushed when such a variable changes.
/// </summary>
internal sealed class PatternService : IPatternEnvironment
{
    private readonly ZScriptEngine _engine;
    private readonly PatternCompiler _compiler;
    private readonly Dictionary<(string, bool, bool), (Regex Regex, IReadOnlyList<string> Vars)> _cache = new();
    private readonly HashSet<string> _patternVariables = new(StringComparer.OrdinalIgnoreCase);

    public PatternService(ZScriptEngine engine)
    {
        _engine = engine;
        _compiler = new PatternCompiler(this);
    }

    public PatternCompiler Compiler => _compiler;

    /// <summary>True if some compiled pattern references <c>@name</c>.</summary>
    public bool IsPatternVariable(string name) => _patternVariables.Contains(name);

    public void OnVariableChanged(string name)
    {
        if (!_patternVariables.Contains(name)) return;
        foreach (var key in _cache.Where(kv => kv.Value.Vars.Contains(name, StringComparer.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList())
            _cache.Remove(key);
    }

    public Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive) =>
        Get(pattern, type == TriggerPatternType.Regex, caseSensitive);

    public Regex CompileZMud(string pattern, bool caseSensitive) => Get(pattern, regexMode: false, caseSensitive);

    public Regex CompileRegex(string pattern, bool caseSensitive) => Get(pattern, regexMode: true, caseSensitive);

    private Regex Get(string pattern, bool regexMode, bool caseSensitive)
    {
        var key = (pattern, regexMode, caseSensitive);
        if (_cache.TryGetValue(key, out var hit)) return hit.Regex;
        var t = regexMode ? _compiler.TranslateRegex(pattern) : _compiler.Translate(pattern);
        var options = RegexOptions.CultureInvariant | (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
        var regex = new Regex(t.Regex, options, PatternCompiler.MatchTimeout);
        foreach (var v in t.Variables) _patternVariables.Add(v);
        if (_cache.Count > 5000) _cache.Clear();
        _cache[key] = (regex, t.Variables);
        return regex;
    }

    // ------------------------------------------------------------------ IPatternEnvironment

    public IReadOnlyList<string>? GetVariableItems(string name)
    {
        if (_engine.Host is null) return null;
        var v = _engine.Variables.Find(name, null);
        if (v is null) return null;
        var value = _engine.Variables.Read(v);
        if (value.Kind == ZValueKind.Record || value.LooksLikeRecord) return value.AsRecord().Keys.ToList();
        if (value.Kind == ZValueKind.List || value.LooksLikeList) return value.AsList().Strings.ToList();
        var s = value.AsString();
        return s.Length == 0 ? [] : [s];
    }

    public string CallFunction(string call) => _engine.Expand("%" + call.TrimStart('%'));

    public IEnumerable<string> DirectionCommands => _engine.Directions.AllCommands;
}
