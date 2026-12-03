using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AzMud.App.Localization;

namespace AzMud.App.Views;

/// <summary>
/// macOS: while the package editor docked in a session's window (the main window, a session's own window) has the
/// keyboard, that window's menu bar is the editor's menus (File, Edit, View, Editor, Help, then the window's own Window
/// menu), as it is in the editor's floating window (<see cref="ToolHostWindow.UpdateMenuBar"/>); with the keyboard back in
/// the output or the command line, it is the session's again.
/// </summary>
/// <remarks>
/// <para>Besides showing the editor's menus where macOS users look for them, this keeps the session's shortcuts off the
/// editor: macOS gives ⌘ keys to the key window's menu bar before the window sees them, so ⌘S would be Speedwalk to
/// Path, ⌘W Close Window and ⌘K Empty Scrollback while editing settings. Hidden menu items have no key equivalents.</para>
/// <para>The window keeps its one menu bar (Avalonia's macOS exporter cannot give a window another): the editor's items
/// are added to it and the session's top-level menus hidden meanwhile (they are shown again, as they were, after).</para>
/// </remarks>
internal sealed class FocusedPaneMenuBar
{
    private readonly Window _window;
    private SettingsEditorView? _pane;
    private NativeMenu? _bar;
    private IDisposable? _subscription;
    private List<NativeMenuItemBase> _items = [];
    private readonly List<NativeMenuItem> _hidden = [];

    private FocusedPaneMenuBar(Window window)
    {
        _window = window;
        window.AddHandler(InputElement.GotFocusEvent, (_, _) => Update(), RoutingStrategies.Bubble, handledEventsToo: true);
        // The keyboard leaving the pane for nothing (the pane closed): checked once things settle.
        window.AddHandler(InputElement.LostFocusEvent, (_, _) => Dispatcher.UIThread.Post(Update, DispatcherPriority.Background),
            RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>Makes <paramref name="window"/>'s menu bar follow the package editor's keyboard focus (macOS only).</summary>
    public static void Attach(Window window)
    {
        if (ToolHostWindow.MenusInMenuBar) Instances.AddOrUpdate(window, new FocusedPaneMenuBar(window));
    }

    /// <summary>The editor pane whose menus the bar shows now (tests).</summary>
    internal static SettingsEditorView? ShownIn(Window window) => Instances.TryGetValue(window, out var bar) ? bar._pane : null;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Window, FocusedPaneMenuBar> Instances = new();

    private void Update()
    {
        var pane = (_window.FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<SettingsEditorView>(includeSelf: true);
        if (pane is { IsEffectivelyVisible: false }) pane = null;
        var bar = NativeMenu.GetMenu(_window);
        if (ReferenceEquals(pane, _pane) && ReferenceEquals(bar, _bar)) return;
        Restore();
        _bar = bar;
        if (pane is null || bar is null || pane.CreateMenuBarItems() is not { } menus) return;
        _pane = pane;
        _subscription = menus.Subscription;
        var windowMenu = bar.Items.OfType<NativeMenuItem>().LastOrDefault(i => UiLanguage.IsHeader(i, "Window"));
        foreach (var item in bar.Items.OfType<NativeMenuItem>().ToList())
            if (item.IsVisible && !ReferenceEquals(item, windowMenu))
            {
                item.IsVisible = false;
                _hidden.Add(item);
            }
        var at = windowMenu is null ? bar.Items.Count : bar.Items.IndexOf(windowMenu);
        _items = [.. menus.Items];
        for (var i = 0; i < _items.Count; i++) bar.Items.Insert(at + i, _items[i]);
    }

    /// <summary>The session's menus back as they were (in the bar they were taken from).</summary>
    private void Restore()
    {
        if (_bar is { } bar)
        {
            foreach (var item in _items) bar.Items.Remove(item);
            foreach (var item in _hidden) item.IsVisible = true;
        }
        _items = [];
        _hidden.Clear();
        _subscription?.Dispose();
        _subscription = null;
        _pane = null;
    }
}
