using System.Windows.Input;
using AzMud.App.Controls;
using AzMud.App.Localization;
using AzMud.App.Services;
using AzMud.App.ViewModels;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.Views;

/// <summary>Package editor menu actions that need the view (the focused text, the find bar), implemented by <see cref="SettingsEditorView"/>.</summary>
public interface IPackageEditorActions
{
    /// <summary>Edit › Undo: the focused text box's or script's own undo, else the editor's (<see cref="SettingsEditorViewModel.Undo"/>).</summary>
    void Undo();

    /// <summary>Edit › Redo.</summary>
    void Redo();

    /// <summary>Edit › Cut: the focused text's selection, else the selected setting (as XML).</summary>
    Task CutAsync();

    Task CopyAsync();

    Task PasteAsync();

    /// <summary>View › Find: the search box.</summary>
    void FocusSearch();

    /// <summary>Editor › Find, Replace: the find bar of the script editor.</summary>
    void FindInScript(bool replace);

    /// <summary>Editor › Find Again.</summary>
    void FindAgainInScript();

    /// <summary>Edit › Insert Colour… (cMUD's colour picker): a colour's name or <c>$RRGGBB</c> at the caret of the focused script or box.</summary>
    Task InsertColorAsync() => Task.CompletedTask;
}

/// <summary>
/// The package editor's menus, laid out as cMUD's Package Editor menus (File, Edit, View, Editor, Help). As
/// <see cref="MainMenu"/>: a NativeMenu whose items are bound to the view model's commands, with check marks refreshed as
/// a menu opens. It is the macOS menu bar while the editor has a floating window (or the keyboard, docked in a session's
/// window: <see cref="FocusedPaneMenuBar"/>), and the pane's own menu row (<see cref="PaneMenuItems"/>) otherwise and on
/// Windows and Linux; the pane runs the items' shortcuts itself while it has the keyboard
/// (<see cref="SettingsEditorView.HandleKey"/>).
/// </summary>
/// <remarks>
/// <para>Shortcuts keep to keys the script editors do not need: ⌘ on macOS, Ctrl elsewhere, and Delete Setting has none
/// (the Delete key deletes in the tree only). cMUD's F3–F11 (View › Show's kinds) are handled by the pane, not given
/// to these items: as menu key equivalents macOS would take them from a macro's key box.</para>
/// <para>cMUD items azMUD does not have are left out rather than shown disabled: View Package, New child setting, Reset
/// Priorities and Refresh Script (what cMUD does with them is not documented), Edit › Options (it is about cMUD's class
/// panel), View › Toolbars › Customize, View › Panels › Show dock panels and Class panel (the editor's panels do not
/// dock and there is no class panel) and View › Show › Styles (azMUD has no style settings).</para>
/// </remarks>
public static class PackageEditorMenu
{
    private static readonly KeyModifiers Primary = PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;

