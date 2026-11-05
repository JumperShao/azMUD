using AzMud.App.Docking;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's window features: Load Layout and Save Layout (named layouts per session and a default for all sessions),
/// #MAKEWINDOW's options on the dock system, a capture window's own command line and status bar, and the status
/// window's colours following the theme.
/// </summary>
public class WindowGapsTests
{
    private static MainWindow Show(MainWindowViewModel vm, int width = 1100, int height = 720)
    {
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        Ui.Drain();
        return window;
    }

    // ------------------------------------------------------------------ layouts

    [AvaloniaFact]
    public async Task A_layout_saved_under_a_name_loads_again_and_the_default_starts_new_sessions()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var store = Assert.IsType<MemoryLayoutStore>(vm.Layouts);
        var profile = vm.Library.Add(new Profile { Name = "Hunter", Host = "hunter.invalid", Port = 4000 });
        var window = Show(vm);
        var tab = await h.ConnectAsync(profile);
        tab.Input.Submit("#WIN tells {Bob tells you: psst}");
        Ui.Drain();
        var tells = tab.Layout.WindowTool(tab.FindNamedWindow("tells")!)!;
        tab.Layout.Float(tells);
        Ui.Drain();

        // Save Layout As… asks for the name.
        h.Windows.DialogAnswers.Enqueue("hunting");
        await tab.SaveLayoutAs();
        Assert.Equal(["hunting"], store.NamedLayouts(profile));
        tab.Layout.Reset();
        Ui.Drain();
        Assert.False(tab.Layout.IsFloating(tells));

        // Load Layout… lists the session's layouts and azMUD's built-in one.
        h.Windows.DialogAnswers.Enqueue(new[] { 0 });
        await tab.LoadLayout();
        Ui.Drain();
        Assert.Equal(("pick", "hunting|" + SessionViewModel.BuiltInLayoutCaption), (h.Windows.Dialogs[^1].Kind, h.Windows.Dialogs[^1].Details));
        Assert.True(tab.Layout.IsFloating(tab.Layout.WindowTool(tab.FindNamedWindow("tells")!)!));
        Assert.False(tab.LoadLayout("no such layout"));

