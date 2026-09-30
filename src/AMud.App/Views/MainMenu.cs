using System.Windows.Input;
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

    public static NativeMenu BuildWindowMenu(MainWindowViewModel vm, IEditActions edit)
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
            Item("Reconnect", vm.ReconnectCommand, Gesture(Key.R)),
            Item("Disconnect", vm.DisconnectCommand, Gesture(Key.D, KeyModifiers.Shift)),
            new NativeMenuItemSeparator(),
            Item("Import cMUD/zMUD Settings…", vm.ImportSettingsCommand),
            Item("Import Map…", vm.ImportMapCommand),
            new NativeMenuItemSeparator(),
            Item("Open Map…", vm.OpenMapCommand),
            Item("New Map…", vm.NewMapCommand),
            Item("Save Map", vm.SaveMapCommand, Gesture(Key.S, KeyModifiers.Alt)),
            new NativeMenuItemSeparator(),
            log,
            Item("Save Scrollback…", vm.SaveScrollbackCommand, Gesture(Key.S, KeyModifiers.Shift)),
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
            Item("Paste", new RelayCommand(edit.Paste), Gesture(Key.V)),
            Item("Select All", new RelayCommand(edit.SelectAll), Gesture(Key.A)),
            new NativeMenuItemSeparator(),
            Item("Find…", vm.OpenFindCommand, Gesture(Key.F)),
            Item("Find Next", vm.FindNextCommand, Gesture(Key.G)),
            Item("Find Previous", vm.FindPreviousCommand, Gesture(Key.G, KeyModifiers.Shift)),
            new NativeMenuItemSeparator(),
            Item("Clear Output", vm.ClearOutputCommand, Gesture(Key.K)),
        };

        var view = new NativeMenu
        {
            Check("Mapper Panel", vm.ToggleMapperPanelCommand, nameof(MainWindowViewModel.IsMapperDocked), () => vm.IsMapperDocked, Gesture(Key.M, KeyModifiers.Shift)),
            Item("Mapper Window", vm.ShowMapperCommand, Gesture(Key.M, KeyModifiers.Alt)),
            Check("Map Edit Mode", vm.ToggleMapEditModeCommand, nameof(MainWindowViewModel.MapEditMode), () => vm.MapEditMode),
            Item("Settings Editor", vm.ShowSettingsEditorCommand, Gesture(Key.E, KeyModifiers.Shift)),
            new NativeMenuItemSeparator(),
            Check("Split Screen Scrollback", vm.ToggleSplitScrollbackCommand, nameof(MainWindowViewModel.SplitScrollback), () => vm.SplitScrollback),
            Check("Freeze Output", vm.ToggleFreezeCommand, nameof(MainWindowViewModel.IsFrozen), () => vm.IsFrozen),
            Check("Lua Command Line (Ctrl+`)", vm.ToggleLuaModeCommand, nameof(MainWindowViewModel.IsLuaMode), () => vm.IsLuaMode),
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
        };
        if (!PlatformInfo.IsMacOS)
            settings.Add(Item("Preferences…", vm.ShowPreferencesCommand, Gesture(Key.OemComma)));

        var window = new NativeMenu
        {
            Item("Minimize", new RelayCommand(edit.Minimize), PlatformInfo.IsMacOS ? Gesture(Key.M) : null),
            Item("Zoom", new RelayCommand(edit.Zoom)),
            new NativeMenuItemSeparator(),
            Item("Next Session", vm.NextSessionCommand, Gesture(Key.OemCloseBrackets, KeyModifiers.Shift)),
            Item("Previous Session", vm.PreviousSessionCommand, Gesture(Key.OemOpenBrackets, KeyModifiers.Shift)),
            new NativeMenuItemSeparator(),
            Item("Mapper Window", vm.ShowMapperCommand),
            Item("Settings Editor", vm.ShowSettingsEditorCommand),
            Item("Script Debugger", vm.ShowDebuggerCommand, Gesture(Key.D, KeyModifiers.Alt)),
        };

        var help = new NativeMenu
        {
            Item("Command Reference", vm.OpenHelpCommand, PlatformInfo.IsMacOS ? Gesture(Key.OemQuestion, KeyModifiers.Shift) : new KeyGesture(Key.F1)),
        };
        if (!PlatformInfo.IsMacOS) help.Add(Item("About aMUD", vm.AboutCommand));

        vm.PropertyChanged += (_, e) =>
        {
            foreach (var (item, property, value) in checks)
                if (e.PropertyName == property || e.PropertyName == nameof(MainWindowViewModel.Active)) item.IsChecked = value();
        };

        return
        [
            Submenu("File", file),
            Submenu("Edit", editMenu),
            Submenu("View", view),
            Submenu("Settings", settings),
            Submenu("Window", window),
            Submenu("Help", help),
        ];
    }

    private static KeyGesture Gesture(Key key, KeyModifiers extra = KeyModifiers.None) => new(key, Primary | extra);

    private static NativeMenuItem Item(string header, ICommand command, KeyGesture? gesture = null) =>
        new(header) { Command = command, Gesture = gesture };

    private static NativeMenuItem Submenu(string header, NativeMenu menu) => new(header) { Menu = menu };
}
