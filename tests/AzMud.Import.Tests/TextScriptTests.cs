using System.Text;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using AzMud.Import.Tests.Support;
using AzMud.Import.Text;
using Xunit.Abstractions;


namespace AzMud.Import.Tests;

public sealed class TextScriptTests
{
    private readonly ITestOutputHelper _out;

    public TextScriptTests(ITestOutputHelper output) => _out = output;

    // docs/formats/cmud-other-files.md §7 plus the forms documented in zscript-commands.md.
    private const string Script = """
        #CLASS {autolog}
        #TRIGGER {What be thy name, adventurer?} {#CH} "" {prompt|nocr}
        #TRIGGER {Password:} {#PW;#T- autolog} "" {prompt|nocr}
        #CLASS 0
        #ALIAS k {kill %1}
        #AL kk($target,$n) {kill $target;kick $target} "combat|melee"
        #VAR container {waterskin} {waterskin}
        #VAR lit "@a+1"
        #VAR people john mary joseph
        #KEY F1 {cast heal}
        #KEY F2 {eat bread} {} {append|nosend}
        <ALT-D>={drink water}
        #PATH goshop {3n2ws}
        #ALARM {-30:00} {save}
        #ALARM tick {*5} {#echo tick}
        #TRIGGER {Zugg} {#CW high,red}
        #COND {Hello} {#CW high,blue} {Within|Param=1}
        #COND {} {#ADDITEM Inv %line} {LoopLines|Param=5}
        #TRIGGER lit {a.b} {x} "" {verbatim|notrig|line=red}
        #TR hp {^HP: (%d)} {#var hp %1
          #if (%1 < 10) {flee}
        } combat {case|pri=50|stop|regex}
        #TRIGGER (@a=1) {Hello!} "" "LoopExp"
        #trig {Char.Name (%w)} {#var CharName %1} "" {telnet|param=200}
        #REGEX {(Zugg|Darker)} {#CW high,red}
        #ONINPUT {^h$} {cast 'heal'}
        #TEMP {You failed your cast} {cast @lastspell}
        #EVENT OnKill($target) {kill $target}
        #EV onConnect {#echo hi}
        #CLASS MyMenu {menu|hidden}
        #CLASS MyMenu 0
        #CLASS 0
        #BU test {Test Button} {look}
        #GAUGE hp "hp" @hp @maxhp (@maxhp/10) "" "blue" "red"
        #ST {Gold: @gold  Tank: @tank} "" goldstat
        #DIR ns "n|north" n
        #DIR h "nw|northwest" nw
        #FUNCTION MySum($a,$b) {#RETURN ($a+$b)}
        #VARFUNC half($x) {@x/2}
        #MENU Kill {kill %selword}
        #TAB zugg
        #TAB zg {Zugg the Great}
        #TEMPVAR scratch 5
        #MODULE Lib
        #AL libby {x}
        #MODULE 0
        #SHOW not a definition;#ECHO also not
        say hello
        """;

