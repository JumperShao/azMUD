using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Mapper.Tracking;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Dock.Model.Core;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// macOS: a floating map window's menu bar (the one at the top of the screen while it is the key window) is cMUD's
/// mapper menus, copied from the panel's own menu, which hides there; docked, the panel keeps its menu row. The native
/// items run the same commands, and their enabled state and check marks follow the view model.
/// </summary>
public class FloatingMapMenuTests
{
    private static MainWindow Show(MainWindowViewModel vm)
    {
        var window = new MainWindow { DataContext = vm, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static ToolHostWindow Float(LoopbackHarness h)
    {
        var layout = h.ViewModel.Active.Layout;
        h.ViewModel.FloatMapperCommand.Execute(null);
        Ui.Drain();
        return Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
    }

    private static NativeMenuItem Native(Window window, params string[] path)
    {
        var menu = NativeMenu.GetMenu(window)!;
        NativeMenuItem? item = null;
        foreach (var header in path)
        {
            item = menu.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator && i.IsVisible).Single(i => i.Header == header);
            menu = item.Menu!;
        }
        return item!;
    }

    /// <summary>The menu's items as shown (a floating window's one menu bar holds the session's and the map's: the hidden ones are left out).</summary>
    private static string[] Headers(NativeMenu menu) =>
        menu.Items.Where(i => i is NativeMenuItemSeparator || ((NativeMenuItem)i).IsVisible)
            .Select(i => i is NativeMenuItemSeparator ? "---" : ((NativeMenuItem)i).Header ?? "").ToArray();

    private static string[] Headers(ItemsControl menu) =>
        menu.Items.Select(i => i is Separator ? "---" : (string?)((MenuItem)i!).Header ?? "").ToArray();

    private static void Run(NativeMenuItem item)
    {
        Assert.True(item.Command!.CanExecute(item.CommandParameter), $"{item.Header} is disabled");
        item.Command.Execute(item.CommandParameter);
        Ui.Drain();
    }

    [AvaloniaFact]
    public async Task A_floating_map_window_has_the_mapper_menus_in_the_menu_bar_and_hides_its_own_row()
    {
        if (!ToolHostWindow.MapMenuInMenuBar) return; // macOS only
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var main = Show(h.ViewModel);
        var docked = main.MapPanel!;
        Assert.True(docked.Menu.IsVisible); // docked: the panel's own menu row, the main window's menu bar
        Assert.Contains("Options", Headers(NativeMenu.GetMenu(main)!));

        var host = Float(h);
        var panel = host.GetVisualDescendants().OfType<MapPanel>().Single();
        Assert.False(panel.Menu.IsVisible);
        var bar = NativeMenu.GetMenu(host)!;
        Assert.Equal(["File", "Edit", "View", "Zone", "Actions", "Config", "Help", "Window"], Headers(bar));
        // Every menu is the panel's, item for item (separators included).
        foreach (var top in panel.Menu.Items.OfType<MenuItem>())
        {
            var native = Native(host, (string)top.Header!);
            Assert.Equal(Headers(top), Headers(native.Menu!));
        }
        Assert.Equal(["Fast Mode", "Safe Mode", "Slow Mode"], Headers(Native(host, "Actions", "Speedwalk Mode").Menu!));
        Assert.Equal(MenuItemToggleType.Radio, Native(host, "File", "Map").ToggleType);
        Assert.Equal(MenuItemToggleType.CheckBox, Native(host, "View", "Toolbars", "Draw").ToggleType);
        Assert.Equal(["Minimize", "Zoom", "---", "Main Window"], Headers(Native(host, "Window").Menu!));

        // Docked again: the panel's row is back.
        h.ViewModel.Active.Layout.DockAll();
        Ui.Drain();
        Assert.True(main.MapPanel!.Menu.IsVisible);
        main.Close();
    }

    [AvaloniaFact]
    public async Task The_native_items_run_the_panels_commands_and_follow_the_view_model()
    {
        if (!ToolHostWindow.MapMenuInMenuBar) return;
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.MapperView;
        var main = Show(h.ViewModel);
        var host = Float(h);

        // File › Map: the mapper mode, its radio mark following.
        Run(Native(host, "File", "Map"));
        Assert.Equal(MapperMode.Map, h.Mapper.Mode);
        Assert.Equal([false, false, true], new[] { "Off", "Follow", "Map" }.Select(m => Native(host, "File", m).IsChecked));
        vm.Mode = MapperMode.Follow; // from elsewhere (the toolbar, #MAP)
        Ui.Drain();
        Assert.Equal([false, true, false], new[] { "Off", "Follow", "Map" }.Select(m => Native(host, "File", m).IsChecked));

        // View › Toolbars › Draw: a check item, both ways.
        var draw = Native(host, "View", "Toolbars", "Draw");
        var shown = vm.ShowDrawToolbar;
        Assert.Equal(shown, draw.IsChecked);
        Run(draw);
        Assert.Equal(!shown, vm.ShowDrawToolbar);
        Assert.Equal(!shown, draw.IsChecked);
        vm.ShowDrawToolbar = shown;
        Ui.Drain();
        Assert.Equal(shown, draw.IsChecked);

        // Edit › Move…: enabled while the map can be edited (Edit map on), as the panel's item.
        var move = Native(host, "Edit", "Move…");
        vm.EditMode = false;
        Ui.Drain();
        Assert.False(move.IsEnabled);
        Assert.False(move.Command!.CanExecute(null));
        vm.EditMode = true;
        Ui.Drain();
        Assert.True(move.IsEnabled);
        Assert.Equal(vm.EditLockTip, move.ToolTip);

        // #MENU {mapper|…} still finds the (hidden) panel menu's items.
        var before = vm.ShowGrid;
        Assert.True(vm.ExecuteMenuPath(["View", "Grid", "Grid"]));
        Ui.Drain();
        Assert.Equal(!before, vm.ShowGrid);
        Assert.Equal(!before, Native(host, "View", "Grid", "Grid").IsChecked);
        main.Close();
    }

    [AvaloniaFact]
    public async Task Another_tool_in_front_of_the_map_in_its_window_gives_it_the_sessions_menu_bar()
    {
        if (!ToolHostWindow.MapMenuInMenuBar) return;
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var layout = h.ViewModel.Active.Layout;
        var main = Show(h.ViewModel);
        var host = Float(h);
        Assert.Equal("Zone", Headers(NativeMenu.GetMenu(host)!)[3]);

        // The Status Window as a tab beside the map, in front.
        var dock = Assert.IsAssignableFrom<IDock>(layout.Map.Owner);
        if (layout.IsOpen(layout.StatusWindow)) layout.Close(layout.StatusWindow);
        layout.Factory.AddDockable(dock, layout.StatusWindow);
        dock.ActiveDockable = layout.StatusWindow;
        Ui.Drain();
        var bar = NativeMenu.GetMenu(host)!; // the same menu bar throughout (macOS cannot be given another)
        Assert.Contains("Options", Headers(bar));
        Assert.DoesNotContain("Zone", Headers(bar));

        dock.ActiveDockable = layout.Map;
        Ui.Drain();
        Assert.Same(bar, NativeMenu.GetMenu(host));
        Assert.Equal(["File", "Edit", "View", "Zone", "Actions", "Config", "Help", "Window"], Headers(bar));
        main.Close();
    }
}
