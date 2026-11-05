using AzMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace AzMud.App.Views;

/// <summary>The gauges and status items (a dock tool). A click on a gauge with a command runs it.</summary>
public partial class StatusStripView : UserControl
{
    public StatusStripView()
    {
        InitializeComponent();
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as Control)?.DataContext is GaugeViewModel { HasCommand: true } gauge)
            {
                gauge.ClickCommand.Execute(null);
                e.Handled = true;
            }
        });
    }

    /// <summary>The strip's border (tests, screenshot tour).</summary>
    public Border StripBorder => Strip;
}
