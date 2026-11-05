using AzMud.App.Tests.Support;
using AzMud.App.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;

namespace AzMud.App.Tests;

/// <summary>
/// A floating Claude pane on macOS has one header row, as the package editor: its own header (the conversation, New
/// conversation, ⋯) is its window's title bar, between the traffic lights and the Stay on Top pin and ▾ (Views/ToolHeader);
/// docked again it is the pane's own row once more. The map keeps its menu bar and toolbar in the pane. Set
/// AZMUD_TEST_SHOTS=/dir to keep the renders.
/// </summary>
public class IntegratedToolHeaderTests
{
    private static async Task<(TransportHarness Harness, AzMud.App.ViewModels.SessionViewModel Tab, MainWindow Window)> StartAsync()
    {
        var harness = TransportHarness.Create();
        harness.ViewModel.Claude = new FakeClaudeRunner().Integration();
        var tab = await harness.ConnectAsync("Aardwolf", _ => { });
        var window = new MainWindow { DataContext = harness.ViewModel, Width = 1200, Height = 800 };
        window.Show();
        Ui.Drain();
        return (harness, tab, window);
    }

    private static ClaudeChatView Pane(Window window) =>
        window.GetVisualDescendants().OfType<ClaudeChatView>().Single(v => v.IsEffectivelyVisible);

