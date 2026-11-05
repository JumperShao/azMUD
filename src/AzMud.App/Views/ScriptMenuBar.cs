using AzMud.App.Controls;
using AzMud.App.ViewModels;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.Views;

/// <summary>
/// The menu bar's Scripts menu: the active session's #MENU items and menu classes (<see cref="MainWindowViewModel.ScriptMenu"/>),
/// placed before the Window menu. cMUD puts menu objects on its main menu and toolbars with its Customize feature; azMUD
/// has no menu customising, so the script-defined menus get a menu of their own, shown only while the session has some.
/// </summary>
/// <remarks>
/// The menu is rebuilt when the active tab changes, when its menu items, classes or buttons change
/// (<see cref="MainWindowViewModel.ScriptMenusChanged"/>), and as it opens, so captions such as <c>HP @hp</c> are expanded
/// with the variables' values then.
/// </remarks>
public static class ScriptMenuBar
{
    /// <summary>The top-level menu's title.</summary>
    public const string Header = "Scripts";

    /// <summary>Adds the Scripts menu to <paramref name="bar"/> and keeps it up to date until <paramref name="lifetime"/> closes.</summary>
    public static void Attach(MainWindowViewModel vm, NativeMenu bar, Window? lifetime = null)
    {
        var menu = new NativeMenu();
        var top = new NativeMenuItem(Header) { Menu = menu };
        void Rebuild()
        {
            var entries = vm.ScriptMenu();
            Fill(menu, entries);
            var index = bar.Items.IndexOf(top);
            if (entries.Count == 0)
            {
                if (index >= 0) bar.Items.RemoveAt(index);
            }
            else if (index < 0) bar.Items.Insert(Place(bar), top);
        }
        Rebuild();
        menu.Opening += (_, _) => Fill(menu, vm.ScriptMenu());

        void OnChanged(object? sender, EventArgs e) => Rebuild();
        void OnPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MainWindowViewModel.Active)) Rebuild();
        }
        vm.ScriptMenusChanged += OnChanged;
        vm.PropertyChanged += OnPropertyChanged;
        if (lifetime is not null)
            lifetime.Closed += (_, _) =>
            {
                vm.ScriptMenusChanged -= OnChanged;
                vm.PropertyChanged -= OnPropertyChanged;
            };
    }

    /// <summary>Before the Window menu (else before Help, else last).</summary>
    private static int Place(NativeMenu bar)
    {
        var headers = bar.Items.OfType<NativeMenuItem>().ToList();
        var at = headers.FindIndex(i => i.Header == "Window");
        if (at < 0) at = headers.FindIndex(i => i.Header == "Help");
        return at < 0 ? bar.Items.Count : bar.Items.IndexOf(headers[at]);
    }

    private static void Fill(NativeMenu menu, IReadOnlyList<OutputMenuEntry> entries)
    {
        menu.Items.Clear();
        foreach (var entry in entries)
        {
            if (entry.IsSeparator)
            {
                if (menu.Items.Count > 0 && menu.Items[^1] is not NativeMenuItemSeparator) menu.Items.Add(new NativeMenuItemSeparator());
                continue;
            }
            if (entry.Children is { Count: > 0 } children)
            {
                var sub = new NativeMenu();
                Fill(sub, children);
                menu.Items.Add(new NativeMenuItem(entry.Caption) { Menu = sub });
            }
            else
            {
                var run = entry.Run;
                menu.Items.Add(new NativeMenuItem(entry.Caption) { Command = new RelayCommand(() => run?.Invoke()), ToolTip = entry.ToolTip });
            }
        }
        if (menu.Items.Count > 0 && menu.Items[^1] is NativeMenuItemSeparator) menu.Items.RemoveAt(menu.Items.Count - 1);
    }
}