    /// <summary>
    /// The menus of <paramref name="vm"/>; <paramref name="subscription"/> stops their check marks following the editor
    /// (dispose it when the menus go).
    /// </summary>
    public static NativeMenu Build(SettingsEditorViewModel vm, IPackageEditorActions view, out IDisposable subscription)
    {
        var checks = new List<(NativeMenuItem Item, Func<bool> Value)>();
        NativeMenuItem Check(string header, ICommand command, Func<bool> value, object? parameter = null, bool radio = false, KeyGesture? gesture = null)
        {
            var item = new NativeMenuItem(header)
            {
                Command = command, CommandParameter = parameter, Gesture = gesture, IsChecked = value(),
                ToggleType = radio ? MenuItemToggleType.Radio : MenuItemToggleType.CheckBox,
            };
            checks.Add((item, value));
            return item;
        }
        void RefreshChecks()
        {
            foreach (var (item, value) in checks) item.IsChecked = value();
        }
        NativeMenu Menu(params NativeMenuItemBase[] items)
        {
            var menu = new NativeMenu();
            foreach (var item in items) menu.Add(item);
            menu.Opening += (_, _) => RefreshChecks();
            return menu;
        }
        NativeMenuItem New(string header, SettingKind kind) => new(header) { Command = vm.AddCommand, CommandParameter = kind };
        NativeMenuItem NewObject(string header, ClassObjectType type) => new(header) { Command = vm.AddObjectCommand, CommandParameter = type };
        NativeMenuItem Show(string header, SettingKind? kind) =>
            Check(header, vm.ShowKindCommand, () => vm.IsShowingOnly(kind), kind?.ToString() ?? "All", radio: true);
        NativeMenuItemSeparator Separator() => new();
        var editor = vm.EditorSettings;

        // ---------------------------------------------------------------- File
        var file = Menu(
            Item("New Package…", vm.NewPackageCommand),
            // cMUD's Open loads a package file into its own tab (azMUD's Load Package…).
            Item("Open…", vm.LoadPackageCommand, Gesture(Key.O)),
            Item("Save", vm.SaveCommand, Gesture(Key.S)),
            Item("Save Package As…", vm.SavePackageAsCommand),
            Separator(),
            // cMUD's Remove Package takes the package off the session's list (azMUD's Unload).
            Item("Remove Package", vm.UnloadPackageCommand),
            Separator(),
            Item("Import XML…", vm.ImportXmlCommand),
            Item("Export XML (All)…", vm.ExportAllXmlCommand),
            Separator(),
            Item("Compatibility Report", vm.ShowCompatibilityReportCommand),
            Separator(),
            Item("Close", vm.CloseCommand, Gesture(Key.W)));

        // ---------------------------------------------------------------- Edit
        // Ask Claude… only while Claude Code is installed (hidden, not disabled, otherwise).
        var askClaude = new NativeMenuItem("Ask Claude…") { Command = vm.AskClaudeCommand, IsVisible = vm.IsClaudeAvailable };
        var askClaudeSeparator = new NativeMenuItemSeparator { IsVisible = vm.IsClaudeAvailable };
        var newMenu = Menu(
            New("New class", SettingKind.Class),
            Separator(),
            New("New Alias", SettingKind.Alias),
            New("New Variable", SettingKind.Variable),
            New("New Function", SettingKind.Function),
            New("New Path", SettingKind.Path),
            New("New Trigger", SettingKind.Trigger),
            New("New Button", SettingKind.Button),
            New("New Menu", SettingKind.Menu),
            New("New Statusbar", SettingKind.StatusBar),
            New("New Event", SettingKind.Event),
            New("New Direction", SettingKind.Direction),
            Separator(),
            // azMUD's other kinds (cMUD's New menu leaves them to the toolbar).
            New("New Macro", SettingKind.Macro),
            New("New Alarm", SettingKind.Alarm),
            New("New Gauge", SettingKind.Gauge),
            New("New Tab Word", SettingKind.TabWord),
            New("New Location", SettingKind.Location),
            Separator(),
            NewObject("New Window", ClassObjectType.Window),
            NewObject("New Module", ClassObjectType.Module),
            NewObject("New Map Module", ClassObjectType.Map));
        var edit = Menu(
            // ⌘Z / ⇧⌘Z (cMUD's Ctrl-Z / Ctrl-Y): a focused text box or script undoes its own typing; elsewhere the editor's steps.
            Item("Undo", new RelayCommand(view.Undo), Gesture(Key.Z)),
            Item("Redo", new RelayCommand(view.Redo), Gesture(Key.Z, KeyModifiers.Shift)),
            Separator(),
            Item("Cut", new AsyncRelayCommand(view.CutAsync), Gesture(Key.X)),
            Item("Copy", new AsyncRelayCommand(view.CopyAsync), Gesture(Key.C)),
            Item("Paste", new AsyncRelayCommand(view.PasteAsync), Gesture(Key.V)),
            Item("Insert Colour…", new AsyncRelayCommand(view.InsertColorAsync)),
            Separator(),
            Check("Enabled", vm.ToggleEnabledCommand, () => vm.Selected?.Enabled == true),
            Item("Export Selection to XML…", vm.ExportSelectionXmlCommand),
            Submenu("New", newMenu),
            Item("Delete Setting", vm.DeleteCommand),
            Separator(),
            Item("Package Properties…", vm.ShowPackagePropertiesCommand),
            askClaudeSeparator,
            askClaude);

        // ---------------------------------------------------------------- View
        var toolbars = Menu(
            Check("Filter", vm.ToggleFilterToolbarCommand, () => vm.ShowFilterToolbar),
            Check("Main Toolbar", vm.ToggleMainToolbarCommand, () => vm.ShowMainToolbar),
            Check("Search", vm.ToggleSearchToolbarCommand, () => vm.ShowSearchToolbar),
            Check("Packages", vm.TogglePackagesToolbarCommand, () => vm.ShowPackagesToolbar),
            Check("Save Change", vm.ToggleSaveToolbarCommand, () => vm.ShowSaveToolbar));
        var panels = Menu(
            Check("Tree panel", vm.ToggleTreePanelCommand, () => vm.ShowTreePanel),
            Check("Editor panel", vm.ToggleEditorPanelCommand, () => vm.ShowEditorPanel));
        var show = Menu(
            Show("All", null),
            Check("Show only this class", vm.ToggleShowOnlyThisClassCommand, () => vm.CurrentClass is not null),
            Separator(),
            Show("Classes", SettingKind.Class),
            Show("Aliases", SettingKind.Alias),
            Show("Variables", SettingKind.Variable),
            Show("Functions", SettingKind.Function),
            Show("Paths", SettingKind.Path),
            Show("Triggers", SettingKind.Trigger),
            Show("Alarms", SettingKind.Alarm),
            Show("Events", SettingKind.Event),
            Show("Macros", SettingKind.Macro),
            Show("Buttons", SettingKind.Button),
            Show("Menus", SettingKind.Menu),
            Separator(),
            Show("Status Lines", SettingKind.StatusBar),
            Show("Gauges", SettingKind.Gauge),
            Show("Directions", SettingKind.Direction),
            Show("Locations", SettingKind.Location),
            Show("Tab Words", SettingKind.TabWord));
        var viewMenu = Menu(
            Item("Find", new RelayCommand(view.FocusSearch), Gesture(Key.F)),
            Separator(),
            // Through the settings reached by ⌘-clicking names in scripts (azMUD's; cMUD's editor has the links, not the menu items).
            Item("Back", vm.GoBackCommand, Gesture(Key.OemOpenBrackets)),
            Item("Forward", vm.GoForwardCommand, Gesture(Key.OemCloseBrackets)),
            Separator(),
            // cMUD's Group by class: the settings in their class folders (off: a flat list), the filter bar's top button.
            Check("Group by class", vm.ToggleClassFoldersCommand, () => vm.ShowClassFolders),
            Submenu("Toolbars", toolbars),
            Submenu("Panels", panels),
            Separator(),
            Submenu("Show", show),
            // A choice (or neither: the settings' own order), so radio items.
            Check("Sort by Name", vm.SortByCommand, () => vm.SortOrder == TreeSortOrder.Name, TreeSortOrder.Name, radio: true),
            Check("Sort by Priority", vm.SortByCommand, () => vm.SortOrder == TreeSortOrder.Priority, TreeSortOrder.Priority, radio: true),
            Separator(),
            Check("Use script wizard", vm.ToggleScriptWizardCommand, () => vm.UseScriptWizard),
            Check("Show hidden classes", vm.ToggleHiddenCommand, () => vm.ShowHidden),
            Check("Show default packages", vm.ToggleDefaultPackagesCommand, () => vm.ShowDefaultPackages),
            // cMUD's options panels: the More/Less panel under the editor.
            Check("Show options panels", vm.ToggleOptionsPanelCommand, () => vm.IsMorePanelVisible),
            Check("Show advanced tabs", vm.ToggleAdvancedTabsCommand, () => vm.ShowAdvancedTabs),
            Separator(),
            Check("Auto Update", vm.ToggleAutoUpdateCommand, () => vm.AutoUpdate),
            Item("Restore default layout", vm.RestoreDefaultLayoutCommand),
            Item("Refresh", vm.RefreshCommand));

        // ---------------------------------------------------------------- Editor
        var editorMenu = Menu(
            Item("Load script from file…", vm.LoadScriptFromFileCommand),
            Item("Save script to file…", vm.SaveScriptToFileCommand),
            Separator(),
            // cMUD's Ctrl-M; on macOS ⌘M is Minimize, so it has no shortcut there.
            Item("Reformat script", vm.ReformatScriptCommand, PlatformInfo.IsMacOS ? null : Gesture(Key.M)),
            Item("Check syntax", vm.CheckSyntaxCommand, Gesture(Key.K)),
            // cMUD's Ctrl-L.
            Item("Check spelling…", vm.CheckSpellingCommand, Gesture(Key.L)),
            Item("Execute script", vm.ExecuteScriptCommand),
            Separator(),
            Item("Find…", new RelayCommand(() => view.FindInScript(replace: false)), Gesture(Key.F, KeyModifiers.Shift)),
            Item("Find Again", new RelayCommand(view.FindAgainInScript), Gesture(Key.G)),
            Item("Replace…", new RelayCommand(() => view.FindInScript(replace: true)),
                PlatformInfo.IsMacOS ? Gesture(Key.F, KeyModifiers.Alt) : Gesture(Key.H)),
            Separator(),
            Check("Auto spell checking", editor.ToggleAutoSpellCheckingCommand, () => editor.AutoSpellChecking),
            Check("Syntax Highlighting", editor.ToggleSyntaxHighlightingCommand, () => editor.SyntaxHighlighting),
            Separator(),
            Check("Show code completion", editor.ToggleShowCompletionCommand, () => editor.ShowCompletion),
            Check("Show syntax tips", editor.ToggleShowSyntaxTipsCommand, () => editor.ShowSyntaxTips),
            Check("Show line numbers", editor.ToggleShowLineNumbersCommand, () => editor.ShowLineNumbers),
            Check("Show folding", editor.ToggleShowFoldingCommand, () => editor.ShowFolding),
            Check("Word wrap", editor.ToggleWordWrapCommand, () => editor.WordWrap));

        // ---------------------------------------------------------------- Help
        var help = Menu(
            Item("Contents", vm.ShowHelpContentsCommand),
            new NativeMenuItem("Getting Started") { Command = vm.ShowOnlineHelpCommand, CommandParameter = "Getting Started" },
            new NativeMenuItem("Package Editor") { Command = vm.ShowOnlineHelpCommand, CommandParameter = "Package Editor" });

        // Check marks also follow changes made while a menu is closed (the pane's menu row shows them at once).
        void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            RefreshChecks();
            if (e.PropertyName is nameof(SettingsEditorViewModel.IsClaudeAvailable) or null or "")
                askClaude.IsVisible = askClaudeSeparator.IsVisible = vm.IsClaudeAvailable;
        }
        vm.PropertyChanged += OnChanged;
        editor.PropertyChanged += OnChanged;
        subscription = new Unsubscriber(() =>
        {
            vm.PropertyChanged -= OnChanged;
            editor.PropertyChanged -= OnChanged;
        });

        NativeMenu bar =
        [
            Submenu("File", file),
            Submenu("Edit", edit),
            Submenu("View", viewMenu),
            Submenu("Editor", editorMenu),
            Submenu("Help", help),
        ];
        UiLanguage.Localize(bar);
        return bar;
    }

    /// <summary>Runs its action once, when disposed.</summary>
    internal sealed class Unsubscriber(Action action) : IDisposable
    {
        private Action? _action = action;

        public void Dispose() => Interlocked.Exchange(ref _action, null)?.Invoke();
    }

    /// <summary>A shortcut with ⌘ on macOS, Ctrl elsewhere (shown as ⌘X / Ctrl+X; the tree's right-click menu too).</summary>
    internal static KeyGesture Gesture(Key key, KeyModifiers extra = KeyModifiers.None) => new(key, Primary | extra);

    private static NativeMenuItem Item(string header, ICommand command, KeyGesture? gesture = null) =>
        new(UiLanguage.T(header)) { Command = command, Gesture = gesture };

    private static NativeMenuItem Submenu(string header, NativeMenu menu) => new(UiLanguage.T(header)) { Menu = menu };
}
