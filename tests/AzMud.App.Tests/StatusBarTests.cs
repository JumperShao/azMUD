using System.Text;
using AzMud.App.Controls;
using AzMud.App.Docking;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Core.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using Button = AzMud.Core.Model.Button;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's status bar: coloured status items with MXP links, clickable gauges (gauge buttons and gauge settings), MXP
/// &lt;GAUGE&gt; and &lt;STAT&gt; (MXPGauges, MXPStatbar, MXPStatus), the #STWIN status window as a dock tool, and the
/// connection and tick timers.
/// </summary>
public class StatusBarTests
{
    private static string? Expand(string s) => s.Replace("@hp", "42").Replace("@maxhp", "100").Replace("%cr", "\n");

    private static string? Evaluate(string s) => s switch
    {
        "@hp" => "42",
        "@maxhp" => "100",
        "10" => "10",
        _ => double.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out _) ? s : null,
    };

    [AvaloniaFact]
    public void StatusItems_KeepTheirAnsiAndMxpColours_AndMxpCanBeTurnedOff()
    {
        var strip = new StatusStripViewModel();
        strip.SetItem("hp", "\e[31mHP\e[0m 100 <color yellow>ok</color>");
        var item = Assert.Single(strip.Items);
        Assert.Equal("HP 100 ok", item.Text);
        var runs = item.Line.Runs;
        Assert.False(runs[0].Style.Foreground.IsDefault); // red
        Assert.Equal("HP", runs[0].Text);
        Assert.True(runs[1].Style.Foreground.IsDefault);
        var yellow = runs.Single(r => r.Text == "ok").Style.Foreground;
        Assert.True(yellow is { R: > 200, G: > 200, B: < 80 }, $"yellow was {yellow}");

        // MXPStatus off: the tags are text.
        strip.AllowMxp = false;
        strip.SetItem("hp", "<color red>HP</color>");
        Assert.Equal("<color red>HP</color>", strip.Items[0].Text);
    }

    [AvaloniaFact]
    public void StatusItemLinks_RunWhenClicked()
    {
        var clicked = new List<string>();
        var strip = new StatusStripViewModel { LinkCommand = new RelayCommand<string>(l => clicked.Add(l!)) };
        strip.SetItem("room", "Exits: <send \"north\">north</send>");
        var view = new StatusStripView { DataContext = strip };
        var window = new Avalonia.Controls.Window { Content = view, Width = 500, Height = 60 };
        window.Show();
        Ui.Drain();
        var block = view.GetVisualDescendants().OfType<StyledTextBlock>().Single();
        var link = Assert.Single(block.Links);
        Assert.Equal("Exits: ".Length, link.Start);
        // Click the link: over "north", at the end of the text.
        var hit = block.TextLayout.HitTestTextPosition(link.Start + 2);
        var point = block.TranslatePoint(hit.Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Assert.Single(clicked);
        Assert.Contains("north", Uri.UnescapeDataString(clicked[0]));
        // A click on "Exits:" runs nothing.
        var plain = block.TranslatePoint(block.TextLayout.HitTestTextPosition(1).Center, window)!.Value;
        window.MouseDown(plain, MouseButton.Left);
        window.MouseUp(plain, MouseButton.Left);
        Assert.Single(clicked);
        window.Close();
    }

    [AvaloniaFact]
    public void Gauges_FromGaugeButtonsAndSettings_RunTheirCommandWhenClicked()
    {
        var profile = new Profile();
        // #BUTTON 1 HP {quaff heal} ... Button-Kind "Gauge|red|blue|@maxhp|10": a gauge button (value in the Value expression).
        var button = profile.Root.Add(new Button { Name = "hpg", Caption = "HP", Type = ButtonType.Gauge, Script = "quaff heal" });
        button.SetExtension("button.value", "@hp");
        button.SetExtension("button.kind", "red|blue|@maxhp|10");
        button.SetExtension("button.offColor", "silver");
        var gauge = profile.Root.Add(new Gauge { Name = "mana", Caption = "Mana", ValueExpression = "@hp", MaxExpression = "@maxhp" });
        gauge.SetExtension("gauge.command", "cast refresh");
        var ran = new List<string>();
        var strip = new StatusStripViewModel { RunScript = (s, _) => ran.Add(s) };
        strip.Refresh(profile, Expand, Evaluate);

        Assert.Equal(["hpg", "mana"], strip.Gauges.Select(g => g.Id));
        var hp = strip.Gauges[0];
        Assert.Equal(42, hp.Value);
        Assert.Equal(100, hp.Maximum);
        Assert.Equal(Colors.Red, ((ISolidColorBrush)hp.Fill).Color);
        Assert.Equal(Colors.Silver, ((ISolidColorBrush)hp.Back).Color);
        Assert.True(hp.HasCommand);

        // Clicked in the view.
        var view = new StatusStripView { DataContext = strip };
        var window = new Avalonia.Controls.Window { Content = view, Width = 500, Height = 60 };
        window.Show();
        Ui.Drain();
        var panels = view.GetVisualDescendants().OfType<Avalonia.Controls.Panel>().Where(p => p.Classes.Contains("gauge")).ToList();
        Assert.Equal(2, panels.Count);
        Assert.All(panels, p => Assert.Contains("clickable", p.Classes));
        foreach (var panel in panels)
        {
            var point = panel.TranslatePoint(new Avalonia.Point(10, 5), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
        }
        Assert.Equal(["quaff heal", "cast refresh"], ran);
        window.Close();
    }

    [AvaloniaFact]
    public void MxpGaugesAndStats_FollowTheEntities()
    {
        var strip = new StatusStripViewModel();
        var entities = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["hp"] = "50", ["maxhp"] = "200", ["gold"] = "12" };
        strip.SetMxpGauge("hp", "maxhp", "HP", "red", entities);
        strip.SetMxpStat("gold", null, "Gold", entities);
        var gauge = Assert.Single(strip.Gauges);
        Assert.Equal((50d, 200d), (gauge.Value, gauge.Maximum));
        Assert.Equal("Gold: 12", Assert.Single(strip.Items).Text);

        entities["hp"] = "20";
        entities["gold"] = "15";
        strip.OnMxpEntity("hp", entities);
        strip.OnMxpEntity("gold", entities);
        Assert.Equal(20, gauge.Value);
        Assert.Equal("Gold: 15", strip.Items[0].Text);

        strip.ClearMxp(gauges: true, stats: false);
        Assert.Empty(strip.Gauges);
        Assert.Single(strip.Items);
    }

    [AvaloniaFact]
    public async Task MxpGaugeAndStat_FromTheMud_AppearInTheStrip_PerTheMxpPreferences()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Mxp");
        var client = tab.Client!.Client;
        client.SetMxpEnabled(true);
        void Receive(string text) => client.ReceiveData(Encoding.UTF8.GetBytes(text));
        Receive("\e[1z<!EN hp 50>\r\n\e[1z<!EN maxhp 200>\r\n\e[1z<!EN gold 7>\r\n");
        Receive("\e[1z<GAUGE hp Max=maxhp Caption=Health Color=red>\r\n\e[1z<STAT gold Caption=Gold>\r\nready\r\n");
        await Ui.WaitUntil(() => tab.StatusStrip.Gauges.Count == 1 && tab.StatusStrip.Items.Count == 1, what: "MXP gauge and stat");
        Assert.Equal("Health 50/200", tab.StatusStrip.Gauges[0].Text);
        Assert.Equal("Gold: 7", tab.StatusStrip.Items[0].Text);
        Receive("\e[1z<!EN hp 120>\r\n");
        await Ui.WaitUntil(() => tab.StatusStrip.Gauges[0].Value == 120, what: "the entity update");
        Assert.True(tab.Layout.IsOpen(tab.Layout.StatusStrip));

        // MXPGauges off: the MXP gauge goes and new ones are ignored; the stat stays.
        h.ViewModel.Prefs.Set("MXPGauges", tab.Session!.Profile, "0");
        Assert.Empty(tab.StatusStrip.Gauges);
        Receive("\e[1z<GAUGE hp Max=maxhp>\r\n");
        Ui.Drain();
        Assert.Empty(tab.StatusStrip.Gauges);
        Assert.Single(tab.StatusStrip.Items);
        h.ViewModel.Prefs.Set("MXPStatbar", tab.Session!.Profile, "0");
        Assert.Empty(tab.StatusStrip.Items);
    }

    [AvaloniaFact]
    public async Task StatusWindow_IsADockTool_WithTheStwinLines()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Stwin");
        var layout = tab.Layout;
        Assert.False(layout.IsOpen(layout.StatusWindow));
        tab.Input.Submit("#VAR hp 42;#STW {HP: @hp%cr<color red>Tank: Bob</color>};#STATUS {Gold: 5}");
        await Ui.WaitUntil(() => tab.StatusStrip.Window.Lines.Count == 2, what: "status window lines");
        tab.RefreshStatusStrip();
        Assert.Equal("HP: 42", tab.StatusStrip.Window.Lines[0].Text);
        Assert.Equal("Tank: Bob", tab.StatusStrip.Window.Lines[1].Text);
        Assert.False(tab.StatusStrip.Window.Lines[1].Runs[0].Style.Foreground.IsDefault);
        // The #STWIN items are in the window, not in the status bar; the #STATUS item is in the bar.
        Assert.Equal(["Gold: 5"], tab.StatusStrip.Items.Select(i => i.Text));
        Ui.Drain();
        Assert.True(layout.IsOpen(layout.StatusWindow));
        Assert.Equal(ToolHome.StatusWindow, layout.StatusWindow.Home);

        // It can be closed (it stays closed), opened and floated like the other tools.
        layout.Close(layout.StatusWindow);
        Assert.False(layout.IsOpen(layout.StatusWindow));
        tab.Input.Submit("#VAR hp 43");
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.StatusWindow));
        layout.Show(layout.StatusWindow);
        layout.Float(layout.StatusWindow);
        Assert.True(layout.IsFloating(layout.StatusWindow));
        Assert.Contains(layout.StatusWindow, layout.Tools);

        // #STW off hides it again.
        layout.DockBack(layout.StatusWindow);
        tab.Input.Submit("#STW off");
        await Ui.WaitUntil(() => !tab.StatusStrip.Window.HasContent, what: "window emptied");
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.StatusWindow));
    }

    [AvaloniaFact]
    public async Task StatusWindow_Colours_FollowStatusColor()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("StatusColours");
        h.ViewModel.Prefs.Set("StatusColor", tab.Session!.Profile, "#FFFF00");
        h.ViewModel.Prefs.Set("StatusBackColor", tab.Session!.Profile, "#000080");
        Assert.Equal(Color.Parse("#FFFF00"), ((ISolidColorBrush)tab.StatusStrip.Window.Foreground!).Color);
        Assert.Equal(Color.Parse("#000080"), ((ISolidColorBrush)tab.StatusStrip.Window.Background!).Color);
    }

    [AvaloniaFact]
    public async Task StatusBar_ShowsOnlyTheDotForConnection_AndNoNawsSize()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Timers");
        tab.TerminalColumns = 171;
        tab.TerminalRows = 35;
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 500 };
        window.Show();
        Ui.Drain();

        var bar = Assert.Single(window.GetVisualDescendants().OfType<SessionStatusBar>());
        // The connection is just the coloured dot, with its text on the tooltip (no layout space).
        var dot = Assert.Single(bar.GetVisualDescendants().OfType<Ellipse>(), e => e.Classes.Contains("connection"));
        Assert.True(dot.IsEffectivelyVisible);
        var visible = bar.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "").ToList();
        Assert.DoesNotContain(tab.ConnectionText, visible);
        Assert.DoesNotContain("171×35", visible); // the NAWS size is no longer shown
        Assert.Contains(tab.StatusText, visible); // the middle is still the status-information area
        window.Close();
    }

    [AvaloniaFact]
    public async Task ConnectionAndTickTimers_ShowPerThePreferences()
    {
        await using var h = TransportHarness.Create();
        var clock = new ManualTimeProvider();
        h.ViewModel.Time = clock;
        var tab = await h.ConnectAsync("Timers");
        clock.Advance(TimeSpan.FromSeconds(65));
        tab.UpdateTimers();
        Assert.Equal("0:01:05", tab.ConnectionTimerText); // cMUD's "Show connection timer" is on by default
        Assert.Equal("", tab.TickTimerText); // "Show tick timer" is off by default
        clock.Advance(TimeSpan.FromHours(2));
        tab.UpdateTimers();
        Assert.Equal("2:01:05", tab.ConnectionTimerText);

        h.ViewModel.Prefs.Set("ConnTimer", tab.Session!.Profile, "0");
        Assert.Equal("", tab.ConnectionTimerText);

        h.ViewModel.Prefs.Set("ShowTickTimer", tab.Session!.Profile, "1");
        Assert.Equal("", tab.TickTimerText); // the tick timer is not running
        tab.Input.Submit("#TSET 60");
        Ui.Drain();
        tab.UpdateTimers();
        Assert.StartsWith("Tick ", tab.TickTimerText);
        Assert.InRange(int.Parse(tab.TickTimerText[5..]), 55, 60);

        // Shown in the main window's status bar.
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 500 };
        window.Show();
        Ui.Drain();
        Assert.Contains(window.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>(), t => t.IsEffectivelyVisible && t.Text == tab.TickTimerText);
        window.Close();
    }
}
