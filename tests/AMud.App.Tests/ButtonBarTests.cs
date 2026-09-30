using AMud.App.Docking;
using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Model;
using AMud.Import.Xml;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Dock.Model.Controls;
using Dock.Model.Core;
using Button = AMud.Core.Model.Button;

namespace AMud.App.Tests;

/// <summary>
/// cMUD's button appearance and placement: colours, images, sizes, alignment and hints from the imported button
/// options; multi-state buttons with their states' captions and colours; the four button bars on any edge, as dock
/// strips or fixed bars (Toolbar1–4, ButtonBarStyle).
/// </summary>
public class ButtonBarTests
{
    /// <summary>Buttons and gauges as cMUD exports them (forum XML exports in references/extracted/forum-xml).</summary>
    private const string ForumButtons = """
        <cmud>
          <button autosize="false" width="100" height="23" toolbar="2" color="red" priority="3006" id="366">
            <caption>Detect Evil</caption>
            <value>c 'detect evil'</value>
          </button>
          <button name="btn_affect_antimagic_shell" type="Gauge" autosize="false" width="144" height="15" toolbar="3" margin="-19" inset="true"
                  toolstyle="true" color="lime" gaugelowcol="maroon" gaugebackcol="None" priority="173" id="787">
            <caption>Antimagic shell (@affects.antimagic_shell)</caption>
            <expr>@affects.antimagic_shell</expr>
            <gaugemax>1350</gaugemax>
            <gaugelow>100</gaugelow>
          </button>
        </cmud>
        """;

    private static ButtonBarItemViewModel Item(Button b, List<string>? ran = null) => new(b, (s, _) => ran?.Add(s));

    [AvaloniaFact]
    public void ImportedButtonOptions_GiveTheButtonsColourSizeAndBar()
    {
        var profile = CmudXmlReader.Read(ForumButtons).Profile;
        var button = profile.All<Button>().Single();
        var item = Item(button);
        Assert.Equal(100, item.Width);
        Assert.Equal(23, item.Height);
        Assert.Equal(Colors.Red, ((ISolidColorBrush)item.Background!).Color);
        Assert.Equal(2, ButtonAppearance.BarNumber(button));
        Assert.Equal("Detect Evil", item.Caption);

        // The gauge: value from <expr>, on bar 3, its size and colours.
        var gauge = profile.All<Gauge>().Single();
        Assert.Equal("@affects.antimagic_shell", gauge.ValueExpression);
        Assert.Equal(3, ButtonAppearance.BarNumber(gauge));
        var strip = new StatusStripViewModel();
        var vm = strip.BarGauge(gauge);
        Assert.Equal(144, vm.Width);
        Assert.Equal(15, vm.Height);
        strip.Refresh(profile, s => s, s => s == "@affects.antimagic_shell" ? "50" : s);
        Assert.Empty(strip.Gauges); // on a button bar, not in the strip
        Assert.Equal(50, vm.Value);
        Assert.Equal(Color.Parse("#800000"), ((ISolidColorBrush)vm.Fill).Color); // below the low value: maroon
    }

    [AvaloniaFact]
    public void ButtonOptions_TextColour_Image_Alignment_Stacking()
    {
        using var dir = new TempDir();
        var image = dir.File("sword.png");
        using (var bitmap = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(8, 8), new Avalonia.Vector(96, 96)))
            bitmap.Save(image, Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        var b = new Button { Caption = "Hit", Script = "kill" };
        b.SetExtension("button.textColor", "14"); // a zMUD colour number (%buttoncolor): yellow
        b.SetExtension("button.offColor", "16711680"); // a Delphi TColor (BGR): blue
        b.SetExtension("button.image", "sword");
        b.SetExtension("button.options", "explore|inset|stack|right|top");
        b.SetExtension("button.margin", "6");
        var item = new ButtonBarItemViewModel(b, (_, _) => { }, look: new ButtonLook(80, 30, name => name == "sword" ? new Avalonia.Media.Imaging.Bitmap(image) : null));
        Assert.Equal(Colors.Yellow, ((ISolidColorBrush)item.Foreground!).Color);
        Assert.Equal(Colors.Blue, ((ISolidColorBrush)item.Background!).Color);
        Assert.True(item.HasImage);
        Assert.Equal(Avalonia.Layout.Orientation.Vertical, item.ImageOrientation); // "top": the image above the caption
        Assert.Equal(6, item.ImageSpacing);
        Assert.True(item.IsToolStyle && item.IsInset && item.IsStacked && item.IsRightAligned);
        Assert.Equal((80d, 30d), (item.Width, item.Height)); // auto-sized: the DefButtonWidth/Height

        // Transparent: the colour is ignored.
        b.SetExtension("button.transparent", "true");
        Assert.Null(Item(b).Background);

        // The bar groups stacked buttons and puts right-aligned ones at the end.
        var bar = new ButtonBarViewModel(1);
        var first = Item(new Button { Caption = "A" });
        var stacked = new Button { Caption = "B" };
        stacked.SetExtension("button.stack", "true");
        var right = new Button { Caption = "C" };
        right.SetExtension("button.alignRight", "1");
        bar.SetItems([first, Item(stacked), Item(right)]);
        Assert.Equal(2, Assert.Single(bar.Stacks).Items.Count);
        Assert.Equal(Avalonia.Layout.Orientation.Vertical, bar.Stacks[0].Orientation);
        Assert.Single(bar.EndStacks);
    }

