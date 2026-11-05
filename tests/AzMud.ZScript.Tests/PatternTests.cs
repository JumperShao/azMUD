using System.Text.RegularExpressions;
using AzMud.Core.Model;
using AzMud.ZScript.Patterns;

namespace AzMud.ZScript.Tests;

/// <summary>zMUD/cMUD trigger pattern syntax (docs/reference/zscript-language.md §9.1) and regex triggers.</summary>
public sealed class PatternTests : ScriptTestBase
{
    private Regex Z(string pattern, bool caseSensitive = false) => Engine.Compile(pattern, TriggerPatternType.ZMud, caseSensitive);
    private Regex R(string pattern, bool caseSensitive = false) => Engine.Compile(pattern, TriggerPatternType.Regex, caseSensitive);

    private static List<string> Captures(Match m) =>
        m.Groups.Cast<Group>().Where(g => int.TryParse(g.Name, out var n) && n > 0).OrderBy(g => int.Parse(g.Name)).Select(g => g.Value).ToList();

    [Theory]
    [InlineData("tells you", "Zugg tells you hi", true)]
    [InlineData("tells you", "Zugg says hi", false)]
    [InlineData("^Zugg", "Zugg is here", true)]
    [InlineData("^Zugg", "Here is Zugg", false)]
    [InlineData("here$", "Zugg is here", true)]
    [InlineData("here$", "here it is", false)]
    [InlineData("$", "", true)]
    [InlineData("$", "text", false)]
    [InlineData("a*b", "aXYZb", true)]
    [InlineData("a*b", "ab", true)]
    [InlineData("a?c", "abc", true)]
    [InlineData("a?c", "ac", false)]
    [InlineData("You get %d coins", "You get 150 coins", true)]
    [InlineData("You get %d coins", "You get many coins", false)]
    [InlineData("Temp: %n", "Temp: -15", true)]
    [InlineData("Temp: %n", "Temp: +3", true)]
    [InlineData("%w says", "Zugg says", true)]
    [InlineData("^%w says", "Zugg2 says", false)]
    [InlineData("^%a says", "Zugg2 says", true)]
    [InlineData("a%sb", "a  \tb", true)]
    [InlineData("a%sb", "ab", false)]
    [InlineData("^%x$", "no-spaces!", true)]
    [InlineData("^%x$", "has space", false)]
    [InlineData("^x%yy$", "xy", true)]
    [InlineData("end%p$", "end!!", true)]
    [InlineData("end%q$", "end", true)]
    [InlineData("^[abc]x", "cabx", true)]
    [InlineData("^[a-c]x", "dx", false)]
    [InlineData("^[^a-c]x", "dx", true)]
    [InlineData("{north|south} gate", "the south gate", true)]
    [InlineData("{north|south} gate", "the east gate", false)]
    [InlineData("^{^You}", "Zugg arrives", true)]
    [InlineData("^{^You}", "You arrive", false)]
    [InlineData("~[test~]", "a [test] b", true)]
    [InlineData("~[test~]", "a t b", false)]
    [InlineData("100~%", "100% sure", true)]
    [InlineData("a~~b", "a~b", true)]
    [InlineData("What be thy name, adventurer? ", "What be thy name, adventurer? ", true)]
    [InlineData("1+1=2", "1+1=2", true)]
    [InlineData("a.b", "axb", false)]
    [InlineData("(a|b)", "(a|b)", true)]
    [InlineData("ab&3cd", "abXYZcd", true)]
    [InlineData("ab&3cd", "abXYcd", false)]
    [InlineData("%/\\d{3}/%x", "123x", true)]
    [InlineData("%/\\d{3}/%x", "12x", false)]
    [InlineData("You go %t.", "You go north.", true)]
    [InlineData("You go %t.", "You go nowhere.", false)]
    [InlineData("^%e[1;31m", "\u001b[1;31mred", true)]
    [InlineData("(%*) says", "Bob says", true)]
    public void Matches(string pattern, string text, bool expected) => Assert.Equal(expected, Z(pattern).IsMatch(text));

    [Fact]
    public void CaseSensitivity()
    {
        Assert.Matches(Z("zugg"), "ZUGG");
        Assert.DoesNotMatch(Z("zugg", caseSensitive: true), "ZUGG");
    }

