using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Dock.Avalonia.Controls;

namespace AzMud.App.Views;

/// <summary>
/// The Stay on Top pin of a floating window's tool header (cMUD's Stay on Top caption button), before the header's ▾
/// menu: checked while its <see cref="ToolHostWindow"/> is pinned (<see cref="ToolHostWindow.IsStayOnTop"/>), and a click
/// toggles that. Shown only while the
/// header is in a floating window (docked tools stay under the main window anyway).
/// </summary>
public sealed class StayOnTopButton : ToggleButton
{
    public const string IconKey = "DockIconStayOnTop";
    private readonly PathIcon _icon = new();
    private ToolHostWindow? _host;

    public StayOnTopButton()
    {
        Classes.Add("stayOnTop");
        Content = _icon;
        ToolTip.SetTip(this, "Stay on Top");
        AutomationProperties.SetName(this, "Stay on Top");
    }

    protected override Type StyleKeyOverride => typeof(ToggleButton);

    /// <summary>Adds the pin to a tool header's buttons (once), visible while the header is floating.</summary>
    internal static void AddTo(ToolChromeControl chrome, INameScope names)
    {
        if (names.Find<Control>("PART_MenuButton") is not { Parent: Panel buttons } menu) return;
        if (buttons.Children.OfType<StayOnTopButton>().Any()) return;
        var pin = new StayOnTopButton();
        pin.Bind(IsVisibleProperty, chrome.GetObservable(ToolChromeControl.IsFloatingProperty));
        buttons.Children.Insert(buttons.Children.IndexOf(menu), pin);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_icon.Data is null && this.TryFindResource(IconKey, ActualThemeVariant, out var icon) && icon is Geometry geometry) _icon.Data = geometry;
        Follow(TopLevel.GetTopLevel(this) as ToolHostWindow);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Follow(null);
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>The click asks the window (and through it the layout) to change; the check mark follows the window.</summary>
    protected override void Toggle()
    {
        if (_host is { } host) host.SetStayOnTop(!host.IsStayOnTop);
        else base.Toggle();
    }

    private void Follow(ToolHostWindow? host)
    {
        if (ReferenceEquals(host, _host)) return;
        if (_host is { } old) old.PropertyChanged -= OnHostPropertyChanged;
        _host = host;
        if (host is not null)
        {
            host.PropertyChanged += OnHostPropertyChanged;
            IsChecked = host.IsStayOnTop;
        }
    }

    private void OnHostPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ToolHostWindow.IsStayOnTopProperty) IsChecked = _host?.IsStayOnTop == true;
    }
}
