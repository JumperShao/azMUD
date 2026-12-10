using AzMud.App.Controls;
using AzMud.App.Output;
using AzMud.App.Tests.Support;
using AzMud.Client.Mxp;
using AzMud.Core.Model;
using MenuSetting = AzMud.Core.Model.MenuItem;
using MenuItem = Avalonia.Controls.MenuItem;
using AzMud.Core.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input.Platform;
using Avalonia.Headless.XUnit;
using Avalonia.Media;

namespace AzMud.App.Tests;

/// <summary>
/// The output's right-click menu: cMUD's #MENU items (with %selword, sub-menus and separators) and MXP &lt;send&gt; link
/// menus with their hints; a prompt link puts its command on the command line.
/// </summary>
public class OutputMenuTests
{
    private static readonly string BreadLink =
        MxpLink.ForSend(["buy bread", "examine bread", "steal bread"], ["buy", "examine", "steal"]).Format();

    [AvaloniaFact]
    public async Task Menu_items_run_with_the_right_clicked_word()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Menus");
        s.Input.Submit("#MENU kill {kill %selword};#MENU - {};#MENU {Look at @target} {look @target};#VAR target Zugg");
        Ui.Drain();
        s.LastClick = new OutputClick("You see a goblin here.", "goblin", 11);
        var menu = s.MenuFor(s.LastClick);
        Assert.False(menu.ReplaceStandard);
        Assert.Equal(["kill", "-", "Look at Zugg"], OwnCaptions(menu)); // captions expanded
        Assert.Equal("Create Trigger from This Line…", menu.Entries[^1].Caption); // cMUD's make trigger, after them
        menu.Entries[0].Run!();
        await h.WaitSent(s, "kill goblin\r\n");
        Assert.Equal("kill", s.MenuCaption); // %caption while it runs
    }

    [AvaloniaFact]
    public async Task Sub_menu_classes_nest_and_are_not_repeated_at_the_top()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Sub");
        var root = s.Session!.Profile.Root;
        var spells = root.Add(new ClassFolder { Name = "Spells" });
        spells.Add(new MenuSetting { Name = "heal", Caption = "Heal", Script = "cast heal %selword" });
        spells.Add(new MenuSetting { Name = "bless", Caption = "Bless", Script = "cast bless" });
        root.Add(new MenuSetting { Name = "cast", Caption = "Cast", SubMenuClass = "Spells" });
        root.Add(new MenuSetting { Name = "off", Caption = "Off", Script = "x", Enabled = false });
        s.Session.NotifySettingsChanged(null);
        Ui.Drain();
        s.LastClick = new OutputClick("Bob is here.", "Bob", 1);
        var entries = OwnEntries(s.MenuFor(s.LastClick));
        var cast = Assert.Single(entries);
        Assert.Equal("Cast", cast.Caption);
        Assert.Equal(["Heal", "Bless"], cast.Children!.Select(c => c.Caption));
        cast.Children![0].Run!();
        await h.WaitSent(s, "cast heal Bob\r\n");
    }

    /// <summary>The quick-create entries (Create Trigger from…) the session adds after the menu's own.</summary>
    private static bool IsQuickCreate(OutputMenuEntry e) => e.Caption.StartsWith("Create ", StringComparison.Ordinal);

    /// <summary>The entries without the quick-create entries and the separator before them.</summary>
    private static List<OutputMenuEntry> OwnEntries(OutputMenuContent menu)
    {
        var entries = menu.Entries.Where(e => !IsQuickCreate(e)).ToList();
        while (entries.Count > 0 && entries[^1].IsSeparator) entries.RemoveAt(entries.Count - 1);
        return entries;
    }

    private static List<string> OwnCaptions(OutputMenuContent menu) => OwnEntries(menu).Select(e => e.Caption).ToList();

    [AvaloniaFact]
    public async Task An_mxp_send_link_menu_replaces_the_standard_menu()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Shop");
        var menu = s.MenuFor(new OutputClick("There is some bread here.", "bread", 15, BreadLink));
        Assert.True(menu.ReplaceStandard);
        Assert.Equal(["buy", "examine", "steal"], menu.Entries.Select(e => e.Caption));
        Assert.Equal("steal bread", menu.Entries[2].ToolTip);
        menu.Entries[2].Run!();
        await h.WaitSent(s, "steal bread\r\n");
        Assert.Equal("steal", s.MenuCaption);

        // A left click sends the first command.
        s.OpenLinkCommand.Execute(BreadLink);
        await h.WaitSent(s, "buy bread\r\n");

        // A web link offers Open and Copy above the #MENU items.
        var web = s.MenuFor(new OutputClick("see www.aardwolf.com", "www", 5, "http://www.aardwolf.com"));
        Assert.Equal(["Open Link", "Copy Link Address"], OwnCaptions(web));
        web.Entries[0].Run!();
        Assert.Equal(new Uri("http://www.aardwolf.com"), h.Windows.OpenedUris.Last());
    }

    [AvaloniaFact]
    public async Task A_prompt_link_puts_its_command_on_the_command_line()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Prompt");
        var link = MxpLink.ForSend(["tell Zugg "], ["Send Zugg a tell"], prompt: true).Format();
        h.Transport(s).ClearWritten();
        s.OpenLinkCommand.Execute(link);
        Ui.Drain();
        Assert.Equal("tell Zugg ", s.Input.Text);
        await Task.Delay(50);
        Assert.DoesNotContain("tell Zugg", h.Sent(s));
    }

    [AvaloniaFact]
    public void The_context_menu_shows_the_owner_s_entries()
    {
        var buffer = new OutputBuffer();
        var line = new StyledLine("There is some ");
        line.Append("bread", TextStyle.Default with { Link = BreadLink });
        buffer.Append(line);
        var provider = new Provider();
        var view = new MudOutputView { Buffer = buffer, FontFamily = FontFamily.Default, FontSize = 13, MenuProvider = provider };
        var window = new Window { Content = view, Width = 500, Height = 200 };
        window.Show();
        Ui.Drain();

        provider.Content = new OutputMenuContent([new OutputMenuEntry("kill"), new OutputMenuEntry("-"), new OutputMenuEntry("Spells", Children: [new OutputMenuEntry("heal")])]);
        var at = new Avalonia.Point(40, window.Bounds.Height - view.Main.Padding.Bottom - view.Main.RowHeight / 2);
        void RightClick()
        {
            window.MouseDown(at, Avalonia.Input.MouseButton.Right);
            window.MouseUp(at, Avalonia.Input.MouseButton.Right);
            Ui.Drain();
        }
        RightClick();
        Assert.True(view.ContextMenu!.IsOpen);
        var owner = view.OwnerMenuItems;
        Assert.Equal(3, owner.Count);
        Assert.Equal("kill", ((MenuItem)owner[0]).Header);
        Assert.IsType<Separator>(owner[1]);
        Assert.Equal("heal", ((MenuItem)((MenuItem)owner[2]).Items[0]!).Header);
        Assert.Contains(view.ContextMenu.Items.OfType<MenuItem>(), m => (string?)m.Header == "Copy with Timestamps" && m.IsVisible);
        view.ContextMenu.Close();
        Ui.Drain();

        // An MXP link's menu replaces the standard items.
        provider.Content = new OutputMenuContent([new OutputMenuEntry("buy"), new OutputMenuEntry("steal")], ReplaceStandard: true);
        RightClick();
        Assert.Equal(2, view.OwnerMenuItems.Count);
        Assert.DoesNotContain(view.ContextMenu.Items.OfType<MenuItem>(), m => (string?)m.Header == "Copy" && m.IsVisible);
        view.ContextMenu.Close();
        window.Close();
    }

    private sealed class Provider : IOutputMenuProvider
    {
        public OutputMenuContent Content { get; set; } = OutputMenuContent.None;
        public OutputMenuContent MenuFor(OutputClick? click) => Content;
    }

    [AvaloniaFact]
    public async Task A_finished_selection_is_copied_when_auto_copy_is_on()
    {
        var buffer = new OutputBuffer(100);
        buffer.Append(new StyledLine("You see a loaf of bread here."));
        var view = new MudOutputView { Buffer = buffer, FontFamily = FontFamily.Default, FontSize = 13 };
        var window = new Window { Content = view, Width = 500, Height = 200 };
        window.Show();
        Ui.Drain();
        var y = window.Bounds.Height - view.Main.Padding.Bottom - view.Main.RowHeight / 2;
        async Task<string?> Drag()
        {
            await window.Clipboard!.SetTextAsync("before");
            window.MouseDown(new Avalonia.Point(view.Main.Padding.Left + 1, y), Avalonia.Input.MouseButton.Left);
            window.MouseMove(new Avalonia.Point(120, y));
            window.MouseUp(new Avalonia.Point(120, y), Avalonia.Input.MouseButton.Left);
            Ui.Drain();
            Assert.True(view.HasSelection);
            return await window.Clipboard!.TryGetTextAsync();
        }

        Assert.Equal("before", await Drag()); // off: the clipboard is left alone
        view.AutoCopySelection = true;
        await Drag();
        string? copied = null;
        await Ui.WaitUntil(() =>
        {
            copied = window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult();
            return copied != "before";
        });
        Assert.StartsWith("You", copied); // (a second press this soon is a double click: the word)
        Assert.Equal(view.SelectedText, copied);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Scrolling_back_into_the_split_keeps_the_screen_where_it_was()
    {
        var buffer = new OutputBuffer(1000);
        for (var i = 0; i < 300; i++) buffer.Append(new StyledLine($"line {i}"));
        var view = new MudOutputView { Buffer = buffer, FontFamily = FontFamily.Default, FontSize = 13, SplitScrollback = true };
        var window = new Window { Content = view, Width = 600, Height = 400 };
        window.Show();
        await Ui.WaitUntil(() => view.Main.Bounds.Height > 100 && view.Main.GetVisibleLines().Count > 5, what: "the output laid out");
        var before = view.Main.GetVisibleLines().Select(l => l.Text).ToList();
        Assert.Equal("line 299", before[^1]);

        view.ScrollLines(3); // the first wheel step
        await Ui.WaitUntil(() => view.Live.IsVisible && view.Live.Bounds.Height > 0 && view.Live.GetVisibleLines().Count > 0, what: "the split laid out");
        Ui.Drain();
        Assert.True(view.Live.IsVisible); // split
        var top = view.Main.GetVisibleLines().Select(l => l.Text).ToList();
        var live = view.Live.GetVisibleLines().Select(l => l.Text).ToList();
        Assert.Equal("line 299", live[^1]); // the live pane: the newest output
        // The upper pane shows what was on screen, three rows further back, not the bottom of the buffer again.
        var shift = before.IndexOf(top[^1]);
        Assert.True(shift >= 0 && shift < before.Count - live.Count, $"upper pane ends at {top[^1]}, live pane starts at {live[0]}");
        static int N(string line) => int.Parse(line["line ".Length..], System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(N(top[0]), N(before[0]) - 4, N(before[0]) - 2); // three rows back (a part-shown row either way)

        view.ScrollLines(-3); // back down the same three rows: the screen it started from, so the split closes
        await Ui.WaitUntil(() => !view.Live.IsVisible, what: "the split closed");
        Ui.Drain();
        Assert.False(view.Main.IsScrolledBack);
        Assert.False(view.Live.IsVisible);
        // Following the end again (after the next layout pass).
        await Ui.WaitUntil(() => view.Main.GetVisibleLines() is { Count: > 0 } shown && shown[^1].Text == "line 299", what: "the view at the end");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Middle_click_toggles_the_split_between_scrollback_and_following()
    {
        var buffer = new OutputBuffer(1000);
        for (var i = 0; i < 300; i++) buffer.Append(new StyledLine($"line {i}"));
        var view = new MudOutputView { Buffer = buffer, FontFamily = FontFamily.Default, FontSize = 13, SplitScrollback = true };
        var window = new Window { Content = view, Width = 600, Height = 400 };
        window.Show();
        await Ui.WaitUntil(() => view.Main.Bounds.Height > 100 && view.Main.GetVisibleLines().Count > 5, what: "the output laid out");

        Assert.False(view.Main.IsScrolledBack);
        Assert.False(view.Live.IsVisible); // normal: no split

        // Middle click over the output enters the split (scrollback above, live pane below).
        var at = new Avalonia.Point(view.Main.Padding.Left + 20, 30);
        window.MouseDown(at, Avalonia.Input.MouseButton.Middle);
        window.MouseUp(at, Avalonia.Input.MouseButton.Middle);
        await Ui.WaitUntil(() => view.Live.IsVisible && view.Live.Bounds.Height > 0, what: "the split opened");
        Ui.Drain();
        Assert.True(view.Main.IsScrolledBack);
        Assert.True(view.Live.IsVisible);

        // A second middle click returns to following the newest output; the split closes.
        window.MouseDown(at, Avalonia.Input.MouseButton.Middle);
        window.MouseUp(at, Avalonia.Input.MouseButton.Middle);
        await Ui.WaitUntil(() => !view.Live.IsVisible, what: "the split closed");
        Ui.Drain();
        Assert.False(view.Main.IsScrolledBack);
        Assert.False(view.Live.IsVisible);
        await Ui.WaitUntil(() => view.Main.GetVisibleLines() is { Count: > 0 } shown && shown[^1].Text == "line 299", what: "following the end again");
        window.Close();
    }
}
