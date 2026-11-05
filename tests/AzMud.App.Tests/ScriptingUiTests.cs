using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Core.Scripting;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Button = AzMud.Core.Model.Button;
using MenuItem = AzMud.Core.Model.MenuItem;

namespace AzMud.App.Tests;

/// <summary>Headless renders and interaction of the scripting UI: named windows, the status strip, dialogs, keys.</summary>
public class ScriptingUiTests
{
    [AvaloniaFact]
    public async Task MainWindow_ShowsNamedWindowTools_AndTheStatusStrip()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var vm = h.ViewModel;
        var window = new MainWindow { DataContext = vm, Width = 1000, Height = 700 };
        window.Show();
        Ui.Drain();
        var view = window.ActiveView!;
        var layout = vm.Active.Layout;
        Assert.Empty(vm.NamedWindows);
        Assert.False(layout.IsOpen(layout.StatusStrip)); // nothing to show yet
        Assert.Null(view.ToolView(layout.StatusStrip));

        vm.Input.Submit("#WIN chat {Alice: hello there}");
        vm.Input.Submit("#WIN tells {Bob tells you: psst}");
        vm.Input.Submit("#VAR hp 70;#GAUGE hp HP @hp 100;#STATUS {Gold: 1234}");
        await Ui.WaitUntil(() => vm.StatusStrip.Gauges.Count == 1, what: "gauge");
        Ui.Drain();

        // Each named window is a tool, docked below the output; the two share a dock as tabs (the first is selected).
        var chat = layout.WindowTool(vm.FindNamedWindow("chat")!)!;
        var tells = layout.WindowTool(vm.FindNamedWindow("tells")!)!;
        Assert.True(layout.IsOpen(chat) && layout.IsOpen(tells));
        Assert.False(layout.IsFloating(chat));
        Assert.Same(chat.Owner, tells.Owner);
        Assert.Equal(AzMud.App.Docking.DockIds.Bottom, chat.Owner!.Id);
        var chatView = Assert.IsType<NamedWindowView>(view.ToolView(chat));
        Assert.True(chatView.IsEffectivelyVisible);
        Assert.True(chatView.Bounds.Height >= 60, $"window height {chatView.Bounds.Height}");
        Assert.True(chatView.Bounds.Width > 500, $"window width {chatView.Bounds.Width}");
        Assert.Equal("Alice: hello there", chat.Window.Output[chat.Window.Output.FirstIndex].Text);

        // The status strip shows under the output while it has gauges or items.
        var strip = Assert.IsType<StatusStripView>(view.ToolView(layout.StatusStrip));
        Assert.True(strip.IsEffectivelyVisible);
        Assert.True(strip.Bounds.Height > 10, $"strip height {strip.Bounds.Height}");
        Assert.True(strip.TranslatePoint(default, view)!.Value.Y > view.Document!.TranslatePoint(default, view)!.Value.Y);

        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        SaveIfRequested(frame!, "main-named-windows-strip.png");

