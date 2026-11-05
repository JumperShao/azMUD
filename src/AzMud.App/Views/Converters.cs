using Avalonia;
using Avalonia.Data.Converters;

namespace AzMud.App.Views;

/// <summary>Converters for values a view sets only when there is one (a button's size: else the style's).</summary>
public static class ValueConverters
{
    /// <summary>A size, or "unset" for NaN (auto) so the style's size applies.</summary>
    public static FuncValueConverter<double, object?> NaNIsUnset { get; } = new(value => double.IsNaN(value) ? AvaloniaProperty.UnsetValue : value);
}

/// <summary>
/// A brush a view sets only when there is one (a button's own colour): set, the control uses it; null, the property is
/// cleared so the theme's brush applies. A binding can't do that itself: in Avalonia 12 a binding that yields "unset"
/// leaves the property null (transparent), not the style's value.
/// </summary>
public static class OptionalBrush
{
    public static readonly AttachedProperty<Avalonia.Media.IBrush?> BackgroundProperty =
        AvaloniaProperty.RegisterAttached<Avalonia.Controls.Control, Avalonia.Media.IBrush?>("Background", typeof(OptionalBrush));

    public static readonly AttachedProperty<Avalonia.Media.IBrush?> ForegroundProperty =
        AvaloniaProperty.RegisterAttached<Avalonia.Controls.Control, Avalonia.Media.IBrush?>("Foreground", typeof(OptionalBrush));

    static OptionalBrush()
    {
        BackgroundProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((c, e) =>
            Apply(c, c switch
            {
                Avalonia.Controls.Primitives.TemplatedControl => Avalonia.Controls.Primitives.TemplatedControl.BackgroundProperty,
                Avalonia.Controls.Panel => Avalonia.Controls.Panel.BackgroundProperty,
                Avalonia.Controls.Border => Avalonia.Controls.Border.BackgroundProperty,
                _ => null,
            }, e.NewValue));
        ForegroundProperty.Changed.AddClassHandler<Avalonia.Controls.Control>((c, e) =>
            Apply(c, c switch
            {
                Avalonia.Controls.Primitives.TemplatedControl => Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty,
                Avalonia.Controls.TextBlock => Avalonia.Controls.TextBlock.ForegroundProperty,
                _ => null,
            }, e.NewValue));
    }

    private static void Apply(Avalonia.Controls.Control control, AvaloniaProperty? property, object? brush)
    {
        if (property is null) return;
        if (brush is null) control.ClearValue(property);
        else control.SetValue(property, brush);
    }

    public static Avalonia.Media.IBrush? GetBackground(Avalonia.Controls.Control c) => c.GetValue(BackgroundProperty);
    public static void SetBackground(Avalonia.Controls.Control c, Avalonia.Media.IBrush? value) => c.SetValue(BackgroundProperty, value);
    public static Avalonia.Media.IBrush? GetForeground(Avalonia.Controls.Control c) => c.GetValue(ForegroundProperty);
    public static void SetForeground(Avalonia.Controls.Control c, Avalonia.Media.IBrush? value) => c.SetValue(ForegroundProperty, value);
}
