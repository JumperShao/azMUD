using System.Text;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's Script Debugger categories on a real session (help, "Script Debugger"): thread start, end and resume, output
/// line changes, ANSI codes, raw input/output with the telnet negotiation, text sent, variable changes and compiles; the
/// class tree and the search box; passwords never shown.
/// </summary>
public class DebuggerCategoriesTests
{
    private static void ShowAll(DebuggerViewModel debugger)
    {
        foreach (var category in debugger.Categories) category.IsShown = true;
    }

    private static void DoubleTap(Control target, Window root)
    {
        var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        var args = new PointerEventArgs(InputElement.PointerMovedEvent, target, pointer, root, new Point(4, 4), 0,
            new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased), KeyModifiers.None);
        target.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, args));
        Ui.Drain();
    }

    [AvaloniaFact]
    public async Task Every_category_is_recorded_while_it_is_shown()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Debug");
        var debugger = s.Debugger;
        s.ShowDebugger(true);
        ShowAll(debugger);
        Ui.Drain();

        s.Input.Submit("#TRIGGER {^(%w) attacks you} {#SUB {%1 ATTACKS YOU};#VAR attacker %1}");
        s.Input.Submit("#ALIAS later {#WAIT 50;#SAY waited}");
        s.Input.Submit("look");
        await h.WaitSent(s, "look\r\n");
        h.ServerSend(s, [255, 251, 201]); // IAC WILL GMCP
        h.ServerSend(s, "\e[31mOrc\e[0m attacks you!\r\n");
        await Ui.WaitUntil(() => debugger.Entries.Any(e => e.Kind == DebugKind.LineChange), what: "the line change");
        s.Input.Submit("later");
        await Ui.WaitUntil(() => debugger.Entries.Any(e => e.Kind == DebugKind.ThreadResume), what: "the resumed #WAIT");

        var entries = debugger.Entries.ToList();
        string Of(DebugKind kind) => string.Join("\n", entries.Where(e => e.Kind == kind).Select(e => e.Text));
        Assert.Contains("look", Of(DebugKind.Sent));
        Assert.Contains("-> look<CR><LF>", Of(DebugKind.Raw));
        Assert.Contains("<- <IAC><WILL><GMCP>", Of(DebugKind.Raw));
        Assert.Contains("telnet: GMCP (201) on, done by the MUD", Of(DebugKind.Raw));
        Assert.Contains("\"Orc attacks you!\" → \"Orc ATTACKS YOU!\"", Of(DebugKind.LineChange));
        Assert.Contains("<ESC>[", Of(DebugKind.Ansi));
        Assert.Contains("@attacker = Orc", Of(DebugKind.Variable));
        Assert.Contains("command line started", Of(DebugKind.ThreadStart));
        Assert.Contains("trigger \"^(%w) attacks you\" started", Of(DebugKind.ThreadStart));
        Assert.Contains("waiting", Of(DebugKind.ThreadEnd));
        Assert.Contains("resumed", Of(DebugKind.ThreadResume));
        Assert.Contains("compiled", Of(DebugKind.Compile));
        Assert.Contains(entries, e => e.Kind == DebugKind.Trigger && e.Text.Contains("%1=Orc", StringComparison.Ordinal));
        var changed = entries.First(e => e.Kind == DebugKind.Variable && e.Text.StartsWith("@attacker", StringComparison.Ordinal));
        h.ServerSend(s, "Troll attacks you!\r\n");
        await Ui.WaitUntil(() => debugger.Entries.Any(e => e.Text == "@attacker: Orc → Troll"), what: "the variable's old and new value");
        _ = changed;
    }

    [AvaloniaFact]
    public async Task A_category_that_is_not_shown_is_not_recorded_and_nothing_without_Enabled()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Quiet");
        var debugger = s.Debugger;
        debugger.IsEnabled = true;
        debugger.ShowSent = false;
        debugger.ShowRaw = false;
        s.Input.Submit("look");
        await h.WaitSent(s, "look\r\n");
        Ui.Drain();
        Assert.DoesNotContain(debugger.Entries, e => e.Kind is DebugKind.Sent or DebugKind.Raw);
        debugger.ShowSent = true;
        debugger.IsEnabled = false;
        s.Input.Submit("score");
        await h.WaitSent(s, "score\r\n");
        Ui.Drain();
        Assert.DoesNotContain(debugger.Entries, e => e.Kind == DebugKind.Sent);
        debugger.IsEnabled = true;
        s.Input.Submit("who");
        await h.WaitSent(s, "who\r\n");
        await Ui.WaitUntil(() => debugger.Entries.Any(e => e is { Kind: DebugKind.Sent, Text: "who" }), what: "the sent command");
    }

    [AvaloniaFact]
    public async Task The_class_tree_and_the_search_filter_the_messages()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Classes");
        var debugger = s.Debugger;
        s.Input.Submit("#TRIGGER {^A goblin} {#VAR seen goblin} combat");
        s.Input.Submit("#TRIGGER {^A rabbit} {#VAR pet rabbit} pets");
        s.ShowDebugger(true);
        Ui.Drain();
        Assert.Contains(debugger.Classes, c => c.Name == "combat");
        h.ServerSend(s, "A goblin snarls.\r\nA rabbit hops.\r\n");
        await Ui.WaitUntil(() => debugger.Entries.Count(e => e.Kind == DebugKind.Trigger) == 2, what: "both triggers");

        var combat = debugger.Classes.Single(c => c.Name == "combat");
        combat.IsChecked = false;
        bool Goblin(DebugEntry e) => e.Kind == DebugKind.Trigger && e.Text.Contains("goblin", StringComparison.Ordinal);
        Assert.DoesNotContain(debugger.VisibleEntries, Goblin);
        Assert.Contains(debugger.VisibleEntries, e => e.Kind == DebugKind.Trigger && e.Text.Contains("rabbit", StringComparison.Ordinal));
        h.ServerSend(s, "A goblin bites.\r\n");
        await Ui.WaitUntil(() => debugger.Entries.Count(e => e.Kind == DebugKind.Trigger) == 3, what: "the third trigger");
        Assert.DoesNotContain(debugger.VisibleEntries, Goblin);
        combat.IsChecked = true;
        Assert.Equal(2, debugger.VisibleEntries.Count(e => e.Kind == DebugKind.Trigger && e.Text.Contains("goblin", StringComparison.Ordinal)));

        debugger.SearchText = "RABBIT";
        Assert.All(debugger.VisibleEntries, e => Assert.Contains("rabbit", e.Text, StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(debugger.VisibleEntries);
        Assert.Matches(@"^\d+ of \d+$", debugger.CountText);
        debugger.SearchText = "";
        Assert.Equal(debugger.Entries.Count, debugger.VisibleEntries.Count);

        // The class tree reads the session's classes again on Refresh.
        s.Input.Submit("#CLASS newclass");
        Ui.Drain();
        debugger.RefreshClasses();
        Assert.Contains(debugger.Classes, c => c.Name == "newclass");
    }

    [AvaloniaFact]
    public async Task The_debugger_view_shows_the_categories_the_classes_and_the_messages()
    {
        using var errors = new BindingErrors();
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Aardwolf");
        var debugger = s.Debugger;
        s.Input.Submit("#TRIGGER {^(%w) tells you} {#CW yellow;#CAPTURE tells} chat");
        s.Input.Submit("#TRIGGER {^HP: (%d)} {#VAR hp %1} vitals");
        s.ShowDebugger(true);
        debugger.ShowRaw = true;
        debugger.ShowThreadStart = true;
        debugger.ShowThreadEnd = true;
        debugger.ShowAnsi = true;
        s.Input.Submit("look");
        h.ServerSend(s, [255, 251, 201]);
        h.ServerSend(s, "\e[1;33mThe Grand City of Aylor\e[0m\r\nBob tells you 'hi'\r\nHP: 312\r\n");
        await Ui.WaitUntil(() => debugger.Entries.Any(e => e.Kind == DebugKind.Variable), what: "the variable change");
        var view = new DebuggerView { DataContext = debugger };
        var window = new Window { Content = view, Width = 1100, Height = 560 };
        window.Show();
        Ui.Drain();
        Assert.Equal(debugger.VisibleEntries.Count, view.Entries.ItemCount);
        UiShots.Save(window, "debugger-categories.png");
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public async Task Double_clicking_a_trigger_entry_opens_that_trigger_in_the_package_editor()
    {
        using var errors = new BindingErrors();
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Jump");
        var debugger = s.Debugger;
        s.Input.Submit("#TRIGGER {^A goblin} {#VAR seen goblin} combat");
        s.ShowDebugger(true);
        Ui.Drain();
        h.ServerSend(s, "A goblin snarls.\r\n");
        await Ui.WaitUntil(() => debugger.Entries.Any(e => e.Kind == DebugKind.Trigger), what: "the trigger entry");

        var entry = debugger.VisibleEntries.First(e => e.Kind == DebugKind.Trigger);
        var trigger = s.Session!.Profile.All<Trigger>().Single();
        Assert.Same(trigger, entry.Setting);

        var view = new DebuggerView { DataContext = debugger };
        var window = new Window { Content = view, Width = 1000, Height = 560 };
        window.Show();
        Ui.Drain();

        ListBoxItem ItemOf(DebugEntry e) =>
            view.Entries.GetVisualDescendants().OfType<ListBoxItem>().ElementAt(debugger.VisibleEntries.IndexOf(e));
        var other = ItemOf(debugger.VisibleEntries.First(e => e.Setting is null));
        DoubleTap(other, window);
        Assert.Empty(h.Windows.SettingsEditors); // other debugger messages have nowhere to jump

        var item = ItemOf(entry);
        Assert.Same(entry, item.DataContext);
        DoubleTap(item, window);

        var editor = Assert.Single(h.Windows.SettingsEditors);
        Assert.Same(trigger, editor.Selected!.Model);
        Assert.Equal(EditorTab.Script, editor.ActiveTab!.Tab);
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public async Task Passwords_are_never_in_the_debugger()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Secret", p => p.Password = "hunter2");
        var debugger = s.Debugger;
        s.ShowDebugger(true);
        ShowAll(debugger);
        s.Input.Submit("#PW");
        h.ServerSend(s, [255, 251, 1]); // IAC WILL ECHO: a password prompt
        h.ServerSend(s, Encoding.UTF8.GetBytes("Password: \r\n"));
        await Ui.WaitUntil(() => s.Input.IsPasswordMode, what: "password mode");
        s.Input.Submit("typedsecret");
        await h.WaitSent(s, "typedsecret\r\n");
        await h.WaitSent(s, "hunter2\r\n");
        Ui.Drain();
        Assert.DoesNotContain(debugger.Entries, e => e.Text.Contains("hunter2", StringComparison.Ordinal) || e.Text.Contains("typedsecret", StringComparison.Ordinal));
        Assert.Contains(debugger.Entries, e => e.Kind == DebugKind.Sent && e.Text == AzMud.Client.ClientSession.HiddenPassword);
    }
}
