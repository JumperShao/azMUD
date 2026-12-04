using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace AzMud.App.Views;

/// <summary>
/// A borderless window that shows one image (#SHOWPIC). It is sized to the image, can be dragged with the mouse,
/// and closes on a double-click (or Escape). Ctrl+wheel zooms it (Meta on macOS); the zoom returns to 1:1 when the
/// picture changes. A single instance is reused: <see cref="SetPicture"/> swaps the bitmap and resizes the window.
/// The bitmap is owned by the window and disposed when it is replaced or the window closes.
/// </summary>
public sealed class PictureWindow : Window
{
    private const double MinZoom = 0.1;
    private const double MaxZoom = 10.0;

    private Bitmap _bitmap;
    private readonly Image _image;
    private readonly ScaleTransform _zoom = new(1, 1);
    private readonly PixelPoint? _initialPosition;
    private PixelPoint _currentPosition;

    /// <summary>Notified once with the final position when the window closes, so the caller can persist it.</summary>
    public Action<PixelPoint>? PositionCallback { get; set; }

    /// <summary>
    /// Notified on mouse-wheel scroll over the picture. <c>+1</c> = scroll down (next image), <c>-1</c> = scroll up
    /// (previous image), so the caller can cycle through the neighbouring pictures.
    /// </summary>
    public Action<int>? WheelCallback { get; set; }

    /// <summary>The image's current scale (tests, zoom state); 1 = the bitmap's own size.</summary>
    internal double Zoom => _zoom.ScaleX;

    public PictureWindow(Bitmap bitmap, string caption, PixelPoint? position)
    {
        _bitmap = bitmap;
        _initialPosition = position;
        _currentPosition = position ?? default;
        Title = caption;
        CanResize = false;
        WindowDecorations = WindowDecorations.None;
        ShowInTaskbar = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        if (position is { } p) Position = p;

        _image = new Image
        {
            Source = bitmap,
            Stretch = Stretch.None,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            RenderTransform = _zoom,
            RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative),
        };
        Content = _image;
        ApplyZoom();

        // Show() can have the platform settle the window's final spot just after it opens; re-apply the saved position
        // then so the remembered location (on any monitor) wins over that default.
        Opened += (_, _) =>
        {
            if (_initialPosition is { } p)
            {
                Position = p;
                _currentPosition = p;
            }
        };

        // BeginMoveDrag hands pointer input to the OS, so OnPointerReleased is not raised after a system drag.
        // WindowBase.PositionChanged fires on every actual move: track the position in memory only, and let Closed
        // write it once (writing preferences on every move is wasteful and can race with other preference writes).
        PositionChanged += (_, _) => _currentPosition = Position;

        Closed += (_, _) =>
        {
            PositionCallback?.Invoke(_currentPosition);
            _bitmap.Dispose();
        };
    }

    /// <summary>
    /// Replaces the picture in the same window: the new bitmap decides the window size, the old one is released, and
    /// the zoom returns to 1:1 so a newly shown picture is always seen whole.
    /// </summary>
    public void SetPicture(Bitmap bitmap, string caption)
    {
        var old = _bitmap;
        _bitmap = bitmap;
        _image.Source = bitmap;
        Title = caption;
        SetZoom(1);
        old.Dispose();
    }

    /// <summary>Scales the image from its top-left corner and sizes the window to the scaled picture.</summary>
    private void SetZoom(double scale)
    {
        _zoom.ScaleX = _zoom.ScaleY = Math.Clamp(scale, MinZoom, MaxZoom);
        ApplyZoom();
    }

    private void ApplyZoom()
    {
        var size = _bitmap.Size;
        Width = Math.Max(1, size.Width * _zoom.ScaleX);
        Height = Math.Max(1, size.Height * _zoom.ScaleY);
    }

    /// <summary>Double-click anywhere closes; a single left press drags the window (the whole window is the handle).</summary>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) Close();
        else BeginMoveDrag(e);
        e.Handled = true;
    }

    /// <summary>
    /// Ctrl+wheel (Meta on macOS) zooms the picture; plain wheel scroll cycles pictures, the sign following the wheel
    /// direction (up = previous, down = next). A zoom is discarded by <see cref="SetPicture"/>.
    /// </summary>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Delta.Y == 0) return;
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
        {
            SetZoom(_zoom.ScaleX * Math.Pow(1.15, e.Delta.Y));
            e.Handled = true;
            return;
        }
        if (WheelCallback is not null)
        {
            WheelCallback(e.Delta.Y > 0 ? -1 : 1);
            e.Handled = true;
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key is Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }
}
