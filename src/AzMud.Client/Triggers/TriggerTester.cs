using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.Client.Triggers;

/// <summary>What a group of a trigger match captures.</summary>
public enum TriggerCaptureKind
{
    /// <summary><c>%1..%99</c> (<c>(...)</c>).</summary>
    Numbered,

    /// <summary>A named subpattern (<c>($name:...)</c>, regex <c>(?&lt;name&gt;...)</c>): the script's <c>$name</c>.</summary>
    Named,

    /// <summary>Captured straight into a variable (<c>&amp;var</c>, <c>&amp;%d{var}</c>): <c>@var</c>.</summary>
    Variable,
}

/// <summary>A group of a trigger match: <c>%1</c>, <c>$name</c> or <c>@var</c>, and where it matched.</summary>
public sealed record TriggerCapture(TriggerCaptureKind Kind, string Name, string Value, int Index, int Length);

/// <summary>One match of a pattern on the line (a trigger with Repeat within line has one per match).</summary>
public sealed record TriggerTestMatch(int Index, int Length, IReadOnlyList<string> Args, IReadOnlyDictionary<string, string> Named,
    IReadOnlyList<TriggerCapture> Captures);

/// <summary>The result of <see cref="TriggerTester.Test"/>: the compiled regex (or the error) and the matches.</summary>
public sealed record TriggerTestResult(string? Regex, string? Error, IReadOnlyList<TriggerTestMatch> Matches)
{
    public bool IsMatch => Matches.Count > 0;
}

/// <summary>
/// cMUD's Trigger Tester: a pattern against a line, compiled and matched exactly as <see cref="TriggerProcessor"/> does
/// for a line trigger (the same <see cref="IPatternCompiler"/>, the Case sensitive, Verbatim and Repeat within line
/// options), with the <c>%0..%n</c> arguments and <c>$name</c> locals the trigger's script would get, and the
/// <c>&amp;var</c> captures it would assign.
/// </summary>
/// <remarks>The line is plain text: a trigger with <see cref="TriggerFlags.MatchColor"/> is matched against the line's
/// ANSI codes at run time, which a typed sample does not have.</remarks>
public static class TriggerTester
{
    /// <summary>
    /// Compiles a trigger pattern as the trigger processor does: a <paramref name="verbatim"/> pattern is matched
    /// literally, anything else goes to <paramref name="compiler"/>. Throws <see cref="ArgumentException"/>,
    /// <see cref="FormatException"/> or <see cref="NotSupportedException"/> for an invalid pattern.
    /// </summary>
    public static CompiledPattern Compile(IPatternCompiler compiler, string pattern, TriggerPatternType type, bool caseSensitive, bool verbatim) =>
        verbatim
            ? new CompiledPattern(new Regex(Regex.Escape(pattern),
                RegexOptions.CultureInvariant | (caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase),
                DefaultPatternCompiler.MatchTimeout))
            : compiler.CompilePattern(pattern, type, caseSensitive);

    /// <summary>Tests <paramref name="line"/> against a pattern with the trigger options in <paramref name="flags"/>.</summary>
    public static TriggerTestResult Test(IPatternCompiler compiler, string pattern, TriggerPatternType type, TriggerFlags flags, string line)
    {
        CompiledPattern compiled;
        try
        {
            compiled = Compile(compiler, pattern, type, (flags & TriggerFlags.CaseSensitive) != 0, (flags & TriggerFlags.Verbatim) != 0);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or NotSupportedException)
        {
            return new TriggerTestResult(null, ex.Message, []);
        }
        var regex = compiled.Regex.ToString();
        if (pattern.Length == 0) return new TriggerTestResult(regex, null, []); // a trigger needs a pattern
        try
        {
            List<Match> matches;
            if ((flags & TriggerFlags.RepeatMatches) != 0) matches = compiled.Regex.Matches(line).ToList();
            else matches = compiled.Regex.Match(line) is { Success: true } m ? [m] : [];
            return new TriggerTestResult(regex, null, matches.Select(x => ToResult(x, compiled)).ToList());
        }
        catch (RegexMatchTimeoutException ex)
        {
            return new TriggerTestResult(regex, ex.Message, []);
        }
    }

    private static TriggerTestMatch ToResult(Match match, CompiledPattern pattern)
    {
        var (args, named) = Arguments(match, pattern, g => g.Value);
        var captures = new List<TriggerCapture>();
        foreach (Group g in match.Groups)
        {
            if (!g.Success) continue;
            if (int.TryParse(g.Name, out var number))
            {
                if (number > 0) captures.Add(new TriggerCapture(TriggerCaptureKind.Numbered, g.Name, g.Value, g.Index, g.Length));
            }
            else if (pattern.VariableCaptures.TryGetValue(g.Name, out var path))
                captures.Add(new TriggerCapture(TriggerCaptureKind.Variable, path, g.Value, g.Index, g.Length));
            else
                captures.Add(new TriggerCapture(TriggerCaptureKind.Named, g.Name, g.Value, g.Index, g.Length));
        }
        return new TriggerTestMatch(match.Index, match.Length, args, named, captures);
    }

    /// <summary>
    /// The script's arguments for a match: <c>%0</c> (the matched text) and <c>%1..%n</c> by group number, and the named
    /// groups except the <c>&amp;var</c> captures (<see cref="CompiledPattern.VariableCaptures"/>), which go to variables.
    /// </summary>
    internal static (List<string> Args, Dictionary<string, string> Named) Arguments(Match match, CompiledPattern? pattern, Func<Group, string> text)
    {
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var args = new List<string>();
        foreach (Group g in match.Groups)
        {
            var value = g.Success ? text(g) : "";
            if (int.TryParse(g.Name, out var number))
            {
                while (args.Count <= number) args.Add("");
                args[number] = value;
            }
            else if (pattern is null || !pattern.VariableCaptures.ContainsKey(g.Name))
            {
                named[g.Name] = value;
            }
        }
        return (args, named);
    }
}
