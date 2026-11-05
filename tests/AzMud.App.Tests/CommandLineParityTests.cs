using AzMud.App.Controls;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's command line: Up recalls by the typed prefix, Down (and Alt+Down) keeps a typed line in the history unsent,
/// F1 opens the reference at the word at the caret, Ctrl+R toggles parsing (with its indicators), the clock and the
/// column number, the bell column, and the <c>!k</c> + Tab and <c>name:</c> + Tab expansions.
/// </summary>
public class CommandLineParityTests
{
    private static (Window Window, CommandTextBox Box, CommandInputViewModel Input, List<string> Sent) CommandLine()
    {
        var sent = new List<string>();
        var input = new CommandInputViewModel(sent.Add);
        var box = new CommandTextBox { Controller = input };
        var window = new Window { Content = box, Width = 600, Height = 200 };
        window.Show();
        box.Focus();
        Ui.Drain();
        return (window, box, input, sent);
    }

    private static void Type(Window window, CommandTextBox box, string text)
    {
        box.Focus();
        window.KeyTextInput(text);
        Ui.Drain();
    }

    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Ui.Drain();
    }

    private static void Send(Window window, CommandTextBox box, params string[] commands)
    {
        foreach (var c in commands)
        {
            Type(window, box, c);
            Press(window, Key.Enter);
        }
    }

    [AvaloniaFact]
    public void Up_recalls_the_last_command_starting_with_the_typed_text()
    {
        var (window, box, _, _) = CommandLine();
        Send(window, box, "cast fireball", "north", "cast heal", "look");
        Type(window, box, "ca");
        Press(window, Key.Up);
        Assert.Equal("cast heal", box.Text);
        Press(window, Key.Up);
        Assert.Equal("cast fireball", box.Text);
        Press(window, Key.Up); // nothing older starts with "ca": stays
        Assert.Equal("cast fireball", box.Text);
        Press(window, Key.Down);
        Assert.Equal("cast heal", box.Text);
        Press(window, Key.Down); // back to what was typed
        Assert.Equal("ca", box.Text);

        // An empty line walks the whole history.
        box.Text = "";
        Ui.Drain();
        Press(window, Key.Up);
        Assert.Equal("look", box.Text);
        Press(window, Key.Up);
        Assert.Equal("cast heal", box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void The_sent_command_stays_selected_after_switching_to_another_window_and_back()
    {
        var (window, box, input, sent) = CommandLine();
        input.KeepSelected = true;
        Send(window, box, "cast heal");
        Assert.Equal("cast heal", box.SelectedText);

        // Another window takes the keyboard (as switching apps or windows does), then this one gets it back.
        var other = new Window { Content = new TextBox(), Width = 200, Height = 100 };
        other.Show();
        other.Activate();
        ((TextBox)other.Content!).Focus();
        Ui.Drain();
        Assert.False(box.IsFocused);
        Assert.Equal("cast heal", box.SelectedText); // not cleared while away
        window.Activate();
        box.Focus();
        Ui.Drain();
        Assert.Equal("cast heal", box.SelectedText);
        Press(window, Key.Enter); // Enter sends it again
        Assert.Equal(["cast heal", "cast heal"], sent);
        Type(window, box, "x"); // typing replaces it
        Assert.Equal("x", box.Text);
        other.Close();
        window.Close();
    }

    [AvaloniaFact]
    public void Prefix_recall_can_be_switched_off()
    {
        var (window, box, input, _) = CommandLine();
        input.PrefixRecall = false;
        Send(window, box, "cast fireball", "north");
        Type(window, box, "ca");
        Press(window, Key.Up);
        Assert.Equal("north", box.Text);
        window.Close();
    }

    [AvaloniaFact]
    public void Down_on_a_typed_line_keeps_it_in_the_history_without_sending_it()
    {
        var (window, box, input, sent) = CommandLine();
        Send(window, box, "north");
        Type(window, box, "tell zugg a long message");
        Press(window, Key.Down);
        Assert.Equal("", box.Text);                                  // cleared, not sent
        Assert.Equal(["north"], sent);
        Assert.Equal("tell zugg a long message", input.History.Items[^1]);

        Send(window, box, "eat bread");                              // something urgent
        Press(window, Key.Up);
        Assert.Equal("eat bread", box.Text);
        Press(window, Key.Up);
        Assert.Equal("tell zugg a long message", box.Text);          // and back to the message
        Press(window, Key.Enter);
        Assert.Equal(["north", "eat bread", "tell zugg a long message"], sent);

        // An empty line: Down does nothing.
        Press(window, Key.Down);
        Assert.Equal("", box.Text);

        // Alt+Down (cMUD's "store command in history") does the same, also while recalling.
        Type(window, box, "draft");
        Press(window, Key.Down, RawInputModifiers.Alt);
        Assert.Equal("", box.Text);
        Assert.Equal("draft", input.History.Items[^1]);
        Assert.Equal(3, sent.Count);
        window.Close();
    }

    [AvaloniaFact]
    public void Passwords_are_never_kept_by_Down()
    {
        var (window, box, input, _) = CommandLine();
        input.IsPasswordMode = true;
        Type(window, box, "secret");
        Press(window, Key.Down);
        Assert.Empty(input.History.Items);
        window.Close();
    }

    [Theory]
    [InlineData("#al foo", 2, "#al")]
    [InlineData("#show %len(@x)", 9, "%len")]
    [InlineData("#show %len(@x)", 12, "x")]
    [InlineData("kill orc", 8, "orc")]
    [InlineData("  #wait 10", 0, "#wait")]
    [InlineData("", 0, null)]
    public void The_help_topic_is_the_word_at_the_caret(string text, int caret, string? topic)
    {
        var input = new CommandInputViewModel(_ => { });
        input.TextChanged(text);
        input.CaretMoved(caret);
        Assert.Equal(topic, input.HelpTopicAtCaret());
    }

    [AvaloniaFact]
    public void F1_opens_the_reference_at_the_command_lines_word_and_a_macro_on_F1_wins()
    {
        var windows = new FakeWindowService();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), windows);
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        var view = window.ActiveView!;
        view.CommandInput.Focus();
        view.CommandInput.Text = "#alias kk {kill %1}";
        view.CommandInput.CaretIndex = 3;
        Ui.Drain();
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        Ui.Drain();
        var help = Assert.Single(windows.HelpShown);
        Assert.Contains("ALIAS", help.Heading, StringComparison.OrdinalIgnoreCase);

        // With a macro on F1 the macro runs instead (cMUD: macros come first).
        var profile = vm.Library.Add(new Profile { Name = "Macro" });
        profile.Root.Add(new Macro { Key = "F1", Script = "score" });
        var tab = vm.ConnectTo(profile);
        Ui.Drain();
        Assert.Same(tab, vm.Active);
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        Ui.Drain();
        Assert.Single(windows.HelpShown); // the macro took the key: no second help window
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public async Task CtrlR_toggles_parsing_with_its_indicators_and_follows_VERBATIM()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Parse");
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        Assert.True(tab.IsParsing);
        Assert.False(h.ViewModel.IsVerbatim);

        window.KeyPress(Key.R, RawInputModifiers.Control, PhysicalKey.R, null);
        Ui.Drain();
        Assert.False(tab.IsParsing);
        Assert.True(h.ViewModel.IsVerbatim);
        Assert.False(tab.Client!.Scripting!.ZScript.ParsingEnabled);
        var view = window.ActiveView!;
        // The command line's parse icon is struck out; no other badge (the user's choice).
        Assert.True(view.Document!.FindControl<Avalonia.Controls.Shapes.Line>("ParseStrike")!.IsVisible);
        Assert.Null(view.Document!.FindControl<Border>("VerbatimBadge"));
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "parse-off-strike.png");
        Assert.Contains("Parsing is off", tab.InputWatermark);

        // Sent as typed: the #command reaches the MUD.
        tab.Input.SubmitText("#echo hi;look");
        await h.WaitSent(tab, "#echo hi;look");

        // Ctrl+R again, or #VERBATIM from a script: the indicator follows.
        window.KeyPress(Key.R, RawInputModifiers.Control, PhysicalKey.R, null);
        Ui.Drain();
        Assert.True(tab.IsParsing);
        tab.Client.Scripting.ZScript.ParsingEnabled = false; // what #VERBATIM and %pref(DoParse,0) do
        await Ui.WaitUntil(() => !tab.IsParsing, what: "the indicator following the engine");
        Assert.True(h.ViewModel.IsVerbatim);
        window.Close();
    }

    [AvaloniaFact]
    public void The_clock_and_the_column_number_follow_their_preferences()
    {
        Assert.Equal("15:07", CommandLineClock.Format(new DateTimeOffset(2026, 9, 30, 15, 7, 12, TimeSpan.Zero), twentyFourHour: true));
        Assert.Equal("3:07 pm", CommandLineClock.Format(new DateTimeOffset(2026, 9, 30, 15, 7, 12, TimeSpan.Zero), twentyFourHour: false));
        Assert.Equal("12:05 am", CommandLineClock.Format(new DateTimeOffset(2026, 9, 30, 0, 5, 0, TimeSpan.Zero), twentyFourHour: false));

        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var clock = new ManualTimeProvider(new DateTimeOffset(2026, 9, 30, 21, 45, 0, TimeSpan.Zero));
        vm.Time = clock;
        Assert.True(vm.Clock.IsVisible);        // cMUD: on by default
        Assert.False(vm.Clock.TwentyFourHour);  // 12-hour by default
        Assert.False(vm.Clock.ShowColumn);      // off by default
        vm.Prefs.Set("TwentyFourhr", null, "1");
        Assert.True(vm.Clock.TwentyFourHour);
        Assert.Equal(CommandLineClock.Format(clock.GetLocalNow(), true), vm.Clock.Text);
        vm.Prefs.Set("ColumnNum", null, "1");
        vm.Prefs.Set("Clock", null, "0");
        Assert.True(vm.Clock.ShowColumn);
        Assert.False(vm.Clock.IsVisible);

        var window = new MainWindow { DataContext = vm, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        var view = window.ActiveView!;
        view.CommandInput.Focus();
        window.KeyTextInput("say hello");
        Ui.Drain();
        Assert.Equal(10, vm.Input.CaretColumn);
        Assert.Equal("Col 10", window.WindowStatusBar.ColumnNumberText.Text);
        Assert.True(window.WindowStatusBar.ColumnNumberText.IsVisible);
        Assert.False(view.Document!.FindControl<TextBlock>("CommandClock")!.IsVisible);
        vm.Prefs.Set("Clock", null, "1");
        Ui.Drain();
        Assert.True(view.Document!.FindControl<TextBlock>("CommandClock")!.IsVisible);
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public void The_bell_column_beeps_once_when_typing_reaches_it()
    {
        var (window, box, input, _) = CommandLine();
        var beeps = 0;
        input.Bell = () => beeps++;
        input.BellColumn = 5;
        Type(window, box, "abcd");
        Assert.Equal(0, beeps);
        Type(window, box, "e");
        Assert.Equal(1, beeps);
        Type(window, box, "fgh");
        Assert.Equal(1, beeps);
        window.Close();
    }

    [AvaloniaFact]
    public void Tab_after_a_history_reference_puts_the_command_on_the_line()
    {
        var input = new CommandInputViewModel(_ => { })
        {
            ResolveHistory = spec => spec switch { "k" => "kill orc", "!" => "look", _ => null },
        };
        Assert.Equal("kill orc", input.Complete("!k", 2, outputOnly: false)!.Value.Text);
        Assert.Equal("look", input.Complete("!!", 2, outputOnly: false)!.Value.Text);
        Assert.Null(input.Complete("!zz", 3, outputOnly: false));
    }

    [AvaloniaFact]
    public async Task Name_colon_Tab_focuses_that_window_and_clears_the_line()
    {
        await using var h = TransportHarness.Create();
        var zugg = await h.ConnectAsync("Zugg");
        var other = await h.ConnectAsync("Other");
        Assert.Same(other, h.ViewModel.Active);
        var edit = other.Input.Complete("zugg:", 5, outputOnly: false);
        Assert.Equal("", edit!.Value.Text);
        Assert.Same(zugg, h.ViewModel.Active);
        // An unknown window: an ordinary completion (nothing here).
        Assert.Null(zugg.Input.Complete("nobody:", 7, outputOnly: false));

        // !k + Tab through the engine's history.
        zugg.Input.SubmitText("kill orc");
        await h.WaitSent(zugg, "kill orc");
        Assert.Equal("kill orc", zugg.Input.Complete("!ki", 3, outputOnly: false)!.Value.Text);
    }
}
