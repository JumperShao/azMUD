using System.Windows.Input;
using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;

namespace AzMud.App.Views;

/// <summary>
/// The right-click menu of the package editor's tree, as cMUD's: the same menu on every row (classes too), its items
/// enabled for what the row is.
/// <code>
/// ✓ Enabled
///   ───
///   Open in new tab
///   Show only this Class
///   ───
///   Cut          ⌘X
///   Copy         ⌘C
///   Paste        ⌘V
///   Delete Setting
///   ───
///   Copy to…     ▸   (a tree of the session's and the packages' modules and classes, ✓ OK and ✕ Cancel)
///   Move to…     ▸
///   Export Selection to XML
///   ───
///   Execute script
/// </code>
/// A right-click selects the row, and the items work on the selected setting: with none, only Paste can be enabled.
/// Enabled is checked as the setting is; Paste is enabled while the clipboard holds settings (read as the menu opens);
/// Execute script only for kinds with a script. The shortcuts show ⌘ on macOS and Ctrl elsewhere, as the menu bar's
/// (they are the menu bar's Edit items: the window's keys, not this menu's).
/// </summary>
public static class PackageEditorTreeMenu
{
    /// <summary>The tree's menu for <paramref name="vm"/>; <paramref name="subscription"/> stops it following the editor.</summary>
    public static ContextMenu Build(SettingsEditorViewModel vm, out IDisposable subscription)
    {
        var menu = new ContextMenu();
        menu.Classes.Add("treeMenu");

        var enabled = new MenuItem { Header = "Enabled", ToggleType = MenuItemToggleType.CheckBox, Command = vm.ToggleEnabledCommand };
        var askSeparator = new Separator { IsVisible = vm.IsClaudeAvailable };
        var ask = Item("Ask Claude…", vm.AskClaudeCommand, "EditorIconClaude");
        ask.IsVisible = vm.IsClaudeAvailable;
        var copyTo = Picker(menu, vm, "Copy to…", move: false);
        var moveTo = Picker(menu, vm, "Move to…", move: true);
        foreach (var item in new Control[]
                 {
                     enabled,
                     new Separator(),
                     Item("Open in new tab", vm.OpenInNewTabCommand, "EditorIconOpenTab"),
                     Item("Show only this Class", vm.ShowOnlyThisClassCommand, "EditorIconShowClass"),
                     new Separator(),
                     Item("Cut", vm.CutSettingCommand, "EditorIconCut", PackageEditorMenu.Gesture(Key.X)),
                     Item("Copy", vm.CopySettingCommand, "EditorIconCopy", PackageEditorMenu.Gesture(Key.C)),
                     Item("Paste", vm.PasteHereCommand, "EditorIconPaste", PackageEditorMenu.Gesture(Key.V)),
                     Item("Delete Setting", vm.DeleteCommand, "EditorIconDelete"),
                     new Separator(),
                     copyTo,
                     moveTo,
                     Item("Export Selection to XML", vm.ExportSelectionXmlCommand, "EditorIconExport"),
                     new Separator(),
                     Item("Execute script", vm.ExecuteScriptCommand, "EditorIconExecute"),
                     // azMUD's: only while Claude Code is installed.
                     askSeparator,
                     ask,
                 })
            menu.Items.Add(item);

        // The check mark and the pickers' items follow the selection (and the setting's Enabled while the menu is open).
        SettingNodeViewModel? watched = null;
        void Refresh()
        {
            enabled.IsChecked = vm.Selected?.Enabled == true;
            ask.IsVisible = askSeparator.IsVisible = vm.IsClaudeAvailable;
            copyTo.IsEnabled = moveTo.IsEnabled = vm.Selected is not null;
        }
        void OnNodeChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName is nameof(SettingNodeViewModel.Enabled) or "" or null) Refresh();
        }
        void Watch()
        {
            if (watched is not null) watched.PropertyChanged -= OnNodeChanged;
            watched = vm.Selected;
            if (watched is not null) watched.PropertyChanged += OnNodeChanged;
            Refresh();
        }
        void OnEditorChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SettingsEditorViewModel.Selected)) Watch();
            else if (e.PropertyName == nameof(SettingsEditorViewModel.IsClaudeAvailable)) Refresh();
        }
        vm.PropertyChanged += OnEditorChanged;
        subscription = new PackageEditorMenu.Unsubscriber(() =>
        {
            vm.PropertyChanged -= OnEditorChanged;
            if (watched is not null) watched.PropertyChanged -= OnNodeChanged;
        });
        // Opening comes with a right-click, Opened however the menu is opened.
        void OnOpening()
        {
            Refresh();
            _ = vm.RefreshClipboardStateAsync();
        }
        menu.Opening += (_, _) => OnOpening();
        menu.Opened += (_, _) => OnOpening();
        Watch();
        return menu;
    }

    private static MenuItem Item(string header, ICommand command, string icon, KeyGesture? gesture = null) =>
        new() { Header = header, Command = command, Icon = Icon(icon), InputGesture = gesture };

    private static PathIcon Icon(string key) => new() { Data = SettingKindIcons.Find(key) as Geometry };

    /// <summary>
    /// Copy to… / Move to…: a submenu holding the picker (<see cref="SettingDestinationPicker"/>), made afresh for the
    /// selected setting each time it opens. Its item is only a frame for the picker: clicks in it leave the menu open,
    /// and OK or Cancel close the whole menu.
    /// </summary>
    private static MenuItem Picker(ContextMenu menu, SettingsEditorViewModel vm, string header, bool move)
    {
        // Its own data context only (not the menu's editor) until the submenu opens.
        var view = new SettingDestinationPicker { DataContext = null };
        var host = new MenuItem
        {
            Header = view,
            StaysOpenOnClick = true,
            Template = new FuncControlTemplate<MenuItem>((item, scope) =>
                new ContentPresenter { Name = "PART_HeaderPresenter", [!ContentPresenter.ContentProperty] = item[!HeaderedSelectingItemsControl.HeaderProperty] }
                    .RegisterInNameScope(scope)),
        };
        host.Classes.Add("destinationPicker");
        var picker = new MenuItem { Header = header };
        picker.Items.Add(host);
        picker.SubmenuOpened += (_, e) =>
        {
            if (!ReferenceEquals(e.Source, picker)) return;
            var model = vm.CreateDestinationPicker(move);
            if (model is not null) model.Finished += (_, _) => menu.Close();
            view.DataContext = model;
        };
        return picker;
    }
}
