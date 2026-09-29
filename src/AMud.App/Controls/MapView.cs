using System.Globalization;
using AMud.Core.Mapping;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AMud.App.Controls;

/// <summary>
/// Placeholder map canvas: draws a grid and a status message. The mapper's rendering API will replace
/// <see cref="Render"/>; the bindable surface (<see cref="Map"/>, <see cref="Zoom"/>, <see cref="Message"/>) is meant to stay.
/// </summary>
public sealed class MapView : Control
{
    public static readonly StyledProperty<IMapService?> MapProperty =
        AvaloniaProperty.Register<MapView, IMapService?>(nameof(Map));

    public static readonly StyledProperty<double> ZoomProperty =
        AvaloniaProperty.Register<MapView, double>(nameof(Zoom), 1.0);

    public static readonly StyledProperty<string?> MessageProperty =
        AvaloniaProperty.Register<MapView, string?>(nameof(Message), "No map loaded");

    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<MapView, IBrush?>(nameof(Background), Brushes.Black);

    public static readonly StyledProperty<IBrush?> GridBrushProperty =
        AvaloniaProperty.Register<MapView, IBrush?>(nameof(GridBrush), Brushes.DimGray);

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        AvaloniaProperty.Register<MapView, IBrush?>(nameof(Foreground), Brushes.Gray);

    static MapView()
    {
        AffectsRender<MapView>(MapProperty, ZoomProperty, MessageProperty, BackgroundProperty, GridBrushProperty, ForegroundProperty);
        ClipToBoundsProperty.OverrideDefaultValue<MapView>(true);
    }

    public IMapService? Map { get => GetValue(MapProperty); set => SetValue(MapProperty, value); }
    public double Zoom { get => GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public string? Message { get => GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    public IBrush? GridBrush { get => GetValue(GridBrushProperty); set => SetValue(GridBrushProperty, value); }
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Background ?? Brushes.Black, bounds);

        var step = Math.Max(8, 32 * Zoom);
        var pen = new Pen(GridBrush ?? Brushes.DimGray, 1);
        var cx = bounds.Width / 2;
        var cy = bounds.Height / 2;
        for (var x = cx % step; x < bounds.Width; x += step) context.DrawLine(pen, new Point(x, 0), new Point(x, bounds.Height));
        for (var y = cy % step; y < bounds.Height; y += step) context.DrawLine(pen, new Point(0, y), new Point(bounds.Width, y));

        if (string.IsNullOrEmpty(Message)) return;
        var text = new FormattedText(Message, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            Typeface.Default, 15, Foreground ?? Brushes.Gray);
        var pad = new Thickness(14, 8);
        var box = new Rect(cx - text.Width / 2 - pad.Left, cy - text.Height / 2 - pad.Top,
            text.Width + pad.Left + pad.Right, text.Height + pad.Top + pad.Bottom);
        context.DrawRectangle(Background, new Pen(GridBrush, 1), box, 6, 6);
        context.DrawText(text, new Point(cx - text.Width / 2, cy - text.Height / 2));
    }
}
