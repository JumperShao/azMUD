using AzMud.App.Docking;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Button = Avalonia.Controls.Button;
using MenuItem = Avalonia.Controls.MenuItem;
using DockEdge = Avalonia.Controls.Dock;

namespace AzMud.App.Tests;

/// <summary>
/// Sessions in windows of their own (cMUD's floating session windows): tearing a tab off the main window, typing there,
/// the menus following the active window, merging it back, saving it with the layout; and the command line docked at the
/// top or the bottom of the window (cMUD's command line is a toolbar).
/// </summary>
public class SessionWindowTests
{
    private static MainWindow Show(MainWindowViewModel vm)
    {
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static Button TabOf(MainWindow window, SessionViewModel session) =>
        window.SessionTabStrip.GetVisualDescendants().OfType<Button>().First(b => b.Classes.Contains("sessionTab") && ReferenceEquals(b.DataContext, session));

    private static void Type(TopLevel target, string text)
    {
        foreach (var c in text)
        {
            target.KeyPress(Key.A + (char.ToLowerInvariant(c) - 'a'), RawInputModifiers.None, PhysicalKey.A + (char.ToLowerInvariant(c) - 'a'), c.ToString());
            target.KeyTextInput(c.ToString());
            Ui.Drain();
        }
    }

    [AvaloniaFact]
    public async Task MoveToNewWindow_PutsTheSessionAndItsViewInAWindowOfItsOwn()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        var view = window.ViewOf(two)!;
        view.CommandInput.Text = "a draft";

        two.MoveToNewWindowCommand.Execute(null); // the tab's menu
        Ui.Drain();

        var own = Assert.Single(window.SessionWindows);
        Assert.Same(own, window.SessionWindowOf(two));
        Assert.True(own.IsVisible);
        Assert.True(two.IsDetached);
        Assert.Same(two, own.Session);
        Assert.Equal("Two — azMUD", own.Title);
        // The session's view moved (its dock layout with it), and what was on its command line.
        Assert.Same(view, own.View);
        Assert.True(view.IsVisible);
        Assert.Same(own, TopLevel.GetTopLevel(own.View!.CommandInput));
        Assert.Equal("a draft", own.View.CommandInput.Text);
        Assert.Equal("a draft", two.Input.Text);
        // The main window keeps the other tab and shows it; the torn-off session is the active one.
        Assert.Equal([one], vm.MainTabs);
        Assert.Equal(1, window.SessionTabStrip.ItemCount);
        Assert.Same(one, vm.MainTab);
        Assert.True(window.ViewOf(one)!.IsVisible);
        Assert.Same(two, vm.Active);
        Assert.Equal("One — azMUD", window.Title);
        // It has its own status bar, of its session.
        Assert.Same(two, own.GetVisualDescendants().OfType<SessionStatusBar>().Single().DataContext);
        Assert.Same(one, window.WindowStatusBar.DataContext);

        using var frame = own.CaptureRenderedFrame();
        Assert.NotNull(frame);
        TestShots.Save(frame!, "session-window.png");
        window.Close();
        Assert.False(own.IsVisible); // it closes with the main window
    }

    [AvaloniaFact]
    public async Task DraggingATabOffTheStrip_TearsItOff_AndDoubleClickingItToo()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        var three = await h.ConnectAsync("Three");

