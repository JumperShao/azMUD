using System.Globalization;
using AMud.Core.Model;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace AMud.App.Views;

/// <summary>Maps a <see cref="SettingKind"/> to its theme brush (<c>Kind{Kind}Brush</c> in Styles/Theme.axaml).</summary>
public sealed class KindBrushConverter : IValueConverter
{
    public static KindBrushConverter Instance { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var key = value switch
        {
            SettingKind.Class => "KindClassBrush",
            SettingKind.Alias => "KindAliasBrush",
            SettingKind.Trigger => "KindTriggerBrush",
            SettingKind.Variable => "KindVariableBrush",
            SettingKind.Alarm => "KindAlarmBrush",
            SettingKind.Macro => "KindMacroBrush",
            SettingKind.Button => "KindButtonBrush",
            SettingKind.Event => "KindEventBrush",
            SettingKind.Path => "KindPathBrush",
            SettingKind.Function => "KindFunctionBrush",
            SettingKind.Menu => "KindMenuBrush",
            SettingKind.TabWord => "KindTabWordBrush",
            SettingKind.Direction => "KindDirectionBrush",
            SettingKind.Location => "KindLocationBrush",
            _ => "KindOtherBrush",
        };
        var app = Application.Current;
        return app is not null && app.TryGetResource(key, app.ActualThemeVariant, out var brush) ? brush as IBrush : Brushes.Gray;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Converters for values a view sets only when there is one (a button's colour: else the theme's).</summary>
public static class ValueConverters
{
    /// <summary>The value, or "unset" when it is null, so the style's value applies (a bound brush of null would be transparent).</summary>
    public static FuncValueConverter<object?, object?> NullIsUnset { get; } = new(value => value ?? AvaloniaProperty.UnsetValue);

    /// <summary>A size, or "unset" for NaN (auto) so the style's size applies.</summary>
    public static FuncValueConverter<double, object?> NaNIsUnset { get; } = new(value => double.IsNaN(value) ? AvaloniaProperty.UnsetValue : value);
}
