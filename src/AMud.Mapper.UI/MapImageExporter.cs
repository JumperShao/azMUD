using AMud.Mapper.Model;
using Avalonia;
using Avalonia.Media.Imaging;

namespace AMud.Mapper.UI;

/// <summary>
/// Renders map views to bitmaps without a window (<see cref="RenderTargetBitmap"/>). Requires an initialised Avalonia
/// platform with a real renderer (the App, or Avalonia.Headless with Skia and <c>UseHeadlessDrawing = false</c>) and
/// must be called on the UI thread.
/// </summary>
public static class MapImageExporter
{
    /// <summary>Renders the view model's current zone/level/zoom into a bitmap of <paramref name="size"/> pixels.</summary>
    public static RenderTargetBitmap Render(MapViewModel viewModel, PixelSize size)
    {
        var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        var state = viewModel.State(new Size(size.Width, size.Height))
                    ?? throw new InvalidOperationException("The view model shows no zone.");
        using (var ctx = bitmap.CreateDrawingContext())
            new MapRenderer().Render(ctx, state, new Size(size.Width, size.Height));
        return bitmap;
    }

    /// <summary>
    /// Renders one level of a zone, fitted to the image (or at <paramref name="scale"/> pixels per map unit, sizing the
    /// image to the zone), and saves it as PNG.
    /// </summary>
    public static void RenderZoneToPng(MapDatabase db, int zoneId, int? level, string path, double? scale = null,
        int maxSize = 2400, MapRenderSettings? settings = null, int currentRoomId = -1)
    {
        var vm = new MapViewModel { Settings = settings ?? new MapRenderSettings(), Database = db };
        vm.FollowCurrentRoom = false;
        vm.ShowZone(zoneId);
        if (level is { } l) vm.Level = l;
        vm.CurrentRoomId = currentRoomId;
        var bounds = vm.Geometry?.GetLevel(vm.Level)?.Bounds ?? new Rect(0, 0, 1000, 1000);
        const double padding = 140;
        PixelSize size;
        if (scale is { } s)
        {
            vm.Scale = s;
            size = new PixelSize(
                (int)Math.Clamp(bounds.Width * s + 2 * padding, 64, maxSize),
                (int)Math.Clamp(bounds.Height * s + 2 * padding, 64, maxSize));
            vm.Center = bounds.Center;
        }
        else
        {
            var aspect = bounds.Height <= 0 ? 1 : bounds.Width / bounds.Height;
            size = aspect >= 1
                ? new PixelSize(maxSize, (int)Math.Max(200, maxSize / aspect))
                : new PixelSize((int)Math.Max(200, maxSize * aspect), maxSize);
            vm.ZoomToFit(new Size(size.Width, size.Height), padding);
        }
        using var bitmap = Render(vm, size);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        bitmap.Save(path, PngBitmapEncoderOptions.Default);
    }
}
