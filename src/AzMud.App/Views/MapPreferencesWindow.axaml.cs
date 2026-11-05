using Avalonia.Controls;
using Avalonia.Input;

namespace AzMud.App.Views;

/// <summary>Map Preferences (<see cref="ViewModels.MapPreferencesViewModel"/>); the chrome is the Preferences window's.</summary>
public partial class MapPreferencesWindow : Window
{
    public MapPreferencesWindow()
    {
        InitializeComponent();
        PreferenceWindowChrome.Init(this);
    }

    /// <summary>Below this width the rows put their larger editors under the label ("narrow").</summary>
    public const double NarrowWidth = 820;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        PreferenceWindowChrome.OnSizeChanged(this, e, NarrowWidth);
    }

    /// <summary>The title bar's parts (the list's top, the page's header) on macOS: drag to move, double-click to zoom.</summary>
    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e) => PreferenceWindowChrome.OnTitleBarPointerPressed(this, e);
}
