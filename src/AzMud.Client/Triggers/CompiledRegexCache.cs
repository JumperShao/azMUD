using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using AzMud.Core.Scripting;

namespace AzMud.Client.Triggers;

/// <summary>
/// Trigger regexes compiled to IL (<see cref="RegexOptions.Compiled"/>), shared by every session of the process.
/// </summary>
/// <remarks>
/// <para>Every received line is matched against every enabled trigger, so the trigger processor trades a slower
/// first use (compiling a regex to IL and running it the first time takes about half a millisecond, and some 8 KB more
/// memory than the interpreter's form) for matching several times faster than the regex interpreter. Sessions that
/// load the same packages share one compiled regex per pattern.</para>
/// <para>Only patterns that do not embed <c>@variables</c> are compiled: those are rebuilt whenever one of their
/// variables changes (a list of enemies a trigger keeps up to date), and compiling them each time would cost more
/// than it saves. A <see cref="Regex"/> is immutable and safe to match from several threads at once; the cache only
/// ever adds entries, and two sessions compiling the same pattern at the same moment just keep one of the two.</para>
/// </remarks>
internal static class CompiledRegexCache
{
    /// <summary>Beyond this many distinct patterns, regexes are no longer compiled (each one holds its IL).</summary>
    private const int MaxEntries = 2048;

    private static readonly ConcurrentDictionary<(string Pattern, RegexOptions Options, TimeSpan Timeout), Regex> Cache = new();

    /// <summary>The number of compiled regexes held (for tests).</summary>
    internal static int Count => Cache.Count;

    /// <summary>True when <paramref name="compiled"/> is worth compiling (see the remarks).</summary>
    public static bool CanUpgrade(CompiledPattern compiled) =>
        compiled.VariableDependencies.Count == 0 && (compiled.Regex.Options & (RegexOptions.Compiled | RegexOptions.NonBacktracking)) == 0;

    /// <summary>
    /// <paramref name="compiled"/> with its regex compiled to IL (the same pattern, options and timeout), or
    /// <paramref name="compiled"/> itself when it cannot be (<see cref="CanUpgrade"/>), the cache is full, or the regex is
    /// not compiled yet and <paramref name="budget"/> (the compilations the caller still allows) is used up. A regex
    /// compiled here takes one from <paramref name="budget"/>; one another trigger or session compiled is free.
    /// </summary>
    public static CompiledPattern Upgrade(CompiledPattern compiled, ref int budget)
    {
        if (!CanUpgrade(compiled)) return compiled;
        var regex = compiled.Regex;
        var key = (regex.ToString(), regex.Options, regex.MatchTimeout);
        if (!Cache.TryGetValue(key, out var shared))
        {
            if (budget <= 0 || Cache.Count >= MaxEntries) return compiled;
            budget--;
            shared = Cache.GetOrAdd(key, k => new Regex(k.Pattern, k.Options | RegexOptions.Compiled, k.Timeout));
        }
        return compiled with { Regex = shared };
    }
}
