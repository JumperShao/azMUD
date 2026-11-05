using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.Core.Scripting;

namespace AzMud.ZScript.Tests;

/// <summary>
/// <see cref="RegexLiterals"/> and <see cref="CompiledPattern.MayMatch"/>: the text search the trigger processor makes
/// before running a trigger's regex must never rule out a line the regex matches.
/// </summary>
public sealed class RegexLiteralsTests : ScriptTestBase
{
    /// <summary>The Kelvin sign, which the regex's invariant case folding equates with <c>k</c>.</summary>
    private static readonly string Kelvin = ((char)0x212A).ToString();

    [Theory]
    [InlineData(@"^You\ receive\ (?<1>\d+)\ experience", "You receive ", true)]
    [InlineData(@".*\ DEVASTATES\ .*", " DEVASTATES ", false)]
    [InlineData(@"^(?<1>[a-zA-Z]+)\ tells\ you\ '(?<2>.*)'", " tells you '", false)]
    [InlineData(@"abc+d", "ab", false)]
    [InlineData(@"^abc*", "ab", true)]
    [InlineData(@"xyz{2}w", "xy", false)]
    [InlineData(@"(?:foo|bar)baz", "baz", false)]
    [InlineData(@"\[(?<1>\w+)\]", "[", false)]
    [InlineData(@"\p{L}abc", "abc", false)]
    [InlineData(@"\x41bc", "bc", false)]
    [InlineData(@"\u0041bcd", "bcd", false)]
    [InlineData(@"(\w)\1xy", "xy", false)]
    [InlineData(@"a[bc]de", "de", false)]
    [InlineData(@"^\.foo", ".foo", true)]
    [InlineData(@"(?<n>a)\k<n>zz", "zz", false)]
    public void Finds_the_text_every_match_contains(string regex, string expected, bool atStart)
    {
        var (text, start) = RegexLiterals.Find(regex, RegexOptions.None);
        Assert.Equal(expected, text);
        Assert.Equal(atStart, start);
    }

    [Theory]
    [InlineData(@"foo|bar")]
    [InlineData(@"(?i)foo")]
    [InlineData(@"(?x)f o o")]
    [InlineData(@"a(?i:b)c")]
    [InlineData(@"a{b")]
    [InlineData(@"[]a]")]
    [InlineData(@"[a-z-[aeiou]]x")]
    [InlineData(@".*")]
    [InlineData(@"(abc)")]
    [InlineData(@"a)")]
    public void Gives_up_when_unsure(string regex) => Assert.Null(RegexLiterals.Find(regex, RegexOptions.None).Text);

    [Fact]
    public void Consecutive_zmud_stars_become_one_wildcard()
    {
        Assert.Equal(@".*\ DEVASTATES\ .*", Engine.TranslatePattern("*** DEVASTATES ***", TriggerPatternType.ZMud).Regex);
        Assert.Equal(@"(?<1>.*)(?<2>.*)", Engine.TranslatePattern("(*)(*)", TriggerPatternType.ZMud).Regex);
        Assert.Matches(Engine.Compile("a**b", TriggerPatternType.ZMud, false), "aXYb");
    }

    [Fact]
    public void Multiline_and_whitespace_options_are_respected()
    {
        Assert.Equal(("abc", false), RegexLiterals.Find("^abc", RegexOptions.Multiline));
        Assert.Equal((null, false), RegexLiterals.Find("abc", RegexOptions.IgnorePatternWhitespace));
    }

