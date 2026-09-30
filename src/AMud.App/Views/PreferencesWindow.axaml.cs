using AMud.App.Services;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AMud.App.Views;

public partial class PreferencesWindow : Window
{
    public PreferencesWindow()
    {
        InitializeComponent();
        // macOS: the client area extends under the title bar (the traffic lights sit over the list's top).
        if (PlatformInfo.IsMacOS) Classes.Add("mac");
    }

    /// <summary>Below this width the rows put their larger editors under the label ("narrow").</summary>
    public const double NarrowWidth = 900;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Classes.Set("narrow", e.NewSize.Width < NarrowWidth);
    }

    /// <summary>
    /// The title bar's parts (the list's top, the page's header) when the client area extends under it (macOS): dragging
    /// an empty part moves the window and a double click zooms it, as the system's title bar does. A press on one of the
    /// header's controls (the scope) is theirs.
    /// </summary>
    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!ExtendClientAreaToDecorationsHint || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.Source is Control source && source.FindAncestorOfType<TemplatedControl>(includeSelf: true) is { } owner && owner != this) return;
        if (e.ClickCount == 2)
        {
            if (CanResize) WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }
        else
        {
            BeginMoveDrag(e);
        }
        e.Handled = true;
    }
}
