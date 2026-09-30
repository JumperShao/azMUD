using Avalonia;
using Avalonia.Data.Converters;

namespace AMud.App.Views;

/// <summary>Converters for values a view sets only when there is one (a button's colour: else the theme's).</summary>
public static class ValueConverters
{
    /// <summary>The value, or "unset" when it is null, so the style's value applies (a bound brush of null would be transparent).</summary>
    public static FuncValueConverter<object?, object?> NullIsUnset { get; } = new(value => value ?? AvaloniaProperty.UnsetValue);

    /// <summary>A size, or "unset" for NaN (auto) so the style's size applies.</summary>
    public static FuncValueConverter<double, object?> NaNIsUnset { get; } = new(value => double.IsNaN(value) ? AvaloniaProperty.UnsetValue : value);
}
