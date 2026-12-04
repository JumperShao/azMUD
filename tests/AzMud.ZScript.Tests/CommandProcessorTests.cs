using AzMud.Core.Mapping;
using AzMud.Core.Model;

namespace AzMud.ZScript.Tests;

/// <summary>Command-line processing (ICommandProcessor): separators, aliases, speedwalks, direct send, movement.</summary>
public sealed class CommandProcessorTests : ScriptTestBase
{
    [Fact]
    public void PlainTextIsSent()
    {
        Input("say hello");
        Assert.Equal(["say hello"], Host.Sent);
    }

    [Fact]
    public void SeparatorsSplitCommands()
    {
        Input("n;e;look");
        Assert.Equal(["n", "e", "look"], Host.Sent);
    }

    [Fact]
    public void EmptyInputSendsBlankLine()
    {
        Input("");
        Assert.Equal([""], Host.Sent);
    }

    [Fact]
    public void QuotesAndBracesAreKeptInMudText()
    {
        Input("say \"hi there\";emote {waves}");
        Assert.Equal(["say \"hi there\"", "emote {waves}"], Host.Sent);
    }

    [Fact]
    public void VariablesExpandInMudText()
    {
        SetVar("target", "orc");
        Input("kill @target;say %upper(@target)");
        Assert.Equal(["kill orc", "say ORC"], Host.Sent);
    }

    [Fact]
    public void SmartCommandLine_SendsALineThatDoesNotCompileAsTyped_UnlessItIsAScript()
    {
        // cMUD 3: "When using the smart command line and the command line doesn't compile and the first word isn't an alias
        // or command, then the resulting command line is sent to the MUD verbatim instead of displaying the parse error".
        SetVar("x", "expanded");
        Input("say {oops");
        Input("say @x {y;n");
        Assert.Equal(["say {oops", "say @x {y;n"], Host.Sent);
        Assert.Empty(Host.Errors);
        // "no longer strips spaces or quotes" and keeps &xxx text.
        Host.Sent.Clear();
        Input("say  hi   \"there\" &foo");
        Assert.Equal(["say  hi   \"there\" &foo"], Host.Sent);

        // A #command or an alias first: it is a script, and the error is shown.
        Host.Sent.Clear();
        Input("#say {oops");
        Assert.Single(Host.Errors);
        Run("#alias greet {say hi %1}");
        Host.Errors.Clear();
        Input("greet {oops");
        Assert.Single(Host.Errors); // the alias still runs, as a script would

        // Off: "the command line is always parsed as if it were a CMUD script".
        Engine.SmartCommandLine = false;
        Host.Errors.Clear();
        Input("say {oops");
        Assert.Single(Host.Errors);
    }

    [Fact]
    public void SmartCommandLine_OnlyTreatsNameColonAsAWindowWhenTheWindowIsOpen()
    {
        Input("tell bob:)");
        Input("chat:hello");
        Assert.Equal(["tell bob:)", "chat:hello"], Host.Sent);
        // Off, name: always names a window (no window is open here, so the text is not sent as typed).
        Engine.SmartCommandLine = false;
        Host.Sent.Clear();
        Input("chat:hello");
        Assert.DoesNotContain("chat:hello", Host.Sent);
    }

    [Fact]
    public void DirectCharSendsVerbatim()
    {
        Input("`#say @x;y");
        Assert.Equal(["#say @x;y"], Host.Sent);
    }

    [Fact]
    public void EscapeBypassesAlias()
    {
        Run("#alias kill {kill %1;kick %1}");
        Input("~kill orc");
        Assert.Equal(["kill orc"], Host.Sent);
    }

    [Fact]
    public void AliasParameters()
    {
        Run("#alias test {#say [%1] [%2] [%-1] [%-2] [%0] [%numparam()] [%params(2)] [%param(1)]}");
        Input("test This is a test");
        Assert.Equal("[This] [is] [This is a test] [is a test] [This is a test] [4] [is a test] [This]", Host.Echoes.Single());
    }