    [Fact]
    public void Definitions_are_extracted()
    {
        var r = ZScriptTextReader.Read(Script);
        var p = r.Profile;
        var d = r.Data;

        var autolog = p.Root.FindClass("autolog")!;
        Assert.Equal(2, autolog.Children.Count);
        var name = (Trigger)autolog.Children[0];
        Assert.Equal("What be thy name, adventurer?", name.Pattern);
        Assert.Equal(TriggerFlags.OnPrompt, name.Flags);
        Assert.Equal("#PW;#T- autolog", ((Trigger)autolog.Children[1]).Script);

        Assert.Equal("kill %1", p.All<Alias>().Single(a => a.Name == "k").Script);
        var kk = p.All<Alias>().Single(a => a.Name == "kk");
        Assert.Equal(["$target", "$n"], kk.Parameters);
        Assert.Equal("combat/melee", kk.ClassPath);

        var container = p.All<Variable>().Single(v => v.Name == "container");
        Assert.Equal("waterskin", container.Value);
        Assert.Equal("waterskin", container.DefaultValue);
        Assert.Equal(VariableType.String, p.All<Variable>().Single(v => v.Name == "lit").Type);
        var people = p.All<Variable>().Single(v => v.Name == "people");
        Assert.Equal(("john", "mary", "joseph"), (people.Value, people.DefaultValue, people.ClassPath));

        Assert.Equal("cast heal", p.All<Macro>().Single(m => m.Key == "F1").Script);
        Assert.Equal(MacroOptions.Append, p.All<Macro>().Single(m => m.Key == "F2").Options);
        Assert.Equal(MacroOptions.Send, p.All<Macro>().Single(m => m.Key == "F1").Options);
        Assert.Equal("drink water", p.All<Macro>().Single(m => m.Key == "ALT-D").Script);
        Assert.Equal("3n2ws", p.All<PathSetting>().Single().Speedwalk);

        Assert.Equal("-30:00", p.All<Alarm>().Single(a => a.Name == "").TimeSpec);
        Assert.Equal("*5", p.All<Alarm>().Single(a => a.Name == "tick").TimeSpec);

        var zugg = p.All<Trigger>().Single(t => t.Pattern == "Zugg");
        Assert.Equal(2, zugg.Conditions.Count);
        Assert.Equal(TriggerConditionType.WithinLines, zugg.Conditions[0].ConditionType);
        Assert.Equal(1, zugg.Conditions[0].Param);
        Assert.Equal(TriggerConditionType.LoopLines, zugg.Conditions[1].ConditionType);
        Assert.Equal(5, zugg.Conditions[1].Param);

        var hp = p.All<Trigger>().Single(t => t.Name == "hp");
        Assert.Equal("^HP: (%d)", hp.Pattern);
        Assert.Equal("combat", hp.ClassPath);
        Assert.Equal(50, hp.Priority);
        Assert.Equal(TriggerPatternType.Regex, hp.PatternType);
        Assert.True(hp.Has(TriggerFlags.CaseSensitive | TriggerFlags.StopFurther | TriggerFlags.OnLine));
        Assert.Contains("#if (%1 < 10) {flee}", hp.Script);

        var exp = p.All<Trigger>().Single(t => t.Pattern == "@a=1");
        Assert.Equal(TriggerConditionType.LoopExpression, exp.TriggerType);
        var telnet = p.All<Trigger>().Single(t => t.Pattern.StartsWith("Char.Name"));
        Assert.Equal(TriggerConditionType.Telnet, telnet.TriggerType);
        Assert.Equal(200, telnet.Param);
        var lit = p.All<Trigger>().Single(t => t.Name == "lit");
        Assert.True(lit.Has(TriggerFlags.Verbatim | TriggerFlags.NoTriggerOnTrigger));
        Assert.Equal("red", lit.LineColor);
        Assert.Equal(TriggerPatternType.Regex, p.All<Trigger>().Single(t => t.Pattern == "(Zugg|Darker)").PatternType);
        var oninput = p.All<Trigger>().Single(t => t.Pattern == "^h$");
        Assert.True(oninput.Has(TriggerFlags.OnInput));
        Assert.Equal(TriggerConditionType.CommandInput, oninput.TriggerType);
        Assert.True(p.All<Trigger>().Single(t => t.Pattern == "You failed your cast").Has(TriggerFlags.Temporary));

        var onKill = p.All<EventSetting>().Single(e => e.EventName == "OnKill");
        Assert.Equal(new[] { "$target" }, onKill.Parameters);
        Assert.Single(p.All<EventSetting>(), e => e.EventName == "onConnect");

        var menu = p.Root.FindClass("MyMenu")!;
        Assert.False(menu.Enabled);
        Assert.Equal(ClassFlags.SubMenu | ClassFlags.Hidden, menu.Flags);

        var btn = p.All<Button>().Single();
        Assert.Equal(("test", "Test Button", "look"), (btn.Name, btn.Caption, btn.Script));
        var g = p.All<Gauge>().Single();
        Assert.Equal(("hp", "hp", "@hp", "@maxhp", "blue"), (g.Name, g.Caption, g.ValueExpression, g.MaxExpression, g.Color));
        Assert.Equal("(@maxhp/10)", g.LowExpression);
        Assert.Equal("red", g.GetExtension("gauge.lowColor"));
        var st = p.All<StatusBarItem>().Single();
        Assert.Equal(("goldstat", "Gold: @gold  Tank: @tank"), (st.Name, st.Expression));

        Assert.Equal(2, r.Directions.Count);
        Assert.Equal(("n", "s", (Direction?)Direction.North), (r.Directions[0].Character, r.Directions[0].ReverseCharacter, r.Directions[0].MapDirection));
        Assert.Equal(new[] { "nw", "northwest" }, r.Directions[1].Commands);

        var half = p.All<Variable>().Single(v => v.Name == "half");
        Assert.Equal(VariableType.ExpandedString, half.Type);
        Assert.Equal(["$x"], half.Parameters);
        var fn = p.All<FunctionSetting>().Single();
        Assert.Equal(("MySum", "#RETURN ($a+$b)"), (fn.Name, fn.Script));
        Assert.Equal(["$a", "$b"], fn.Parameters);
        var kill = p.All<MenuItem>().Single();
        Assert.Equal(("Kill", "kill %selword"), (kill.Caption, kill.Script));
        Assert.Equal(["zugg", "zg"], p.All<TabWord>().Select(t => t.Name));
        Assert.Equal("Zugg the Great", p.All<TabWord>().Last().Value);
        Assert.True(p.All<Variable>().Single(v => v.Name == "scratch").Transient);
        Assert.Empty(r.Unsupported);

        var lib = p.Root.FindClass("Lib")!;
        Assert.Equal(ClassObjectType.Module, lib.ObjectType);
        Assert.Equal("libby", Assert.Single(lib.Children).Name);

        Assert.Contains(r.Warnings, w => w.Code == ImportWarningCodes.Skipped && w.Message.Contains("#SHOW"));
    }

