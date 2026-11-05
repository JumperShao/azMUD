using AzMud.Client.Tests.Support;

namespace AzMud.Client.Tests.Session;

/// <summary>
/// Passive line observers (<see cref="ClientSession.ObserveLines"/>, what Claude's probes read the output with): each line
/// from the MUD once, as received (before the triggers changed or gagged it) and after the triggers ran; prompts once;
/// no local lines; no effect on what is shown; gone when disposed.
/// </summary>
public class LineObserverTests
{
    [Fact]
    public async Task Observers_see_the_lines_as_received_after_the_triggers_and_change_nothing()
    {
        await using var h = new SessionHarness();
        h.Engine.On("sub", c => c.Line!.Line.Replace(0, c.Line.Line.Text.Length, "CHANGED"));
        h.Engine.On("gag", c => c.Line!.Gagged = true);
        h.AddTrigger("^change", "sub");
        h.AddTrigger("^hidden", "gag");
        var seen = new List<ObservedLine>();
        var executedWhenSeen = new List<int>();
        Assert.Equal(0, h.Session.LineObserverCount);
        var handle = h.Session.ObserveLines(l =>
        {
            seen.Add(l);
            executedWhenSeen.Add(h.Engine.Executions.Count);
        });
        Assert.Equal(1, h.Session.LineObserverCount);

        h.Receive("change me\r\nhidden line\r\nplain\r\n");
        h.Session.Show("a local #SHOW line"); // not the MUD's: not observed
        h.Receive("HP 100> ");
        h.Receive(255, 249); // IAC GA: a prompt
        h.Receive("\r\n"); // the prompt completed: not reported again
        h.Run();

        Assert.Equal(["change me", "hidden line", "plain", "HP 100> "], seen.Select(l => l.Line.Text));
        Assert.Equal([false, false, false, true], seen.Select(l => l.IsPrompt));
        Assert.Equal(1, executedWhenSeen[0]); // the user's trigger ran first
        // What is shown is untouched: the substitution and the gag stand.
        Assert.Contains("CHANGED", h.Texts);
        Assert.DoesNotContain("hidden line", h.Texts);

        handle.Dispose();
        handle.Dispose(); // harmless
        Assert.Equal(0, h.Session.LineObserverCount);
        h.Receive("after\r\n");
        Assert.Equal(4, seen.Count);
    }

    [Fact]
    public async Task An_observer_that_throws_does_not_stop_the_line_or_the_others()
    {
        await using var h = new SessionHarness();
        var seen = new List<string>();
        using var bad = h.Session.ObserveLines(_ => throw new InvalidOperationException("boom"));
        using var good = h.Session.ObserveLines(l => seen.Add(l.Line.Text));
        h.Receive("hello\r\n");
        Assert.Equal(["hello"], seen);
        Assert.Contains("hello", h.Texts);
    }
}
