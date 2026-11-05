using AzMud.App.Docking;
using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Dock.Model.Core;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

/// <summary>
/// The package editor as a tool of the session's layout: it opens floating in its own window (cMUD's editor size), docks
/// in the session's window and floats again like the other tools, keeps its editor (and its view) when closed, is saved
/// and restored with the layout, asks about unsaved edits when its tool or its window closes, has its menus in the macOS
/// menu bar while it floats and in its own row when docked, keeps its shortcuts to itself (and off the command line), and
/// has no Claude pane of its own: Ask Claude opens the session's one, beside the editor. Set AZMUD_TEST_SHOTS=/dir to keep
/// the renders.
/// </summary>
public class PackageEditorToolTests
{
    private static readonly RawInputModifiers Primary = PlatformInfo.IsMacOS ? RawInputModifiers.Meta : RawInputModifiers.Control;

    private static async Task<(TransportHarness Harness, SessionViewModel Tab, MainWindow Window)> StartAsync(bool claude = false)
    {
        var harness = TransportHarness.Create();
        if (claude) harness.ViewModel.Claude = new FakeClaudeRunner().Integration();
        var tab = await harness.ConnectAsync("Aardwolf", p =>
        {
            var food = p.Root.Add(new ClassFolder { Name = "Food" });
            food.Add(new Alias { Name = "eb", Script = "eat bread" });
            food.Add(new Trigger { Pattern = "You are hungry", Script = "eb" });
        });
        var window = new MainWindow { DataContext = harness.ViewModel, Width = 1200, Height = 800 };
        window.Show();
        Ui.Drain();
        return (harness, tab, window);
    }

    private static SettingsEditorViewModel Open(SessionViewModel tab)
    {
        tab.ShowSettingsEditorCommand.Execute(null);
        Ui.Drain();
        return tab.Layout.Editor.Editor!;
    }

    private static ToolHostWindow FloatingHost(SessionViewModel tab) =>
        Assert.IsType<ToolHostWindow>(tab.Layout.WindowOf(tab.Layout.Editor)!.Host);

    private static SettingsEditorView EditorView(TopLevel window) =>
        window.GetVisualDescendants().OfType<SettingsEditorView>().Single(v => v.IsEffectivelyVisible);

