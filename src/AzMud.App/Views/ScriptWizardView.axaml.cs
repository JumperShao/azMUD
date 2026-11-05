using System.Globalization;
using AzMud.Client.Ansi;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace AzMud.App.Views;

/// <summary>The Script Wizard tab (<see cref="ViewModels.ScriptWizardViewModel"/>).</summary>
public partial class ScriptWizardView : UserControl
{
    public ScriptWizardView() => InitializeComponent();
}

/// <summary>
/// The Colour step's preview: a cMUD colour name (<c>red</c>, <c>high,blue</c>, <c>#ff8000</c>) as a brush of zMUD's ANSI
/// palette; an empty background is the output's own.
/// </summary>
public sealed class CmudColorBrushConverter : IValueConverter
{
    private readonly bool _background;
    private readonly bool _weight;

    private CmudColorBrushConverter(bool background, bool weight)
    {
        _background = background;
        _weight = weight;
    }

    public static CmudColorBrushConverter Foreground { get; } = new(false, false);

    public static CmudColorBrushConverter Background { get; } = new(true, false);

    /// <summary>Bold (a bool) as the font weight.</summary>
    public static CmudColorBrushConverter Weight { get; } = new(false, true);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (_weight) return value is true ? FontWeight.Bold : FontWeight.Normal;
        if (value is string spec && CmudColors.TryParse(spec, AnsiPalette.ZMud, out var c) && !c.IsDefault)
            return new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
        if (_background && Avalonia.Application.Current?.TryGetResource("MudOutputBackgroundBrush",
                Avalonia.Application.Current.ActualThemeVariant, out var brush) == true)
            return brush;
        return _background ? Brushes.Black : Brushes.Silver;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