        // Save Layout as Default: a session without a layout of its own starts with it.
        tab.SaveDefaultLayout();
        Assert.NotNull(store.DefaultJson);
        var other = vm.Library.Add(new Profile { Name = "Alt", Host = "alt.invalid", Port = 4000 });
        var second = await h.ConnectAsync(other);
        Ui.Drain();
        Assert.NotNull(second.FindNamedWindow("tells"));
        Assert.True(second.Layout.IsFloating(second.Layout.WindowTool(second.FindNamedWindow("tells")!)!));
        h.Windows.DialogAnswers.Enqueue(new[] { 0 });
        await second.LoadLayout();
        Assert.Equal(SessionViewModel.DefaultLayoutCaption + "|" + SessionViewModel.BuiltInLayoutCaption, h.Windows.Dialogs[^1].Details);
        Assert.True(second.LoadLayout(SessionViewModel.BuiltInLayoutCaption));
        Ui.Drain();
        Assert.False(second.Layout.IsFloating(second.Layout.WindowTool(second.FindNamedWindow("tells")!)!));
        window.Close();
    }

    [Fact]
    public void The_file_store_keeps_named_layouts_per_session_and_one_default()
    {
        var store = new FileLayoutStore();
        var profile = new Profile { Name = "Layout store test " + Guid.NewGuid().ToString("N")[..6] };
        var layout = new LayoutState { Root = new LayoutNode { Type = LayoutNode.DocumentsType, Id = DockIds.Documents } };
        store.SaveNamed(profile, "Evening: chat", layout);
        store.SaveNamed(profile, "combat", layout);
        Assert.Equal(["combat", "Evening: chat"], store.NamedLayouts(profile));
        Assert.Equal("Evening: chat", store.LoadNamed(profile, "evening: chat")?.Name);
        Assert.True(store.DeleteNamed(profile, "combat"));
        Assert.Equal(["Evening: chat"], store.NamedLayouts(profile));
        var hadDefault = store.LoadDefault();
        try
        {
            store.SaveDefault(layout);
            Assert.NotNull(store.LoadDefault());
            store.SaveDefault(null);
            Assert.Null(store.LoadDefault());
        }
        finally
        {
            store.SaveDefault(hadDefault);
            Directory.Delete(FileLayoutStore.NamedFolder(profile), recursive: true);
        }
    }

    // ------------------------------------------------------------------ #MAKEWINDOW

    [Fact]
    public void MakeWindow_options_parse_as_the_help_describes()
    {
        var o = MakeWindowOptions.Parse(new Dictionary<string, string>
        {
            ["scrolling"] = "no", ["left"] = "50%", ["top"] = "0", ["width"] = "40c", ["height"] = "30%", ["persistant"] = "", ["title"] = "\"My Tells\"",
        });
        Assert.Equal(false, o.Scrolling);
        Assert.True(o.FloatsWindow);
        Assert.True(o.Persistent);
        Assert.Equal("My Tells", o.Title);
        Assert.Equal(new WindowCoordinate(50, WindowUnit.Percent), o.Left);
        Assert.Equal(new WindowCoordinate(40, WindowUnit.Characters), o.Width);
        var b = o.Bounds(0, 0, 1000, 800, 8, 16);
        Assert.Equal((500d, 0d, 320d, 240d), (b.X, b.Y, b.Width, b.Height));
        var inside = MakeWindowOptions.Parse(new Dictionary<string, string> { ["internal"] = "", ["align"] = "left", ["left"] = "10" });
        Assert.True(inside.Internal);
        Assert.False(inside.FloatsWindow); // internal ignores the position
        Assert.Equal(WindowAlign.Right, inside.Align); // "Left is currently ignored and functions the same as Right"
        Assert.True(MakeWindowOptions.Parse(new Dictionary<string, string>()).IsEmpty);
    }

    [AvaloniaFact]
    public async Task MakeWindow_floats_docks_titles_and_keeps_persistant_places()
    {
        await using var h = TransportHarness.Create();
        var window = Show(h.ViewModel);
        var tab = await h.ConnectAsync("Windows");
        tab.Layout.ScreenArea = () => (0, 0, 1600, 1000, 1);

        // The help's example: the upper right of the screen.
        tab.Input.Submit("#MAKEWINDOW Tells open {scrolling=yes|left=50%|top=0|width=50%|height=30%|persistant}");
        Ui.Drain();
        var tells = tab.Layout.WindowTool(tab.FindNamedWindow("Tells")!)!;
        var floating = tab.Layout.WindowOf(tells)!;
        Assert.Equal((800d, 0d, 800d, 300d), (floating.X, floating.Y, floating.Width, floating.Height));

        // Internal windows dock at the edge align names; title names the tab.
        tab.Input.Submit("#MAKEWINDOW Side open {internal|align=right|title=Side panel}");
        tab.Input.Submit("#MAKEWINDOW Banner open {internal|align=top|scrolling=no}");
        Ui.Drain();
        var side = tab.Layout.WindowTool(tab.FindNamedWindow("Side")!)!;
        Assert.Equal(DockIds.Right, tab.Layout.DockIdOf(side));
        Assert.Equal("Side panel", side.Title);
        var banner = tab.FindNamedWindow("Banner")!;
        Assert.Equal(DockIds.Top, tab.Layout.DockIdOf(tab.Layout.WindowTool(banner)!));
        Assert.False(banner.IsScrolling);

        // A persistant window keeps where it was when it opens again; force uses the options.
        var host = Assert.IsType<ToolHostWindow>(floating.Host);
        host.Position = new Avalonia.PixelPoint(100, 120);
        Ui.Drain();
        tab.Input.Submit("#MAKEWINDOW Tells close");
        Ui.Drain();
        Assert.Null(tab.FindNamedWindow("Tells"));
        tab.Input.Submit("#MAKEWINDOW Tells open {left=50%|top=0|width=50%|height=30%|persistant}");
        Ui.Drain();
        var again = tab.Layout.WindowOf(tab.Layout.WindowTool(tab.FindNamedWindow("Tells")!)!)!;
        Assert.Equal((100d, 120d), (again.X, again.Y));
        tab.Input.Submit("#MAKEWINDOW Tells open {left=10%|top=10%|width=400|height=200|persistant|force}");
        Ui.Drain();
        var forced = tab.Layout.WindowOf(tab.Layout.WindowTool(tab.FindNamedWindow("Tells")!)!)!;
        Assert.Equal((160d, 100d, 400d, 200d), (forced.X, forced.Y, forced.Width, forced.Height));

        // Without options a window opens at its home, as #WIN does.
        tab.Input.Submit("#MAKEWINDOW Plain open");
        Ui.Drain();
        Assert.Equal(DockIds.Bottom, tab.Layout.DockIdOf(tab.Layout.WindowTool(tab.FindNamedWindow("Plain")!)!));
        window.Close();
    }

    // ------------------------------------------------------------------ a capture window's command line and status bar

    [AvaloniaFact]
    public async Task A_capture_window_gets_its_own_command_line_and_status_bar()
    {
        using var errors = new BindingErrors();
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm, 1100, 700);
        var tab = await h.ConnectAsync("Aardwolf");
        tab.Input.Submit("#WIN tells {Bob tells you 'meet at the fountain'}");
        tab.Input.Submit("#WIN tells {Alice tells you 'on my way'}");
        tab.Input.Submit("#VAR hp 312;#VAR maxhp 400;#GAUGE hp {HP @hp} @hp @maxhp;#STATUS {Gold: 1234}");
        h.ServerSend(tab, "\e[1;33mThe Grand City of Aylor\e[0m\r\nYou are standing in the main square.\r\n");
        Ui.Drain();
        var tells = tab.FindNamedWindow("tells")!;
        Assert.False(tells.HasCommandLine);
        Assert.Contains(tells.MenuFor(null).Entries, e => e.Caption == "Show Command Line");

        tells.ToggleCommandLine();
        tells.ToggleStatusBar();
        Ui.Drain();
        Assert.Equal("1", tab.Session!.Profile.Options[SessionViewModel.WindowOptionKey("tells", "commandline")]);
        Assert.Same(tab.StatusStrip, tells.Status);
        Assert.Contains(tells.MenuFor(null).Entries, e => e.Caption == "Hide Command Line");

        // The view shows them; what is typed there runs in the session.
        var view = window.GetVisualDescendants().OfType<NamedWindowView>().Single();
        Assert.True(view.CommandInput.IsEffectivelyVisible);
        tells.Input.Submit("tell bob ok");
        await h.WaitSent(tab, "tell bob ok\r\n");
        tab.RefreshStatusStrip();
        Ui.Drain();
        await Task.Delay(50);
        Ui.Drain();
        UiShots.Save(window, "capture-window-command-line.png");

        // The options come back with the window.
        tab.CloseNamedWindow("tells");
        tab.Input.Submit("#WIN tells {again}");
        Ui.Drain();
        Assert.True(tab.FindNamedWindow("tells")!.HasCommandLine);
        Assert.True(tab.FindNamedWindow("tells")!.HasStatusBar);
        window.Close();
        Assert.Empty(errors.Errors);
    }

    [AvaloniaFact]
    public async Task Window_Options_set_a_capture_windows_scrollback_word_wrap_and_timestamps()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var tab = await h.ConnectAsync("Chat");
        vm.Prefs.Set("MemChild", tab.Session!.Profile, "300");
        tab.Input.Submit("#WIN chat {Bob: hi}");
        Ui.Drain();
        var chat = tab.FindNamedWindow("chat")!;
        Assert.Equal(300, chat.Output.Capacity); // the session's MemChild
        Assert.True(chat.WordWrap);
        Assert.Contains(chat.MenuFor(null).Entries, e => e.Caption == "Window Options…");

        // Cancel changes nothing.
        h.Windows.EditWindowOptions = o =>
        {
            o.OwnScrollback = true;
            o.ScrollbackLines = 150;
            o.CancelCommand.Execute(null);
        };
        await chat.OpenOptions();
        var dialog = Assert.Single(h.Windows.WindowOptions);
        Assert.Equal(300, dialog.SessionScrollback);
        Assert.Equal(300, chat.Output.Capacity);
        Assert.False(tab.Session.Profile.Options.ContainsKey(SessionViewModel.WindowOptionKey("chat", "scrollback")));

        // Save: its own scrollback, no word wrap, timestamps always.
        for (var i = 0; i < 260; i++) tab.WindowText("chat", new AzMud.Core.Text.StyledLine($"line {i}"));
        h.Windows.EditWindowOptions = o =>
        {
            o.OwnScrollback = true;
            o.ScrollbackLines = 200;
            o.WordWrap = false;
            o.TimestampIndex = 1;
            o.HasCommandLine = true;
            o.SaveCommand.Execute(null);
        };
        await chat.OpenOptions();
        Assert.Equal(200, chat.Output.Capacity);
        Assert.Equal(200, chat.Output.Count); // the oldest went
        Assert.False(chat.WordWrap);
        Assert.True(chat.ShowTimestamps);
        Assert.True(chat.HasCommandLine);
        var options = tab.Session.Profile.Options;
        Assert.Equal("200", options[SessionViewModel.WindowOptionKey("chat", "scrollback")]);
        Assert.Equal("0", options[SessionViewModel.WindowOptionKey("chat", "wordwrap")]);
        Assert.Equal("1", options[SessionViewModel.WindowOptionKey("chat", "timestamps")]);

        // The session's MemChild no longer applies to it; other windows follow it.
        vm.Prefs.Set("MemChild", tab.Session.Profile, "500");
        tab.Input.Submit("#WIN other {x}");
        Ui.Drain();
        Assert.Equal(200, chat.Output.Capacity);
        Assert.Equal(500, tab.FindNamedWindow("other")!.Output.Capacity);

        // The options come back with the window; the view wraps as it says.
        tab.CloseNamedWindow("chat");
        tab.Input.Submit("#WIN chat {again}");
        Ui.Drain();
        var again = tab.FindNamedWindow("chat")!;
        Assert.Equal((200, false, "1", true), (again.Output.Capacity, again.WordWrap, again.Timestamps, again.ShowTimestamps));
        tab.CloseNamedWindow("other"); // the chat tab is the one shown
        using var errors = new BindingErrors();
        var window = Show(vm);
        var view = window.GetVisualDescendants().OfType<NamedWindowView>().First(v => ReferenceEquals(v.DataContext, again));
        Assert.False(view.Output.Main.WordWrap);
        var dialogWindow = new WindowOptionsWindow { DataContext = new WindowOptionsViewModel(again, 500) };
        dialogWindow.Show();
        Ui.Drain();
        UiShots.Save(dialogWindow, "window-options.png");
        dialogWindow.Close();
        window.Close();
        Assert.Empty(errors.Errors);
    }

    // ------------------------------------------------------------------ the status window's colours

    [AvaloniaFact]
    public async Task The_status_window_follows_the_theme_except_in_cMUDs_scheme()
    {
        await using var h = TransportHarness.Create();
        var vm = h.ViewModel;
        var window = Show(vm);
        var tab = await h.ConnectAsync("Status");
        tab.Input.Submit("#STW {Affects%crSanctuary 12m}");
        await Ui.WaitUntil(() => tab.StatusStrip.Window.HasContent, what: "the status window");
        Ui.Drain();
        StatusWindowView View() => window.GetVisualDescendants().OfType<StatusWindowView>().Single();
        Color Back() => ((ISolidColorBrush)View().FrameBorder.Background!).Color;

        // azMUD Dark: the theme's dark status background, and its text in the theme's status text colour.
        Assert.Null(tab.StatusStrip.Window.Background);
        var lines = View().GetVisualDescendants().OfType<AzMud.App.Controls.StyledTextBlock>().ToList();
        Assert.Equal(["Affects", "Sanctuary 12m"], lines.Select(l => l.Line?.Text));
        Assert.True(((ISolidColorBrush)lines[0].Foreground!).Color.R > 0x80, $"light text expected, got {lines[0].Foreground}");
        Assert.True(Back().R < 0x60, $"dark background expected, got {Back()}");
        UiShots.Save(window, "status-window-azmud-dark.png");

        // cMUD's scheme: its silver status window with black text…
        vm.Prefs.Set("Scheme", tab.Session!.Profile, "cMUD default");
        Ui.Drain();
        Assert.Equal(Color.FromRgb(0xC0, 0xC0, 0xC0), Back());
        Assert.Equal(Colors.Black, ((ISolidColorBrush)View().GetVisualDescendants().OfType<AzMud.App.Controls.StyledTextBlock>().First().Foreground!).Color);
        UiShots.Save(window, "status-window-cmud-default.png");

        // …and back to azMUD Dark: the theme's again.
        vm.Prefs.Set("Scheme", tab.Session!.Profile, "azMUD Dark");
        Ui.Drain();
        Assert.Null(tab.StatusStrip.Window.Background);
        Assert.True(Back().R < 0x60);
        Assert.True(((ISolidColorBrush)View().GetVisualDescendants().OfType<AzMud.App.Controls.StyledTextBlock>().First().Foreground!).Color.R > 0x80);
        window.Close();
    }
}