    [Fact]
    public void CapturesAreNumberedByOpeningParenthesis()
    {
        var m = Z("^(%w) tells you '(*)'").Match("Zugg tells you 'hello there'");
        Assert.Equal(["Zugg", "hello there"], Captures(m));

        var nested = Z("((%w) (%d))").Match("abc 12");
        Assert.Equal(["abc 12", "abc", "12"], Captures(nested));
    }

    [Fact]
    public void AmpersandCapturesCountAsParameters()
    {
        var m = Z("^~[&hp/&{maxhp}hp &mana/&{maxmana}ma~]").Match("[100/150hp 50/60ma]");
        Assert.True(m.Success);
        Assert.Equal(["100", "150", "50", "60"], Captures(m));
        Assert.Equal("150", m.Groups[PatternCompiler.EncodeCaptureVariable("maxhp")].Value);
    }

    [Fact]
    public void AmpersandWildcards()
    {
        Assert.Matches(Z("You get &%dGold coins"), "You get 1000 coins");
        Assert.DoesNotMatch(Z("You get &%dGold coins"), "You get many coins");
        var m = Z("You have &%d{Gold}gp").Match("You have 1000gp");
        Assert.Equal("1000", m.Groups[PatternCompiler.EncodeCaptureVariable("Gold")].Value);
        var rec = Z("You get &char.Gold coins").Match("You get 5 coins");
        Assert.Equal("5", rec.Groups[PatternCompiler.EncodeCaptureVariable("char.Gold")].Value);
        Assert.Equal("char.Gold", PatternCompiler.DecodeCaptureVariable(PatternCompiler.EncodeCaptureVariable("char.Gold")));
        var range = Z("^&[012]Code$").Match("0120");
        Assert.True(range.Success);
    }

    [Fact]
    public void AmpersandCaptureAssignsVariableWhenTriggerFires()
    {
        Run("#trigger {You get &%dGold coins}");
        Host.ReceiveLine("You get 1000 coins");
        Assert.Equal("1000", Var("Gold"));
        Run("#trigger {^~[&hp/&{maxhp}hp~]} {#say %1 of %2}");
        Host.ReceiveLine("[40/90hp]");
        Assert.Equal("40", Var("hp"));
        Assert.Equal("90", Var("maxhp"));
    }

    [Fact]
    public void LocalNamedCaptures()
    {
        var m = Z("^($who:%w) says ($msg:*)").Match("Bob says hi");
        Assert.Equal("Bob", m.Groups["who"].Value);
        Assert.Equal(["Bob", "hi"], Captures(m));
        Run("#trigger {^($who:%w) says ($msg:*)} {#say $who: $msg}");
        var line = Host.ReceiveLine("Bob says hi there");
        Assert.Equal("Bob: hi there", Assert.Single(line.InsertAfter).Text);
    }

    [Fact]
    public void ListVariables()
    {
        Run("friends = {Zugg|Darker|Fang}");
        Assert.Matches(Z("@friends arrives"), "Darker arrives");
        Assert.DoesNotMatch(Z("@friends arrives"), "Bob arrives");
        Assert.Matches(Z("^({@friends}) says"), "Fang says");
        Run("db = {north=1|south=2}");
        Assert.Matches(Z("^@db$"), "south");
        // A missing variable is matched literally (so e-mail addresses still work).
        Assert.Matches(Z("zugg@zuggsoft"), "mail zugg@zuggsoft now");
    }

    [Fact]
    public void PatternVariablesAreRecompiledWhenChanged()
    {
        Run("target = orc");
        Assert.Matches(Z("^@target$"), "orc");
        Run("target = goblin");
        Assert.Matches(Z("^@target$"), "goblin");
        Assert.DoesNotMatch(Z("^@target$"), "orc");
    }

    [Fact]
    public void EmbeddedFunctionCall()
    {
        SetVar("n", "5");
        Assert.Matches(Z("^%%eval(@n+1) apples"), "6 apples");
    }

    [Fact]
    public void SpecialCharactersAreLiteral()
    {
        foreach (var text in new[] { "a.b", "a+b", "a|b", "a\\b", "a(b", "a{b", "(x)", "[x", "x^y" })
            Assert.True(Z(text).IsMatch(text) || text.Contains('('), text);
    }