    [Fact]
    public void AliasGroupedParameters()
    {
        Run("#ALIAS testParam {#SAY %numParam()}");
        Input("testparam 123 \"456 789\" {abc def}");
        Assert.Equal("3", Host.Echoes.Single());
        Run("#alias show2 {#say %2}");
        Input("show2 a \"b c\"");
        Assert.Equal("b c", Host.Echoes.Last());
    }

    [Fact]
    public void AliasNoAutoAppend()
    {
        Run("#alias k {kill}");
        Input("k orc");
        Assert.Equal(["kill"], Host.Sent);
        Run("#alias k2 {kill %params}");
        Input("k2 big orc");
        Assert.Equal("kill big orc", Host.Sent.Last());
    }

    [Fact]
    public void AliasCallingItselfRecursesAsInCmud()
    {
        // cMUD help (#ALIAS): "#ALIAS kill {kill %1} actually causes an infinite alias loop"; ~kill sends the word.
        Run("#alias north {~north;look}");
        Input("north");
        Assert.Equal(["north", "look"], Host.Sent);

        Host.Sent.Clear();
        Run("#alias kill {kill %1}");
        Input("kill rabbit");
        Assert.True(Host.Sent.Count == 0, "Sent: " + string.Join(" | ", Host.Sent));
        Assert.True(Host.Errors.Any(e => e.Contains("nesting too deep")), "Errors: " + string.Join(" | ", Host.Errors));
    }

    [Fact]
    public void AliasCanRecurseConditionally()
    {
        Run("#alias countdown {#if (%1 > 0) {#say %1;countdown %eval(%1-1)} {#say liftoff}}");
        Input("countdown 3");
        Assert.Equal(["3", "2", "1", "liftoff"], Host.Echoes);
        AssertNoErrors();
    }

    [Fact]
    public void AliasesCallOtherAliases()
    {
        Run("#alias a1 {a2 %1};#alias a2 {say %1!}");
        Input("a1 hi");
        Assert.Equal(["say hi!"], Host.Sent);
    }

    [Fact]
    public void AliasInDisabledClassIsIgnored()
    {
        Run("#alias foo {bar} Off");
        Profile.FindClassByName("Off")!.SetEnabledTree(false);
        Engine.InvalidateCaches();
        Input("foo");
        Assert.Equal(["foo"], Host.Sent);
    }

    [Fact]
    public void LuaAliasRunsThroughHost()
    {
        Profile.Root.Add(new Alias { Name = "lua1", Script = "send('x')", Language = ScriptLanguage.Lua });
        Engine.InvalidateCaches();
        Input("lua1 a");
        Assert.Equal(("send('x')", ScriptLanguage.Lua), Host.ForeignScripts.Single());
    }

    [Fact]
    public void Speedwalks()
    {
        Input(".3n2e");
        Assert.Equal(["n", "n", "n", "e", "e"], Host.Sent);
        Host.Sent.Clear();
        Input(".n2es(open door;knock)u");
        Assert.Equal(["n", "e", "e", "s", "open door", "knock", "u"], Host.Sent);
        Host.Sent.Clear();
        Input(".hjkl");
        Assert.Equal(["nw", "ne", "sw", "se"], Host.Sent);
    }

    [Fact]
    public void SendDelay_spaces_the_speedwalk_steps_and_abort_stops_the_rest()
    {
        Engine.SendDelay = 100;
        Input(".3n;say done");
        Assert.Equal(["n"], Host.Sent);
        Host.AdvanceMs(100);
        Assert.Equal(["n", "n"], Host.Sent);
        Host.AdvanceMs(100);
        Assert.Equal(["n", "n", "n", "say done"], Host.Sent); // the script waited for the walk

        Host.Sent.Clear();
        Input(".2s2w");
        Host.AdvanceMs(100);
        Engine.Abort();
        Host.AdvanceMs(1000);
        Assert.Equal(["s", "s"], Host.Sent);
    }

