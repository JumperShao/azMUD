using AzMud.App.Docking;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's system-menu options: Stay on Top and Transparency for the main window (the Window menu, <c>%pref(Alpha)</c>)
/// and for a floating panel (its header's ▾ › Transparency, kept in the layout); and <c>AutoFront</c>, "Automatically
/// bring to front window with activity", for the named windows.
/// </summary>
public class WindowFeaturesTests
{
    private static MainWindow Show(MainWindowViewModel vm)
    {
        var window = new MainWindow { DataContext = vm, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static NativeMenuItem MainMenuItem(Window window, params string[] path)
    {
        var menu = NativeMenu.GetMenu(window)!;
        NativeMenuItem? item = null;
        foreach (var header in path)
        {
            item = menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == header);
            menu = item.Menu!;
        }
        return item!;
    }

    private static void Run(NativeMenuItem item)
    {
        item.Command!.Execute(item.CommandParameter);
        Ui.Drain();
    }

    // ------------------------------------------------------------------ the main window

    [AvaloniaFact]
    public async Task Window_Stay_on_Top_keeps_the_main_window_topmost_while_azMUD_is_in_front()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        try
        {
            Assert.False(window.Topmost);
            var item = MainMenuItem(window, "Window", "Stay on Top");
            Assert.Equal(MenuItemToggleType.CheckBox, item.ToggleType);
            Assert.False(item.IsChecked);

            Run(item);
            Assert.True(vm.IsStayOnTop);
            Assert.Equal("1", vm.Prefs.Get("StayOnTop", null)); // remembered with the preferences
            Assert.True(window.Topmost);

            // Above azMUD's windows only: with another application in front it is not topmost.
            AppActivation.Set(false);
            Assert.False(window.Topmost);
            AppActivation.Set(true);
            Assert.True(window.Topmost);

            // The preference turns it off too.
            vm.Prefs.Set("StayOnTop", null, "0");
            Ui.Drain();
            Assert.False(window.Topmost);
        }
        finally { AppActivation.Set(true); }
        window.Close();
    }

    [AvaloniaFact]
    public async Task Window_Transparency_and_pref_Alpha_set_the_main_windows_opacity()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var tab = await h.ConnectAsync("Glass");
        Assert.Equal(255, vm.WindowAlpha);
        Assert.Equal(1.0, WindowOpacity.Get(window));

        var steps = MainMenuItem(window, "Window", "Transparency").Menu!.Items.OfType<NativeMenuItem>().ToList();
        Assert.Equal(["Opaque", "10 %", "20 %", "30 %", "40 %", "50 %"], steps.Select(i => i.Header));
        Assert.All(steps, i => Assert.Equal(MenuItemToggleType.Radio, i.ToggleType));
        Assert.True(steps[0].IsChecked);

        Run(steps[3]); // 30 %
        Assert.Equal(178, vm.WindowAlpha); // cMUD's 0–255
        Assert.Equal(30, vm.TransparencyPercent);
        Assert.Equal(178 / 255.0, WindowOpacity.Get(window), 3);

        // %pref(Alpha) is the same setting; too low a value keeps a fifth of the window.
        tab.Input.Submit("#CALL %pref(Alpha, 204)");
        Ui.Drain();
        Assert.Equal(0.8, WindowOpacity.Get(window), 3);
        Assert.Equal(20, vm.TransparencyPercent);
        tab.Input.Submit("#CALL %pref(Alpha, 5)");
        Ui.Drain();
        Assert.Equal(51, vm.WindowAlpha);
        Assert.Equal(WindowOpacity.Minimum, WindowOpacity.Get(window), 3);

