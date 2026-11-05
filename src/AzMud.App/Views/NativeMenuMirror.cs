using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AzMud.App.Views;

/// <summary>
/// A <see cref="NativeMenu"/> copy of a window's own <see cref="Menu"/> (the map panel's cMUD mapper menus), for the macOS
/// menu bar: one native item per menu item (header, check or radio mark, enabled, visible, tooltip; separators and
/// submenus as they are), kept in step with the source items as their bindings change. The source menu is the one
/// definition: it stays in the panel (hidden), so its bindings stay live, and a native item runs its source item as
/// <c>#MENU</c> does (<see cref="Run"/>: its command with its parameter, or its click), enabled while that can run
/// (<see cref="CanRun"/>, following the command's CanExecuteChanged).
/// </summary>
/// <remarks>
/// <para>Key gestures are not copied. The source items' <see cref="MenuItem.InputGesture"/> is only shown: the panel
/// handles its keys itself, after the macros (cMUD's "Macros override menu shortcuts"). As menu key equivalents macOS
/// would take those keys before the window, and from a macro on them.</para>
/// <para>The source menu's item list is read once (the map's menus are fixed in XAML); items added to it later are not
/// copied. <see cref="Dispose"/> stops following the source items.</para>
/// </remarks>
internal sealed class NativeMenuMirror : IDisposable
{
    private readonly List<Action> _detach = [];

    public NativeMenuMirror(Menu source) => Items = Mirror(source.Items, []);

    /// <summary>The top-level items (the menus of the bar), in the source's order.</summary>
    public IReadOnlyList<NativeMenuItemBase> Items { get; }

    public void Dispose()
    {
        foreach (var detach in _detach) detach();
        _detach.Clear();
    }

    /// <summary>Copies <paramref name="items"/>, adding the commands of the items without a submenu to <paramref name="commands"/>.</summary>
    private List<NativeMenuItemBase> Mirror(ItemCollection items, List<SourceCommand> commands)
    {
        var mirrored = new List<NativeMenuItemBase>();
        foreach (var source in items)
            switch (source)
            {
                case MenuItem item:
                    mirrored.Add(Mirror(item, commands));
                    break;
                case Separator separator:
                    var native = new NativeMenuItemSeparator { IsVisible = separator.IsVisible };
                    Follow(separator, e =>
                    {
                        if (e.Property == Visual.IsVisibleProperty) native.IsVisible = separator.IsVisible;
                    });
                    mirrored.Add(native);
                    break;
            }
        return mirrored;
    }

    private NativeMenuItem Mirror(MenuItem source, List<SourceCommand> commands)
    {
        var item = new NativeMenuItem();
        SourceCommand? command = null;
        List<SourceCommand> inside = [];
        if (source.Items.Count > 0)
        {
            var menu = new NativeMenu();
            foreach (var child in Mirror(source.Items, inside)) menu.Add(child);
            commands.AddRange(inside);
            item.Menu = menu;
        }
        else
        {
            item.Command = command = new SourceCommand(source); // its CanExecute is the source item's (CanRun)
            commands.Add(command);
            // The source's command, followed directly: a MenuItem asks its command only while its menu is open.
            var followed = source.Command;
            void OnCanExecuteChanged(object? sender, EventArgs e) => command.Changed();
            if (followed is not null) followed.CanExecuteChanged += OnCanExecuteChanged;
            _detach.Add(() =>
            {
                if (followed is not null) followed.CanExecuteChanged -= OnCanExecuteChanged;
            });
            Follow(source, e =>
            {
                if (e.Property != MenuItem.CommandProperty) return;
                if (followed is not null) followed.CanExecuteChanged -= OnCanExecuteChanged;
                followed = source.Command;
                if (followed is not null) followed.CanExecuteChanged += OnCanExecuteChanged;
            });
        }

        void Sync()
        {
            item.Header = Header(source.Header);
            item.ToggleType = source.ToggleType;
            item.IsChecked = source.IsChecked;
            item.IsVisible = source.IsVisible;
            item.ToolTip = ToolTip.GetTip(source) as string;
            if (command is null) item.IsEnabled = source.IsEffectivelyEnabled; // a submenu (View › Grid without a map)
        }
        Sync();
        Follow(source, e =>
        {
            // (IsEnabled too: the source's IsEffectivelyEnabled may not change with it, see CanRun.) A submenu enabled or
            // disabled (View › Grid with or without a map) enables or disables what is in it.
            if (e.Property == Avalonia.Input.InputElement.IsEffectivelyEnabledProperty || e.Property == Avalonia.Input.InputElement.IsEnabledProperty
                || e.Property == MenuItem.CommandProperty || e.Property == MenuItem.CommandParameterProperty)
            {
                command?.Changed();
                foreach (var child in inside) child.Changed();
            }
            if (e.Property == MenuItem.HeaderProperty || e.Property == MenuItem.ToggleTypeProperty
                || e.Property == MenuItem.IsCheckedProperty || e.Property == Visual.IsVisibleProperty
                || e.Property == ToolTip.TipProperty || e.Property == Avalonia.Input.InputElement.IsEffectivelyEnabledProperty)
                Sync();
        });
        return item;
    }

    /// <summary>
    /// Whether a menu item (one without a submenu) can be run: it is enabled, so is the submenu it is in, and its command
    /// can execute with its parameter. Not <see cref="Avalonia.Input.InputElement.IsEffectivelyEnabled"/>: a MenuItem asks
    /// its command only while its submenu is open, so that is stale for the items of a closed (or hidden) menu.
    /// </summary>
    internal static bool CanRun(MenuItem item) =>
        item.IsEnabled
        && (item.Parent as Avalonia.Input.InputElement)?.IsEffectivelyEnabled != false
        && item.Command?.CanExecute(item.CommandParameter) != false;

    /// <summary>Runs a menu item as a click on it would: its command with its parameter, or its Click handlers. False when it cannot be run.</summary>
    internal static bool Run(MenuItem item)
    {
        if (!CanRun(item)) return false;
        if (item.Command is { } command) command.Execute(item.CommandParameter);
        else item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        return true;
    }

    private void Follow(AvaloniaObject source, Action<AvaloniaPropertyChangedEventArgs> changed)
    {
        EventHandler<AvaloniaPropertyChangedEventArgs> handler = (_, e) => changed(e);
        source.PropertyChanged += handler;
        _detach.Add(() => source.PropertyChanged -= handler);
    }

    /// <summary>A header as the native menu shows it: its text, without access-key underscores ("__" is a "_").</summary>
    internal static string Header(object? header) =>
        (header?.ToString() ?? "").Replace("__", "\0").Replace("_", "").Replace("\0", "_");

    /// <summary>A native item's command: runs its source item (<see cref="Run"/>), and can while that can (<see cref="CanRun"/>).</summary>
    private sealed class SourceCommand(MenuItem source) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => CanRun(source);

        public void Execute(object? parameter) => Run(source);

        public void Changed() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
