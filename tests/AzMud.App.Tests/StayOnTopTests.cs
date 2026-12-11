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
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Button = Avalonia.Controls.Button;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// "Pinning" the map: cMUD's Stay on Top for a floating tool window (the header's pin, the map's View › Stay on Top,
/// Tools › Map › Stay on Top), kept with the window's bounds in the session layout; and docking the map at the top edge.
/// </summary>
public class StayOnTopTests
{
    private static MainWindow Show(MainWindowViewModel vm)
    {
        var window = new MainWindow { DataContext = vm, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static StayOnTopButton Pin(Window host) =>
        host.GetVisualDescendants().OfType<StayOnTopButton>().Single(b => b.IsEffectivelyVisible);

    private static void ClickPin(Window host)
    {
        var pin = Pin(host);
        var centre = pin.TranslatePoint(new Point(pin.Bounds.Width / 2, pin.Bounds.Height / 2), host)!.Value;
        host.MouseDown(centre, MouseButton.Left);
        host.MouseUp(centre, MouseButton.Left);
        Ui.Drain();
    }

    private static MenuItem MapMenuItem(MapPanel panel, string menu, string header) =>
        panel.Menu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == menu).Items.OfType<MenuItem>().Single(i => (string?)i.Header == header);

    private static NativeMenuItem MainMenuItem(Window window, params string[] path)
    {
        var menu = NativeMenu.GetMenu(window)!;
        NativeMenuItem? item = null;
        foreach (var header in path)
        {
            item = menu.Items.OfType<NativeMenuItem>().Where(i => i.IsVisible).Single(i => i.Header == header);
            menu = item.Menu!;
        }
        return item!;
    }

    [AvaloniaFact]
    public async Task The_floating_maps_pin_keeps_its_window_on_top_and_the_menus_check_marks_follow()
    {
        using var errors = new BindingErrors();
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);

        // Docked: the header has no pin (the main window's tools are under it anyway), and nothing is on top.
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<StayOnTopButton>(), b => b.IsEffectivelyVisible);
        Assert.False(layout.IsStayOnTop(layout.Map));
        Assert.False(MapMenuItem(window.MapPanel!, "View", "Stay on Top").IsChecked);

        vm.FloatMapperCommand.Execute(null);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        var pin = Pin(host);
        Assert.False(pin.IsChecked);
        Assert.False(host.IsStayOnTop);
        Assert.False(host.Topmost);
        // The pin sits in the header, before the ▾ menu.
        var chrome = host.GetVisualDescendants().OfType<ToolChromeControl>().Single();
        var menuButton = chrome.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_MenuButton");
        Assert.True(pin.TranslatePoint(default, host)!.Value.X < menuButton.TranslatePoint(default, host)!.Value.X);
        Assert.True(pin.TranslatePoint(default, host)!.Value.Y < 20);
        using (var frame = host.CaptureRenderedFrame()) TestShots.Save(frame!, "map-stay-on-top-off.png");

        ClickPin(host);
        Assert.True(host.IsStayOnTop);
        Assert.True(host.Topmost); // azMUD is in front
        Assert.True(layout.WindowOf(layout.Map)!.Topmost);
        Assert.True(pin.IsChecked);
        Assert.True(layout.IsStayOnTop(layout.Map));
        Assert.True(vm.Mapper.IsStayOnTop);
        var panel = window.ActiveView!.MapPanel!;
        Assert.True(MapMenuItem(panel, "View", "Stay on Top").IsChecked);
        Assert.True(vm.IsMapStayOnTop);
        Assert.True(MainMenuItem(window, "Tools", "Map", "Stay on Top").IsChecked);
        // The floating window's own menu bar: on macOS the mapper's menus (the map's View), elsewhere the session's.
        Assert.True((ToolHostWindow.MapMenuInMenuBar ? MainMenuItem(host, "View", "Stay on Top") : MainMenuItem(host, "Tools", "Map", "Stay on Top")).IsChecked);
        using (var frame = host.CaptureRenderedFrame()) TestShots.Save(frame!, "map-stay-on-top.png");

        // The map's View › Stay on Top turns it off again (and the pin follows).
        MapPanel.Click(MapMenuItem(panel, "View", "Stay on Top"));
        Ui.Drain();
        Assert.False(host.Topmost);
        Assert.False(pin.IsChecked);
        Assert.False(MapMenuItem(panel, "View", "Stay on Top").IsChecked);
        Assert.False(MainMenuItem(window, "Tools", "Map", "Stay on Top").IsChecked);