    [AvaloniaFact]
    public void MultiState_ShowsTheCurrentStatesCaptionAndColour_AndItsMenuPicksAState()
    {
        var profile = new Profile();
        profile.Root.Add(new Variable { Name = "stance", Value = "1" });
        // #BUTTON 1 Stance {stance} "Defensive|Normal|{Berserk|Mad}" "stance defensive|stance normal|stance berserk" ... Off-color, On-colors
        var multi = profile.Root.Add(new Button
        {
            Caption = "Stance", Type = ButtonType.MultiState, OffCaption = "Defensive|Normal|{Berserk|Mad}",
            OffScript = "stance defensive|stance normal|stance berserk", Variable = "stance", Script = "stance",
        });
        multi.SetExtension("button.offColor", "gray");
        multi.SetExtension("button.color", "blue|green|red");
        var ran = new List<string>();
        var variables = new Dictionary<string, string>();
        var b = new ButtonBarItemViewModel(multi, (s, _) => ran.Add(s), setVariable: (n, v) => variables[n] = v);
        Assert.True(b.IsMultiState);
        Assert.False(b.IsPlainButton);
        Assert.Equal(3, b.StateCount);
        Assert.Equal(1, b.State); // the variable: state 1 is the first state (0 is the master state)
        Assert.Equal("Defensive", b.Caption);
        Assert.Equal(Colors.Blue, ((ISolidColorBrush)b.Background!).Color);
        Assert.Equal(["Defensive", "Normal", "Berserk|Mad"], b.StateMenu.Select(s => s.Caption));
        Assert.True(b.StateMenu[0].IsCurrent);

        b.StateMenu[2].SelectCommand.Execute(null);
        Assert.Equal("Berserk|Mad", b.Caption);
        Assert.Equal(Colors.Red, ((ISolidColorBrush)b.Background!).Color);
        Assert.Equal(["stance berserk"], ran);
        Assert.Equal("3", variables["stance"]);

        b.ClickCommand.Execute(null); // #BUTTON n: the next state, wrapping to the first
        Assert.Equal("Defensive", b.Caption);
        b.OnVariableChanged(new Variable { Name = "stance", Value = "0" }); // the master state
        Assert.Equal("Stance", b.Caption);
        Assert.Equal(Colors.Gray, ((ISolidColorBrush)b.Background!).Color);

        // A toggle: the off colour, then the on colour.
        var toggle = new Button { Caption = "Split", Type = ButtonType.Toggle, OffCaption = "Splitting", Script = "on", OffScript = "off" };
        toggle.SetExtension("button.offColor", "silver");
        toggle.SetExtension("button.color", "lime");
        var t = Item(toggle);
        Assert.Equal(Colors.Silver, ((ISolidColorBrush)t.Background!).Color);
        t.ClickCommand.Execute(null);
        Assert.Equal(Colors.Lime, ((ISolidColorBrush)t.Background!).Color);
    }

    [AvaloniaFact]
    public void FourButtonBars_GoOnTheEdgesTheirPreferencesName_AsDockStripsOrFixedBars()
    {
        var profile = new Profile { Name = "Bars" };
        profile.Root.Add(new Button { Caption = "Look", Script = "look" });
        var second = profile.Root.Add(new Button { Caption = "Flee", Script = "flee" });
        second.SetExtension("button.panel", "2");
        var third = profile.Root.Add(new Button { Caption = "Rest", Script = "rest" });
        third.SetExtension("button.toolbar", "3");
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var tab = vm.ConnectTo(profile);
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 600 };
        window.Show();
        Ui.Drain();
        var layout = tab.Layout;
        Assert.Equal(["Look"], tab.ButtonBars[0].AllItems.OfType<ButtonBarItemViewModel>().Select(b => b.Caption));
        Assert.Equal(["Flee"], tab.ButtonBars[1].AllItems.OfType<ButtonBarItemViewModel>().Select(b => b.Caption));
        Assert.Equal(["Rest"], tab.ButtonBars[2].AllItems.OfType<ButtonBarItemViewModel>().Select(b => b.Caption));
        Assert.False(tab.ButtonBars[3].HasButtons);

