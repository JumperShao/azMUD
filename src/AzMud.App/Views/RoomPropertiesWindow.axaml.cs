using AzMud.App.Services;
using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AzMud.App.Views;

/// <summary>
/// Room Properties (<see cref="RoomPropertiesViewModel"/>). Code-behind is view glue: the status bar's hint of the control
/// under the pointer (<see cref="StatusHint"/>), the room script read again when the window is activated (it is edited
/// in the settings editor), and on macOS the header as the title bar (drag to move, double-click to zoom).
/// </summary>
public partial class RoomPropertiesWindow : Window
{
    public RoomPropertiesWindow()
    {
        InitializeComponent();
        // macOS: the client area extends under the title bar (the traffic lights sit at the left of the header).
        if (PlatformInfo.IsMacOS) Classes.Add("mac");
        Opened += (_, _) => NameBox.Focus();
        Activated += (_, _) => ViewModel?.RefreshScript();
        AddHandler(PointerMovedEvent, (_, e) => ShowHint(e.Source), RoutingStrategies.Tunnel, handledEventsToo: true);
        // Escape closes the window (no Close button: changes are written as they are made).
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || e.Handled || e.KeyModifiers != KeyModifiers.None) return;
            ViewModel?.CloseCommand.Execute(null);
            e.Handled = true;
        };
        PointerExited += (_, _) => ShowHint(null);
    }

    private RoomPropertiesViewModel? ViewModel => DataContext as RoomPropertiesViewModel;

    /// <summary>Shows the hint of <paramref name="source"/> (the control under the pointer) in the status bar.</summary>
    public void ShowHint(object? source)
    {
        if (ViewModel is { } vm) vm.StatusHint = StatusHint.Find(source) ?? "";
    }

    /// <summary>
    /// The header when the client area extends under the title bar (macOS): dragging an empty part moves the window and a
    /// double click zooms it, as the system's title bar does.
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
