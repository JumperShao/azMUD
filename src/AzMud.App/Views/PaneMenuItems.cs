using Avalonia.Controls;
using Avalonia.Threading;

namespace AzMud.App.Views;

/// <summary>
/// A pane's own menu row (an Avalonia <see cref="Menu"/>) showing a <see cref="NativeMenu"/>: the package editor's menus
/// while they are not the macOS menu bar's (docked in a session's window, and on Windows and Linux). One
/// <see cref="MenuItem"/> per native item (header, shortcut shown, command and parameter, check or radio mark, enabled,
/// visible; separators and submenus as they are), kept in step with the native items as they change, so the native menu
/// stays the one definition.
/// </summary>
/// <remarks>
/// The shortcuts are only shown (<see cref="MenuItem.InputGesture"/>), not registered as hot keys: those would act in the
/// whole window, the session's command line included. The pane runs them itself while it has the keyboard
/// (<see cref="SettingsEditorView.HandleKey"/>).
/// </remarks>
internal static class PaneMenuItems
{
    /// <summary>Fills <paramref name="row"/> with <paramref name="menu"/>'s items (replacing what it had).</summary>
    public static void Fill(Menu row, NativeMenu menu)
    {
        row.Items.Clear();
        foreach (var item in menu.Items) row.Items.Add(Build(item));
    }

    private static Control Build(NativeMenuItemBase source)
    {
        if (source is NativeMenuItemSeparator separator)
        {
            var line = new Separator { IsVisible = separator.IsVisible };
            separator.PropertyChanged += (_, e) =>
            {
                if (e.Property == NativeMenuItem.IsVisibleProperty) line.IsVisible = separator.IsVisible;
            };
            return line;
        }
        var native = (NativeMenuItem)source;
        var item = new MenuItem();
        void Sync()
        {
            item.Header = native.Header;
            item.InputGesture = native.Gesture;
            item.Command = native.Command;
            item.CommandParameter = native.CommandParameter;
            item.ToggleType = native.ToggleType;
            item.IsChecked = native.IsChecked;
            item.IsVisible = native.IsVisible;
            item.IsEnabled = native.IsEnabled;
            ToolTip.SetTip(item, native.ToolTip);
        }
        Sync();
        native.PropertyChanged += (_, e) =>
        {
            if (e.Property != NativeMenuItem.MenuProperty) Sync();
        };
        // (Check marks follow the editor as it changes: PackageEditorMenu refreshes them, not only as a menu opens.)
        if (native.Menu is { } submenu)
            foreach (var child in submenu.Items) item.Items.Add(Build(child));
        else
        {
            // A check item's mark is the native item's (the command changes it), not the one the click toggles.
            item.Click += (_, _) => Dispatcher.UIThread.Post(() => item.IsChecked = native.IsChecked);
        }
        return item;
    }
}
