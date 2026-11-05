using AzMud.App.Services;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>
/// What the Preferences window and Map Preferences do alike around their pages: on macOS the client area extends under
/// the title bar (<c>Window.mac</c>), whose parts (the list's top, the page's header) move and zoom the window; a
/// narrow window puts the rows' larger editors under their label (<c>Window.narrow</c>).
/// </summary>
internal static class PreferenceWindowChrome
{
    /// <summary>Marks the window for its platform (call after InitializeComponent).</summary>
    public static void Init(Window window)
    {
        // macOS: the client area extends under the title bar (the traffic lights sit over the list's top).
        if (PlatformInfo.IsMacOS) window.Classes.Add("mac");
    }

    /// <summary>Below <paramref name="narrowWidth"/> the rows put their larger editors under the label.</summary>
    public static void OnSizeChanged(Window window, SizeChangedEventArgs e, double narrowWidth) =>
        window.Classes.Set("narrow", e.NewSize.Width < narrowWidth);

    /// <summary>
    /// The title bar's parts when the client area extends under it (macOS): dragging an empty part moves the window and
    /// a double click zooms it, as the system's title bar does. A press on one of the header's controls is theirs.
    /// </summary>
    public static void OnTitleBarPointerPressed(Window window, PointerPressedEventArgs e)
    {
        if (!window.ExtendClientAreaToDecorationsHint || !e.GetCurrentPoint(window).Properties.IsLeftButtonPressed) return;
        if (e.Source is Control source && source.FindAncestorOfType<TemplatedControl>(includeSelf: true) is { } owner && owner != window) return;
        if (e.ClickCount == 2)
        {
            if (window.CanResize) window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            window.BeginMoveDrag(e);
        }
        e.Handled = true;
    }
}
