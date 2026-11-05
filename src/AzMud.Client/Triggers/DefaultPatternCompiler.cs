using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Client.Triggers;

/// <summary>
/// Fallback <see cref="IPatternCompiler"/> used until the zScript engine supplies the real zMUD pattern
/// compiler. Regex patterns are compiled as-is; zMUD patterns are treated as literal text, except that a
/// leading <c>^</c> and trailing <c>$</c> are honoured as anchors.
/// </summary>
public sealed class DefaultPatternCompiler : IPatternCompiler
{
    public static DefaultPatternCompiler Instance { get; } = new();

    /// <summary>Guards against catastrophic backtracking in user-written regexes.</summary>
    public static TimeSpan MatchTimeout { get; } = TimeSpan.FromSeconds(1);

    public Regex Compile(string pattern, TriggerPatternType type, bool caseSensitive)
    {
        var options = RegexOptions.CultureInvariant | (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase);
        if (type == TriggerPatternType.Regex) return new Regex(pattern, options, MatchTimeout);

        var start = pattern.StartsWith('^');
        var end = pattern.Length > (start ? 1 : 0) && pattern.EndsWith('$');
        var body = pattern[(start ? 1 : 0)..(end ? pattern.Length - 1 : pattern.Length)];
        return new Regex((start ? "^" : "") + Regex.Escape(body) + (end ? "$" : ""), options, MatchTimeout);
    }
}
