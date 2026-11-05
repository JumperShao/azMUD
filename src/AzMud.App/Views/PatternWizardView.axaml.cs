using System.Globalization;
using AzMud.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;

namespace AzMud.App.Views;

/// <summary>The trigger Pattern Wizard tab (<see cref="PatternWizardViewModel"/>).</summary>
public partial class PatternWizardView : UserControl
{
    public PatternWizardView()
    {
        InitializeComponent();
        // Enter in the Text field: the text becomes the pattern (as in cMUD).
        SampleBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && DataContext is PatternWizardViewModel vm)
            {
                vm.UseText();
                e.Handled = true;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is PatternWizardViewModel vm)
            vm.CopyToClipboard = text => _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(text);
    }
}

/// <summary>The background of a pattern part: a colour per wildcard (<c>WizardPart{n}Brush</c>), none for literal text.</summary>
public sealed class WizardPartBrushConverter : IValueConverter
{
    public static WizardPartBrushConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not PatternPartViewModel { IsWildcard: true } part) return Brushes.Transparent;
        var app = Application.Current;
        return app is not null && app.TryGetResource($"WizardPart{part.ColorIndex}Brush", app.ActualThemeVariant, out var brush) ? brush as IBrush : Brushes.Orange;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