        // Tools › Map › Stay on Top turns it on.
        MainMenuItem(window, "Tools", "Map", "Stay on Top").Command!.Execute(null);
        Ui.Drain();
        Assert.True(host.Topmost);
        Assert.True(pin.IsChecked);
        Assert.Empty(errors.Errors);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Stay_on_Top_on_a_docked_map_floats_it_on_top_and_it_floats_on_top_again_after_docking()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);
        Assert.False(layout.IsFloating(layout.Map));

        // View › Stay on Top on the docked map: it floats, on top.
        MapPanel.Click(MapMenuItem(window.MapPanel!, "View", "Stay on Top"));
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.Map));
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        Assert.True(host.Topmost);
        Assert.True(MapMenuItem(window.ActiveView!.MapPanel!, "View", "Stay on Top").IsChecked);

        // Docked again it is not on top (nothing floats); floated again it is.
        layout.DockBack(layout.Map);
        Ui.Drain();
        Assert.False(layout.IsFloating(layout.Map));
        Assert.False(layout.IsStayOnTop(layout.Map));
        Assert.False(vm.Mapper.IsStayOnTop);
        layout.Float(layout.Map);
        Ui.Drain();
        var again = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        Assert.True(again.Topmost);
        Assert.True(Pin(again).IsChecked);

        // Closed while floating on top, it reopens floating on top.
        vm.IsMapperVisible = false;
        Ui.Drain();
        vm.IsMapperVisible = true;
        Ui.Drain();
        Assert.True(layout.IsStayOnTop(layout.Map));
        Assert.True(((Window)layout.WindowOf(layout.Map)!.Host!).Topmost);

        // Unpinned, it floats normally after the next dock/float.
        ClickPin((Window)layout.WindowOf(layout.Map)!.Host!);
        layout.DockBack(layout.Map);
        layout.Float(layout.Map);
        Ui.Drain();
        Assert.False(layout.IsStayOnTop(layout.Map));
        Assert.False(((Window)layout.WindowOf(layout.Map)!.Host!).Topmost);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_pinned_floating_map_is_saved_with_its_bounds_and_reopens_pinned()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var store = Assert.IsType<MemoryLayoutStore>(vm.Layouts);
        var profile = vm.Library.Add(new Profile { Name = "Pinned", Host = "pinned.invalid", Port = 4000 });
        var window = Show(vm);
        var tab = await h.ConnectAsync(profile);
        tab.IsMapperVisible = true;
        Ui.Drain();
        tab.Layout.SetStayOnTop(tab.Layout.Map, true);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(tab.Layout.WindowOf(tab.Layout.Map)!.Host);
        Assert.True(host.Topmost);

        // In the layout file it is part of the window's bounds (left out while off).
        var json = LayoutSerializer.Serialize(tab.Layout.Capture());
        Assert.Contains("\"stayOnTop\": true", json);
        Assert.True(Assert.Single(LayoutSerializer.Deserialize(json)!.Windows).Bounds.StayOnTop);
        Assert.DoesNotContain("stayOnTop", LayoutSerializer.Serialize(new LayoutState { Windows = [new FloatingWindowState()] }));

        // Closing the tab saves it; connecting again reopens the map's window on top.
        vm.CloseSessionCommand.Execute(tab);
        Ui.Drain();
        Assert.True(Assert.Single(LayoutSerializer.Deserialize(store.Saved["Pinned"])!.Windows).Bounds.StayOnTop);
        var again = await h.ConnectAsync(profile);
        Ui.Drain();
        Assert.True(again.Layout.IsFloating(again.Layout.Map));
        Assert.True(again.Layout.IsStayOnTop(again.Layout.Map));
        var restored = Assert.IsType<ToolHostWindow>(again.Layout.WindowOf(again.Layout.Map)!.Host);
        Assert.True(restored.IsVisible);
        Assert.True(restored.Topmost);
        Assert.True(Pin(restored).IsChecked);
        Assert.True(again.Mapper.IsStayOnTop);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_pin_works_for_any_floating_tool_window_and_MAKEWINDOW_floating_is_stay_on_top()
    {
        await using var h = TransportHarness.Create();
        var window = Show(h.ViewModel);
        var tab = await h.ConnectAsync("Windows");
        tab.Input.Submit("#WIN tells {Bob tells you: psst}");
        Ui.Drain();
        var tells = tab.Layout.WindowTool(tab.FindNamedWindow("tells")!)!;
        tab.Layout.Float(tells);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(tab.Layout.WindowOf(tells)!.Host);
        ClickPin(host);
        Assert.True(host.Topmost);
        Assert.True(tab.Layout.IsStayOnTop(tells));
        Assert.False(tab.Layout.IsStayOnTop(tab.Layout.Map));

        // cMUD's #MAKEWINDOW: "floating sets the window to be stay on top"; a window with just a position does not.
        tab.Input.Submit("#MAKEWINDOW Radar open {floating|width=300|height=200}");
        tab.Input.Submit("#MAKEWINDOW Plain open {left=10|top=10|width=300|height=200}");
        Ui.Drain();
        var radar = tab.Layout.WindowTool(tab.FindNamedWindow("radar")!)!;
        var plain = tab.Layout.WindowTool(tab.FindNamedWindow("plain")!)!;
        Assert.True(tab.Layout.IsStayOnTop(radar));
        Assert.True(((Window)tab.Layout.WindowOf(radar)!.Host!).Topmost);
        Assert.True(tab.Layout.IsFloating(plain));
        Assert.False(tab.Layout.IsStayOnTop(plain));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Stay_on_Top_keeps_the_window_above_azMUDs_windows_only_while_azMUD_is_in_front()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);
        vm.ToggleMapStayOnTopCommand.Execute(null);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        // Owned by the main window (so it is in front of it and goes with it), and pinned.
        Assert.Same(window, host.MainOwner);
        Assert.True(host.IsStayOnTop);
        try
        {
            // azMUD in front: topmost, so above the main window, the package editor, Preferences and other panels.
            Assert.True(AppActivation.IsActive);
            Assert.True(host.Topmost);
            var other = new Window { Width = 300, Height = 200, Title = "Package Editor" };
            other.Show();
            other.Activate();
            Ui.Drain();
            Assert.True(AppActivation.IsActive);
            Assert.True(host.Topmost); // still above the window just activated

            // azMUD in the background: not topmost, so other applications cover it; still pinned (the pin, the menus, the layout).
            AppActivation.Set(false);
            Assert.False(host.Topmost);
            Assert.True(host.IsStayOnTop);
            Assert.True(Pin(host).IsChecked);
            Assert.True(layout.IsStayOnTop(layout.Map));
            Assert.True(vm.Mapper.IsStayOnTop);
            Assert.True(LayoutSerializer.Deserialize(LayoutSerializer.Serialize(layout.Capture()))!.Windows.Single().Bounds.StayOnTop);

            // An azMUD window activated again brings it back above them.
            other.Activate();
            host.Activate();
            Ui.Drain();
            AppActivation.Set(true);
            Assert.True(host.Topmost);

            // Unpinned it is never topmost.
            ClickPin(host);
            Assert.False(host.IsStayOnTop);
            Assert.False(host.Topmost);
            other.Close();
        }
        finally { AppActivation.Set(true); }
        window.Close();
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
    public async Task A_floating_windows_tool_header_is_its_title_bar_on_macOS()
    {
        using var errors = new BindingErrors();
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);
        vm.FloatMapperCommand.Execute(null);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        var chrome = host.GetVisualDescendants().OfType<ToolChromeControl>().Single();
        var header = chrome.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Border" && ReferenceEquals(b.TemplatedParent, chrome));
        var title = chrome.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Title");
        // Dock's HostWindow moves the window when its tool header is dragged (and docks it when it is dropped on a target).
        Assert.True(host.ToolChromeControlsWholeWindow);
        if (!AzMud.App.Services.PlatformInfo.IsMacOS)
        {
            // Windows and Linux: no system title bar, just a resize frame; the tool header is the title bar.
            Assert.False(host.ExtendClientAreaToDecorationsHint);
            Assert.Equal(WindowDecorations.BorderOnly, host.WindowDecorations);
            window.Close();
            return;
        }

        Assert.Equal(WindowDecorations.Full, host.WindowDecorations);
        // No separate title bar: the client area extends under it, the header is 36 high (level with the traffic lights) and leaves the traffic lights room.
        Assert.True(host.ExtendClientAreaToDecorationsHint);
        Assert.Equal(36, host.ExtendClientAreaTitleBarHeightHint);
        Assert.Contains("windowTitleBar", chrome.Classes);
        Assert.Contains("trafficLights", chrome.Classes);
        Assert.Equal(36, header.Bounds.Height);
        Assert.Equal(0, header.TranslatePoint(default, host)!.Value.Y);
        // The title is centred in the bar (as a macOS window title), well clear of the traffic lights, and level with them.
        var titleAt = title.TranslatePoint(default, host)!.Value;
        Assert.True(titleAt.X >= 84, $"title at {titleAt.X}: too close to the traffic lights");
        Assert.InRange(titleAt.X + title.Bounds.Width / 2, host.Bounds.Width / 2 - 50, host.Bounds.Width / 2 + 50);
        Assert.InRange(titleAt.Y + title.Bounds.Height / 2, 17, 19); // level with the traffic lights
        var pin = Pin(host);
        Assert.InRange(pin.TranslatePoint(default, host)!.Value.Y + pin.Bounds.Height / 2, 17, 19); // centred in the header
        using (var frame = host.CaptureRenderedFrame()) TestShots.Save(frame!, "map-floating-titlebar.png");

        // A double-click on the header zooms the window, and again restores it; on the map it does not.
        DoubleTap(title, host);
        Assert.Equal(WindowState.Maximized, host.WindowState);
        DoubleTap(title, host);
        Assert.Equal(WindowState.Normal, host.WindowState);
        DoubleTap(pin, host);
        Assert.Equal(WindowState.Normal, host.WindowState);
        DoubleTap(window.ActiveView!.MapPanel!, host);
        Assert.Equal(WindowState.Normal, host.WindowState);

        // Docked, the header is a plain tool header again.
        layout.DockBack(layout.Map);
        Ui.Drain();
        var docked = window.GetVisualDescendants().OfType<ToolChromeControl>().First(c => c.DataContext == layout.Map.Owner);
        Assert.DoesNotContain("windowTitleBar", docked.Classes);
        Assert.Empty(errors.Errors);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Dock_at_Top_docks_the_map_above_the_output()
    {
        using var errors = new BindingErrors();
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);
        Assert.Equal(DockIds.Right, layout.DockIdOf(layout.Map));

        // The tool header's ▾ › Dock At › Top.
        var chrome = window.GetVisualDescendants().OfType<ToolChromeControl>().First(c => c.DataContext == layout.Map.Owner);
        var dockAt = Assert.IsType<MenuFlyout>(chrome.ToolFlyout).Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Dock At");
        Assert.Equal(["Top", "Right", "Bottom"], dockAt.Items.OfType<MenuItem>().Select(i => (string)i.Header!));
        layout.Factory.DockToolTopCommand!.Execute(layout.Map);
        Ui.Drain();
        Assert.Equal(DockIds.Top, layout.DockIdOf(layout.Map));
        var top = Assert.IsAssignableFrom<Dock.Model.Controls.IToolDock>(layout.Map.Owner);
        Assert.Equal(Alignment.Top, top.Alignment);
        var view = window.ActiveView!;
        var map = view.MapPanel!;
        var output = view.Document!;
        Assert.True(map.TranslatePoint(default, view)!.Value.Y + map.Bounds.Height <= output.TranslatePoint(default, view)!.Value.Y + 1);
        Assert.True(map.Bounds.Width > output.Bounds.Width * 0.8, $"map {map.Bounds.Width}, output {output.Bounds.Width}");
        Assert.InRange(map.Bounds.Height, 80, output.Bounds.Height);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "map-docked-top.png");

        // Saved and restored there.
        var json = LayoutSerializer.Serialize(layout.Capture());
        layout.Restore(LayoutSerializer.Deserialize(json), mapOpen: true);
        Ui.Drain();
        Assert.Equal(DockIds.Top, layout.DockIdOf(layout.Map));

        // From a floating window, and from Tools › Map › Dock at Top.
        layout.Float(layout.Map);
        Ui.Drain();
        MainMenuItem(window, "Tools", "Map", "Dock at Top").Command!.Execute(null);
        Ui.Drain();
        Assert.False(layout.IsFloating(layout.Map));
        Assert.Equal(DockIds.Top, layout.DockIdOf(layout.Map));
        Assert.Empty(layout.Windows);

        // ▾ › Dock At › Right puts it back at the side.
        layout.Factory.DockToolRightCommand!.Execute(layout.Map);
        Ui.Drain();
        Assert.Equal(DockIds.Right, layout.DockIdOf(layout.Map));
        Assert.Empty(errors.Errors);
        window.Close();
    }
}