    private static string[] Headers(NativeMenu menu) =>
        menu.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator && i.IsVisible).Select(i => i.Header ?? "").ToArray();

    private static void FocusTree(SettingsEditorView view)
    {
        view.TakeKeyboard(always: true); // the tree's selected row
        Ui.Drain();
    }

    [AvaloniaFact]
    public async Task Opening_the_editor_floats_it_in_a_window_of_its_own_and_closing_keeps_it_for_the_next_time()
    {
        var (harness, tab, window) = await StartAsync();
        await using var _ = harness;
        var layout = tab.Layout;
        Assert.False(layout.IsOpen(layout.Editor));

        var editor = Open(tab);
        Assert.Same(editor, Assert.Single(harness.Windows.SettingsEditors));
        Assert.True(layout.IsFloating(layout.Editor));
        var host = FloatingHost(tab);
        Assert.True(host.IsVisible);
        Assert.Equal(1180, host.Width);
        Assert.Equal(780, host.Height);
        Assert.Equal("Package Editor — Aardwolf", host.Title);
        var view = EditorView(host);
        Assert.Same(editor, view.DataContext);
        Assert.Empty(window.GetVisualDescendants().OfType<SettingsEditorView>()); // not in the session's window
        // The keyboard is in the editor (its tree), not the command line.
        await Ui.WaitUntil(() => host.FocusManager?.GetFocusedElement() is Visual f && f.FindAncestorOfType<SettingsEditorView>(includeSelf: true) == view,
            what: "the editor's tree focused");

        // Closed: the tool goes, the editor and its view stay; opened again, it is the same editor and view, where it was.
        layout.Close(layout.Editor);
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.Editor));
        Assert.Same(editor, layout.Editor.Editor);
        tab.Session!.Profile.Root.FindClass("Food")!.Add(new Alias { Name = "dr", Script = "drink water" }); // changed meanwhile
        Assert.Same(editor, Open(tab));
        Assert.True(layout.IsFloating(layout.Editor));
        Assert.Same(view, EditorView(FloatingHost(tab)));
        Assert.Contains(editor.AllNodes(), n => n.Label == "dr"); // brought up to date as it opened
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_editor_docks_in_the_sessions_window_with_its_menus_in_a_row_of_its_own_and_floats_again()
    {
        var (harness, tab, window) = await StartAsync();
        await using var _ = harness;
        var layout = tab.Layout;
        var editor = Open(tab);
        var floating = EditorView(FloatingHost(tab));
        Assert.Equal(!ToolHostWindow.MenusInMenuBar, floating.MenuRow.IsVisible); // macOS: the menu bar's

        layout.DockAt(layout.Editor, DockIds.Right);
        Ui.Drain();
        Assert.False(layout.IsFloating(layout.Editor));
        Assert.Equal(DockIds.Right, layout.DockIdOf(layout.Editor));
        Assert.Empty(layout.Windows);
        var docked = EditorView(window);
        Assert.Same(floating, docked); // the same view, moved
        Assert.Same(editor, docked.DataContext);
        Assert.True(docked.MenuRow.IsVisible);
        Assert.Equal(["File", "Edit", "View", "Editor", "Help"], docked.MenuRow.Items.OfType<MenuItem>().Where(i => i.IsVisible).Select(i => (string)i.Header!));
        // The row's items are the menus' (their shortcuts shown, not registered as the window's hot keys).
        var save = docked.MenuRow.Items.OfType<MenuItem>().Single(i => (string)i.Header! == "File").Items.OfType<MenuItem>().Single(i => (string)i.Header! == "Save");
        Assert.Same(editor.SaveCommand, save.Command);
        Assert.NotNull(save.InputGesture);
        Assert.Null(save.HotKey);
        SaveShot(window, "editor-docked.png");

        layout.Float(layout.Editor);
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.Editor));
        Assert.Same(docked, EditorView(FloatingHost(tab)));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_editors_place_is_saved_and_restored_with_the_layout()
    {
        var (harness, tab, window) = await StartAsync();
        await using var _ = harness;
        var layout = tab.Layout;
        Open(tab);
        var host = FloatingHost(tab); // moved and resized by the user
        host.Width = 1000;
        host.Height = 700;
        Ui.Drain();

        // Floating: in the saved layout's floating windows, with its bounds.
        var floating = layout.Capture();
        var saved = Assert.Single(floating.Windows, w => w.Root!.Items?.Any(i => i.Id == ToolIds.Editor) == true);
        Assert.Equal(1000, saved.Bounds.Width);
        layout.Close(layout.Editor);
        Ui.Drain();
        layout.Restore(LayoutSerializer.Deserialize(LayoutSerializer.Serialize(floating)), mapOpen: false);
        Ui.Drain();
        Assert.True(layout.IsFloating(layout.Editor));
        var restored = layout.WindowOf(layout.Editor)!;
        Assert.Equal(1000, restored.Width);
        Assert.Equal(700, restored.Height);
        Assert.NotNull(EditorView(FloatingHost(tab)).DataContext);

        // Docked at the bottom: restored there.
        layout.DockAt(layout.Editor, DockIds.Bottom);
        Ui.Drain();
        var docked = layout.Capture();
        layout.Restore(null, mapOpen: false); // the default layout: no editor
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.Editor));
        layout.Restore(LayoutSerializer.Deserialize(LayoutSerializer.Serialize(docked)), mapOpen: false);
        Ui.Drain();
        Assert.Equal(DockIds.Bottom, layout.DockIdOf(layout.Editor));
        Assert.Same(tab.Layout.Editor.Editor, EditorView(window).DataContext);

        // An old layout (before the editor was a tool) has no editor: it opens floating as before.
        layout.Restore(null, mapOpen: false);
        Ui.Drain();
        Open(tab);
        Assert.True(layout.IsFloating(layout.Editor));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Ask_Claude_opens_the_sessions_one_Claude_pane_beside_the_editor_in_its_window()
    {
        var (harness, tab, window) = await StartAsync(claude: true);
        await using var _ = harness;
        var layout = tab.Layout;
        var editor = Open(tab);
        var host = FloatingHost(tab);
        editor.SelectItem(tab.Session!.Profile.Root.FindClass("Food")!);
        Assert.True(editor.AskClaudeCommand.CanExecute(null));

        editor.AskClaudeCommand.Execute(null);
        Ui.Drain();
        // The session's Claude tool, docked beside the editor in the editor's window (a split, the editor wider).
        Assert.True(layout.IsOpen(layout.Claude));
        Assert.Same(layout.WindowOf(layout.Editor), layout.WindowOf(layout.Claude));
        Assert.Single(layout.Windows);
        var chat = host.GetVisualDescendants().OfType<ClaudeChatView>().Single(v => v.IsEffectivelyVisible);
        Assert.Same(tab.ClaudeChat, chat.DataContext);
        Assert.True(EditorView(host).IsEffectivelyVisible);
        Assert.True(chat.Bounds.Width < EditorView(host).Bounds.Width);
        Assert.Equal("Food", tab.ClaudeChat.SelectedClass); // the editor's context
        await Ui.WaitUntil(() => ReferenceEquals(host.FocusManager?.GetFocusedElement(), chat.FindControl<TextBox>("InputBox")),
            what: "the Claude pane's message box focused");
        // One Claude pane for the session: none in the main window, no other window, the editor has none of its own.
        Assert.Empty(window.GetVisualDescendants().OfType<ClaudeChatView>());
        Assert.Empty(EditorView(host).GetVisualDescendants().OfType<ClaudeChatView>());
        SaveShot(host, "editor-with-claude.png");

        // Saved with the editor's window, and restored there.
        var state = layout.Capture();
        layout.Restore(LayoutSerializer.Deserialize(LayoutSerializer.Serialize(state)), mapOpen: false);
        Ui.Drain();
        Assert.Same(layout.WindowOf(layout.Editor), layout.WindowOf(layout.Claude));

        // Docked out of it (to the main window's right), Ask Claude again leaves it where it is.
        layout.DockAt(layout.Claude, DockIds.Right);
        Ui.Drain();
        editor.AskClaudeCommand.Execute(null);
        Ui.Drain();
        Assert.Equal(DockIds.Right, layout.DockIdOf(layout.Claude));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Claude_docked_in_the_main_windows_right_dock_with_the_editor_opens_beside_it_not_behind_it()
    {
        var (harness, tab, window) = await StartAsync(claude: true);
        await using var _ = harness;
        var layout = tab.Layout;
        var editor = Open(tab);
        layout.DockAt(layout.Editor, DockIds.Right);
        Ui.Drain();
        editor.AskClaudeCommand.Execute(null);
        Ui.Drain();
        Assert.True(layout.IsOpen(layout.Claude));
        Assert.Null(layout.WindowOf(layout.Claude));
        Assert.True(EditorView(window).IsEffectivelyVisible); // not a tab behind Claude
        Assert.True(window.GetVisualDescendants().OfType<ClaudeChatView>().Single().IsEffectivelyVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task On_macOS_the_floating_editors_menus_are_the_menu_bars_and_the_pane_with_the_keyboard_decides()
    {
        if (!ToolHostWindow.MenusInMenuBar) return; // Windows and Linux: the editor's own row everywhere
        var (harness, tab, window) = await StartAsync(claude: true);
        await using var _ = harness;
        var editor = Open(tab);
        var host = FloatingHost(tab);
        var bar = NativeMenu.GetMenu(host)!;
        Assert.Equal(["File", "Edit", "View", "Editor", "Help", "Window"], Headers(bar));
        Assert.False(EditorView(host).MenuRow.IsVisible);
        // The menu bar's items run the editor's commands (File › Save).
        editor.Add(SettingKind.Alias);
        Assert.True(editor.IsDirty);
        var save = bar.Items.OfType<NativeMenuItem>().Single(i => i.Header == "File" && i.IsVisible).Menu!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Save");
        save.Command!.Execute(save.CommandParameter);
        Ui.Drain();
        Assert.False(editor.IsDirty);

        // Claude beside it: the keyboard in Claude's message box gives the window the session's menus; back in the editor, its own.
        editor.AskClaudeCommand.Execute(null);
        Ui.Drain();
        Assert.Same(bar, NativeMenu.GetMenu(host)); // one menu bar throughout (macOS cannot be given another)
        await Ui.WaitUntil(() => Headers(bar).Contains("Options"), what: "the session's menus while Claude has the keyboard");
        Assert.DoesNotContain("Editor", Headers(bar));
        FocusTree(EditorView(host));
        Assert.Equal(["File", "Edit", "View", "Editor", "Help", "Window"], Headers(bar));

        // Docked in the main window: its own row, and the main window's menu bar is the editor's while it has the keyboard.
        tab.Layout.DockAt(tab.Layout.Editor, DockIds.Bottom);
        Ui.Drain();
        var docked = EditorView(window);
        Assert.True(docked.MenuRow.IsVisible);
        var main = NativeMenu.GetMenu(window)!;
        Assert.Contains("Options", Headers(main));
        FocusTree(docked);
        Assert.Same(docked, FocusedPaneMenuBar.ShownIn(window));
        Assert.Equal(["File", "Edit", "View", "Editor", "Help", "Window"], Headers(main));
        window.ActiveView!.CommandInput.Focus();
        Ui.Drain();
        Assert.Null(FocusedPaneMenuBar.ShownIn(window));
        Assert.Contains("Options", Headers(main));
        Assert.DoesNotContain("Editor", Headers(main));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Closing_the_editor_with_unsaved_edits_asks_first_from_its_tool_and_its_window()
    {
        var (harness, tab, window) = await StartAsync();
        await using var _ = harness;
        var layout = tab.Layout;
        var editor = Open(tab);
        var questions = new List<string>();
        var answer = 2; // Cancel
        editor.Ask = (question, buttons) =>
        {
            questions.Add(question);
            Assert.Equal(["Save", "Discard", "Cancel"], buttons);
            return Task.FromResult<int?>(answer);
        };
        editor.Add(SettingKind.Alias);
        Assert.True(editor.IsDirty);

        // The tool's × (Dock's close): asked; Cancel keeps it open with the edits.
        layout.Factory.CloseDockable(layout.Editor);
        Ui.Drain();
        Assert.Single(questions);
        Assert.True(layout.IsOpen(layout.Editor));
        Assert.True(editor.IsDirty);

        // Its window's close button: asked too, and the window stays.
        var host = FloatingHost(tab);
        host.Close();
        Ui.Drain();
        Assert.Equal(2, questions.Count);
        Assert.True(host.IsVisible);
        Assert.True(layout.IsFloating(layout.Editor));

        // Discard: the edits go and the tool closes.
        answer = 1;
        layout.Factory.CloseDockable(layout.Editor);
        Ui.Drain();
        Assert.Equal(3, questions.Count);
        Assert.False(layout.IsOpen(layout.Editor));
        Assert.False(editor.IsDirty);

        // Opened again and closed without edits: nothing asked.
        Open(tab);
        layout.Close(layout.Editor);
        Ui.Drain();
        Assert.Equal(3, questions.Count);
        Assert.False(layout.IsOpen(layout.Editor));
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_editors_shortcuts_work_while_it_has_the_keyboard_and_never_from_the_command_line()
    {
        var (harness, tab, window) = await StartAsync();
        await using var _ = harness;
        var layout = tab.Layout;
        var editor = Open(tab);
        layout.DockAt(layout.Editor, DockIds.Bottom);
        Ui.Drain();
        var view = EditorView(window);
        var commandLine = window.ActiveView!.CommandInput;

        // The command line has the keyboard: ⌘S (Ctrl+S) and Delete are not the editor's; typed letters are the command line's.
        editor.Add(SettingKind.Alias);
        Assert.True(editor.IsDirty);
        commandLine.Focus();
        Ui.Drain();
        window.KeyPressQwerty(PhysicalKey.S, Primary);
        Ui.Drain();
        Assert.True(editor.IsDirty);

        // The editor has it (its tree): ⌘S saves, ⌘F goes to its search box, typing stays out of the command line.
        FocusTree(view);
        window.KeyPressQwerty(PhysicalKey.S, Primary);
        Ui.Drain();
        Assert.False(editor.IsDirty);
        commandLine.Text = "";
        window.KeyPressQwerty(PhysicalKey.Q, RawInputModifiers.None);
        window.KeyTextInput("q");
        Ui.Drain();
        Assert.Equal("", commandLine.Text);
        window.KeyPressQwerty(PhysicalKey.F, Primary);
        Ui.Drain();
        Assert.Same(view.FindControl<TextBox>("SearchBox"), window.FocusManager?.GetFocusedElement());

        // A menu shortcut the pane runs itself (it is no window's menu bar here): File › Close (⌘W) closes the editor, not the session.
        FocusTree(view);
        window.KeyPressQwerty(PhysicalKey.W, Primary);
        Ui.Drain();
        Assert.False(layout.IsOpen(layout.Editor));
        Assert.Contains(tab, harness.ViewModel.Sessions);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("dark")]
    [InlineData("light")]
    public async Task The_editor_renders_floating_and_docked(string variant)
    {
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        try
        {
            var (harness, tab, window) = await StartAsync(claude: true);
            await using var _ = harness;
            app.RequestedThemeVariant = variant == "dark" ? ThemeVariant.Dark : ThemeVariant.Light; // (after the ThemeName preference's)
            var editor = Open(tab);
            editor.SelectItem(tab.Session!.Profile.Root.FindClass("Food")!.Children.OfType<Alias>().Single());
            Ui.Drain();
            var host = FloatingHost(tab);
            SaveShot(host, $"editor-floating-{variant}.png");
            editor.AskClaudeCommand.Execute(null);
            Ui.Drain();
            SaveShot(host, $"editor-floating-claude-{variant}.png");
            tab.Layout.DockAt(tab.Layout.Editor, DockIds.Bottom);
            Ui.Drain();
            Assert.True(EditorView(window).Bounds.Height > 100);
            SaveShot(window, $"editor-docked-{variant}.png");
            window.Close();
        }
        finally
        {
            app.RequestedThemeVariant = previous;
        }
    }

    private static void SaveShot(TopLevel window, string name)
    {
        Ui.Drain();
        using var frame = window.CaptureRenderedFrame();
        if (frame is not null) TestShots.Save(frame, name);
    }
}
