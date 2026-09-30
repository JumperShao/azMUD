using AMud.App.Controls;
using Avalonia.Controls;

namespace AMud.App.Views;

/// <summary>A named window's output (a dock tool).</summary>
public partial class NamedWindowView : UserControl
{
    public NamedWindowView()
    {
        InitializeComponent();
    }

    public MudOutputView Output => OutputView;
}
