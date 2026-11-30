using AzMud.App.Tests.Support;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>
/// What a trigger shows comes after the line that fired it, as in cMUD: the triggering line is in the scrollback first,
/// then the echo of the command the trigger sent (or its #ECHO), then the MUD's next line. Triggers still run before the
/// line is shown, so #SUB and #GAG change or hide it. Real sessions over the in-memory transport, with zScript.
/// </summary>
public class TriggerOrderTests
{
    private static async Task<(TransportHarness H, SessionViewModelRef Tab)> Connect(params Trigger[] triggers)
    {
        var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Order", p =>
        {
            foreach (var t in triggers) p.Root.Add(t);
        });
        return (h, new SessionViewModelRef(tab));
    }

    /// <summary>The lines after the connection's own (the banner and status lines are left out).</summary>
    private static List<string> LinesFrom(SessionViewModelRef tab, string first)
    {
        var lines = TransportHarness.Lines(tab.Tab);
        var at = lines.FindIndex(l => l == first);
        Assert.True(at >= 0, $"\"{first}\" is not in the output:\n{string.Join("\n", lines)}");
        return lines[at..];
    }

    [AvaloniaFact]
    public async Task A_command_a_trigger_sends_is_echoed_after_the_line_that_fired_it()
    {
        var (h, tab) = await Connect(new Trigger { Pattern = "^You are hungry.$", Script = "eat bread" });
        await using var _ = h;
        h.ServerSend(tab.Tab, "You are hungry.\r\nThe sun rises.\r\n");
        await h.WaitSent(tab.Tab, "eat bread\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab.Tab).Contains("The sun rises."));
        Assert.Equal(["You are hungry.", "eat bread", "The sun rises."], LinesFrom(tab, "You are hungry."));
    }

    [AvaloniaFact]
    public async Task Echo_and_say_in_a_trigger_come_after_its_line()
    {
        var (h, tab) = await Connect(
            new Trigger { Pattern = "^A goblin arrives.$", Script = "#ECHO [goblin!];#SAY [say too]" });
        await using var _ = h;
        h.ServerSend(tab.Tab, "A goblin arrives.\r\nIt looks hungry.\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab.Tab).Contains("It looks hungry."));
        Assert.Equal(["A goblin arrives.", "[goblin!]", "[say too]", "It looks hungry."], LinesFrom(tab, "A goblin arrives."));
    }

    [AvaloniaFact]
    public async Task Several_lines_in_one_packet_keep_each_triggers_output_beside_its_own_line()
    {
        var (h, tab) = await Connect(
            new Trigger { Pattern = "^(%w) attacks you!$", Script = "cast 'magic missile' %1" },
            new Trigger { Pattern = "^You are bleeding.$", Script = "quaff red" });
        await using var _ = h;
        h.ServerSend(tab.Tab, "Orc attacks you!\r\nYou are bleeding.\r\nThe orc snarls.\r\n");
        await h.WaitSent(tab.Tab, "quaff red\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab.Tab).Contains("The orc snarls."));
        var got = LinesFrom(tab, "Orc attacks you!");
        Assert.True(got.SequenceEqual(["Orc attacks you!", "cast 'magic missile' Orc", "You are bleeding.", "quaff red", "The orc snarls."]),
            string.Join(" | ", TransportHarness.Lines(tab.Tab)));
        Assert.Contains("cast 'magic missile' Orc\r\nquaff red\r\n", h.Sent(tab.Tab)); // sent in the lines' order
    }

    [AvaloniaFact]
    public async Task Sub_still_changes_the_line_before_it_is_shown_and_the_echo_follows_it()
    {
        var (h, tab) = await Connect(new Trigger { Pattern = "^You feel weak.$", Script = "#SUB {** WEAK **};rest" });
        await using var _ = h;
        h.ServerSend(tab.Tab, "You feel weak.\r\nDone.\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab.Tab).Contains("Done."));
        Assert.Equal(["** WEAK **", "rest", "Done."], LinesFrom(tab, "** WEAK **"));
    }

    [AvaloniaFact]
    public async Task A_gagged_lines_trigger_output_is_shown_where_the_line_would_have_been()
    {
        var (h, tab) = await Connect(new Trigger { Pattern = "^Spam line$", Script = "#GAG;#ECHO {(gagged)}" });
        await using var _ = h;
        h.ServerSend(tab.Tab, "Before.\r\nSpam line\r\nAfter.\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab.Tab).Contains("After."));
        Assert.Equal(["Before.", "(gagged)", "After."], LinesFrom(tab, "Before."));
    }

    [AvaloniaFact]
    public async Task A_prompt_trigger_echoes_after_the_prompt_line()
    {
        var (h, tab) = await Connect(new Trigger
        {
            Pattern = "^<(%d)hp>", Script = "#IF (%1 < 50) {quaff red}",
            Flags = TriggerFlags.OnPrompt | TriggerFlags.OnLine,
        });
        await using var _ = h;
        // A prompt ended by telnet GA (IAC GA), as Aardwolf sends it.
        h.ServerSend(tab.Tab, [.. "<20hp> "u8.ToArray(), 0xFF, 0xF9]);
        await h.WaitSent(tab.Tab, "quaff red\r\n");
        h.ServerSend(tab.Tab, "You quaff a red potion.\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab.Tab).Contains("You quaff a red potion."));
        var lines = LinesFrom(tab, TransportHarness.Lines(tab.Tab).First(l => l.StartsWith("<20hp>", StringComparison.Ordinal)));
        Assert.StartsWith("<20hp>", lines[0]);
        Assert.Contains("quaff red", lines[0] + "\n" + lines[1]); // after the prompt, or on its line as the command typed there
        Assert.Equal("You quaff a red potion.", lines[^1]);
    }

    [AvaloniaFact]
    public async Task A_line_split_across_packets_fires_once_with_the_echo_after_its_text()
    {
        // A live MUD's line can come in two packets; the first part waits as a "prompt" (no newline yet) for longer than
        // the prompt timeout. cMUD's triggers fire on prompts too by default (imported ones carry "prompt").
        var (h, tab) = await Connect(new Trigger
        {
            Pattern = "^You are hungry.$", Script = "eat bread", Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt,
        });
        await using var _ = h;
        h.ServerSend(tab.Tab, "You are hungry.");
        await Task.Delay(600);
        Ui.Drain();
        h.ServerSend(tab.Tab, "\r\nThe sun rises.\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab.Tab).Contains("The sun rises."));
        var got = TransportHarness.Lines(tab.Tab);
        // The first part waited as a prompt, so the trigger fired on it as a prompt and its command is echoed on that line,
        // after the text, as typing at a prompt is ("Echo commands on the prompt line", zMUD's style); the MUD's newline
        // that follows does not make an empty line, and the trigger does not fire again on it.
        Assert.True(got.SkipWhile(l => !l.StartsWith("You are hungry", StringComparison.Ordinal))
                .SequenceEqual(["You are hungry.eat bread", "The sun rises."]),
            string.Join(" | ", got));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(h.Sent(tab.Tab), "eat bread")); // fired once
    }

    [AvaloniaFact]
    public async Task Aardwolf_style_line_endings_and_a_GA_prompt_keep_the_echo_after_its_line()
    {
        // Aardwolf ends lines with LF CR, and sends its prompt (ended by IAC GA) straight after the text.
        var (h, tab) = await Connect(
            new Trigger { Pattern = "^You are hungry.$", Script = "eat bread", Flags = TriggerFlags.OnLine | TriggerFlags.OnPrompt });
        await using var _ = h;
        h.ServerSend(tab.Tab, [.. "\n\rYou are hungry.\n"u8.ToArray()]);
        await Task.Delay(400); // the CR in the next packet, after the prompt timeout
        Ui.Drain();
        h.ServerSend(tab.Tab, [.. "\r\n\r[100/100hp] "u8.ToArray(), 0xFF, 0xF9]);
        await h.WaitSent(tab.Tab, "eat bread\r\n");
        h.ServerSend(tab.Tab, "\n\rYou eat a loaf of bread.\n\r"u8.ToArray());
        await Ui.WaitUntil(() => TransportHarness.Lines(tab.Tab).Any(l => l.Contains("You eat a loaf")));
        var got = TransportHarness.Lines(tab.Tab);
        var hungry = got.FindIndex(l => l == "You are hungry.");
        var echo = got.FindIndex(l => l.Contains("eat bread"));
        Assert.True(hungry >= 0 && echo > hungry, string.Join(" | ", got));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(h.Sent(tab.Tab), "eat bread"));
    }

    [AvaloniaFact]
    public async Task A_trigger_that_raises_an_event_whose_handler_casts_echoes_after_the_line()
    {
        // The spellup package's way: a (gagged) tag line raises an event; the handler casts the next spell.
        var h = TransportHarness.Create();
        await using var _ = h;
        var tab = await h.ConnectAsync("Events", p =>
        {
            p.Root.Add(new Trigger { Pattern = "^You feel yourself moving more quickly.$", Script = "#RAISEEVENT onSpellCast haste" });
            p.Root.Add(new EventSetting { EventName = "onSpellCast", Script = "cast 'sanctuary'" });
            p.Root.Add(new Trigger { Pattern = "^A warm aura surrounds you.$", Script = "ward" });
            p.Root.Add(new Alias { Name = "ward", Script = "cast 'protection good'" });
        });
        h.ServerSend(tab, [.. "You feel yourself moving more quickly.\n\rA warm aura surrounds you.\n\r\n\r[100hp] "u8.ToArray(), 0xFF, 0xF9]);
        try { await h.WaitSent(tab, "cast 'protection good'\r\n"); }
        catch (Exception) { Assert.Fail(string.Join(" | ", TransportHarness.Lines(tab)) + " || sent: " + h.Sent(tab).Replace("\r\n", "\\n")); }
        Ui.Drain();
        var got = TransportHarness.Lines(tab);
        var lines = got.SkipWhile(l => !l.StartsWith("You feel yourself", StringComparison.Ordinal)).Where(l => l.Length > 0).ToList();
        Assert.True(lines.Take(4).SequenceEqual(["You feel yourself moving more quickly.", "cast 'sanctuary'", "A warm aura surrounds you.", "cast 'protection good'"]),
            string.Join(" | ", got));
        Assert.Contains("cast 'sanctuary'\r\ncast 'protection good'\r\n", h.Sent(tab));
    }

    [AvaloniaFact]
    public async Task A_command_typed_at_a_shown_prompt_is_drawn_on_the_prompt_line()
    {
        // Live on Aardwolf: "[160/160hp ...] >" (IAC GA) was drawn as the prompt, then "eq" typed: the session's line read
        // "... > eq" but the view kept drawing the layout it had made before the echo was added to the same line.
        var h = TransportHarness.Create();
        await using var _ = h;
        var window = new AzMud.App.Views.MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        var tab = await h.ConnectAsync("Prompt");
        h.ServerSend(tab, [.. "Welcome.\n\r[160/160hp] > "u8.ToArray(), 0xFF, 0xF9]);
        await Ui.WaitUntil(() => tab.Output.Prompt is not null);
        Ui.Drain();
        Ui.Drain(); // the prompt drawn
        tab.Input.SubmitText("eq");
        await h.WaitSent(tab, "eq\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Any(l => l.EndsWith("> eq", StringComparison.Ordinal)));
        Ui.Drain();
        Ui.Drain();
        AzMud.Core.Text.StyledLine? line = null;
        for (var i = tab.Output.FirstIndex; i < tab.Output.EndIndex; i++)
            if (tab.Output[i].Text.EndsWith("> eq", StringComparison.Ordinal)) line = tab.Output[i];
        var view = window.ActiveView!.Output.Main;
        // Drawn as it is now (after the next render pass; a slow machine may need more than one).
        await Ui.WaitUntil(() => view.IsLaidOutAsItIs(line!), what: "the prompt line drawn as it is, with the command");
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_event_a_trigger_raises_changes_the_triggering_line_with_sub_gag_and_color()
    {
        // cMUD: the handlers of an event raised from a trigger run on that line (the user's spellup tags were #SUBbed there).
        var h = TransportHarness.Create();
        await using var _ = h;
        var tab = await h.ConnectAsync("Events", p =>
        {
            p.Root.Add(new Trigger { Pattern = "^AFFON (%d)$", Script = "#RAISEEVENT onAffOn %1" });
            p.Root.Add(new EventSetting { EventName = "onAffOn", Script = "#SUB {Spell %1 is up}" });
            p.Root.Add(new Trigger { Pattern = "^AFFOFF (%d)$", Script = "#RAISEEVENT onAffOff %1" });
            p.Root.Add(new EventSetting { EventName = "onAffOff", Script = "#GAG" });
        });
        h.ServerSend(tab, "AFFON 12\r\nAFFOFF 7\r\nAfter.\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(tab).Contains("After."));
        var lines = TransportHarness.Lines(tab);
        Assert.Contains("Spell 12 is up", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("AFFON", StringComparison.Ordinal) || l.StartsWith("AFFOFF", StringComparison.Ordinal));
    }

    /// <summary>A holder so the tuple can carry the tab (keeps the helpers' signatures short).</summary>
    private sealed record SessionViewModelRef(AzMud.App.ViewModels.SessionViewModel Tab);
}
