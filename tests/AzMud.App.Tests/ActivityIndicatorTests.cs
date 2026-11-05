using AzMud.App.Tests.Support;
using AzMud.App.Views;
using Avalonia.Headless;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's tab icons (new text, disconnected, reconnected, connecting) and "Update main icon with status"
/// (<c>Activity</c>): the Dock badge and the window icon's state.
/// </summary>
public class ActivityIndicatorTests
{
    private sealed class FakeDockHost : IDockBadgeHost
    {
        public List<string?> Labels { get; } = [];
        public void SetBadge(string? label) => Labels.Add(label);
    }

    [AvaloniaFact]
    public async Task Text_in_a_tab_not_shown_is_unread_until_the_tab_is_shown()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var one = await h.ConnectAsync("One");
        var two = await h.ConnectAsync("Two"); // shown: One is not
        Assert.True(two.IsShown);
        Assert.False(one.IsShown);

        h.ServerSend(two, "seen at once\r\n");
        h.ServerSend(one, "Bob tells you 'hi'\r\n");
        await Ui.WaitUntil(() => one.HasUnread, what: "One unread");
        Ui.Drain();
        Assert.False(two.HasUnread); // shown, and azMUD is in front
        Assert.Equal("New text", one.ActivityText);
        Assert.Equal(1, vm.UnreadSessions);
        Assert.Equal("1", vm.DockBadgeText);

        vm.Activate(one);
        Assert.False(one.HasUnread);
        Assert.Equal("", vm.DockBadgeText);

        // azMUD in the background: the shown tab's text is not seen either, until azMUD comes back.
        vm.IsAppInFront = () => false;
        h.ServerSend(one, "more text\r\n");
        await Ui.WaitUntil(() => one.HasUnread, what: "unread in the background");
        Assert.Equal(2, one.EffectiveIconState); // cMUD's green
        vm.IsAppInFront = () => true;
        vm.OnAppActivated();
        Assert.False(one.HasUnread);

        // Local lines (#ECHO, azMUD's messages) are not new text.
        vm.Activate(two);
        one.LocalLine("a note");
        Ui.Drain();
        Assert.False(one.HasUnread);

        // Activity off: no badge (the tab still shows it).
        h.ServerSend(one, "again\r\n");
        await Ui.WaitUntil(() => one.HasUnread, what: "unread again");
        vm.Prefs.Set("Activity", null, "0");
        Assert.Equal("", vm.DockBadgeText);
        Assert.Equal(1, one.EffectiveIconState);
    }

    [AvaloniaFact]
    public async Task Connecting_shows_the_bolt_and_a_lost_connection_is_red()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Slow");
        Assert.False(tab.IsConnecting);
        Assert.Equal("Connected", tab.ActivityText);
        Assert.Equal(1, tab.EffectiveIconState);

        h.Transport(tab).ServerClose();
        await Ui.WaitUntil(() => tab.IsConnectionLost, what: "the connection lost");
        Assert.Equal("Disconnected", tab.ActivityText);
        Assert.Equal(3, tab.EffectiveIconState); // cMUD's red
        tab.IconState = 4; // a script's %iconstate wins
        Assert.Equal(4, tab.EffectiveIconState);
        tab.IconState = 1;

        tab.ReconnectCommand.Execute(null);
        Assert.True(tab.IsConnecting); // until the connection is made
        Assert.Equal("Connecting…", tab.ActivityText);
        Assert.False(tab.IsConnectionLost);
        Assert.Equal(1, tab.EffectiveIconState);
        await Ui.WaitUntil(() => tab.IsConnected, what: "connected again");
        Ui.Drain();
        Assert.False(tab.IsConnecting);
    }

    [AvaloniaFact]
    public async Task The_tab_strip_shows_the_states_and_the_Dock_badge_counts_unread_sessions()
    {
        var previous = DockBadge.Host;
        var dock = new FakeDockHost();
        DockBadge.Host = dock;
        try
        {
            using var errors = new BindingErrors();
            await using var h = TransportHarness.Create();
            var vm = h.ViewModel;
            var window = new MainWindow { DataContext = vm, Width = 900, Height = 600 };
            window.Show();
            vm.IsAppInFront = () => true;
            var one = await h.ConnectAsync("One");
            var two = await h.ConnectAsync("Two");
            h.ServerSend(one, "news\r\n");
            await Ui.WaitUntil(() => one.HasUnread, what: "unread");
            Ui.Drain();
            Assert.Equal("1", DockBadge.Label);
            Assert.Equal("1", dock.Labels[^1]);

            var tabs = window.FindControl<ItemsControl>("SessionTabs")!;
            var buttons = tabs.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Where(b => b.Classes.Contains("sessionTab")).ToList();
            Assert.Equal(2, buttons.Count);
            Assert.Contains("unread", buttons[0].Classes);
            Assert.DoesNotContain("unread", buttons[1].Classes);
            var dot = buttons[0].GetVisualDescendants().OfType<Ellipse>().First(e => e.Classes.Contains("connection"));
            Assert.Contains("unread", dot.Classes);
            using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "tab-unread.png");

            vm.Activate(one);
            Ui.Drain();
            Assert.Equal("", DockBadge.Label);
            Assert.DoesNotContain("unread", buttons[0].Classes);
            window.Close();
            Assert.Empty(errors.Errors);
        }
        finally
        {
            DockBadge.Host = previous;
            DockBadge.Set("");
        }
    }
}
