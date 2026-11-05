using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Tests;

public sealed class ParserTests
{
    private static ScriptBlock Parse(string text, SyntaxChars? chars = null)
    {
        var p = ScriptParser.Parse(text, chars);
        Assert.False(p.HasErrors, string.Join("\n", p.Diagnostics));
        return p.Root;
    }

    private static IReadOnlyList<Statement> Statements(string text) => Parse(text).Statements;

    [Theory]
    [InlineData("a;b;c", 3)]
    [InlineData("a\nb\nc", 3)]
    [InlineData("a\r\nb\r\n\r\nc", 3)]
    [InlineData(";;a;;", 1)]
    [InlineData("#if (1) {a;b};c", 2)]
    [InlineData("#if (1) {\n a\n b\n}\nc", 2)]
    [InlineData("say \"a;b\";c", 2)]
    [InlineData("say ~;hi;c", 2)]
    [InlineData("say %if(1,a;b,c);d", 2)]
    [InlineData("say (hi;there)", 2)]
    [InlineData("#show (a;b)", 1)]
    [InlineData("", 0)]
    public void SplitsStatements(string text, int count) => Assert.Equal(count, Statements(text).Count);

    [Fact]
    public void Comments_AtStatementStartAndInline()
    {
        var s = Statements("// comment\n#say hi // trailing\n/* block\n comment */ #say there");
        Assert.Equal(2, s.Count);
        Assert.Equal("hi", ((CommandStatement)s[0]).RawArgs);
    }

    [Fact]
    public void DoubleSlashPathIsNotAComment()
    {
        var s = Statements("#var //Combat/Data/combatData.Enemy {$enemyName}");
        var cmd = Assert.IsType<CommandStatement>(Assert.Single(s));
        Assert.Equal(2, cmd.Args.Count);
        Assert.Equal("//Combat/Data/combatData.Enemy", cmd.Args[0].Raw);
        Assert.Equal("http://x.org", ((CommandStatement)Statements("#url http://x.org")[0]).Args[0].Raw);
    }

    [Fact]
    public void ContinuationLines_ForElseBranchAndSwitch()
    {
        var s = Statements("#if (@a) {\n  one\n}\n{\n  two\n}\nthree");
        Assert.Equal(2, s.Count);
        Assert.Equal(3, ((CommandStatement)s[0]).Args.Count);

        var sw = Statements("#switch (@a=1) {one}\n  (@a=2) {two}\n  {other}\nnext");
        Assert.Equal(2, sw.Count);
        Assert.Equal(5, ((CommandStatement)sw[0]).Args.Count);
    }

    [Fact]
    public void IndentedTextIsNotAContinuation()
    {
        var s = Statements("#if (1) {\n  #say a\n  (b)\n}");
        var block = ((CommandStatement)s[0]).Args[1].Block;
        Assert.Equal(2, block.Statements.Count);
    }

    [Theory]
    [InlineData("#AL", "ALIAS")]
    [InlineData("#alias", "ALIAS")]
    [InlineData("#TR", "TRIGGER")]
    [InlineData("#trig", "TRIGGER")]
    [InlineData("#VA", "VARIABLE")]
    [InlineData("#var", "VARIABLE")]
    [InlineData("#SH", "SHOW")]
    [InlineData("#EC", "ECHO")]
    [InlineData("#ec", "ECHO")]
    [InlineData("#CO", "COLOR")]
    [InlineData("#CON", "CONNECT")]
    [InlineData("#COND", "CONDITION")]
    [InlineData("#QUE", "QUEUE")]
    [InlineData("#RET", "RETURN")]
    [InlineData("#RE", "RETRACE")]
    [InlineData("#SCR", "SCRIPT")]
    [InlineData("#STA", "STATE")]
    [InlineData("#STAT", "STATE")]
    [InlineData("#ST", "STATUS")]
    [InlineData("#UNT", "UNTRIGGER")]
    [InlineData("#UN", "UNTIL")]
    [InlineData("#T+", "T+")]
    [InlineData("#t-", "T-")]
    [InlineData("#I", "IF")]
    [InlineData("#raise", "RAISEEVENT")]
    [InlineData("#raiseevent", "RAISEEVENT")]
    [InlineData("#win", "WINDOW")]
    [InlineData("#exec", "EXECUTE")]
    [InlineData("#sendp", "SENDPROMPT")]
    [InlineData("#zap", "DISCONNECT")]
    public void ResolvesCommandAbbreviations(string text, string name)
    {
        var cmd = Assert.IsType<CommandStatement>(Assert.Single(Statements(text + " x")));
        Assert.Equal(name, cmd.Command.Name);
    }

