using System.Windows.Input;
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
        // File › Log…: starts a session log (asks for the file) or, while logging, stops it.
        var log = new NativeMenuItem("Log…")
        {
            Command = vm.ToggleLogCommand,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = vm.IsLogging,
            Gesture = Gesture(Key.L, KeyModifiers.Shift),
        };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsLogging)) log.IsChecked = vm.IsLogging;
        };

        var file = new NativeMenu
        {
            Item("New Session…", vm.NewSessionCommand, Gesture(Key.N)),
            Item("Connect…", vm.ConnectCommand, Gesture(Key.O)),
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
            Item("Paste", new RelayCommand(edit.Paste), Gesture(Key.V)),
            Item("Select All", new RelayCommand(edit.SelectAll), Gesture(Key.A)),
            new NativeMenuItemSeparator(),
            Item("Clear Output", vm.ClearOutputCommand, Gesture(Key.K)),
        };

        var split = new NativeMenuItem("Split Screen Scrollback")
        {
            Command = vm.ToggleSplitScrollbackCommand,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = vm.SplitScrollback,
        };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.SplitScrollback)) split.IsChecked = vm.SplitScrollback;
        };

        var mapperPanel = new NativeMenuItem("Mapper Panel")
        {
            Command = vm.ToggleMapperPanelCommand,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = vm.IsMapperDocked,
            Gesture = Gesture(Key.M, KeyModifiers.Shift),
        };
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainWindowViewModel.IsMapperDocked)) mapperPanel.IsChecked = vm.IsMapperDocked;
        };

        var mapEdit = new NativeMenuItem("Map Edit Mode")
        {
            Command = vm.Mapper.ToggleEditModeCommand,
            ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = vm.Mapper.EditMode,
        };
        vm.Mapper.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MapperViewModel.EditMode)) mapEdit.IsChecked = vm.Mapper.EditMode;
        };

        var view = new NativeMenu
        {
            mapperPanel,
            Item("Mapper Window", vm.ShowMapperCommand, Gesture(Key.M, KeyModifiers.Alt)),
            mapEdit,
            Item("Settings Editor", vm.ShowSettingsEditorCommand, Gesture(Key.E, KeyModifiers.Shift)),
            new NativeMenuItemSeparator(),
            split,
            new NativeMenuItemSeparator(),
            Item("Bigger Text", vm.IncreaseFontSizeCommand, Gesture(Key.OemPlus)),
            Item("Smaller Text", vm.DecreaseFontSizeCommand, Gesture(Key.OemMinus)),
            Item("Actual Size", vm.ResetFontSizeCommand, Gesture(Key.D0)),
        };

        var settings = new NativeMenu
        {
            Item("Settings Editor…", vm.ShowSettingsEditorCommand),
            Item("Mapper Preferences…", vm.Mapper.ShowPreferencesCommand),
        };
        if (!PlatformInfo.IsMacOS)
            settings.Add(Item("Preferences…", vm.ShowPreferencesCommand, Gesture(Key.OemComma)));

        var window = new NativeMenu
        {
            Item("Minimize", new RelayCommand(edit.Minimize), PlatformInfo.IsMacOS ? Gesture(Key.M) : null),
            Item("Zoom", new RelayCommand(edit.Zoom)),
            new NativeMenuItemSeparator(),
            Item("Mapper Window", vm.ShowMapperCommand),
            Item("Settings Editor", vm.ShowSettingsEditorCommand),
        };

        var help = new NativeMenu { Item("aMUD Help", vm.OpenHelpCommand) };
        if (!PlatformInfo.IsMacOS) help.Add(Item("About aMUD", vm.AboutCommand));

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
