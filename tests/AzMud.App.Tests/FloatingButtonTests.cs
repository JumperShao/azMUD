using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Import.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Button = AzMud.Core.Model.Button;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's free-floating buttons (Toolbar 0, drawn over the MUD output), Auto Position off (a button at its Left and Top
/// on its bar), and Layout › Lock Buttons: unlocked, a button is dragged onto a bar or over the text, and the drop saves
/// its place in the setting; locked, a click runs it.
/// </summary>
public class FloatingButtonTests
{
    [AvaloniaFact]
    public void ToolbarZero_Floats_AndAutoPositionOff_PlacesTheButtonAtItsLeftAndTop()
    {
        // cMUD XML: toolbar="0" floats; autopos="false" with top and left places it.
        var profile = CmudXmlReader.Read("""
            <cmud>
              <button toolbar="0" autopos="false" top="40" left="30"><caption>Flee</caption><value>flee</value></button>
              <button toolbar="2" autopos="false" top="2" left="120"><caption>Rest</caption><value>rest</value></button>
              <button><caption>Look</caption><value>look</value></button>
            </cmud>
            """).Profile;
        var (flee, rest, look) = (profile.All<Button>().ElementAt(0), profile.All<Button>().ElementAt(1), profile.All<Button>().ElementAt(2));
        Assert.True(ButtonAppearance.IsFloating(flee));
        Assert.Equal(0, ButtonAppearance.Toolbar(flee));
        Assert.Null(ButtonAppearance.BarNumber(flee)); // not one of the four bars
        Assert.False(ButtonAppearance.IsAutoPosition(flee));
        Assert.Equal((30d, 40d), ButtonAppearance.Position(flee));
        Assert.True(ButtonAppearance.IsAutoPosition(look)); // not set: after the previous button
        var blank = new Button();
        blank.SetExtension("button.autoPos", ""); // #BUTTON's AutoPos: "if blank, then the AutoPosition option is selected"
        Assert.True(ButtonAppearance.IsAutoPosition(blank));

        // Setting the bar keeps the key the button came with (the XML's toolbar).
        ButtonAppearance.SetToolbar(rest, 3);
        Assert.Equal("3", rest.GetExtension("button.toolbar"));
        Assert.Null(rest.GetExtension("button.panel"));
        ButtonAppearance.SetToolbar(look, 0);
        Assert.Equal("0", look.GetExtension("button.panel"));
        ButtonAppearance.SetToolbar(look, 1);

        // A bar keeps positioned buttons apart from the ones in order.
        var bar = new ButtonBarViewModel(2);
        bar.SetItems([new ButtonBarItemViewModel(rest, (_, _) => { }), new ButtonBarItemViewModel(look, (_, _) => { })]);
        Assert.Equal("Rest", Assert.Single(bar.Positioned).Caption);
        Assert.Single(bar.Stacks);
        Assert.True(bar.HasButtons);

        // In a session: Flee over the output at (30, 40); Rest on bar 2 at (120, 2); Look in order on bar 1.
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var tab = vm.ConnectTo(profile);
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 600 };
        window.Show();
        Ui.Drain();
        Assert.Equal(["Flee"], tab.FloatingButtons.AllItems.OfType<ButtonBarItemViewModel>().Select(b => b.Caption));
        Assert.Equal(["Look"], tab.ButtonBars[0].AllItems.OfType<ButtonBarItemViewModel>().Select(b => b.Caption));
        var output = window.ActiveView!.Document!.GetVisualDescendants().OfType<AzMud.App.Controls.MudOutputView>().Single();
        var fleeButton = ButtonControl(window, "Flee");
        var at = fleeButton.TranslatePoint(default, output)!.Value;
        Assert.Equal(30, at.X, 0.5);
        Assert.Equal(40, at.Y, 0.5);
        var restButton = ButtonControl(window, "Rest");
        var restBar = restButton.FindAncestorOfType<ButtonBarView>()!;
        Assert.Equal(120, restButton.TranslatePoint(default, restBar.PositionSurface)!.Value.X, 0.5);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "floating-buttons.png");
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public void Unlocked_ADraggedButtonMovesOverTheText_OrOntoABar_AndItsPlaceIsSaved()
    {
        var store = new MemoryProfileStore();
        var profile = new Profile { Name = "Drag" };
        var look = profile.Root.Add(new Button { Caption = "Look", Script = "look", Type = ButtonType.Toggle, OffScript = "unlook" });
        profile.Root.Add(new Button { Caption = "Rest", Script = "rest" });
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), store: store);
        var tab = vm.ConnectTo(profile);
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 600 };
        window.Show();
        Ui.Drain();
        var output = window.ActiveView!.Document!.GetVisualDescendants().OfType<AzMud.App.Controls.MudOutputView>().Single();

        // Locked (as azMUD starts): a click runs the button (a toggle turns on), a drag does nothing.
        Assert.True(vm.AreButtonsLocked);
        Assert.False(tab.ButtonBars[0].IsUnlocked);
        Click(window, ButtonControl(window, "Look"));
        Assert.True(Item(tab, "Look").IsOn);
        Drag(window, ButtonControl(window, "Look"), output.TranslatePoint(new Point(200, 150), window)!.Value);
        Assert.Null(look.GetExtension("button.panel"));
        Assert.True(ButtonAppearance.IsAutoPosition(look));

        // Unlocked: every bar of the tab, and the floating buttons, follow; a click no longer runs the button.
        vm.ToggleLockButtonsCommand.Execute(null);
        Ui.Drain();
        Assert.False(vm.AreButtonsLocked);
        Assert.All(tab.ButtonBars.Append(tab.FloatingButtons), b => Assert.True(b.IsUnlocked));
        Assert.Contains("unlocked", tab.StatusText);
        Click(window, ButtonControl(window, "Look"));
        Assert.True(Item(tab, "Look").IsOn); // still on: the click did not reach it

        // Esc while dragging leaves the button where it was.
        var source = ButtonControl(window, "Look");
        var start = source.TranslatePoint(new Point(10, 8), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + new Point(40, 60));
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        window.MouseUp(start + new Point(40, 60), MouseButton.Left);
        Ui.Drain();
        Assert.True(ButtonAppearance.IsAutoPosition(look));

        // Dragged over the text: a floating button (Toolbar 0) where it was dropped, saved at once.
        var saves = store.Saved.Count;
        Drag(window, ButtonControl(window, "Look"), output.TranslatePoint(new Point(210, 158), window)!.Value, grab: new Point(10, 8));
        Assert.Equal("0", look.GetExtension("button.panel"));
        Assert.False(ButtonAppearance.IsAutoPosition(look));
        Assert.Equal((200d, 150d), ButtonAppearance.Position(look));
        Assert.True(store.Saved.Count > saves);
        Assert.Contains("over the output", tab.StatusText);
        Assert.Equal(["Rest"], tab.ButtonBars[0].AllItems.OfType<ButtonBarItemViewModel>().Select(b => b.Caption));
        Assert.Equal("Look", Assert.Single(tab.FloatingButtons.Positioned).Caption);
        var floating = ButtonControl(window, "Look");
        Assert.Equal(200, floating.TranslatePoint(default, output)!.Value.X, 0.5);
        Assert.Equal(150, floating.TranslatePoint(default, output)!.Value.Y, 0.5);

        // And back onto bar 1, at the place it was dropped there (off the output: the bar's dock strip above it).
        var bar1 = window.GetVisualDescendants().OfType<ButtonBarView>().Single(b => b.DataContext == tab.ButtonBars[0] && b.IsEffectivelyVisible);
        // Over the text only the caption takes the mouse (the button has no colour of its own): grab it there.
        var grab = new Point(Math.Floor(floating.Bounds.Width / 2), Math.Floor(floating.Bounds.Height / 2));
        var target = bar1.PositionSurface.TranslatePoint(new Point(150, 2) + grab, window)!.Value;
        Drag(window, floating, target, grab: grab);
        Assert.Equal("1", look.GetExtension("button.panel"));
        Assert.Equal((150d, 2d), ButtonAppearance.Position(look));
        Assert.False(tab.FloatingButtons.HasButtons);
        Assert.Equal("Look", Assert.Single(tab.ButtonBars[0].Positioned).Caption);

        // Locked again: clicks run buttons.
        vm.ToggleLockButtonsCommand.Execute(null);
        Ui.Drain();
        Assert.All(tab.ButtonBars.Append(tab.FloatingButtons), b => Assert.False(b.IsUnlocked));
        // The toggle kept its state while it moved (the state is the setting's, Button.IsOn); its click turns it off.
        Assert.True(Item(tab, "Look").IsOn);
        ButtonControl(window, "Look").Command!.Execute(null);
        Ui.Drain();
        Assert.False(Item(tab, "Look").IsOn);
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public void TheLockIsLayoutsLockButtons_AndThePackageEditorEditsThePlace()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var profile = new Profile { Name = "Menu" };
        var button = profile.Root.Add(new Button { Caption = "Hit", Script = "kill" });
        vm.ConnectTo(profile);
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 500 };
        window.Show();
        Ui.Drain();
        var layout = NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Layout").Menu!;
        var lockButtons = layout.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Lock Buttons");
        Assert.True(lockButtons.IsChecked);
        lockButtons.Command!.Execute(null);
        Ui.Drain();
        Assert.False(vm.AreButtonsLocked);
        Assert.False(lockButtons.IsChecked);
        window.Close();
        vm.Dispose();

        // The package editor's button options: Toolbar, Auto position, Left, Top (drafts, as every field).
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
        var node = editor.AllNodes().OfType<ButtonNodeViewModel>().Single();
        Assert.Equal(1, node.Toolbar);
        Assert.True(node.AutoPosition);
        node.Toolbar = 0;
        node.AutoPosition = false;
        node.Left = 64;
        node.Top = 12;
        Assert.Null(button.GetExtension("button.panel")); // not saved yet
        editor.Save();
        Assert.True(ButtonAppearance.IsFloating(button));
        Assert.Equal((64d, 12d), ButtonAppearance.Position(button));
        node.AutoPosition = true;
        editor.Undo();
        Assert.False(node.AutoPosition);
    }

    // ------------------------------------------------------------------ helpers

    private static ButtonBarItemViewModel Item(SessionViewModel tab, string caption) =>
        tab.Buttons.Single(b => b.Model.Caption == caption);

    /// <summary>The visible button control showing <paramref name="caption"/>.</summary>
    private static Avalonia.Controls.Button ButtonControl(Window window, string caption) =>
        window.GetVisualDescendants().OfType<Avalonia.Controls.Button>()
            .Single(b => b.IsEffectivelyVisible && b.DataContext is ButtonBarItemViewModel item && item.Model.Caption == caption);

    private static void Click(Window window, Control control)
    {
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Ui.Drain();
    }

    /// <summary>Presses on <paramref name="control"/> at <paramref name="grab"/> (its centre by default), moves in steps and releases at <paramref name="to"/>.</summary>
    private static void Drag(Window window, Control control, Point to, Point? grab = null)
    {
        var from = control.TranslatePoint(grab ?? new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(from, MouseButton.Left);
        for (var i = 1; i <= 4; i++) window.MouseMove(from + (to - from) * (i / 4.0));
        window.MouseUp(to, MouseButton.Left);
        Ui.Drain();
    }
}