    [Theory]
    [InlineData("#TRIGGERS")] // longer than the name
    [InlineData("#T")] // shorter than any minimum abbreviation that matches uniquely
    [InlineData("#XYZZY")]
    public void UnknownCommandsAreErrors(string text)
    {
        // cMUD 3.34 does not compile a line with an unknown #command: none of it runs.
        var p = ScriptParser.Parse(text + " x");
        Assert.True(p.HasErrors);
        Assert.IsType<UnknownCommandStatement>(p.Root.Statements[0]);
    }

    [Fact]
    public void TokenizesArguments()
    {
        var cmd = (CommandStatement)Statements("#tr {pat (%d)} {say %1} \"cls\" (1+2) bare%ansi(red)\"q\" {a}{b}")[0];
        var forms = cmd.Args.Select(a => a.Form).ToList();
        Assert.Equal([ArgForm.Brace, ArgForm.Brace, ArgForm.Quoted, ArgForm.Paren, ArgForm.Bare, ArgForm.Brace, ArgForm.Brace], forms);
        Assert.Equal("pat (%d)", cmd.Args[0].Content);
        Assert.Equal("bare%ansi(red)\"q\"", cmd.Args[4].Raw);
    }

    [Fact]
    public void AdjacentGroupsAreSeparateArguments()
    {
        var cmd = (CommandStatement)Statements("#if(@a){b}{c}")[0];
        Assert.Equal(3, cmd.Args.Count);
        Assert.Equal(ArgForm.Paren, cmd.Args[0].Form);
    }

    [Fact]
    public void FunctionParenthesesGroupSpaces()
    {
        var cmd = (CommandStatement)Statements("#exec %replace( %walk( $roomKey), \".\", \"ru \")")[0];
        Assert.Single(cmd.Args);
    }

    [Fact]
    public void RestOfLineCommandsKeepOneArgument()
    {
        var cmd = (CommandStatement)Statements("#show   hello   world")[0];
        Assert.Single(cmd.Args);
        Assert.Equal("hello   world", cmd.Args[0].Raw);
    }

    [Fact]
    public void RepeatStatement()
    {
        var r = Assert.IsType<RepeatStatement>(Statements("#3 kill mound")[0]);
        Assert.Equal(3, r.Count);
        Assert.IsType<TextStatement>(Assert.Single(r.Body.Statements));
        var braced = Assert.IsType<RepeatStatement>(Statements("#2 {n;e}")[0]);
        Assert.Equal(2, braced.Body.Statements.Count);
    }

    [Theory]
    [InlineData("hp = 100", "hp")]
    [InlineData("hp=100", "hp")]
    [InlineData("hp := 100", "hp")]
    [InlineData("$x = 1", "$x")]
    [InlineData("rec.key = 1", "rec.key")]
    [InlineData("//Pkg/Data/rec.key = 1", "//Pkg/Data/rec.key")]
    [InlineData("Class/var = 1", "Class/var")]
    [InlineData("@hp = 1", "hp")]
    public void Assignments(string text, string target)
    {
        var a = Assert.IsType<AssignmentStatement>(Parse(text).Statements[0]);
        Assert.Equal(target, a.Target);
    }

    [Theory]
    [InlineData("say x = y")]
    [InlineData("a == b")]
    [InlineData("a =~ b")]
    public void NotAssignments(string text) => Assert.IsNotType<AssignmentStatement>(Parse(text).Statements[0]);

    [Fact]
    public void Speedwalks()
    {
        var s = Assert.IsType<SpeedwalkStatement>(Statements(".3n2e")[0]);
        Assert.Equal("3n2e", s.Path);
        Assert.False(s.Reverse);
        var r = Assert.IsType<SpeedwalkStatement>(Statements("..magic")[0]);
        Assert.True(r.Reverse);
        Assert.Equal("magic", r.Path);
        Assert.IsType<TextStatement>(Statements(". hello")[0]);
    }