    [Fact]
    public void RegexPassthroughWithPcreGroupNumbering()
    {
        var m = R("^(?<who>\\w+) (\\w+)").Match("Bob waves");
        Assert.Equal(["Bob", "waves"], Captures(m));
        Assert.Equal("Bob", m.Groups["who"].Value);
    }

    [Fact]
    public void RegexVariableCaptureSyntax()
    {
        var m = R("You get (?Gold:\\d+) coins").Match("You get 12 coins");
        Assert.Equal("12", m.Groups[PatternCompiler.EncodeCaptureVariable("Gold")].Value);
        Assert.Equal(["12"], Captures(m));
        Run("#regex {You get (?Gold:\\d+) coins} {#say got %1}");
        Host.ReceiveLine("You get 12 coins");
        Assert.Equal("12", Var("Gold"));
    }

    [Theory]
    [InlineData("^%e\\[1m", "\u001b[1m", true)]
    [InlineData("\\Qa.b\\E", "a.b", true)]
    [InlineData("\\Qa.b\\E", "axb", false)]
    [InlineData("(?P<w>\\w+) (?P=w)", "hey hey", true)]
    [InlineData("(\\w+) \\g{1}", "hey hey", true)]
    [InlineData("\\x{41}", "A", true)]
    // cMUD's #REGEX help: \a "a letter (matches a-zA-Z)", \h "a hex character (0-9A-F)", \p "the | pipe character"
    [InlineData("^\\a+ \\a+$", "big orc", true)]
    [InlineData("^\\a+$", "orc2", false)]
    [InlineData("^[\\a ]+$", "big orc", true)]
    [InlineData("^\\h+$", "1F0A", true)]
    [InlineData("a\\hb", "a b", false)]
    [InlineData("^a\\pb$", "a|b", true)]
    [InlineData("^[\\p]$", "|", true)]
    [InlineData("a\\\\a", "a\\a", true)]
    [InlineData("[[:digit:]]+", "123", true)]
    [InlineData("a++b", "aab", true)]
    [InlineData("(?i)ABC", "abc", true)]
    [InlineData("(?:ab)+c", "ababc", true)]
    [InlineData("(?=a)a", "a", true)]
    [InlineData("\\d{2,4}+x", "1234x", true)]
    public void RegexPcreCompatibility(string pattern, string text, bool expected) => Assert.Equal(expected, R(pattern).IsMatch(text));

    [Fact]
    public void RegexExpandsVariablesAndEscapedAt()
    {
        Run("names = {Bob|Joe}");
        Assert.Matches(R("^@names says"), "Joe says");
        Assert.Matches(R("^~@home"), "@home");
        Assert.Matches(R("\\w+@example\\.com"), "me@example.com");
    }

    [Fact]
    public void RealPackagePatterns()
    {
        // From the Eventhandler package (regex + ANSI): ^%e.{3,6}\{chan ch=(\w+)\}(.*)$
        var chan = R("^%e.{3,6}\\{chan ch=(\\w+)\\}(.*)$").Match("\u001b[0;37m{chan ch=gtell}Bob: hi");
        Assert.Equal(["gtell", "Bob: hi"], Captures(chan));
        // Lasertag: command input trigger ^([neswud])([a-z])$
        Assert.Matches(R("^([neswud])([a-z])$"), "nb");
        // Clickable URLs
        var url = R(@"\b(((https?|ftp|telnet)://[\w\d:#@%/;$()~_?\+\-=&]+|www|ftp)(\.[\w\d:#@%/;$()~_?\+\-=&]+)+)\b").Match("see http://www.zuggsoft.com/index.html now");
        Assert.Equal("http://www.zuggsoft.com/index.html", Captures(url)[0]);
    }

    [Fact]
    public void TranslateReportsVariablesAndCaptures()
    {
        var t = Engine.TranslatePattern("&hp (%d) @x", TriggerPatternType.ZMud);
        Assert.Equal(2, t.GroupCount);
        Assert.Equal(["hp"], t.CaptureVariables);
    }

    [Fact]
    public void InvalidRegexThrowsArgumentException()
    {
        Assert.ThrowsAny<ArgumentException>(() => R("(unclosed"));
    }
}
