using AzMud.Mapper.Model;
using Avalonia;
using Avalonia.Media.Imaging;

namespace AzMud.Mapper.UI;

/// <summary>
/// Renders map views to bitmaps without a window (<see cref="RenderTargetBitmap"/>). Requires an initialised Avalonia
/// platform with a real renderer (the App, or Avalonia.Headless with Skia and <c>UseHeadlessDrawing = false</c>) and
/// must be called on the UI thread.
/// </summary>
public static class MapImageExporter
{
    /// <summary>Space around the level in exported images, in pixels.</summary>
    private const double Padding = 140;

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
        int maxSize = 2400, MapRenderSettings? settings = null, int currentRoomId = -1,
        IReadOnlyList<MapLocationMarker>? locations = null)
    {
        var vm = new MapViewModel { Settings = settings ?? new MapRenderSettings(), Database = db };
        vm.FollowCurrentRoom = false;
        vm.ShowZone(zoneId);
        if (level is { } l) vm.Level = l;
        vm.CurrentRoomId = currentRoomId;
        if (locations is not null) vm.Locations = locations;
        var bounds = LevelBounds(vm);
        PixelSize size;
        if (scale is { } s)
        {
            vm.Scale = s;
            size = new PixelSize(
                (int)Math.Clamp(bounds.Width * s + 2 * Padding, 64, maxSize),
                (int)Math.Clamp(bounds.Height * s + 2 * Padding, 64, maxSize));
            vm.Center = bounds.Center;
        }
        else
        {
            var aspect = bounds.Height <= 0 ? 1 : bounds.Width / bounds.Height;
            size = aspect >= 1
                ? new PixelSize(maxSize, (int)Math.Max(200, maxSize / aspect))
                : new PixelSize((int)Math.Max(200, maxSize * aspect), maxSize);
            vm.ZoomToFit(new Size(size.Width, size.Height), Padding);
        }
        Save(vm, size, path);
    }

    /// <summary>
    /// Saves what a map view shows as PNG (the map window's image export): the whole displayed level of the displayed
    /// zone, with the view's settings and theme colours, current room and location markers (not its selection, hover,
    /// path highlight or edit handles). The image is drawn at <paramref name="scale"/> pixels per map unit (default: the
    /// view's zoom), reduced when the level would exceed <paramref name="maxSize"/> pixels, and sized to the level.
    /// </summary>
    public static void RenderZoneToPng(MapViewModel view, string path, double? scale = null, int maxSize = 4000)
    {
        if (view.Database is not { } db || view.Zone is null) throw new InvalidOperationException("The view model shows no zone.");
        var vm = new MapViewModel { Settings = view.Settings, Database = db, FollowCurrentRoom = false };
        vm.ShowZone(view.ZoneId);
        vm.Level = view.Level;
        vm.CurrentRoomId = view.CurrentRoomId;
        vm.Locations = view.Locations;
        var bounds = LevelBounds(vm);
        var s = scale is > 0 ? scale.Value : view.Scale;
        var room = Math.Max(1, maxSize - 2 * Padding);
        if (bounds.Width * s > room || bounds.Height * s > room) s = Math.Min(room / Math.Max(1, bounds.Width), room / Math.Max(1, bounds.Height));
        vm.Scale = s;
        vm.Center = bounds.Center;
        var size = new PixelSize(
            (int)Math.Clamp(Math.Ceiling(bounds.Width * vm.Scale + 2 * Padding), 64, maxSize),
            (int)Math.Clamp(Math.Ceiling(bounds.Height * vm.Scale + 2 * Padding), 64, maxSize));
        Save(vm, size, path);
    }

    private static Rect LevelBounds(MapViewModel vm) => vm.Geometry?.GetLevel(vm.Level)?.Bounds ?? new Rect(0, 0, 1000, 1000);

    private static void Save(MapViewModel vm, PixelSize size, string path)
    {
        try
        {
            using var bitmap = Render(vm, size);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            bitmap.Save(path, PngBitmapEncoderOptions.Default);
        }
        finally
        {
            vm.Database = null; // stop listening to the map's changes
        }
    }
}