        var tab = TabOf(window, two);
        var at = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Point(10, 80));
        window.MouseMove(at + new Point(20, 240));
        window.MouseUp(at + new Point(20, 240), MouseButton.Left);
        Ui.Drain();
        Assert.True(two.IsDetached);
        Assert.NotNull(window.SessionWindowOf(two));
        Assert.Equal([one, three], vm.MainTabs);

        // A small move along the strip is a click, not a tear-off.
        tab = TabOf(window, one);
        at = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Point(6, 2));
        window.MouseUp(at + new Point(6, 2), MouseButton.Left);
        Ui.Drain();
        Assert.False(one.IsDetached);
        Assert.Same(one, vm.MainTab);

        // cMUD: a double-click on the caption undocks the window.
        tab = TabOf(window, three);
        at = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        window.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
        window.MouseUp(at, MouseButton.Left);
        Ui.Drain();
        Assert.True(three.IsDetached);
        Assert.Equal(2, window.SessionWindows.Count);
        window.Close();
    }

    [AvaloniaFact]
    public async Task CommandsTypedInASessionWindow_GoToItsSession()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        vm.MoveToOwnWindow(two);
        Ui.Drain();
        var own = window.SessionWindowOf(two)!;

        // The main window activated: typing there goes to its tab.
        window.Activate();
        Ui.Drain();
        Assert.Same(one, vm.Active);
        Type(window, "north");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Ui.Drain();
        await h.WaitSent(one, "north\r\n");

        // The session window activated: typing there goes to its session, through its macros.
        own.Activate();
        Ui.Drain();
        Assert.Same(two, vm.Active);
        Type(own, "look");
        Assert.Equal("look", own.View!.CommandInput.Text);
        own.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Ui.Drain();
        await h.WaitSent(two, "look\r\n");
        Assert.DoesNotContain("look", h.Sent(one));
        two.Input.Submit("#KEY F5 {say from two}");
        Ui.Drain();
        own.KeyPress(Key.F5, RawInputModifiers.None, PhysicalKey.F5, null);
        Ui.Drain();
        await h.WaitSent(two, "say from two\r\n");
        Assert.DoesNotContain("say from two", h.Sent(one));
        window.Close();
    }

    [AvaloniaFact]
    public async Task TheMenusActOnTheSessionOfTheActiveWindow()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        vm.MoveToOwnWindow(two);
        Ui.Drain();
        var own = window.SessionWindowOf(two)!;

        window.Activate();
        Ui.Drain();
        Assert.Same(one, vm.Active);
        Assert.Same(one.Input, vm.Input);
        Assert.Contains(WindowMenu(window), i => i.Header == "Move to New Window");

        own.Activate();
        Ui.Drain();
        Assert.Same(two, vm.Active);
        Assert.Same(two.Input, vm.Input);
        Assert.Equal("Two — azMUD", vm.Title);
        // The session window has the app's menu bar; its Window menu offers to merge it back.
        var menu = WindowMenu(own);
        Assert.Contains(menu, i => i.Header == "Merge into Main Window");
        Assert.DoesNotContain(menu, i => i.Header == "Move to New Window");
        // A menu command acts on it: Options › Enable Triggers.
        vm.ToggleTriggersCommand.Execute(null);
        Assert.False(two.TriggersEnabled);
        Assert.True(one.TriggersEnabled);

        // Choosing a session (the Window menu, Ctrl+Tab) brings its window forward.
        vm.Activate(one);
        Ui.Drain();
        Assert.True(window.IsActive);
        vm.Activate(two);
        Ui.Drain();
        Assert.True(own.IsActive);
        window.Close();
    }

    private static List<NativeMenuItem> WindowMenu(Window window)
    {
        var bar = NativeMenu.GetMenu(window)!;
        var item = bar.Items.OfType<NativeMenuItem>().First(i => i.Header == "Window");
        return item.Menu!.Items.OfType<NativeMenuItem>().ToList();
    }

    [AvaloniaFact]
    public async Task MergingBack_PutsTheTabAndItsFloatingPanelsBackInTheMainWindow()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        two.Layout.Float(two.Layout.Map);
        Ui.Drain();
        var map = Assert.IsType<ToolHostWindow>(two.Layout.WindowOf(two.Layout.Map)!.Host);
        Assert.Same(window, map.MainOwner);

        vm.MoveToOwnWindow(two);
        Ui.Drain();
        var own = window.SessionWindowOf(two)!;
        // Its floating map is now the session window's, and still shown (the main window shows One, but Two is shown in its own).
        Assert.Same(own, map.MainOwner);
        Assert.True(map.IsVisible);
        Assert.True(two.Layout.IsFloating(two.Layout.Map));
        // A floating panel activated makes its session the active one.
        window.Activate();
        Ui.Drain();
        Assert.Same(one, vm.Active);
        map.Activate();
        Ui.Drain();
        Assert.Same(two, vm.Active);

        // The caption dropped on the main window's tab strip merges it back.
        var strip = window.SessionTabStrip;
        var onStrip = window.PointToScreen(strip.TranslatePoint(new Point(4, 4), window)!.Value);
        Assert.False(own.DropCaptionAt(new PixelPoint(onStrip.X, onStrip.Y + 2000))); // elsewhere: nothing
        Assert.True(own.DropCaptionAt(onStrip));
        Ui.Drain();
        Assert.False(two.IsDetached);
        Assert.False(own.IsVisible);
        Assert.Empty(window.SessionWindows);
        Assert.Equal([one, two], vm.MainTabs);
        Assert.Same(two, vm.MainTab);
        Assert.Same(two, vm.Active);
        Assert.Same(window, TopLevel.GetTopLevel(window.ViewOf(two)));
        Assert.True(window.ViewOf(two)!.IsVisible);
        Assert.False(window.ViewOf(one)!.IsVisible);
        Assert.Same(window, map.MainOwner);
        Assert.True(map.IsVisible);
        // The floating map follows its tab in the main window again.
        vm.Activate(one);
        Ui.Drain();
        Assert.False(map.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task TearingOffTheLastTab_LeavesAnEmptyTab_ThatMergingBackRemoves()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var one = await h.ConnectAsync("One");
        Assert.True(vm.MoveToOwnWindow(one));
        Ui.Drain();
        var empty = Assert.Single(vm.MainTabs);
        Assert.False(empty.HasSession);
        Assert.Same(empty, vm.MainTab);
        Assert.False(vm.CanMoveToNewWindow(empty)); // nothing to tear off

        one.MergeIntoMainWindowCommand.Execute(null);
        Ui.Drain();
        Assert.Equal([one], vm.Sessions);
        Assert.Equal([one], vm.MainTabs);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ClosingASessionWindow_ClosesItsSession()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        vm.MoveToOwnWindow(two);
        Ui.Drain();
        var own = window.SessionWindowOf(two)!;
        var client = two.Client!.Client;

        own.Close();
        await Ui.WaitUntil(() => !client.IsConnected, what: "the closed session disconnected");
        Ui.Drain();
        Assert.Equal([one], vm.Sessions);
        Assert.Empty(window.SessionWindows);
        Assert.False(own.IsVisible);
        Assert.Same(one, vm.Active);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ASessionWindow_IsSavedWithTheLayout_AndOpensAgainWhereItWas()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var store = Assert.IsType<MemoryLayoutStore>(vm.Layouts);
        var profile = vm.Library.Add(new Profile { Name = "Saved", Host = "saved.invalid", Port = 4000 });
        var window = Show(vm);
        await h.ConnectAsync("Other");
        var tab = await h.ConnectAsync(profile);
        vm.MoveToOwnWindow(tab);
        Ui.Drain();
        var own = window.SessionWindowOf(tab)!;
        own.Position = new PixelPoint(210, 130);
        own.Width = 640;
        own.Height = 480;
        Ui.Drain();

        // Closing it saves the layout with its window.
        vm.CloseSessionCommand.Execute(tab);
        Ui.Drain();
        var saved = LayoutSerializer.Deserialize(store.Saved["Saved"])!;
        var ownState = Assert.IsType<SessionWindowState>(saved.SessionWindow);
        Assert.Equal(210, ownState.Bounds.X);
        Assert.Equal(130, ownState.Bounds.Y);
        Assert.Equal(640, ownState.Bounds.Width);
        Assert.Equal(480, ownState.Bounds.Height);

        // Opening the session again puts it in its own window there.
        var again = await h.ConnectAsync(profile);
        Ui.Drain();
        Assert.True(again.IsDetached);
        var reopened = window.SessionWindowOf(again)!;
        Assert.Equal(new PixelPoint(210, 130), reopened.Position);
        Assert.Equal(640, reopened.Width);
        Assert.Equal(480, reopened.Height);

        // Merged back, its layout says so: it opens as a tab next time. A default layout never carries a session window.
        vm.MergeIntoMainWindow(again);
        again.SaveLayout(force: true);
        Assert.Null(LayoutSerializer.Deserialize(store.Saved["Saved"])!.SessionWindow);
        vm.MoveToOwnWindow(again);
        again.SaveDefaultLayout();
        Assert.Null(LayoutSerializer.Deserialize(store.DefaultJson!)!.SessionWindow);
        window.Close();
    }

    // ------------------------------------------------------------------ the command line as a toolbar

    [AvaloniaFact]
    public async Task TheCommandLine_DocksAtTheTopOrTheBottom_AndRemembersIt()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var profile = vm.Library.Add(new Profile { Name = "Top", Host = "top.invalid", Port = 4000 });
        var window = Show(vm);
        var tab = await h.ConnectAsync(profile);
        var document = window.ActiveView!.Document!;
        Assert.Equal(DockEdge.Bottom, DockPanel.GetDock(document.InputAreaBorder)); // cMUD's default
        Assert.False(vm.IsCommandLineAtTop);

        // The command line's menu (right-click its buttons): Command Line at Top.
        tab.CommandLineToTopCommand.Execute(null);
        Ui.Drain();
        Assert.True(tab.IsCommandLineAtTop);
        Assert.Equal(DockEdge.Top, DockPanel.GetDock(document.InputAreaBorder));
        Assert.Contains("top", document.InputAreaBorder.Classes);
        Assert.True(document.InputAreaBorder.TranslatePoint(default, document)!.Value.Y < document.Output.TranslatePoint(default, document)!.Value.Y);
        Assert.Equal("top", vm.Prefs.Get(AzMud.App.Preferences.PreferenceCatalog.CommandLinePositionId, profile)); // kept for the session
        Assert.Equal("bottom", vm.Prefs.Get(AzMud.App.Preferences.PreferenceCatalog.CommandLinePositionId, null));
        Assert.True(vm.IsCommandLineAtTop);

        // Its grip dropped in the lower half of the window docks it at the bottom again.
        document.DropCommandLineAt(document.Bounds.Height - 10);
        Ui.Drain();
        Assert.False(tab.IsCommandLineAtTop);
        Assert.Equal(DockEdge.Bottom, DockPanel.GetDock(document.InputAreaBorder));

        // Layout › Command Line at Top; the session opens with it there next time.
        vm.ToggleCommandLinePositionCommand.Execute(null);
        Ui.Drain();
        Assert.True(tab.IsCommandLineAtTop);
        vm.CloseSessionCommand.Execute(tab);
        Ui.Drain();
        var again = await h.ConnectAsync(profile);
        Assert.True(again.IsCommandLineAtTop);
        Assert.Equal(DockEdge.Top, DockPanel.GetDock(window.ViewOf(again)!.Document!.InputAreaBorder));
        // Typing still goes to the command line there.
        window.Activate();
        Type(window, "look");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Ui.Drain();
        await h.WaitSent(again, "look\r\n");
        window.Close();
    }

    [AvaloniaFact]
    public async Task TheCommandLinesButtons_History_Parse_AndTriggers()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var tab = await h.ConnectAsync("Buttons");
        tab.Input.Submit("north");
        tab.Input.Submit("look");
        Ui.Drain();
        var document = window.ActiveView!.Document!;

        // ▾: the commands sent, the latest first; one picked goes on the command line.
        document.FillHistory();
        var flyout = (MenuFlyout)document.CommandHistoryButton.Flyout!;
        var items = flyout.Items.OfType<MenuItem>().ToList();
        Assert.Equal(["look", "north", "Command History…"], items.Select(i => i.Header as string));
        items[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Ui.Drain();
        Assert.Equal("north", document.CommandInput.Text);

        // The parse button (Ctrl+R) and the trigger button (#IGNORE) are dimmed while off.
        var parse = document.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ParseButton");
        var triggers = document.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "TriggersButton");
        Assert.DoesNotContain("off", parse.Classes);
        parse.Command!.Execute(null);
        Ui.Drain();
        Assert.False(tab.IsParsing);
        Assert.Contains("off", parse.Classes);
        triggers.Command!.Execute(null);
        Ui.Drain();
        Assert.False(tab.TriggersEnabled);
        Assert.Contains("off", triggers.Classes);
        triggers.Command!.Execute(null);
        Ui.Drain();
        Assert.True(tab.TriggersEnabled);

        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        TestShots.Save(frame!, "command-line-toolbar.png");
        window.Close();
    }
}