    [AvaloniaFact]
    public async Task The_floating_Claude_panes_header_is_its_windows_title_bar_and_goes_back_when_docked()
    {
        if (!AzMud.App.Services.PlatformInfo.IsMacOS) return; // the system title bar elsewhere: nothing changes
        var (harness, tab, window) = await StartAsync();
        await using var _ = harness;
        tab.ShowClaudePane();
        Ui.Drain();

        // Docked: the pane's own row, under the tool's header.
        var pane = Pane(window);
        var header = pane.FindControl<Border>("HeaderBar")!;
        Assert.False(ToolHeader.IsLifted(header));
        Assert.Same(pane, header.FindAncestorOfType<ClaudeChatView>());

        tab.Layout.Float(tab.Layout.Claude);
        Ui.Drain();
        var host = Assert.IsType<ToolHostWindow>(tab.Layout.WindowOf(tab.Layout.Claude)!.Host);
        Ui.Drain();
        pane = Pane(host);
        header = pane.FindControl<Border>("HeaderBar")!;

        // Floating: the row is in the title bar (the tool header along the top), in place of the title, after the
        // traffic lights and before the pin; the pane starts with the conversation.
        var chrome = host.GetVisualDescendants().OfType<ToolChromeControl>().Single(c => c.Classes.Contains("windowTitleBar"));
        Assert.True(ToolHeader.IsLifted(header));
        Assert.Same(ToolHeader.SlotOf(chrome), header.Parent);
        Assert.Null(header.FindAncestorOfType<ClaudeChatView>());
        Assert.Same(pane.DataContext, header.DataContext);
        Assert.False(chrome.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Title").IsEffectivelyVisible);
        var top = header.TranslatePoint(default, host)!.Value;
        Assert.InRange(top.X, 80, 100);
        Assert.InRange(header.Bounds.Height, 18, 36);
        // Everything on one line with the traffic lights (centred about 18 points down): the row and the pin.
        Assert.InRange(top.Y + header.Bounds.Height / 2, 17, 19);
        var pin = host.GetVisualDescendants().OfType<StayOnTopButton>().Single();
        Assert.True(pin.IsEffectivelyVisible);
        Assert.InRange(pin.TranslatePoint(default, host)!.Value.Y + pin.Bounds.Height / 2, 17, 19);
        Assert.True(top.X + header.Bounds.Width <= pin.TranslatePoint(default, host)!.Value.X);
        Assert.InRange(pane.TranslatePoint(default, host)!.Value.Y, 35, 37);
        Assert.Equal(36, header.GetVisualAncestors().OfType<Border>().First(b => b.Name == "PART_Border").Bounds.Height);
        SaveIfRequested(host, "claude-floating.png");

        // Between its buttons the row is the title bar's grip: Dock's HostWindow drags the window from there (and
        // ToolHostWindow zooms it on a double-click), as the hit is no button.
        var conversations = pane.FindControl<Button>("ConversationsButton")!;
        var newChat = pane.FindControl<Button>("NewChatButton")!;
        var gapLeft = conversations.TranslatePoint(new Point(conversations.Bounds.Width, 0), host)!.Value.X;
        var gapRight = newChat.TranslatePoint(default, host)!.Value.X;
        Assert.True(gapRight - gapLeft > 20, $"no room between {gapLeft} and {gapRight}");
        var empty = new Point((gapLeft + gapRight) / 2, top.Y + header.Bounds.Height / 2);
        host.MouseMove(empty);
        Ui.Drain();
        var grip = header.GetVisualAncestors().OfType<Grid>().First(g => g.Name == "PART_Grip");
        Assert.True(grip.IsPointerOver);
        var hit = host.InputHitTest(empty) as Visual;
        Assert.NotNull(hit);
        Assert.Null(hit.FindAncestorOfType<Button>(includeSelf: true));

        // Its buttons work there: the conversations menu opens.
        var centre = conversations.TranslatePoint(new Point(conversations.Bounds.Width / 2, conversations.Bounds.Height / 2), host)!.Value;
        host.MouseDown(centre, MouseButton.Left);
        host.MouseUp(centre, MouseButton.Left);
        Ui.Drain();
        Assert.True(pane.ConversationsMenu.IsOpen);
        Assert.Contains(pane.ConversationsMenu.Items.OfType<MenuItem>(), i => (string?)i.Header == "New conversation");
        pane.ConversationsMenu.Hide();
        Ui.Drain();

        // Docked again: the row is the pane's again, where it was.
        tab.Layout.DockBack(tab.Layout.Claude);
        Ui.Drain();
        Ui.Drain();
        Assert.False(ToolHeader.IsLifted(header)); // the floating window's pane has its row back
        Assert.Same(pane, header.FindAncestorOfType<ClaudeChatView>());
        Assert.Equal(0, ((Panel)header.Parent!).Children.IndexOf(header));
        pane = Pane(window);
        header = pane.FindControl<Border>("HeaderBar")!;
        Assert.False(ToolHeader.IsLifted(header));
        Assert.Same(pane, header.FindAncestorOfType<ClaudeChatView>());
        Assert.True(header.IsEffectivelyVisible);
        Assert.Equal(0, ((Panel)header.Parent!).Children.IndexOf(header));
        SaveIfRequested(window, "claude-docked.png");

        // Floating once more: back in the title bar.
        tab.Layout.Float(tab.Layout.Claude);
        Ui.Drain();
        host = Assert.IsType<ToolHostWindow>(tab.Layout.WindowOf(tab.Layout.Claude)!.Host);
        Ui.Drain();
        header = Pane(host).FindControl<Border>("HeaderBar")!;
        Assert.True(ToolHeader.IsLifted(header));
        Assert.Same(host, TopLevel.GetTopLevel(header));
    }

    [AvaloniaFact]
    public async Task The_floating_map_keeps_its_toolbar_in_the_pane_and_its_menu_bar_where_the_platform_has_it()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: true);
        var window = new MainWindow { DataContext = h.ViewModel, Width = 1100, Height = 720 };
        window.Show();
        Ui.Drain();
        h.ViewModel.FloatMapperCommand.Execute(null);
        Ui.Drain();
        var layout = h.ViewModel.Active.Layout;
        var host = Assert.IsType<ToolHostWindow>(layout.WindowOf(layout.Map)!.Host);
        Ui.Drain();
        var chrome = host.GetVisualDescendants().OfType<ToolChromeControl>().Single();
        Assert.False(ToolHeader.SlotOf(chrome)!.IsVisible);
        var panel = host.GetVisualDescendants().OfType<MapPanel>().Single();
        Assert.Same(panel, panel.Menu.FindAncestorOfType<MapPanel>());
        // macOS: the menus are the menu bar's at the top of the screen (FloatingMapMenuTests); elsewhere the pane's row.
        Assert.Equal(!ToolHostWindow.MapMenuInMenuBar, panel.Menu.IsEffectivelyVisible);
        Assert.True(panel.FindControl<Border>("MainToolbar")!.IsEffectivelyVisible);
        if (AzMud.App.Services.PlatformInfo.IsMacOS)
            Assert.True(chrome.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Title").IsEffectivelyVisible);
        SaveIfRequested(host, "map-floating.png");
    }

    private static void SaveIfRequested(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("AZMUD_TEST_SHOTS") is not { Length: > 0 } dir) return;
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
    }
}
