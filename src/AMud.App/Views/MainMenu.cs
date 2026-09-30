using System.Windows.Input;
using AMud.App.Docking;
using AMud.App.Output;
using AMud.App.Services;
using AMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;

namespace AMud.App.Views;

/// <summary>Edit-menu actions that need the view (clipboard, focus), implemented by <see cref="MainWindow"/>.</summary>
public interface IEditActions
{
    void Cut();
    Task CopyAsync();
    /// <summary>Copies the output selection with its colours (HTML or ANSI).</summary>
    Task CopyAsync(AMud.App.Output.OutputCopyFormat format);
    /// <summary>Copies the output selection as text, each line with its timestamp.</summary>
    Task CopyWithTimestampsAsync();
    void Paste();
    void SelectAll();
    void Minimize();
    void Zoom();
}

/// <summary>
/// Builds the native (macOS global) menu bar. On Windows/Linux the same menu is rendered in-window by
/// <see cref="NativeMenuBar"/>. Items are bound to view-model commands directly (NativeMenu isn't in the
/// visual tree, so there's no DataContext to bind against).
/// </summary>
public static class MainMenu
{
    private static readonly KeyModifiers Primary = PlatformInfo.IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;

    /// <summary>macOS application menu (the "aMUD" menu): About, Preferences. Avalonia adds Hide/Quit.</summary>
    public static NativeMenu BuildApplicationMenu(MainWindowViewModel vm) =>
    [
        Item("About aMUD", vm.AboutCommand),
        new NativeMenuItemSeparator(),
        Item("Preferences…", vm.ShowPreferencesCommand, new KeyGesture(Key.OemComma, Primary)),
    ];

