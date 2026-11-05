using AzMud.App.Mapping;
using AzMud.App.Session;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Mapper.UI;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;

namespace AzMud.App.Tests;

public class SmokeTests
{
    private static MainWindowViewModel ViewModelWithMap(TempDir dir, bool docked)
    {
        var prefs = new MemoryPreferencesStore();
        prefs.Current.MapperDocked = docked;
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)), preferences: prefs);
        var map = dir.File("smoke.dbm");
        LoopbackMud.CreateMap(map);
        vm.ConnectTo(new Profile { Name = "Smoke", Host = "smoke.invalid", MapFile = map });
        return vm;
    }

    [AvaloniaFact]
    public async Task MainWindow_WithDockedMapper_Renders()
    {
        using var dir = new TempDir();
        var vm = ViewModelWithMap(dir, docked: true);
        await Ui.WaitUntil(() => vm.Mapper.HasMap, what: "map opened");
        vm.SessionMapper!.Teleport(vm.SessionMapper.Map!.Database.RoomsByVnum(1001).Single().Id);

        var window = new MainWindow { DataContext = vm, Width = 1100, Height = 700 };
        window.Show();
        Ui.Drain();
        var panel = window.MapPanel!;
        Assert.True(panel.IsEffectivelyVisible);
        Assert.False(vm.Active.Layout.IsFloating(vm.Active.Layout.Map));
        Assert.True(panel.Bounds.Width >= 200, $"docked panel width {panel.Bounds.Width}");
        Assert.Same(vm.Mapper, panel.DataContext);
        Assert.Equal("Town Square · vnum 1001 · Loopback Town", vm.Mapper.StatusText);
        Assert.Equal(LoopbackMud.ZoneName, vm.Mapper.SelectedZone?.Name);

        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        SaveIfRequested(frame!, "main-docked.png");

        // View › Mapper closes the map panel and opens it again (the same view, where it was).
        vm.ToggleMapperPanelCommand.Execute(null);
        Ui.Drain();
        Assert.False(vm.IsMapperVisible);
        Assert.Null(window.MapPanel);
        vm.ToggleMapperPanelCommand.Execute(null);
        Ui.Drain();
        Assert.True(vm.IsMapperVisible);
        Assert.Same(panel, window.MapPanel);
        Assert.True(panel.IsEffectivelyVisible);
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public async Task MapperWindow_Toolbar_Works()
    {
        using var dir = new TempDir();
        var vm = ViewModelWithMap(dir, docked: false);
        await Ui.WaitUntil(() => vm.Mapper.HasMap, what: "map opened");
        var mapper = vm.Mapper;
        var window = new MapHostWindow { DataContext = mapper, Width = 700, Height = 500 };
        window.Show();
        Ui.Drain();

        var scale = mapper.View.Scale;
        mapper.ZoomInCommand.Execute(null);
        Assert.True(mapper.View.Scale > scale);
        mapper.ZoomOutCommand.Execute(null);
        Assert.Equal(scale, mapper.View.Scale, 6);
        mapper.ZoomToFitCommand.Execute(null);
        Assert.True(mapper.View.FollowPaused);

        mapper.LevelUpCommand.Execute(null);
        Assert.Equal(1, mapper.View.Level); // Tower Top
        Assert.Equal("+1", mapper.LevelText);
        mapper.LevelDownCommand.Execute(null);
        Assert.Equal(0, mapper.View.Level);

        mapper.Mode = AzMud.Mapper.Tracking.MapperMode.Off;
        Assert.Equal(AzMud.Mapper.Tracking.MapperMode.Off, vm.SessionMapper!.Map!.Tracker.Mode);

        var room = vm.SessionMapper.Map.Database.RoomsByVnum(1014).Single();
        Assert.True(mapper.Teleport(room.Id));
        mapper.CenterOnMeCommand.Execute(null);
        Assert.Equal(1, mapper.View.Level);
        Assert.Equal("Tower Top", mapper.RoomName);

        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        SaveIfRequested(frame!, "mapper-window.png");
        window.Close();
        vm.Dispose();
    }

    [AvaloniaFact]
    public void MapperWindow_WithoutMap_ShowsOpenAndNewButtons()
    {
        var vm = new MapperViewModel { ProfileName = "Nobody" };
        var window = new MapHostWindow { DataContext = vm, Width = 500, Height = 400 };
        window.Show();
        Ui.Drain();
        var panel = window.Panel;
        Assert.False(panel.MapView.IsVisible);
        Assert.Equal("No map loaded for Nobody.", vm.EmptyText);
        window.Close();
    }

    [AvaloniaFact]
    public void RoomPropertiesWindow_Renders()
    {
        using var dir = new TempDir();
        LoopbackMud.CreateMap(dir.File("r.dbm"));
        var map = AzMud.Mapper.Services.MapService.Open(dir.File("r.dbm"));
        var window = new RoomPropertiesWindow { DataContext = new RoomPropertiesViewModel(map, map.Database.Rooms.First()) };
        window.Show();
        Ui.Drain();
        Assert.StartsWith("Room ", window.Title);
        window.Close();
    }

    /// <summary>Set AZMUD_TEST_SHOTS=/dir to keep the headless renders.</summary>
    private static void SaveIfRequested(WriteableBitmap frame, string name)
    {
        if (Environment.GetEnvironmentVariable("AZMUD_TEST_SHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            frame.Save(Path.Combine(dir, name), PngBitmapEncoderOptions.Default);
        }
    }
}