        // cMUD's defaults here: bar 1 at the top, 2 at the bottom, 3 on the left.
        IToolDock Dock(ButtonBarTool t) => Assert.IsAssignableFrom<IToolDock>(DockOf(layout.Root, t));
        Assert.Equal(DockIds.ButtonBar, Dock(layout.ButtonBars[0]).Id);
        Assert.Equal(Alignment.Top, Dock(layout.ButtonBars[0]).Alignment);
        Assert.Equal(Alignment.Bottom, Dock(layout.ButtonBars[1]).Alignment);
        Assert.Equal(Alignment.Left, Dock(layout.ButtonBars[2]).Alignment);
        Assert.False(layout.IsOpen(layout.ButtonBars[3]));
        var view = window.ActiveView!;
        var output = view.Document!;
        var bar1 = view.ToolView(layout.ButtonBars[0])!;
        var bar2 = view.ToolView(layout.ButtonBars[1])!;
        var bar3 = view.ToolView(layout.ButtonBars[2])!;
        Assert.True(bar1.TranslatePoint(default, view)!.Value.Y < output.TranslatePoint(default, view)!.Value.Y);
        Assert.True(bar2.TranslatePoint(default, view)!.Value.Y > output.TranslatePoint(default, view)!.Value.Y);
        Assert.True(bar3.TranslatePoint(default, view)!.Value.X < output.TranslatePoint(default, view)!.Value.X);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "button-bars-docked.png");

        // Toolbar2 on the right: the strip moves there; None hides it.
        vm.Prefs.Set("Toolbar2", profile, "right");
        Ui.Drain();
        Assert.Equal(Alignment.Right, Dock(layout.ButtonBars[1]).Alignment);
        Assert.True(view.ToolView(layout.ButtonBars[1])!.TranslatePoint(default, view)!.Value.X > output.TranslatePoint(default, view)!.Value.X);
        vm.Prefs.Set("Toolbar2", profile, "none");
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.ButtonBars[1]));

        // Fixed bars: no dock strips; the bars are on the output's edges.
        vm.Prefs.Set("Toolbar2", profile, "bottom");
        vm.Prefs.Set("ButtonBarStyle", profile, "fixed");
        Ui.Drain();
        Assert.All(layout.ButtonBars, b => Assert.False(layout.IsOpen(b)));
        var fixedBars = output.GetVisualDescendants().OfType<ButtonBarView>()
            .Where(b => b.IsEffectivelyVisible && !((ButtonBarViewModel)b.DataContext!).IsFloating).ToList(); // bar 0: the floating buttons' layer
        Assert.Equal(3, fixedBars.Count);
        var top = fixedBars.Single(b => ((ButtonBarViewModel)b.DataContext!).Number == 1);
        var bottom = fixedBars.Single(b => ((ButtonBarViewModel)b.DataContext!).Number == 2);
        Assert.True(top.TranslatePoint(default, output)!.Value.Y < bottom.TranslatePoint(default, output)!.Value.Y);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "button-bars-fixed.png");
        window.Close();
        vm.Dispose();
    }

    private static IDock? DockOf(IDock dock, IDockable target)
    {
        foreach (var child in dock.VisibleDockables ?? [])
        {
            if (ReferenceEquals(child, target)) return dock;
            if (child is IDock sub && DockOf(sub, target) is { } found) return found;
        }
        return null;
    }

    [AvaloniaFact]
    public void A_button_without_colours_of_its_own_has_the_themes_and_one_with_colours_keeps_them()
    {
        var profile = new Profile { Name = "Colours" };
        profile.Root.Add(new Button { Caption = "Plain", Script = "look" });
        var red = profile.Root.Add(new Button { Caption = "Red", Script = "flee" });
        red.SetExtension("button.offColor", "red");
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var tab = vm.ConnectTo(profile);
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 600 };
        window.Show();
        Ui.Drain();
        var bar = window.ActiveView!.ToolView(tab.Layout.ButtonBars[0])!;
        Avalonia.Controls.Button Rendered(string caption) => bar.GetVisualDescendants().OfType<Avalonia.Controls.Button>()
            .Single(b => b.IsVisible && b.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Any(t => t.Text == caption));

        // No colour: the theme's brushes (a bound null used to leave the button transparent with black text).
        var plain = Rendered("Plain");
        Assert.NotNull(plain.Background);
        var text = Assert.IsAssignableFrom<ISolidColorBrush>(plain.Foreground).Color;
        Assert.True(text.A > 0 && (text.R + text.G + text.B) / 3 > 128, $"caption colour {text} on the dark theme");

        Assert.Equal(Colors.Red, ((ISolidColorBrush)Rendered("Red").Background!).Color);

        window.Close();
    }
}
