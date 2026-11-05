using Avalonia.Controls;
using Avalonia.Input;

namespace AzMud.App.Views;

public partial class PreferencesWindow : Window
{
    public PreferencesWindow()
    {
        InitializeComponent();
        PreferenceWindowChrome.Init(this);
    }

    /// <summary>Below this width the rows put their larger editors under the label ("narrow").</summary>
    public const double NarrowWidth = 900;

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        PreferenceWindowChrome.OnSizeChanged(this, e, NarrowWidth);
    }

    /// <summary>The title bar's parts (the list's top, the page's header) on macOS: drag to move, double-click to zoom.</summary>
    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e) => PreferenceWindowChrome.OnTitleBarPointerPressed(this, e);
}
