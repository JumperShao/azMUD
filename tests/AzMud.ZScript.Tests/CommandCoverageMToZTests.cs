using AzMud.Core.Model;
using AzMud.Core.Scripting;
using AzMud.Core.Text;

namespace AzMud.ZScript.Tests;

/// <summary>Coverage for the M-Z commands that no other suite named: #RECORD #RETRACE #SAYPROMPT #SCROLL #TZERO #UNBUTTON #UNKEY #UNSTYLE #WIZLIST.</summary>
public sealed class CommandCoverageMToZTests : ScriptTestBase
{
    [Fact]
    public void Record_SavesSentCommandsAsAlias()
    {
        Run("#RECORD");
        Input("n");
        Input("w");
        Input("open door");
        Run("#RECORD");
        Assert.Equal("Current alias: n;w;open door", Host.Echoes.Last());
        Run("#RECORD temple");
        Assert.Equal("n;w;open door", Profile.All<Alias>().Single(a => a.Name == "temple").Script);
        // Recording has stopped: further commands are not added.
        Input("s");
        Run("#RECORD temple2");
        Assert.DoesNotContain(Profile.All<Alias>(), a => a.Name == "temple2" && a.Script.Contains('s') && a.Script.Contains("open"));
    }

    [Fact]
    public void Record_OffDiscardsTheRecording()
    {
        Run("#RECORD");
        Input("n");
        Run("#RECORD off");
        Assert.Empty(Profile.All<Alias>());
    }

    [Fact]
    public void Retrace_WalksAStoredPathBackwards()
    {
        Run("#PATH magic .2s2wn");
        Host.Sent.Clear();
        Run("#RETRACE magic");
        // .2s2wn reversed is .s2e2n (azMUD sends a line per step).
        Assert.Equal(["s", "e", "e", "n", "n"], Host.Sent);
    }

    [Fact]
    public void Retrace_WithoutPathOrRecordingSendsNothing()
    {
        Run("#RETRACE");
        Assert.Empty(Host.Sent);
    }

    [Fact]
    public void SayPrompt_BuildsAPartialLineLocally()
    {
        Run("#SAYPROMPT test");
        Run("#SAYPROMPT hello");
        Assert.Equal(["test", "hello"], Host.EchoPrompts);
        Assert.Empty(Host.Sent);
        Assert.Empty(Host.ShownPrompts);
    }

    [Fact]
    public void Scroll_ShowsMatchingLinesAgain()
    {
        foreach (var t in new[] { "Zugg waves", "nothing here", "Zugg sits", "Zugg stands", "Zugg runs" })
            Host.Recent.Add(new StyledLine(t));
        Run("#SCROLL Zugg");
        Assert.Equal(["Zugg waves", "Zugg sits", "Zugg stands", "Zugg runs"], Host.Echoes);
        Host.EchoLines.Clear();
        Run("#SCROLL Zugg 2");
        Assert.Equal(["Zugg waves", "Zugg sits"], Host.Echoes);
        Host.EchoLines.Clear();
        Run("#SCROLL Zugg 2 1");
        Assert.Equal(["Zugg runs", "Zugg stands"], Host.Echoes);
    }

    [Fact]
    public void Tzero_RestartsTheCountdown()
    {
        Run("#TSET 60");
        Host.AdvanceMs(20_000);
        Run("#TZERO");
        // Without the zero the tick would come at 60s; it now comes 60s after the zero.
        Host.AdvanceMs(45_000);
        Assert.DoesNotContain(Host.Events, e => e.Name == "onTick");
        Host.AdvanceMs(16_000);
        Assert.Contains(Host.Events, e => e.Name == "onTick");
        Assert.Equal("60", EvalText("%tick"));
    }

    [Fact]
    public void Unbutton_DeletesByNumberAndByName()
    {
        Run("#BUTTON 1 {First} {look}");
        Run("#BUTTON 2 {Heal} {cast heal}");
        Run("#BUTTON 3 {Third} {score}");
        Assert.Equal(3, Profile.All<Button>().Count());
        Run("#UNBUTTON 2");
        Assert.Equal(["First", "Third"], Profile.All<Button>().Select(b => b.Caption).ToArray());
        Run("#UNBUTTON Third");
        Assert.Equal(["First"], Profile.All<Button>().Select(b => b.Caption).ToArray());
    }

    [Fact]
    public void Unkey_RemovesTheMacro()
    {
        Run("#KEY F1 {eat bread}");
        Run("#KEY F2 {drink}");
        Run("#UNKEY <F1>");
        Assert.Equal(["F2"], Profile.All<Macro>().Select(m => m.Key).ToArray());
    }

    [Fact]
    public void Unstyle_DeletesAUserStyle()
    {
        Run("#STYLE Bar fore:white,back:blue,eolfilled");
        var line = new LineContext(new StyledLine("Status: ok"));
        Engine.Execute("#COLOR Bar", new ScriptContext { Line = line, Args = [line.Line.Text] });
        Assert.True(line.Line.StyleAt(0).Has(TextAttributes.EolFilled));
        Run("#UNSTYLE Bar");
        var again = new LineContext(new StyledLine("Status: ok"));
        Engine.Execute("#COLOR Bar", new ScriptContext { Line = again, Args = [again.Line.Text] });
        Assert.False(again.Line.StyleAt(0).Has(TextAttributes.EolFilled));
    }

    [Fact]
    public void Wizlist_WritesTheCreditsLine()
    {
        Run("#WIZLIST");
        Assert.Contains("zMUD/cMUD by Zugg Software", Host.Echoes.Single());
    }
}
