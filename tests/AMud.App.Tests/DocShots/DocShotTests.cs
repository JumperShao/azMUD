using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Model;
using AMud.Mapper.Walking;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;

namespace AMud.App.Tests.DocShots;

/// <summary>
/// The documentation site's screenshots (pages/docs/images/shots, listed in pages/SHOTS.md), rendered headless from the
/// real windows against the built-in loopback MUD serving the docs' demo world (<see cref="DemoWorld"/>) and a demo
/// package (<see cref="DemoPackage"/>). Opt-in: they run only with <c>AMUD_DOCSHOTS=1</c> (pages/tools/shots.sh).
/// </summary>
[Trait("Category", "DocShots")]
public sealed class DocShotTests
{
    internal static string? OutDir =>
        Environment.GetEnvironmentVariable("AMUD_DOCSHOTS") is { Length: > 0 }
            ? Environment.GetEnvironmentVariable("AMUD_DOCSHOTS_DIR") ?? Path.Combine(RepoRoot(), "pages", "docs", "images", "shots")
            : null;

    internal static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "pages")) && File.Exists(Path.Combine(d.FullName, "AMud.slnx"))) return d.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    internal static void Save(TopLevel window, string name)
    {
        Ui.Drain();
        using var frame = window.CaptureRenderedFrame()!;
        Directory.CreateDirectory(OutDir!);
        frame.Save(Path.Combine(OutDir!, name), PngBitmapEncoderOptions.Default);
    }

    private static void SkipUnlessAsked() =>
        Assert.SkipWhen(OutDir is null, "set AMUD_DOCSHOTS=1 to render the documentation's screenshots");

    /// <summary>A session connected to the demo world, its map open and the player in Riverbend Square.</summary>
    internal static Task<LoopbackHarness> StartAsync() =>
        LoopbackHarness.StartAsync(mud: DemoWorld.CreateMud(), configure: DemoPackage.AddTo, createMap: DemoWorld.CreateMap);

    /// <summary>Some lively output: a look, chat, a fight.</summary>
    internal static async Task PlayAsync(LoopbackHarness h)
    {
        h.ViewModel.Input.Submit("look");
        await Task.Delay(250);
        h.Mud.Broadcast("\e[1;35mMira tells you 'Meet me at the Rusty Anchor when you are done?'\e[0m");
        await Task.Delay(120);
        h.Mud.Broadcast("\e[33m[Gossip] Tobin: anyone selling a lantern? the mine is pitch black\e[0m");
        await Task.Delay(120);
        h.Mud.Broadcast("\e[1;31mA goblin attacks you!\e[0m\r\nYou slash the goblin. \e[32m[12]\e[0m\r\nThe goblin misses you.\r\nYou kick the goblin. \e[32m[7]\e[0m\r\n\e[1;37mThe goblin is DEAD!\e[0m\r\nYou get 9 gold coins from the corpse of the goblin.");
        await Task.Delay(250);
    }

    private static MainWindow ShowMain(LoopbackHarness h, int width = 1280, int height = 800)
    {
        var window = new MainWindow { DataContext = h.ViewModel, Width = width, Height = height };
        window.Show();
        h.ViewModel.IsMapperVisible = true;
        Ui.Drain();
        return window;
    }

    private static void FrameMap(LoopbackHarness h, double scale = 0.42)
    {
        var view = h.MapperView.View;
        view.Scale = scale;
        view.CenterOnCurrentRoom();
        view.Invalidate();
        Ui.Drain();
    }

    // ------------------------------------------------------------------ the main window

    [AvaloniaFact]
    public async Task Main_window()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var window = ShowMain(h);
        await PlayAsync(h);
        FrameMap(h, 0.32);
        Save(window, "main-window.png");

        var app = Application.Current!;
        var theme = app.RequestedThemeVariant;
        try
        {
            app.RequestedThemeVariant = ThemeVariant.Light;
            Ui.Drain();
            await Task.Delay(100);
            Save(window, "main-window-light.png");
        }
        finally
        {
            app.RequestedThemeVariant = theme;
        }
        window.Close();
    }

    // ------------------------------------------------------------------ the mapper

    private static (MapHostWindow Window, MapperViewModel Map) ShowMap(LoopbackHarness h, int width = 900, int height = 640)
    {
        var window = new MapHostWindow { DataContext = h.MapperView, Width = width, Height = height };
        window.Show();
        Ui.Drain();
        return (window, h.MapperView);
    }

    [AvaloniaFact]
    public async Task Map()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var (window, map) = ShowMap(h);
        FrameMap(h);
        Save(window, "map.png");

        map.EditMode = true;
        var square = h.Key(2001);
        map.View.Select(h.Key(2004));
        map.View.Invalidate();
        Ui.Drain();
        Save(window, "map-edit.png");
        map.EditMode = false;
        _ = square;
        window.Close();
    }

    [AvaloniaFact]
    public async Task Map_walk()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var (window, map) = ShowMap(h);
        FrameMap(h);
        // A Slow walk to the lighthouse: the path highlighted, the queue below the map.
        h.Mud.ResponseDelay = TimeSpan.FromMilliseconds(300);
        map.WalkMode = WalkMode.Slow;
        Assert.Equal(AMud.App.Mapping.WalkResult.Started, map.WalkTo(h.Key(2022)));
        await Ui.WaitUntil(() => h.CurrentVnum == 2007, what: "the walk under way");
        Save(window, "map-walk.png");
        map.ClearQueueCommand.Execute(null);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Map_maze()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var (window, map) = ShowMap(h);
        FrameMap(h);
        map.WalkMode = WalkMode.Safe;
        // The clearing is past the Whispering Woods: the walk stops in the maze's first room.
        map.WalkTo(h.Key(2018));
        await Ui.WaitUntil(() => h.CurrentVnum == 2016 && !map.IsWalking, what: "the walk stops at the maze");
        FrameMap(h);
        Save(window, "map-maze.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Map_pause()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var (window, map) = ShowMap(h);
        FrameMap(h);
        map.WalkMode = WalkMode.Safe;
        // The mine shaft is past the mine entrance, a Pause room: the walk pauses there.
        map.WalkTo(h.Key(2020));
        await Ui.WaitUntil(() => map.IsWalkPaused, what: "the walk pauses at the mine entrance");
        FrameMap(h);
        Save(window, "map-pause.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Map_dialogs()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        h.MapperView.EditMode = true;
        var map = h.Mapper.Map!;

        var room = map.Database.GetRoom(h.Key(2019))!; // the mine entrance: a Pause room
        var props = new RoomPropertiesViewModel(map, room, h.Mapper);
        var rp = new RoomPropertiesWindow { DataContext = props, Width = 760, Height = 560 };
        rp.Show();
        Ui.Drain();
        Save(rp, "room-properties.png");
        props.SelectedPageIndex = 3; // Other
        Ui.Drain();
        Save(rp, "room-properties-other.png");
        rp.Close();

        var kinds = new RoomKindsViewModel(map);
        kinds.Selected = kinds.Rows.FirstOrDefault(r => r.Name == "shop");
        var kw = new RoomKindsWindow { DataContext = kinds };
        kw.Show();
        Save(kw, "room-types.png");
        kw.Close();

        var links = new LinkKindsViewModel(map);
        links.Selected = links.Rows.FirstOrDefault(r => r.Name == "Door");
        var lw = new LinkKindsWindow { DataContext = links };
        lw.Show();
        Save(lw, "link-kinds.png");
        lw.Close();

        var prefs = new MapPreferencesViewModel(new MapPreferencesContext(map, h.MapperView.View.Zone,
            h.ViewModel.CreatePreferencesContext(h.ViewModel.Active)), "Speedwalking");
        var pw = new MapPreferencesWindow { DataContext = prefs, Width = 980, Height = 680 };
        pw.Show();
        Save(pw, "map-preferences.png");
        pw.Close();
    }

    // ------------------------------------------------------------------ the package editor

    [AvaloniaFact]
    public void Package_editor()
    {
        SkipUnlessAsked();
        var profile = new Profile();
        DemoPackage.AddTo(profile);
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1180, Height = 720 };
        window.Show();
        Ui.Drain();

        void Shot(SettingItem item, string name)
        {
            editor.SelectItem(item);
            Ui.Drain();
            Save(window, name);
        }

        var all = profile.All<SettingItem>().ToList();
        Shot(all.OfType<Trigger>().First(t => t.Comment == "Drink a potion below @hpLow"), "package-editor.png");
        Shot(all.OfType<Alias>().First(a => a.Name == "kk"), "editor-alias.png");
        Shot(all.OfType<Trigger>().First(t => t.Comment == "Fight back"), "editor-trigger.png");
        Shot(all.OfType<Variable>().First(v => v.Name == "friends"), "editor-variable.png");
        Shot(all.OfType<EventSetting>().First(), "editor-event.png");
        Shot(all.OfType<AMud.Core.Model.Button>().First(), "editor-button.png");
        Shot(all.OfType<Macro>().First(), "editor-macro.png");
        Shot(all.OfType<PathSetting>().First(), "editor-path.png");
        window.Close();
    }
}