    [Fact]
    public void A_smiley_is_text_but_a_separator_before_a_command_still_splits()
    {
        // cMUD: "putting some punctuation after the ; might cause CMUD to think you are sending a 'smiley'".
        Input("say hi there ;)");
        Input("say wink;-) and ;( and ;]");
        Input("say a;say b");            // a letter after it: two commands
        Input("say a;#echo local;say c"); // a #command after it: still a separator
        Input("say a;.2n");               // a speedwalk after it
        Assert.Equal(["say hi there ;)", "say wink;-) and ;( and ;]", "say a", "say b", "say a", "say c", "say a", "n", "n"], Host.Sent);
        Assert.Contains("local", Host.Echoes);
    }

    [Fact]
    public void RUN_sends_each_run_of_directions_with_the_run_command_and_the_mapper_follows_every_step()
    {
        Host.FakeMap = new FakeMap();
        Input("#run 2n3e"); // no run command: a speedwalk
        Assert.Equal(["n", "n", "e", "e", "e"], Host.Sent);
        Host.Sent.Clear();
        Host.FakeMap.Moves.Clear();
        Profile.Options["pref.SpeedwalkRun"] = "run";
        Input("#run 2n3s6e");
        Assert.Equal(["run 2n3s6e"], Host.Sent);
        Assert.Equal(11, Host.FakeMap.Moves.Count);
        Host.Sent.Clear();
        Input("#run 2n(open door)e(knock)3w");
        Assert.Equal(["run 2n", "open door", "e", "knock", "run 3w"], Host.Sent); // a single step goes as itself
        Host.Sent.Clear();
        Input(".2n"); // speedwalks never use it
        Assert.Equal(["n", "n"], Host.Sent);
        Host.Sent.Clear();
        Profile.Options["pref.SpeedwalkRun"] = "#%1";
        Input("#run 2s");
        Assert.Equal(["#2s"], Host.Sent);
    }

    [Fact]
    public void SpeedwalkNotifiesMapper()
    {
        Host.FakeMap = new FakeMap();
        Input(".2n;north;say hi;ne");
        Assert.Equal(["n", "n", "north", "ne"], Host.FakeMap.Moves);
    }

    [Fact]
    public void CustomSpecialCharacters()
    {
        Profile.Syntax.SeparatorChar = '|';
        Profile.Syntax.CommandChar = '/';
        Input("/say a|b");
        Assert.Equal(["a"], Host.Echoes);
        Assert.Equal(["b"], Host.Sent);
    }

    [Fact]
    public void VerbatimDisablesParsing()
    {
        Input("#VERBATIM 0");
        Input("#say x;y");
        Assert.Equal(["#say x;y"], Host.Sent);
        Engine.GetType(); // parsing can be re-enabled from a script
        Run("#verbatim 1");
        Input("#say z");
        Assert.Equal("z", Host.Echoes.Last());
    }

    [Fact]
    public void InputHistoryVariables()
    {
        Input("one");
        Input("two;three");
        Assert.Equal("two;three|one|three|two", EchoOf("#say %lastinput|%lastin2|%lastcom|%lastcom2"));
    }

    [Fact]
    public void SyntaxErrorsAreReportedOnce()
    {
        // A setting whose script does not compile (here one loaded as it is, not made by #ALIAS) reports once and does not run.
        Profile.Root.Add(new Alias { Name = "bad", Script = "#say ran;#if (1 +) {x}" });
        Engine.SettingsChanged(null);
        Input("bad");
        var count = Host.Errors.Count(e => e.Contains("syntax"));
        Input("bad");
        Input("bad");
        Assert.Equal(count, Host.Errors.Count(e => e.Contains("syntax")));
        Assert.Contains(Host.Errors, e => e.Contains("Alias \"bad\"") && e.Contains("line 1"));
        Assert.DoesNotContain("ran", Host.Echoes);
    }

    [Fact]
    public void RuntimeErrorsNameTheSetting()
    {
        Run("#alias query {#var x %sql(nosuchdb,\"select 1\")}");
        Input("query");
        Assert.Contains(Host.Errors, e => e.Contains("Alias \"query\"") && e.Contains("nosuchdb"));
    }

    [Fact]
    public void MovementCommandsAreReportedToTheMap()
    {
        var map = new FakeMap();
        Host.FakeMap = map;
        Input("n;look;southwest");
        Assert.Equal(["n", "southwest"], map.Moves);
    }
}