    [Fact]
    public void TextStatementFirstWord()
    {
        var t = Assert.IsType<TextStatement>(Statements("kk orc \"big one\" {x y}")[0]);
        Assert.Equal("kk", t.FirstWord);
        Assert.Equal(3, t.Args.Count);
        Assert.Null(((TextStatement)Statements("~kill orc")[0]).FirstWord);
        Assert.Null(((TextStatement)Statements("@cmd orc")[0]).FirstWord);
    }

    [Fact]
    public void ElseAndElseIfAttachToIf()
    {
        var s = Statements("#if (@a) {x}\n#elseif (@b) {y}\n#else {z}\nw");
        Assert.Equal(2, s.Count);
        var ifStmt = (CommandStatement)s[0];
        Assert.Equal(2, ifStmt.ElseClauses.Count);
        Assert.NotNull(ifStmt.ElseClauses[0].Condition);
        Assert.Null(ifStmt.ElseClauses[1].Condition);
    }

    [Fact]
    public void ElseWithoutIfIsAnError()
    {
        var p = ScriptParser.Parse("#say a\n#else {b}");
        Assert.True(p.HasErrors);
    }

    [Fact]
    public void ReportsErrorsWithLineAndColumn()
    {
        var p = ScriptParser.Parse("#say ok\n#if (@a > ) {b}");
        var e = Assert.Single(p.Errors);
        Assert.Equal(2, e.Line);
        Assert.True(e.Column > 1);

        var brace = ScriptParser.Parse("#say hi\n  #if (1) {oops");
        var b = Assert.Single(brace.Errors);
        Assert.Equal(2, b.Line);
        Assert.Equal(11, b.Column);
        Assert.Contains("brace", b.Message);
    }

    [Fact]
    public void NestedBlocksAreParsedEagerly()
    {
        var p = ScriptParser.Parse("#alias foo {#if (1 +) {x}}");
        Assert.True(p.HasErrors);
    }

    [Fact]
    public void UnknownFunctionIsAnError()
    {
        // cMUD 3.34 does not compile a line with an unknown function.
        var p = ScriptParser.Parse("#say %nosuchfunction(1)");
        Assert.True(p.HasErrors);
        Assert.Contains(p.Diagnostics, d => d.Severity == DiagnosticSeverity.Error && d.Message.Contains("%nosuchfunction"));
    }

    [Fact]
    public void CustomSyntaxCharacters()
    {
        var chars = new SyntaxChars(Command: '/', Separator: '|', Variable: '$');
        var s = Parse("/echo a|/echo b", chars).Statements;
        Assert.Equal(2, s.Count);
        Assert.All(s, st => Assert.Equal("ECHO", ((CommandStatement)st).Command.Name));
    }

    [Fact]
    public void QuotesDoNotSpanLines()
    {
        var s = Statements("say 6\" tall\nsmile");
        Assert.Equal(2, s.Count);
    }

    [Fact]
    public void TriggerShapeDetectsId()
    {
        var withId = (CommandStatement)Statements("#trigger \"InvTrig\" {Inventory} {#say hi}")[0];
        Assert.Equal([ParamKind.Name, ParamKind.Pattern, ParamKind.CommandStore], withId.Args.Select(a => a.Kind));
        var noId = (CommandStatement)Statements("#trig {^You get (%d) coins} {split %1} autosplit")[0];
        Assert.Equal([ParamKind.Pattern, ParamKind.CommandStore, ParamKind.ClassName], noId.Args.Select(a => a.Kind));
        var bareClass = (CommandStatement)Statements("#tr tells {#beep} myclass")[0];
        Assert.Equal(ParamKind.Pattern, bareClass.Args[0].Kind);
    }

    [Fact]
    public void EmptyQuotedArgument()
    {
        var cmd = (CommandStatement)Statements("#trig {x} {y} \"\" \"prompt\"")[0];
        Assert.Equal(4, cmd.Args.Count);
        Assert.Equal(ArgForm.Quoted, cmd.Args[2].Form);
        Assert.Equal("", cmd.Args[2].Content);
    }

    [Fact]
    public void ParseExpressionText_ReportsError()
    {
        var (e, diags) = ScriptParser.ParseExpressionText("1 + (2");
        Assert.Null(e);
        Assert.NotEmpty(diags);
        var (ok, _) = ScriptParser.ParseExpressionText("(1 + 2) * 3");
        Assert.NotNull(ok);
    }
}