    [Fact]
    public void Ignoring_case_outside_ascii_leaves_the_decision_to_the_regex()
    {
        // The regex's invariant case folding equates the Kelvin sign with k; ordinal case folding does not.
        var regex = new Regex("kelvin", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var pattern = new CompiledPattern(regex) { RequiredText = "kelvin" };
        Assert.Matches(regex, Kelvin + "elvin");
        Assert.True(pattern.MayMatch(Kelvin + "elvin"));
        Assert.True(pattern.MayMatch("KELVIN"));
        Assert.False(pattern.MayMatch("celsius"));
        var exact = new CompiledPattern(new Regex("kelvin", RegexOptions.CultureInvariant)) { RequiredText = "kelvin" };
        Assert.False(exact.MayMatch("KELVIN"));
    }

    /// <summary>Every pattern and line of the pattern tests, crossed: a line the regex matches is never ruled out.</summary>
    [Fact]
    public void Never_rules_out_a_line_the_pattern_tests_match()
    {
        var zmud = InlineData(nameof(PatternTests.Matches));
        var regex = InlineData(nameof(PatternTests.RegexPcreCompatibility));
        Assert.NotEmpty(zmud);
        Assert.NotEmpty(regex);
        var lines = zmud.Concat(regex).Select(d => d.Line).SelectMany(Variants).Distinct().ToList();
        var ruledOut = 0;
        foreach (var (patterns, type) in new[] { (zmud, TriggerPatternType.ZMud), (regex, TriggerPatternType.Regex) })
            foreach (var p in patterns.Select(d => d.Pattern).Distinct())
                foreach (var caseSensitive in new[] { false, true })
                    ruledOut += Check(Engine.Compile(p, type, caseSensitive), lines);
        Assert.True(ruledOut > 100, $"only {ruledOut} lines ruled out");
    }

    /// <summary>Random zMUD patterns against random lines over a small alphabet.</summary>
    [Fact]
    public void Never_rules_out_a_line_random_patterns_match()
    {
        var random = new Random(7);
        string[] tokens = ["a", "b", "ab", " ", "K", "k", Kelvin, "x", "%w", "%d", "*", "?", "(", ")", "~(", "{a|b}", "[ab]", "^", "$", "~*", "1", "\u00E9", "\u00C9", "&3", "%s"];
        string[] alphabet = ["a", "b", "A", "B", " ", "k", "K", Kelvin, "x", "X", "1", "2", "(", ")", "*", "\u00E9", "\u00C9", "^", "$"];
        var ruledOut = 0;
        for (var n = 0; n < 1500; n++)
        {
            var sb = new StringBuilder();
            var length = random.Next(1, 7);
            for (var i = 0; i < length; i++) sb.Append(tokens[random.Next(tokens.Length)]);
            var pattern = sb.ToString();
            var lines = new List<string>();
            for (var l = 0; l < 40; l++)
            {
                var line = new StringBuilder();
                var size = random.Next(0, 12);
                for (var i = 0; i < size; i++) line.Append(alphabet[random.Next(alphabet.Length)]);
                lines.Add(line.ToString());
            }
            // Lines made from the pattern's own literal characters, so that some of them match.
            lines.Add(pattern.Replace("%w", "ab").Replace("%d", "12").Replace("~", "").Replace("*", "xx").Replace("?", "a").Replace("%s", " "));
            lines.AddRange(lines.SelectMany(Variants).ToList());
            foreach (var caseSensitive in new[] { false, true })
            {
                Regex regex;
                try
                {
                    regex = Engine.Compile(pattern, TriggerPatternType.ZMud, caseSensitive);
                }
                catch (ArgumentException)
                {
                    continue;
                }
                ruledOut += Check(regex, lines);
            }
        }
        Assert.True(ruledOut > 1000, $"only {ruledOut} lines ruled out");
    }

    /// <summary>Random regexes (quantifiers, groups, classes, escapes, alternations, inline options) against random lines.</summary>
    [Fact]
    public void Never_rules_out_a_line_random_regexes_match()
    {
        var random = new Random(11);
        string[] tokens =
        [
            "a", "b", "k", "K", " ", "x", "ab", "b+", "a*", "k?", "x{2}", "a{1,}", "(a|b)", "(?:ab)?", "[ab]", "[^a]", @"\d", @"\w+",
            @"\.", @"\(", "|", "(?i)", "(?i:k)", "^", "$", ".", ".*?", @"\x41", @"\p{L}", "(?<n>a)", @"\k<n>", @"\1", "1", "\u00E9",
        ];
        string[] alphabet = ["a", "b", "A", "B", " ", "k", "K", Kelvin, "x", "X", "1", ".", "(", "\u00E9", "\u00C9"];
        var ruledOut = 0;
        for (var n = 0; n < 1500; n++)
        {
            var sb = new StringBuilder();
            var length = random.Next(1, 6);
            for (var i = 0; i < length; i++) sb.Append(tokens[random.Next(tokens.Length)]);
            var lines = new List<string>();
            for (var l = 0; l < 40; l++)
            {
                var line = new StringBuilder();
                var size = random.Next(0, 10);
                for (var i = 0; i < size; i++) line.Append(alphabet[random.Next(alphabet.Length)]);
                lines.Add(line.ToString());
            }
            lines.AddRange(lines.SelectMany(Variants).ToList());
            foreach (var options in new[] { RegexOptions.None, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexOptions.Multiline })
            {
                Regex regex;
                try
                {
                    regex = new Regex(sb.ToString(), options);
                }
                catch (ArgumentException)
                {
                    continue;
                }
                ruledOut += Check(regex, lines);
            }
        }
        Assert.True(ruledOut > 1000, $"only {ruledOut} lines ruled out");
    }

    /// <summary>Asserts the property for every line; returns how many lines the text search ruled out.</summary>
    private static int Check(Regex regex, IEnumerable<string> lines)
    {
        var (text, atStart) = RegexLiterals.Find(regex.ToString(), regex.Options);
        var pattern = new CompiledPattern(regex) { RequiredText = text, RequiredAtStart = atStart };
        var ruledOut = 0;
        foreach (var line in lines)
        {
            var may = pattern.MayMatch(line);
            if (!may) ruledOut++;
            if (regex.IsMatch(line)) Assert.True(may, $"/{regex}/ (required \"{text}\", at start {atStart}) matches \"{line}\" but was ruled out");
        }
        return ruledOut;
    }

    private static IEnumerable<string> Variants(string line) =>
        [line, line.ToUpperInvariant(), line.ToLowerInvariant(), line.Replace("k", Kelvin).Replace("K", Kelvin), "pre " + line, line + " post"];

    private static List<(string Pattern, string Line)> InlineData(string method) =>
        typeof(PatternTests).GetMethod(method)!.GetCustomAttributes<InlineDataAttribute>()
            .Select(a => a.GetData(null!).Single())
            .Select(d => ((string)d[0], (string)d[1]))
            .ToList();
}