    /// <summary>
    /// The window menu bar (File … Help). A floating tool window gets its own copy (macOS shows the key window's menu),
    /// which stops following the view model when <paramref name="lifetime"/> closes.
    /// </summary>
    public static NativeMenu BuildWindowMenu(MainWindowViewModel vm, IEditActions edit, Window? lifetime = null)
    {
        // Check marks follow the view model (the active tab's state, the display settings).
        var checks = new List<(NativeMenuItem Item, string Property, Func<bool> Value)>();
        NativeMenuItem Check(string header, ICommand command, string property, Func<bool> value, KeyGesture? gesture = null)
        {
            var item = new NativeMenuItem(header) { Command = command, ToggleType = MenuItemToggleType.CheckBox, IsChecked = value(), Gesture = gesture };
            checks.Add((item, property, value));
            return item;
        }

        // File › Log…: starts a session log (asks for the file) or, while logging, stops it.
        var log = Check("Log…", vm.ToggleLogCommand, nameof(MainWindowViewModel.IsLogging), () => vm.IsLogging, Gesture(Key.L, KeyModifiers.Shift));

        var file = new NativeMenu
        {
            Item("New Session…", vm.NewSessionCommand, Gesture(Key.N)),
            Item("Connect…", vm.ConnectCommand, Gesture(Key.O)),
            Item("Close Session", vm.CloseSessionCommand, Gesture(Key.W)),
            // Ctrl+R is cMUD's parse toggle, so on Windows and Linux Reconnect takes Ctrl+Shift+R.
            Item("Reconnect", vm.ReconnectCommand, PlatformInfo.IsMacOS ? Gesture(Key.R) : Gesture(Key.R, KeyModifiers.Shift)),
            Item("Disconnect", vm.DisconnectCommand, Gesture(Key.D, KeyModifiers.Shift)),
            Item("Save Session As…", vm.SaveSessionAsCommand),
            new NativeMenuItemSeparator(),
            Item("Import cMUD/zMUD Settings…", vm.ImportSettingsCommand),
            Item("Import Map…", vm.ImportMapCommand),
            Item("Export Settings…", vm.ExportSettingsCommand),
            new NativeMenuItemSeparator(),
            Item("Open Map…", vm.OpenMapCommand),
            Item("New Map…", vm.NewMapCommand),
            Item("Save Map", vm.SaveMapCommand, Gesture(Key.S, KeyModifiers.Alt)),
            Item("Export Map Image…", vm.ExportMapImageCommand),
            new NativeMenuItemSeparator(),
            log,
            Item("Save Scrollback…", vm.SaveScrollbackCommand, Gesture(Key.S, KeyModifiers.Shift)),
            Item("View Log…", vm.ViewLogCommand),
        };
        if (!PlatformInfo.IsMacOS)
        {
            // On macOS Quit lives in the application menu.
            file.Add(new NativeMenuItemSeparator());
            file.Add(Item("Quit", vm.QuitCommand, Gesture(Key.Q)));
        }

        var editMenu = new NativeMenu
        {
            Item("Cut", new RelayCommand(edit.Cut), Gesture(Key.X)),
            Item("Copy", new AsyncRelayCommand(edit.CopyAsync), Gesture(Key.C)),
            Item("Copy as HTML", new AsyncRelayCommand(() => edit.CopyAsync(OutputCopyFormat.Html)), Gesture(Key.C, KeyModifiers.Shift)),
            Item("Copy with ANSI Colours", new AsyncRelayCommand(() => edit.CopyAsync(OutputCopyFormat.Ansi))),
            Item("Copy with Timestamps", new AsyncRelayCommand(edit.CopyWithTimestampsAsync)),
            Item("Paste", new RelayCommand(edit.Paste), Gesture(Key.V)),
            Item("Select All", new RelayCommand(edit.SelectAll), Gesture(Key.A)),
            new NativeMenuItemSeparator(),
            Item("Find…", vm.OpenFindCommand, Gesture(Key.F)),
            Item("Find Next", vm.FindNextCommand, Gesture(Key.G)),
            Item("Find Previous", vm.FindPreviousCommand, Gesture(Key.G, KeyModifiers.Shift)),
            new NativeMenuItemSeparator(),
            // Ctrl+K is cMUD's syntax check, so on Windows and Linux Clear Output takes cMUD's Ctrl+J ("clear window").
            Item("Clear Output", vm.ClearOutputCommand, PlatformInfo.IsMacOS ? Gesture(Key.K) : Gesture(Key.J)),
        };

        // View › Panels (open/close) and View › Float Panel (float/dock): the active tab's tools, rebuilt as they change.
        var panels = new NativeMenu();
        var floating = new NativeMenu();
        void RebuildPanels()
        {
            var layout = vm.Active.Layout;
            panels.Items.Clear();
            floating.Items.Clear();
            var named = false;
            foreach (var tool in layout.Tools)
            {
                if (tool is NamedWindowTool && !named)
                {
                    named = true;
                    panels.Items.Add(new NativeMenuItemSeparator());
                    floating.Items.Add(new NativeMenuItemSeparator());
                }
                panels.Items.Add(new NativeMenuItem(tool.MenuTitle)
                {
                    Command = vm.TogglePanelCommand, CommandParameter = tool.Id,
                    ToggleType = MenuItemToggleType.CheckBox, IsChecked = layout.IsEnabled(tool),
                });
                floating.Items.Add(new NativeMenuItem(tool.MenuTitle)
                {
                    Command = vm.ToggleFloatPanelCommand, CommandParameter = tool.Id,
                    ToggleType = MenuItemToggleType.CheckBox, IsChecked = layout.IsFloating(tool),
                });
            }
        }
        RebuildPanels();

        var view = new NativeMenu
        {
            Check("Mapper", vm.ToggleMapperPanelCommand, nameof(MainWindowViewModel.IsMapperVisible), () => vm.IsMapperVisible, Gesture(Key.M, KeyModifiers.Shift)),
            Item("Mapper Window", vm.FloatMapperCommand, Gesture(Key.M, KeyModifiers.Alt)),
            Check("Map Edit Mode", vm.ToggleMapEditModeCommand, nameof(MainWindowViewModel.MapEditMode), () => vm.MapEditMode),
            Item("Settings Editor", vm.ShowSettingsEditorCommand, Gesture(Key.E, KeyModifiers.Shift)),
            new NativeMenuItemSeparator(),
            Submenu("Panels", panels),
            Submenu("Float Panel", floating),
            Item("Dock Floating Panels", vm.DockAllPanelsCommand),
            Item("Reset Layout", vm.ResetLayoutCommand),
            Item("Load Layout…", vm.LoadLayoutCommand),
            Item("Save Layout As…", vm.SaveLayoutAsCommand),
            Item("Save Layout as Default", vm.SaveDefaultLayoutCommand),
            Item("Import cMUD Layout…", vm.ImportCmudLayoutCommand),
            new NativeMenuItemSeparator(),
            Check("Split Screen Scrollback", vm.ToggleSplitScrollbackCommand, nameof(MainWindowViewModel.SplitScrollback), () => vm.SplitScrollback),
            Check("Freeze Output", vm.ToggleFreezeCommand, nameof(MainWindowViewModel.IsFrozen), () => vm.IsFrozen),
            Check("Timestamps", vm.ToggleTimestampsCommand, nameof(MainWindowViewModel.ShowTimestamps), () => vm.ShowTimestamps, Gesture(Key.T, KeyModifiers.Alt)),
            Check("Lua Command Line (Ctrl+`)", vm.ToggleLuaModeCommand, nameof(MainWindowViewModel.IsLuaMode), () => vm.IsLuaMode),
            Check("Parse Commands (Ctrl+R)", vm.ToggleParsingCommand, nameof(MainWindowViewModel.IsParsing), () => vm.IsParsing),
            Check("Sounds", vm.ToggleSoundsCommand, nameof(MainWindowViewModel.SoundsOn), () => vm.SoundsOn),
            new NativeMenuItemSeparator(),
            Item("Bigger Text", vm.IncreaseFontSizeCommand, Gesture(Key.OemPlus)),
            Item("Smaller Text", vm.DecreaseFontSizeCommand, Gesture(Key.OemMinus)),
            Item("Actual Size", vm.ResetFontSizeCommand, Gesture(Key.D0)),
        };

        var settings = new NativeMenu
        {
            Item("Settings Editor…", vm.ShowSettingsEditorCommand),
            Item("Mapper Preferences…", vm.ShowMapperPreferencesCommand),
            Item("Set Up Auto-Login…", vm.DetectLoginCommand),
            Item("MSP Sounds…", vm.ShowSoundListCommand),
        };
        if (!PlatformInfo.IsMacOS)
            settings.Add(Item("Preferences…", vm.ShowPreferencesCommand, Gesture(Key.OemComma)));

        var tools = new NativeMenu
        {
            Item("Check Scripts…", vm.CheckScriptsCommand),
            new NativeMenuItemSeparator(),
            // cMUD's quick-create keys (Ctrl-Y, Ctrl-A, Ctrl-K, Ctrl-E): menu commands, since plain Ctrl letters are macros.
            Item("Make Trigger from Selection…", vm.MakeTriggerCommand),
            Item("Make Alias…", vm.MakeAliasCommand),
            Item("Define Macro…", vm.DefineMacroCommand),
            Item("Record Path", vm.RecordPathCommand),
        };

        var window = new NativeMenu
        {
            Item("Minimize", new RelayCommand(edit.Minimize), PlatformInfo.IsMacOS ? Gesture(Key.M) : null),
            Item("Zoom", new RelayCommand(edit.Zoom)),
            new NativeMenuItemSeparator(),
            Item("Next Session", vm.NextSessionCommand, Gesture(Key.OemCloseBrackets, KeyModifiers.Shift)),
            Item("Previous Session", vm.PreviousSessionCommand, Gesture(Key.OemOpenBrackets, KeyModifiers.Shift)),
            new NativeMenuItemSeparator(),
            Item("Mapper Window", vm.FloatMapperCommand),
            Item("Settings Editor", vm.ShowSettingsEditorCommand),
            Item("Script Debugger", vm.ShowDebuggerCommand, Gesture(Key.D, KeyModifiers.Alt)),
        };

        var help = new NativeMenu
        {
            Item("Command Reference", vm.OpenHelpCommand, PlatformInfo.IsMacOS ? Gesture(Key.OemQuestion, KeyModifiers.Shift) : new KeyGesture(Key.F1)),
        };
        if (!PlatformInfo.IsMacOS) help.Add(Item("About aMUD", vm.AboutCommand));

        void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            foreach (var (item, property, value) in checks)
                if (e.PropertyName == property || e.PropertyName == nameof(MainWindowViewModel.Active)) item.IsChecked = value();
        }
        void OnPanelsChanged(object? sender, EventArgs e)
        {
            RebuildPanels();
            foreach (var (item, _, value) in checks) item.IsChecked = value();
        }
        vm.PropertyChanged += OnPropertyChanged;
        vm.PanelsChanged += OnPanelsChanged;
        if (lifetime is not null)
            lifetime.Closed += (_, _) =>
            {
                vm.PropertyChanged -= OnPropertyChanged;
                vm.PanelsChanged -= OnPanelsChanged;
            };

        return
        [
            Submenu("File", file),
            Submenu("Edit", editMenu),
            Submenu("View", view),
            Submenu("Settings", settings),
            Submenu("Tools", tools),
            Submenu("Window", window),
            Submenu("Help", help),
        ];
    }

    private static KeyGesture Gesture(Key key, KeyModifiers extra = KeyModifiers.None) => new(key, Primary | extra);

    private static NativeMenuItem Item(string header, ICommand command, KeyGesture? gesture = null) =>
        new(header) { Command = command, Gesture = gesture };

    private static NativeMenuItem Submenu(string header, NativeMenu menu) => new(header) { Menu = menu };
}
