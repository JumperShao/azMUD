using AzMud.App.Docking;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Logging;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace AzMud.App.Tests;

/// <summary>
/// The dock layout of the session tabs (Docking/SessionLayout): the default layout, floating and docking tools, named
/// windows as tools, saving and restoring a session's layout, Reset Layout, per-tab layouts and the View menu's panels.
/// </summary>
public class DockLayoutTests
{
    private static MainWindow Show(MainWindowViewModel vm, int width = 1100, int height = 720)
    {
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Ui.Drain();
        return window;
    }

    private static IDock? DockOf(IDockable tool) => tool.Owner as IDock;

    /// <summary>Every dock id of the main tree, depth first (the layout's shape).</summary>
    private static List<string> Shape(IDock dock)
    {
        var ids = new List<string>();
        void Walk(IDock d)
        {
            foreach (var child in d.VisibleDockables ?? [])
                if (child is IDock sub)
                {
                    ids.Add(sub.Id);
                    Walk(sub);
                }
        }
        Walk(dock);
        return ids;
    }

    // ------------------------------------------------------------------ the default layout

    [AvaloniaFact]
    public async Task DefaultLayout_OutputInTheMiddle_MapAtTheRight_StripsOnlyWithContent()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);

        // The profile has a map: it is docked at the right of the output column; nothing else is open.
        Assert.True(vm.IsMapperVisible);
        Assert.Equal(DockIds.Right, DockOf(layout.Map)!.Id);
        Assert.Equal(Alignment.Right, ((IToolDock)DockOf(layout.Map)!).Alignment);
        Assert.Equal(DockIds.Documents, DockOf(layout.Output)!.Id);
        Assert.Equal([DockIds.Main, DockIds.Center, DockIds.Documents, DockIds.Right], Shape(layout.Root));
        Assert.False(layout.IsOpen(layout.StatusStrip));
        Assert.False(layout.IsOpen(layout.ButtonBar));
        Assert.False(layout.IsOpen(layout.Debugger));
        Assert.Empty(layout.Windows);

        var view = window.ActiveView!;
        Assert.NotNull(view.Document);
        var map = window.MapPanel!;
        var output = view.Document!;
        Assert.True(map.TranslatePoint(default, view)!.Value.X > output.TranslatePoint(default, view)!.Value.X + output.Bounds.Width / 2);
        Assert.True(output.Bounds.Width > map.Bounds.Width, $"output {output.Bounds.Width}, map {map.Bounds.Width}");
        Assert.True(view.CommandInput.IsEffectivelyVisible);

        // Gauges and buttons bring the strips: the status strip under the output, the button bar above it.
        vm.Input.Submit("#GAUGE hp HP 50 100;#BUTTON 1 {Look} {look}");
        await Ui.WaitUntil(() => vm.StatusStrip.HasContent && vm.HasButtons, what: "gauge and button");
        Ui.Drain();
        Assert.Equal(DockIds.StatusStrip, DockOf(layout.StatusStrip)!.Id);
        Assert.Equal(DockIds.ButtonBar, DockOf(layout.ButtonBar)!.Id);
        var center = Assert.IsAssignableFrom<IProportionalDock>(DockOf(layout.Output)!.Owner);
        var order = center.VisibleDockables!.OfType<IDock>().Select(d => d.Id).ToList();
        Assert.Equal([DockIds.ButtonBar, DockIds.Documents, DockIds.StatusStrip], order);
        var strip = Assert.IsType<StatusStripView>(view.ToolView(layout.StatusStrip));
        var buttons = Assert.IsType<ButtonBarView>(view.ToolView(layout.ButtonBar));
        Assert.InRange(strip.Bounds.Height, 20, 130);
        Assert.InRange(buttons.Bounds.Height, 20, 170);
        Assert.True(buttons.TranslatePoint(default, view)!.Value.Y < output.TranslatePoint(default, view)!.Value.Y);
        Assert.True(strip.TranslatePoint(default, view)!.Value.Y > output.TranslatePoint(default, view)!.Value.Y);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "dock-default.png");

        // The document tabs stay hidden while the output is the only document.
        var tabs = window.GetVisualDescendants().OfType<DocumentTabStrip>().Single();
        Assert.False(tabs.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void WelcomeTab_HasJustTheOutput()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var layout = vm.Active.Layout;
        Assert.False(vm.IsMapperVisible);
        Assert.Equal([DockIds.Main, DockIds.Center, DockIds.Documents], Shape(layout.Root));
        Assert.All(layout.Tools, t => Assert.False(layout.IsOpen(t)));
        vm.Dispose();
    }

    // ------------------------------------------------------------------ floating and docking

    [AvaloniaFact]
    public async Task FloatingTheMap_OpensAnOwnedTitledWindow_AndDockingPutsItBack()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);
        var panel = window.MapPanel!;

        vm.FloatMapperCommand.Execute(null); // View › Mapper Window
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.Map));
        Assert.True(vm.IsMapperVisible);
        Assert.Null(layout.Root.VisibleDockables!.OfType<IDock>().SelectMany(Shape).FirstOrDefault(id => id == DockIds.Right)); // the dock went
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        Assert.True(host.IsVisible);
        // Not an owned window (an owned one is always in front of the main window, as if pinned): it belongs to it.
        Assert.Null(host.Owner);
        Assert.Same(window, host.MainOwner);
        Assert.Equal($"Map — {h.Profile.Name}", host.Title);
        Assert.Contains(host, ToolHostWindow.Of(window));
        var floatingPanel = window.ActiveView!.MapPanel!; // the map's view is now in the window
        Assert.Same(host, TopLevel.GetTopLevel(floatingPanel));
        Assert.Same(vm.Mapper, floatingPanel.DataContext);
        Assert.True(floatingPanel.Bounds.Width > 300);
        using (var frame = host.CaptureRenderedFrame()) TestShots.Save(frame!, "dock-floating-map.png");

        // Floating it again only brings the window to the front.
        layout.Float(layout.Map);
        Assert.Single(layout.Windows);

        // Dock (the tool's ▾ menu, View › Float Panel) puts it back where it was.
        vm.ToggleFloatPanelCommand.Execute(ToolIds.Map);
        Ui.Drain();
        Assert.False(layout.IsFloating(layout.Map));
        Assert.Equal(DockIds.Right, DockOf(layout.Map)!.Id);
        Assert.False(host.IsVisible);
        Assert.Empty(layout.Windows);
        Assert.Same(window, TopLevel.GetTopLevel(window.ActiveView.MapPanel!));
        window.Close();
    }

    [AvaloniaFact]
    public async Task ToolHeaderMenu_HasFloatAndDock_BoundToTheSessionLayout()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);
        var chrome = window.GetVisualDescendants().OfType<ToolChromeControl>().First(c => c.DataContext == DockOf(layout.Map));
        var menu = Assert.IsType<MenuFlyout>(chrome.ToolFlyout);
        var items = menu.Items.OfType<Avalonia.Controls.MenuItem>().ToList();
        Assert.Equal(["Float", "Dock", "Dock At", "Auto Hide", "Transparency", "Close"], items.Select(i => (string)i.Header!));
        Assert.Same(layout.Factory.FloatToolCommand, layout.Factory.FloatToolCommand);

        layout.Factory.FloatToolCommand!.Execute(layout.Map);
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.Map));
        layout.Factory.DockToolCommand!.Execute(layout.Map);
        Ui.Drain();
        Assert.False(layout.IsFloating(layout.Map));
        window.Close();
    }

    [AvaloniaFact]
    public async Task AWin_CreatesADockedTool_AndClosingItsToolClosesTheWindow()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        vm.Input.Submit("#WIN Chat {[Gossip] hello}");
        Ui.Drain();
        var named = vm.FindNamedWindow("chat")!;
        var tool = layout.WindowTool(named)!;
        Assert.Equal("window:chat", tool.Id);
        Assert.Equal("Chat", tool.Title);
        Assert.True(layout.IsOpen(tool));
        Assert.False(layout.IsFloating(tool));
        Assert.Equal(DockIds.Bottom, DockOf(tool)!.Id);
        Assert.Equal(Alignment.Bottom, ((IToolDock)DockOf(tool)!).Alignment);

        // %autohide hides the tool and shows it again in its place.
        vm.Input.Submit("#VAR was %autohide(chat, 0)");
        Ui.Drain();
        Assert.True(layout.IsHidden(tool));
        Assert.False(layout.IsOpen(tool));
        vm.Input.Submit("#VAR was %autohide(chat, 1)");
        Ui.Drain();
        Assert.True(layout.IsOpen(tool));
        Assert.Equal(DockIds.Bottom, DockOf(tool)!.Id);

        // The tool's × (Dock's close) closes the named window; a later #WIN makes a new one, docked again.
        layout.Factory.CloseDockable(tool);
        Ui.Drain();
        Assert.Null(vm.FindNamedWindow("chat"));
        Assert.False(layout.IsOpen(tool));
        vm.Input.Submit("#WIN chat {again}");
        Ui.Drain();
        Assert.True(layout.IsOpen(layout.WindowTool(vm.FindNamedWindow("chat")!)!));
    }

    // ------------------------------------------------------------------ saving and restoring

    [AvaloniaFact]
    public async Task AFloatingCaptureWindow_IsSavedAndRestored_AfterReconnecting()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var store = Assert.IsType<MemoryLayoutStore>(vm.Layouts);
        var profile = vm.Library.Add(new Profile { Name = "Saved", Host = "saved.invalid", Port = 4000 });
        var window = Show(vm);
        var tab = await h.ConnectAsync(profile);
        tab.Input.Submit("#WIN tells {Bob tells you: psst};#WIN chat {[Gossip] hi}");
        Ui.Drain();
        var tells = tab.Layout.WindowTool(tab.FindNamedWindow("tells")!)!;
        tab.Layout.Float(tells);
        Ui.Drain();
        var floating = tab.Layout.WindowOf(tells)!;
        var host = Assert.IsType<ToolHostWindow>(floating.Host);
        Assert.Equal("tells — Saved", host.Title);
        host.Position = new PixelPoint(140, 160);
        host.Width = 480;
        host.Height = 300;
        Ui.Drain();
        tab.IsMapperVisible = true;
        Ui.Drain();

        // Closing the tab saves the layout (the floating window closes with the tab).
        vm.CloseSessionCommand.Execute(tab);
        Ui.Drain();
        Assert.False(host.IsVisible);
        var saved = LayoutSerializer.Deserialize(store.Saved["Saved"])!;
        var savedWindow = Assert.Single(saved.Windows);
        Assert.Equal("window:tells", Assert.Single(savedWindow.Root!.Items!).Id);
        Assert.Equal(140, savedWindow.Bounds.X);
        Assert.Equal(160, savedWindow.Bounds.Y);
        Assert.Equal(480, savedWindow.Bounds.Width);
        Assert.Equal(300, savedWindow.Bounds.Height);

        // Connecting again restores it: the windows exist (empty) where they were, the map is open again.
        var again = await h.ConnectAsync(profile);
        Ui.Drain();
        var restored = again.Layout.WindowTool(again.FindNamedWindow("tells")!)!;
        Assert.True(again.Layout.IsFloating(restored));
        Assert.True(again.Layout.IsOpen(again.Layout.WindowTool(again.FindNamedWindow("chat")!)!));
        Assert.True(again.IsMapperVisible);
        var restoredHost = Assert.IsType<ToolHostWindow>(again.Layout.WindowOf(restored)!.Host);
        Assert.True(restoredHost.IsVisible);
        Assert.Equal(new PixelPoint(140, 160), restoredHost.Position);
        Assert.Equal(480, restoredHost.Width);
        Assert.Equal(300, restoredHost.Height);
        Assert.Equal("tells — Saved", restoredHost.Title);
        Assert.Same(window, restoredHost.MainOwner);

        // Text goes to the restored window.
        again.Input.Submit("#WIN tells {Carol tells you: hi}");
        Ui.Drain();
        Assert.Equal("Carol tells you: hi", restored.Window.Output[restored.Window.Output.EndIndex - 1].Text);
        window.Close();
    }

    [AvaloniaFact]
    public async Task ClosingTheMainWindow_SavesTheLayout_AndClosesTheFloatingWindows()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var store = Assert.IsType<MemoryLayoutStore>(vm.Layouts);
        var profile = vm.Library.Add(new Profile { Name = "Quitter", Host = "quit.invalid", Port = 4000 });
        var window = Show(vm);
        var tab = await h.ConnectAsync(profile);
        tab.Layout.Float(tab.Layout.Map);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(tab.Layout.WindowOf(tab.Layout.Map)!.Host);
        window.Close();
        Ui.Drain();
        Assert.False(host.IsVisible);
        var saved = LayoutSerializer.Deserialize(store.Saved["Quitter"])!;
        Assert.Equal(ToolIds.Map, Assert.Single(saved.Windows).Root!.Items![0].Id); // saved before the windows closed
    }

    [AvaloniaFact]
    public void LayoutState_RoundTrips_PinnedAndActiveTools_AndIgnoresBadFiles()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var tab = vm.Active;
        tab.WindowText("chat", null);
        tab.WindowText("tells", null);
        var layout = tab.Layout;
        var chat = layout.WindowTool(tab.FindNamedWindow("chat")!)!;
        var tells = layout.WindowTool(tab.FindNamedWindow("tells")!)!;
        layout.Show(layout.Map);
        layout.Activate(tells);
        layout.Factory.PinDockable(layout.Map); // Auto Hide
        var json = LayoutSerializer.Serialize(layout.Capture());

        var other = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        other.Active.Layout.Restore(LayoutSerializer.Deserialize(json), mapOpen: false);
        var restored = other.Active.Layout;
        var restoredTells = restored.WindowTool(other.Active.FindNamedWindow("tells")!)!;
        Assert.Same(restoredTells, DockOf(restoredTells)!.ActiveDockable);
        Assert.True(restored.IsOpen(restored.Map));
        Assert.True(restored.Factory.IsDockablePinned(restored.Map));
        Assert.Equal(json, LayoutSerializer.Serialize(restored.Capture()));

        Assert.Null(LayoutSerializer.Deserialize("not json"));
        Assert.Null(LayoutSerializer.Deserialize("""{ "version": 99 }"""));
        // A layout without the output document is not used: the default one is.
        restored.Restore(new LayoutState { Root = new LayoutNode { Items = [new LayoutItem { Id = ToolIds.Map }] } }, mapOpen: true);
        Assert.Equal([DockIds.Main, DockIds.Center, DockIds.Documents, DockIds.Right], Shape(restored.Root));
        vm.Dispose();
        other.Dispose();
    }

    // ------------------------------------------------------------------ Reset Layout, per-tab layouts, the View menu

    [AvaloniaFact]
    public async Task ResetLayout_PutsTheOpenToolsBackAtTheirHomes()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);
        vm.Input.Submit("#WIN chat {hello};#WIN tells {psst}");
        Ui.Drain();
        var chat = layout.WindowTool(vm.FindNamedWindow("chat")!)!;
        layout.Float(chat);
        layout.Float(layout.Map);
        vm.ShowDebuggerCommand.Execute(null);
        Ui.Drain();
        Assert.Equal(3, layout.Windows.Count);

        vm.ResetLayoutCommand.Execute(null); // View › Reset Layout
        Ui.Drain();
        Assert.Equal(DockIds.Right, DockOf(layout.Map)!.Id);
        Assert.Equal(DockIds.Bottom, DockOf(chat)!.Id);
        Assert.Same(DockOf(chat), DockOf(layout.WindowTool(vm.FindNamedWindow("tells")!)!));
        Assert.True(layout.IsFloating(layout.Debugger)); // the debugger's home is its own window
        Assert.Single(layout.Windows);
        Assert.Single(ToolHostWindow.Of(window), w => w.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task EachTab_KeepsItsOwnLayout_AndItsFloatingWindowsShowOnlyWithIt()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two");
        one.Layout.Float(one.Layout.Map);
        two.IsMapperVisible = true;
        Ui.Drain();
        Assert.Same(two, vm.Active);
        var oneMap = Assert.IsType<ToolHostWindow>(one.Layout.WindowOf(one.Layout.Map)!.Host);
        Assert.False(oneMap.IsVisible); // tab one is not the active tab
        Assert.False(two.Layout.IsFloating(two.Layout.Map));
        Assert.Equal("Map — One", oneMap.Title);

        vm.Activate(one);
        Ui.Drain();
        Assert.True(oneMap.IsVisible);
        Assert.True(vm.IsMapperVisible);
        vm.Activate(two);
        Ui.Drain();
        Assert.False(oneMap.IsVisible);
        Assert.NotSame(one.Layout.Root, two.Layout.Root);
        Assert.NotSame(window.SessionViews.First().Dock, window.SessionViews.Last().Dock);

        // View › Mapper acts on the active tab only.
        vm.ToggleMapperPanelCommand.Execute(null);
        Assert.False(two.IsMapperVisible);
        Assert.True(one.IsMapperVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task LayoutMenuPanels_CloseAndReopenTools()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var vm = h.ViewModel;
        var layout = vm.Active.Layout;
        var window = Show(vm);
        var menu = NativeMenu.GetMenu(window)!;
        var layoutMenu = menu.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Layout").Menu!;
        var panels = layoutMenu.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Panels").Menu!;
        NativeMenuItem Panel(string header) => panels.Items.OfType<NativeMenuItem>().Single(i => i.Header == header);
        Assert.True(Panel("Map").IsChecked);
        Assert.False(Panel("Script Debugger").IsChecked);

        // Closing the map (its ×, or the menu) and opening it again: docked where it was.
        Panel("Map").Command!.Execute(Panel("Map").CommandParameter);
        Ui.Drain();
        Assert.False(vm.IsMapperVisible);
        Assert.False(Panel("Map").IsChecked);
        Panel("Map").Command!.Execute(Panel("Map").CommandParameter);
        Ui.Drain();
        Assert.Equal(DockIds.Right, DockOf(layout.Map)!.Id);

        // A tool closed while floating opens floating again, where it was.
        layout.Float(layout.Map);
        Ui.Drain();
        var host = (ToolHostWindow)layout.WindowOf(layout.Map)!.Host!;
        host.Position = new PixelPoint(300, 200);
        Ui.Drain();
        host.Close(); // the window's close button
        Ui.Drain();
        Assert.False(vm.IsMapperVisible);
        Panel("Map").Command!.Execute(Panel("Map").CommandParameter);
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.Map));
        Assert.Equal(new PixelPoint(300, 200), ((Window)layout.WindowOf(layout.Map)!.Host!).Position);

        // The status bar: closed, it stays closed when gauges come; opened, it shows them.
        vm.Input.Submit("#GAUGE hp HP 50 100");
        await Ui.WaitUntil(() => vm.StatusStrip.HasContent, what: "gauge");
        Assert.True(layout.IsOpen(layout.StatusStrip));
        Panel("Status Bar").Command!.Execute(Panel("Status Bar").CommandParameter);
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.StatusStrip));
        Assert.False(Panel("Status Bar").IsChecked);
        vm.Input.Submit("#GAUGE mana Mana 20 100");
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.StatusStrip));
        Panel("Status Bar").Command!.Execute(Panel("Status Bar").CommandParameter);
        Ui.Drain();
        Assert.True(layout.IsOpen(layout.StatusStrip));

        // Named windows are listed too.
        vm.Input.Submit("#WIN chat {hi}");
        Ui.Drain();
        Assert.True(Panel("chat").IsChecked);
        Panel("chat").Command!.Execute(Panel("chat").CommandParameter);
        Ui.Drain();
        Assert.Null(vm.FindNamedWindow("chat"));
        Assert.DoesNotContain(panels.Items.OfType<NativeMenuItem>(), i => i.Header == "chat");
        window.Close();
    }

    [AvaloniaFact]
    public async Task DockTools_BindWithoutErrors_InBothThemes()
    {
        var sink = new CapturingLogSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        var app = Avalonia.Application.Current!;
        var variant = app.RequestedThemeVariant;
        try
        {
            foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Dark, Avalonia.Styling.ThemeVariant.Light })
            {
                app.RequestedThemeVariant = theme;
                await using var h = await LoopbackHarness.StartAsync(withMap: true);
                var vm = h.ViewModel;
                var layout = vm.Active.Layout;
                var window = Show(vm);
                vm.Input.Submit("#WIN chat {hello};#GAUGE hp HP 50 100;#BUTTON 1 {Look} {look}");
                Ui.Drain();
                vm.ShowDebuggerCommand.Execute(null);
                layout.Float(layout.WindowTool(vm.FindNamedWindow("chat")!)!);
                layout.Float(layout.Map);
                Ui.Drain();
                using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, $"dock-{theme}.png");
                foreach (var host in layout.Windows.Select(w => w.Host).OfType<ToolHostWindow>())
                    using (var frame = host.CaptureRenderedFrame()) TestShots.Save(frame!, $"dock-{theme}-{(host.Title ?? "window").Split(' ')[0]}.png");
                layout.Factory.PinDockable(layout.WindowTool(vm.FindNamedWindow("chat")!)!);
                layout.DockAll();
                Ui.Drain();
                layout.Factory.PinDockable(layout.WindowTool(vm.FindNamedWindow("chat")!)!);
                Ui.Drain();
                vm.ResetLayoutCommand.Execute(null);
                Ui.Drain();
                window.Close();
                Ui.Drain();
            }
        }
        finally
        {
            Logger.Sink = previous;
            app.RequestedThemeVariant = variant;
        }
        Assert.True(sink.Errors.Count == 0, string.Join("\n", sink.Errors.Distinct()));
    }

    private sealed class CapturingLogSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Log(level, area, source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (IsEnabled(level, area))
                lock (Errors) Errors.Add($"[{area}] {string.Join(", ", propertyValues)} on {source}");
        }
    }
}