        Run(MainMenuItem(window, "Window", "Transparency", "Opaque"));
        Assert.Equal(255, vm.WindowAlpha);
        Assert.Equal(1.0, WindowOpacity.Get(window));
        window.Close();
    }

    [AvaloniaFact]
    public void The_window_options_page_has_AutoFront_first_and_azMUDs_window_options_after_cMUDs()
    {
        using var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var prefs = vm.CreatePreferencesViewModel();
        Assert.True(prefs.ShowPage("User Interface/Window options"));
        var ids = prefs.VisibleItems.Select(i => i.Definition.Id).ToList();
        Assert.Equal(["AutoFront", "Activity", "AutoCopySelection"], ids.Take(3)); // cMUD's order (its unused ALTDock left out)
        Assert.Equal(["StayOnTop", "Alpha"], ids.TakeLast(2));
        Assert.Equal("Automatically bring to front window with activity", prefs.Item("AutoFront")!.Label);
        Assert.Equal("0", vm.Prefs.Get("AutoFront", null)); // cMUD: "Default is disabled"
        Assert.Equal("255", vm.Prefs.Get("Alpha", null));
    }

    // ------------------------------------------------------------------ a floating panel

    [AvaloniaFact]
    public async Task A_floating_panels_Transparency_is_its_own_and_is_kept_with_its_bounds()
    {
        using var errors = new BindingErrors();
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);

        // The header's ▾ has Transparency, with the same steps as the Window menu.
        var chrome = window.GetVisualDescendants().OfType<ToolChromeControl>().First(c => c.DataContext == layout.Map.Owner);
        var transparency = Assert.IsType<MenuFlyout>(chrome.ToolFlyout).Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Transparency");
        Assert.Equal(["Opaque", "10 %", "20 %", "30 %", "40 %", "50 %"], transparency.Items.OfType<MenuItem>().Select(i => (string)i.Header!));

        // On a docked panel it floats the panel first, as Stay on Top does.
        layout.Factory.Transparency!.Twenty.Execute(layout.Map);
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.Map));
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        Assert.Equal(0.8, WindowOpacity.Get(host), 3);
        Assert.Equal(0.8, layout.OpacityOf(layout.Map), 3);
        Assert.Equal(1.0, WindowOpacity.Get(window)); // the main window keeps its own
        Assert.Equal(0.8, LayoutSerializer.Deserialize(LayoutSerializer.Serialize(layout.Capture()))!.Windows.Single().Bounds.Opacity!.Value, 3);

        // Docked and floated again, it is as transparent as it was.
        layout.DockBack(layout.Map);
        Ui.Drain();
        Assert.Equal(1.0, layout.OpacityOf(layout.Map));
        layout.Float(layout.Map);
        Ui.Drain();
        var again = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        Assert.Equal(0.8, WindowOpacity.Get(again), 3);

        // Opaque again: nothing is saved for it.
        layout.Factory.Transparency.Opaque.Execute(layout.Map);
        Ui.Drain();
        Assert.Equal(1.0, WindowOpacity.Get(again));
        Assert.Null(LayoutSerializer.Deserialize(LayoutSerializer.Serialize(layout.Capture()))!.Windows.Single().Bounds.Opacity);
        Assert.Empty(errors.Errors);
        window.Close();
    }

    // ------------------------------------------------------------------ AutoFront

    private static async Task<(TransportHarness H, MainWindow Window, SessionViewModel Tab, SessionTool Tells, SessionTool Chat)> TwoWindowsAsync()
    {
        var h = TransportHarness.Create();
        var window = Show(h.ViewModel);
        var tab = await h.ConnectAsync("Front");
        tab.Input.Submit("#WIN tells {Bob tells you: hi}");
        tab.Input.Submit("#WIN chat {[chat] Ann: hello}");
        Ui.Drain();
        var tells = tab.Layout.WindowTool(tab.FindNamedWindow("tells")!)!;
        var chat = tab.Layout.WindowTool(tab.FindNamedWindow("chat")!)!;
        tab.Layout.Activate(chat);
        window.ActiveView!.Document!.CommandInput.Focus();
        Ui.Drain();
        return (h, window, tab, tells, chat);
    }

    [AvaloniaFact]
    public async Task AutoFront_brings_a_window_with_new_text_to_the_front_and_the_command_line_keeps_the_keyboard()
    {
        var (h, window, tab, tells, chat) = await TwoWindowsAsync();
        await using var _ = h;
        var dock = Assert.IsAssignableFrom<IDock>(tells.Owner);
        Assert.Same(dock, chat.Owner); // tabs of one dock
        Assert.Same(chat, dock.ActiveDockable);

        // Off (cMUD's default): text arrives behind the tab in front.
        tab.Input.Submit("#WIN tells {Bob tells you: again}");
        Ui.Drain();
        Assert.Same(chat, dock.ActiveDockable);

        // On: the window with the text comes to the front.
        h.ViewModel.Prefs.Set("AutoFront", null, "1");
        tab.Input.Submit("#WIN tells {Bob tells you: still there?}");
        Ui.Drain();
        Assert.Same(tells, dock.ActiveDockable);
        Assert.True(window.ActiveView!.Document!.CommandInput.IsFocused);

        // Text from the MUD captured to a window (#CAPTURE) too.
        tab.Input.Submit("#TRIGGER {^%w chats:} {#CAPTURE chat}");
        h.ServerSend(tab, "Carl chats: yo\r\n");
        await Ui.WaitUntil(() => ReferenceEquals(dock.ActiveDockable, chat), what: "chat in front");
        Assert.True(window.ActiveView!.Document!.CommandInput.IsFocused);
        window.Close();
    }

    [AvaloniaFact]
    public async Task AutoFront_flies_an_Auto_Hide_window_out_and_raises_a_floating_one_but_leaves_hidden_ones()
    {
        var (h, window, tab, tells, chat) = await TwoWindowsAsync();
        await using var _ = h;
        h.ViewModel.Prefs.Set("AutoFront", null, "1");
        var layout = tab.Layout;

        // Auto Hide (a pinned tab at the edge): it flies out (cMUD: "Autohide windows are also made visible").
        layout.Factory.PinDockable(tells);
        Ui.Drain();
        var root = layout.Root;
        Assert.True(root.PinnedDock?.VisibleDockables?.Contains(tells) != true);
        tab.Input.Submit("#WIN tells {Bob tells you: over here}");
        Ui.Drain();
        Assert.Contains(tells, root.PinnedDock!.VisibleDockables!);
        Assert.True(window.ActiveView!.Document!.CommandInput.IsFocused);

        // Floating: raised without being made the key window.
        layout.Factory.UnpinDockable(tells);
        layout.Float(chat);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(chat)!.Host);
        window.Activate();
        window.ActiveView!.Document!.CommandInput.Focus();
        Ui.Drain();
        tab.Input.Submit("#WIN chat {[chat] Ann: up here}");
        Ui.Drain();
        Assert.Equal(1, host.RaiseRequests); // (macOS: orderFront:, unless it is the active window already)
        Assert.True(window.ActiveView!.Document!.CommandInput.IsFocused);

        // A window hidden by %autohide stays hidden, and a closed one stays closed.
        tab.Input.Submit("#CALL %autohide(tells, 0)");
        Ui.Drain();
        Assert.True(tab.FindNamedWindow("tells")!.IsHidden);
        tab.Input.Submit("#WIN tells {Bob tells you: hidden}");
        Ui.Drain();
        Assert.True(tab.FindNamedWindow("tells")!.IsHidden);
        Assert.True(layout.IsHidden(tells));
        window.Close();
    }
}
