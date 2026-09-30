using Avalonia.Controls;

namespace AMud.App.Views;

/// <summary>The gauges and status items (a dock tool).</summary>
public partial class StatusStripView : UserControl
{
    public StatusStripView()
    {
        InitializeComponent();
    }

    /// <summary>The strip's border (tests, screenshot tour).</summary>
    public Border StripBorder => Strip;
}
