using AMud.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace AMud.App.Views;

/// <summary>A button bar (a dock tool, or fixed on the output's edge). A click on a bar gauge runs its command.</summary>
public partial class ButtonBarView : UserControl
{
    public ButtonBarView()
    {
        InitializeComponent();
        AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && (e.Source as Control)?.DataContext is ButtonBarGaugeViewModel { Gauge.HasCommand: true } bar)
            {
                bar.Gauge.ClickCommand.Execute(null);
                e.Handled = true;
            }
        }, handledEventsToo: false);
    }
}
