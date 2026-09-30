using AMud.App.Session;
using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Model;
using AMud.Mapper.UI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;

namespace AMud.App.Tests;

/// <summary>
/// Headless renders of the mapper window in the light and dark themes and in edit mode. The PNGs are written to
/// <c>$AMUD_TEST_SHOTS</c> (or <c>&lt;temp&gt;/amud-mapper-shots</c>) for a visual check.
/// </summary>
public class MapperRenderTests
{
    internal static string ShotDir => Environment.GetEnvironmentVariable("AMUD_TEST_SHOTS") is { Length: > 0 } d
        ? d
        : Path.Combine(Path.GetTempPath(), "amud-mapper-shots");

    private static (MainWindowViewModel Vm, TempDir Dir) ViewModelWithMap(string name)
    {
        var dir = new TempDir();
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        var map = dir.File(name + ".dbm");
        LoopbackMud.CreateMap(map);
        vm.ConnectTo(new Profile { Name = name, Host = "render.invalid", MapFile = map });
        return (vm, dir);
    }

    private static Color Pixel(WriteableBitmap frame, int x, int y)
    {
        using var fb = frame.Lock();
        var bytes = new byte[4];
        System.Runtime.InteropServices.Marshal.Copy(fb.Address + y * fb.RowBytes + x * 4, bytes, 0, 4);
        return fb.Format == Avalonia.Platform.PixelFormat.Rgba8888
            ? Color.FromRgb(bytes[0], bytes[1], bytes[2])
            : Color.FromRgb(bytes[2], bytes[1], bytes[0]);
    }

    internal static string Save(WriteableBitmap frame, string name)
    {
        Directory.CreateDirectory(ShotDir);
        var path = Path.Combine(ShotDir, name);
        frame.Save(path, PngBitmapEncoderOptions.Default);
        return path;
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task MapperWindow_FollowsTheAppTheme(string variant)
    {
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        var (vm, dir) = ViewModelWithMap("Theme");
        app.RequestedThemeVariant = variant == "dark" ? ThemeVariant.Dark : ThemeVariant.Light; // after the view model, which applies the Theme preference
        try
        {
            await Ui.WaitUntil(() => vm.Mapper.HasMap, what: "map opened");
            vm.SessionMapper!.Teleport(vm.SessionMapper.Map!.Database.RoomsByVnum(1001).Single().Id);
            var window = new MapperWindow { DataContext = vm.Mapper, Width = 760, Height = 560 };
            window.Show();
            Ui.Drain();
            vm.Mapper.ZoomToFitCommand.Execute(null);
            Ui.Drain();

            var expected = variant == "dark" ? MapTheme.Dark : MapTheme.Light;
            Assert.True(vm.Mapper.View.Settings.UsesTheme);
            Assert.Equal(expected.Background, vm.Mapper.View.Settings.Background);
            using var frame = window.CaptureRenderedFrame()!;
            var panel = window.FindControl<MapPanel>("Panel")!;
            var corner = panel.MapView.TranslatePoint(new Point(3, 3), window)!.Value;
            Assert.Equal(expected.Background, Pixel(frame, (int)corner.X, (int)corner.Y));
            Save(frame, $"mapper-{variant}.png");

            // "Use cMUD colours": white map whatever the theme.
            vm.Mapper.UseCmudColors = true;
            Ui.Drain();
            Assert.False(vm.Mapper.View.Settings.UsesTheme);
            Assert.Equal(Colors.White, vm.Mapper.View.Settings.Background);
            using var cmud = window.CaptureRenderedFrame()!;
            Assert.Equal(Colors.White, Pixel(cmud, (int)corner.X, (int)corner.Y));
            if (variant == "dark") Save(cmud, "mapper-dark-cmud-colours.png");
            window.Close();
        }
        finally
        {
            vm.Dispose();
            dir.Dispose();
            app.RequestedThemeVariant = previous;
        }
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task MapperWindow_EditMode_Renders(string variant)
    {
        var app = Application.Current!;
        var previous = app.RequestedThemeVariant;
        var (vm, dir) = ViewModelWithMap("Edit");
        app.RequestedThemeVariant = variant == "dark" ? ThemeVariant.Dark : ThemeVariant.Light; // after the view model, which applies the Theme preference
        try
        {
            await Ui.WaitUntil(() => vm.Mapper.HasMap, what: "map opened");
            var mapper = vm.Mapper;
            var db = mapper.Map!.Database;
            vm.SessionMapper!.Teleport(db.RoomsByVnum(1001).Single().Id);
            var window = new MapperWindow { DataContext = mapper, Width = 760, Height = 560 };
            window.Show();
            Ui.Drain();
            mapper.EditMode = true;
            mapper.FollowCurrentRoom = false;
            mapper.View.Scale = 0.16;
            mapper.View.Center = new Point(600, 480);
            // A selection, a door, a one-way link and a label, as drawn in edit mode.
            var market = db.RoomsByVnum(1004).Single();
            var spice = db.RoomsByVnum(1005).Single();
            mapper.View.SelectRooms([market.Id, spice.Id]);
            var docks = db.ExitsFrom(db.RoomsByVnum(1006).Single().Id).First(e => e.ToId == db.RoomsByVnum(1007).Single().Id);
            mapper.SetDoor(docks.Id, DoorKind.Locked);
            var library = db.ExitsFrom(db.RoomsByVnum(1002).Single().Id).First(e => e.ToId == db.RoomsByVnum(1012).Single().Id);
            mapper.SetOneWay(library.Id);
            mapper.View.AddLabel(new Point(840, 560), "Harbour District");
            mapper.View.SelectRooms([market.Id, spice.Id]);
            mapper.View.Interaction = new MapInteraction { DraggedRoomIds = [market.Id, spice.Id], DragOffset = new Vector(0, 240) };
            Ui.Drain();
            using var frame = window.CaptureRenderedFrame()!;
            Save(frame, $"mapper-edit-{variant}.png");
            mapper.View.Interaction = null;
            window.Close();
        }
        finally
        {
            vm.Dispose();
            dir.Dispose();
            app.RequestedThemeVariant = previous;
        }
    }
}
