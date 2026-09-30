using Avalonia.Controls;

namespace AMud.App.Views;

/// <summary>The status window (#STWIN; a dock tool).</summary>
public partial class StatusWindowView : UserControl
{
    public StatusWindowView()
    {
        InitializeComponent();
    }

    /// <summary>The window's frame (tests, screenshots).</summary>
    public Border FrameBorder => Frame;
}