        // Closing every window removes their tools (and the dock they were in).
        foreach (var w in vm.NamedWindows.ToList()) w.CloseCommand.Execute(null);
        Ui.Drain();
        Assert.False(layout.IsOpen(chat));
        Assert.False(layout.IsOpen(tells));
        Assert.Null(view.ToolView(chat));
        window.Close();
    }

    [AvaloniaFact]
    public async Task EscapeKey_AbortsScripts()
    {
        await using var h = await LoopbackHarness.StartAsync(withMap: false);
        var vm = h.ViewModel;
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        vm.Input.Submit("#VAR n 0;#WHILE (1) {#ADD n 1;#WAIT 10}");
        await Ui.WaitUntil(() => h.Scripting!.ZScript.PendingScripts > 0, what: "the loop waiting");
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Ui.Drain();
        await Task.Delay(60);
        Ui.Drain();
        Assert.Equal(0, h.Scripting!.ZScript.PendingScripts);
        window.Close();
    }

    [AvaloniaFact]
    public async Task WindowService_ShowsRealScriptDialogs()
    {
        var window = new Window { Width = 600, Height = 400 };
        window.Show();
        var service = new WindowService(window, new ProfileLibrary(new MemoryProfileStore()));

        var prompt = service.PromptAsync("Your name?", "Frodo", password: false);
        Ui.Drain();
        var dialog = Assert.Single(window.OwnedWindows);
        var input = dialog.GetLogicalDescendants().OfType<TextBox>().Single(t => t.Name == "Input");
        Assert.Equal("Frodo", input.Text);
        input.Text = "Sam";
        Click(dialog, "Ok");
        Assert.Equal("Sam", await prompt);

        var cancelled = service.PromptAsync("Password?", null, password: true);
        Ui.Drain();
        dialog = Assert.Single(window.OwnedWindows);
        Assert.Equal('•', dialog.GetLogicalDescendants().OfType<TextBox>().Single().PasswordChar);
        Click(dialog, "Cancel");
        Assert.Null(await cancelled);

        var pick = service.PickAsync("Where?", [new PickItem("north", "n"), new PickItem("south", "s", Selected: true), new PickItem("east", "e")], multiple: true);
        Ui.Drain();
        dialog = Assert.Single(window.OwnedWindows);
        var list = dialog.GetLogicalDescendants().OfType<ListBox>().Single();
        list.Selection.Select(2);
        Click(dialog, "Ok");
        Assert.Equal([1, 2], await pick);

        var question = service.YesNoAsync("Really quit?", [new DialogButton("Yes"), new DialogButton("No", IsDefault: true), new DialogButton("Later")]);
        Ui.Drain();
        dialog = Assert.Single(window.OwnedWindows);
        Click(dialog, "Button2");
        Assert.Equal(2, await question);
        window.Close();
    }

    [AvaloniaFact]
    public void SettingsEditor_HidesHiddenClasses_UnlessShowHidden()
    {
        var profile = new Profile();
        var visible = profile.Root.Add(new ClassFolder { Name = "Visible" });
        var hidden = profile.Root.Add(new ClassFolder { Name = "Secret", Flags = ClassFlags.Hidden });
        var inner = hidden.Add(new Alias { Name = "inside" });
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
        var hiddenNode = editor.Nodes.Single(n => n.Model == hidden);
        var innerNode = ((ClassNodeViewModel)hiddenNode).Children.Single();
        Assert.True(editor.Nodes.Single(n => n.Model == visible).IsShownInTree);
        Assert.False(hiddenNode.IsShownInTree);
        Assert.False(SettingsEditorViewModel.IsShown(innerNode));
        Assert.Same(inner, innerNode.Model);

        editor.ShowHidden = true;
        Assert.True(hiddenNode.IsShownInTree);
        Assert.True(SettingsEditorViewModel.IsShown(innerNode));

        editor.ShowHidden = false;
        editor.Selected = editor.Nodes.Single(n => n.Model == visible);
        var node = (ClassNodeViewModel)editor.Nodes.Single(n => n.Model == visible);
        node.Hidden = true; // ticking Hidden hides it (and the tree follows)
        Assert.False(node.IsShownInTree);
        editor.Save();
        Assert.True(visible.Has(ClassFlags.Hidden));

        // The tree has no row for the hidden class until Show hidden.
        var window = new SettingsEditorWindow { DataContext = editor, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        Assert.DoesNotContain(hiddenNode, editor.TreeRows.Rows);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<ListBoxItem>(), i => i.DataContext == hiddenNode && i.IsEffectivelyVisible);
        editor.ShowHidden = true;
        Ui.Drain();
        Assert.Contains(hiddenNode, editor.TreeRows.Rows);
        Assert.Contains(window.GetVisualDescendants().OfType<ListBoxItem>(), i => i.DataContext == hiddenNode && i.IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public void ButtonBar_SupportsSeparators_Menus_AndMultiState()
    {
        var profile = new Profile();
        var bar = profile.Root.Add(new ClassFolder { Name = "Bar" });
        bar.Add(new Button { Caption = "Look", Script = "look" });
        bar.Add(new Button { Type = ButtonType.Separator });
        bar.Add(new Button { Caption = "Spells", Type = ButtonType.Menu });
        bar.Add(new Button { Caption = "Stance", Type = ButtonType.MultiState, Script = "stance next" });
        bar.Add(new MenuItem { Caption = "Heal", Script = "cast heal" });
        bar.Add(new MenuItem { Caption = "-" });
        bar.Add(new MenuItem { Caption = "Attack", SubMenuClass = "Attacks" });
        var attacks = profile.Root.Add(new ClassFolder { Name = "Attacks", Flags = ClassFlags.SubMenu });
        attacks.Add(new MenuItem { Caption = "Fireball", Script = "cast fireball" });

        var ran = new List<string>();
        var items = profile.Active<Button>().Select(b => new ButtonBarItemViewModel(b, (s, _) => ran.Add(s))).ToList();
        Assert.True(items[0].IsPlainButton);
        Assert.True(items[1].IsSeparator);
        Assert.False(items[1].IsPlainButton);
        var menu = items[2];
        Assert.True(menu.IsMenu);
        Assert.Equal(["Heal", "—", "Attack"], menu.MenuItems.Select(m => m.Caption));
        Assert.True(menu.MenuItems[1].IsSeparator);
        Assert.Equal(["Fireball"], menu.MenuItems[2].Children!.Select(c => c.Caption));
        menu.MenuItems[0].ClickCommand.Execute(null);
        menu.MenuItems[2].Children![0].ClickCommand.Execute(null);
        items[3].ClickCommand.Execute(null);
        items[1].ClickCommand.Execute(null);
        Assert.Equal(["cast heal", "cast fireball", "stance next"], ran);

        // Rendered in the main window's button bar.
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        vm.ConnectTo(profile);
        var window = new MainWindow { DataContext = vm, Width = 900, Height = 500 };
        window.Show();
        Ui.Drain();
        Assert.Contains(window.GetVisualDescendants().OfType<DropDownButton>(), d => d.IsVisible && Equals(d.Content, "Spells"));
        Assert.Contains(window.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("buttonSeparator") && b.IsVisible);
        window.Close();
        vm.Dispose();
    }

    private static void Click(Window dialog, string name)
    {
        var button = dialog.GetLogicalDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == name);
        button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        Ui.Drain();
    }

    private static void SaveIfRequested(WriteableBitmap frame, string name)
    {
        if (Environment.GetEnvironmentVariable("AZMUD_TEST_SHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
        }
    }

    [AvaloniaFact]
    public async Task The_pick_dialog_accepts_with_Enter_and_cancels_with_Escape()
    {
        var owner = new Window { Width = 400, Height = 300 };
        owner.Show();
        var items = new[] { new AzMud.Core.Scripting.PickItem("north", "north"), new AzMud.Core.Scripting.PickItem("south", "south") };

        // Enter on the highlighted item (the list has the keyboard from the start; Down moves to "south").
        var dialog = AzMud.App.Views.ScriptDialogs.CreatePick("Which way?", items, multiple: false);
        var shown = dialog.ShowDialog<IReadOnlyList<int>?>(owner);
        Ui.Drain();
        dialog.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
        dialog.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Ui.Drain();
        Assert.Equal([1], await shown.WaitAsync(TimeSpan.FromSeconds(5))); // (a dialog that ignores Enter never closes)

        // Escape cancels.
        dialog = AzMud.App.Views.ScriptDialogs.CreatePick("Which way?", items, multiple: false);
        shown = dialog.ShowDialog<IReadOnlyList<int>?>(owner);
        Ui.Drain();
        dialog.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Ui.Drain();
        Assert.Null(await shown.WaitAsync(TimeSpan.FromSeconds(5)));
        owner.Close();
    }
}