    [Fact]
    public void Text_import_exports_to_a_package()
    {
        var r = ZScriptTextReader.Read(Script, profileName: "Scripted");
        var path = TempFiles.NewPath(".pkg");
        Package.CmudPackageWriter.Write(r.Profile, path);
        var back = Package.CmudPackageReader.Read(path);
        Assert.Equal(r.Profile.All<Alias>().Count(), back.Profile.All<Alias>().Count());
        Assert.Equal(r.Profile.All<Trigger>().Count(), back.Profile.All<Trigger>().Count());
        Assert.Equal(2, back.Directions.Count);
        Assert.Empty(back.Unsupported);
        Assert.Single(back.Profile.All<FunctionSetting>());
        Assert.Single(back.Profile.All<MenuItem>());
        Assert.Equal(2, back.Profile.All<TabWord>().Count());
        Assert.DoesNotContain(back.Profile.All<Variable>(), v => v.Name == "scratch"); // #TEMPVAR is not saved
        Assert.Equal("$target", back.Profile.All<EventSetting>().Single(e => e.EventName == "OnKill").Parameters.Single());
    }

    [Fact]
    public void Tokenizer_handles_nesting_quotes_and_escapes()
    {
        var st = new ScriptTokenizer("#TR {a {b} c} {x;y} \"q \"\"z\"\" ~\"\" (1+(2)) bare~;semi;#AL n {v}").Statements().ToList();
        Assert.Equal(2, st.Count);
        var a = st[0].Args;
        Assert.Equal(("a {b} c", ArgKind.Brace), (a[0].Text, a[0].Kind));
        Assert.Equal("x;y", a[1].Text);
        Assert.Equal(("q \"z\" \"", ArgKind.Quoted), (a[2].Text, a[2].Kind));
        Assert.Equal(("1+(2)", ArgKind.Paren), (a[3].Text, a[3].Kind));
        Assert.Equal("bare~;semi", a[4].Text);
        Assert.Equal("AL", st[1].Command);
    }

    [Fact]
    public void Unbalanced_braces_are_reported()
    {
        var r = ZScriptTextReader.Read("#ALIAS a {never closed");
        Assert.Contains(r.Warnings, w => w.Code == ImportWarningCodes.Syntax);
    }

    [SamplesFact("extracted/forum-xml")]
    public void Forum_scripts_extract_definitions()
    {
        var blocks = ForumCorpus.Blocks().Where(ForumCorpus.IsScript).ToList();
        var sb = new StringBuilder($"forum zScript blocks: {blocks.Count}\n");
        var withDefs = 0;
        foreach (var b in blocks)
        {
            var r = ZScriptTextReader.Read(b.Text, profileName: b.Name);
            var n = r.Profile.Root.Descendants().Count() + r.Directions.Count + r.Unsupported.Count;
            if (n > 0) withDefs++;
            sb.AppendLine(SamplePackageTests.Summarize(b.Name, r));
        }
        _out.WriteLine(sb.ToString());
        Assert.True(withDefs >= blocks.Count * 3 / 4, $"only {withDefs}/{blocks.Count} blocks yielded definitions");
    }
}
