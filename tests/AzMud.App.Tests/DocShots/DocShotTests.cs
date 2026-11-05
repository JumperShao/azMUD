using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using AzMud.Mapper.Walking;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;

namespace AzMud.App.Tests.DocShots;

/// <summary>
/// The documentation site's screenshots (pages/docs/images/shots, listed in pages/SHOTS.md), rendered headless from the
/// real windows against the built-in loopback MUD serving the docs' demo world (<see cref="DemoWorld"/>) and a demo
/// package (<see cref="DemoPackage"/>). Opt-in: they run only with <c>AZMUD_DOCSHOTS=1</c> (pages/tools/shots.sh).
/// </summary>
[Trait("Category", "DocShots")]
public sealed class DocShotTests
{
    internal static string? OutDir =>
        Environment.GetEnvironmentVariable("AZMUD_DOCSHOTS") is { Length: > 0 }
            ? Environment.GetEnvironmentVariable("AZMUD_DOCSHOTS_DIR") ?? Path.Combine(RepoRoot(), "pages", "docs", "images", "shots")
            : null;

    internal static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (Directory.Exists(Path.Combine(d.FullName, "pages")) && File.Exists(Path.Combine(d.FullName, "AzMud.slnx"))) return d.FullName;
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
        Assert.SkipWhen(OutDir is null, "set AZMUD_DOCSHOTS=1 to render the documentation's screenshots");

    /// <summary>A session connected to the demo world, its map open and the player in Riverbend Square.</summary>
    internal static Task<LoopbackHarness> StartAsync() =>
        LoopbackHarness.StartAsync(mud: DemoWorld.CreateMud(), configure: DemoPackage.AddTo, createMap: DemoWorld.CreateMap);

    /// <summary>Some lively output: a look, chat, a fight.</summary>
    internal static async Task PlayAsync(LoopbackHarness h)
    {
        // Without the app's own start-up notes: the shots read like a session in play.
        h.ViewModel.ClearOutputCommand.Execute(null);
        h.Mud.Broadcast("\e[1;36mWelcome to Riverbend\e[0m, a quiet river town at the edge of the Whispering Woods.");
        await Task.Delay(150);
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
        Assert.Equal(AzMud.App.Mapping.WalkResult.Started, map.WalkTo(h.Key(2022)));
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
        Shot(all.OfType<AzMud.Core.Model.Button>().First(), "editor-button.png");
        Shot(all.OfType<Macro>().First(), "editor-macro.png");
        Shot(all.OfType<PathSetting>().First(), "editor-path.png");
        window.Close();
    }

    // ------------------------------------------------------------------ the session window, batch 2

    [AvaloniaFact]
    public async Task Session_window_features()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var window = ShowMain(h);
        h.ViewModel.IsMapperVisible = false;
        await PlayAsync(h);
        var tab = h.ViewModel.Active!;

        // Buttons on the button bar: a plain one (Temple, from the demo package), a toggle and a multi-state one.
        tab.Input.Submit("#BUTTON 2 {Look} {look}");
        tab.Input.Submit("#BUTTON 3 {Auto-heal: off} {#VAR autoheal 1} {Auto-heal: on} {#VAR autoheal 0}");
        tab.Input.Submit("#BUTTON 4 {Score} {score}");
        await Task.Delay(300);
        Save(window, "button-bar.png");

        // Gauges and the status line, fed from variables.
        tab.Input.Submit("#VAR hp 412;#VAR maxhp 520;#VAR mana 236;#VAR maxmana 300;#VAR gold 1234");
        tab.Input.Submit("#GAUGE hpbar HP @hp @maxhp 200 {} green red");
        tab.Input.Submit("#GAUGE manabar Mana @mana @maxmana 150 {} blue red");
        tab.Input.Submit("#STATUS {Gold: @gold   Target: @target   Room: %roomname()}");
        await Task.Delay(500);
        Save(window, "status-gauges.png");

        // Named windows: channels captured by #WIN, docked under the output.
        tab.Input.Submit("#WIN Chat {[Gossip] Tobin: anyone selling a lantern?}");
        tab.Input.Submit("#WIN Chat {[Gossip] Ash: try the armourer, east of the square}");
        tab.Input.Submit("#WIN Tells {Mira tells you: meet me at the Rusty Anchor}");
        await Task.Delay(500);
        Save(window, "named-windows.png");

        // The command line: a command with several parts typed in.
        var input = window.ActiveView!.CommandInput;
        input.Text = "kk goblin;#WAIT 2000;get all corpse";
        input.CaretIndex = input.Text.Length;
        await Task.Delay(200);
        Save(window, "command-line.png");
        input.Text = "";

        // Find in the scrollback.
        h.ViewModel.OpenFindCommand.Execute(null);
        tab.Find.Query = "goblin";
        await Task.Delay(300);
        tab.Find.Previous();
        await Task.Delay(300);
        Save(window, "find.png");
        tab.Find.Close();

        // Scrolled back while output arrives: the live pane below.
        for (var i = 0; i < 40; i++) h.Mud.Broadcast($"\e[33m[Gossip] Tobin: line {i} of a very long story about lanterns\e[0m");
        await Task.Delay(500);
        window.ActiveView!.Output.Main.ScrollRows(-25);
        h.Mud.Broadcast("\e[1;35mMira tells you 'Are you still there?'\e[0m");
        await Task.Delay(500);
        Save(window, "scrollback-split.png");
        window.ActiveView!.Output.ScrollToEnd();

        // The debugger: its own window (it floats by default), or docked in the main window.
        h.ViewModel.ShowDebuggerCommand.Execute(null);
        tab.Input.Submit("#DEBUG Checking the healing trigger");
        tab.Input.Submit("#WATCH @hp;#VAR hp 180");
        tab.Input.Submit("#NOSUCHCOMMAND");
        await Task.Delay(600);
        Ui.Drain();
        if (tab.Layout.WindowOf(tab.Layout.Debugger)?.Host is TopLevel debugger) Save(debugger, "debugger.png");
        else Save(window, "debugger.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Dialogs()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();

        // A library of a few (invented) sessions, with a password store, as a player's would look.
        var library = new AzMud.App.Services.ProfileLibrary(new AzMud.App.Services.CredentialProfileStore(
            new MemoryProfileStore(), new DocCredentialStore()));
        library.Add(new Profile { Name = "Riverbend", Host = "riverbend.example.org", Port = 4000, Character = "Ash" });
        library.Add(new Profile { Name = "Northern Realms", Host = "realms.example.net", Port = 6666, Character = "Thorne" });
        library.Add(new Profile { Name = "Shadow Keep", Host = "shadowkeep.example.com", Port = 2323 });
        var sessions = new SessionsViewModel(library);
        sessions.SelectedProfile = sessions.Profiles.FirstOrDefault(p => p.Name == "Riverbend");
        var sw = new SessionsWindow { DataContext = sessions };
        sw.Show();
        Save(sw, "sessions.png");
        // A session set up to log in by itself: the character, a saved password, auto-login.
        if (sessions.SelectedProfile is { } riverbend)
        {
            riverbend.Password = "correct horse";
            riverbend.SavePassword = true;
            riverbend.AutoLogin = true;
        }
        Ui.Drain();
        Save(sw, "session-settings.png");
        sw.Close();

        var prefs = h.ViewModel.CreatePreferencesViewModel();
        var pw = new PreferencesWindow { DataContext = prefs, Width = 980, Height = 700 };
        pw.Show();
        Save(pw, "preferences.png");
        prefs.ShowPage("Scripting/Special Characters");
        Ui.Drain();
        Save(pw, "preferences-scripting.png");
        pw.Close();

        var help = new HelpViewModel(AzMud.App.Services.HelpLibrary.Default, _ => { });
        help.Show("#WALK");
        var hw = new HelpWindow { DataContext = help, Width = 1000, Height = 680 };
        hw.Show();
        Ui.Drain();
        Save(hw, "help.png");
        hw.Close();

        var prompt = ScriptDialogs.CreatePrompt("What is your character's name?", "Ash", password: false);
        prompt.Show();
        Save(prompt, "script-prompt.png");
        prompt.Close();

        var portals = new PortalsViewModel(h.Mapper.Map!, h.Key(2003));
        var po = new PortalsWindow { DataContext = portals };
        po.Show();
        Save(po, "portals.png");
        po.Close();

        var wizard = new MapperConfigWizardViewModel(new AzMud.Mapper.Services.MapperSettings(), reconfigure: false, new MapperConfigWizardHost
        {
            ParseText = text => AzMud.Client.Logging.LogReader.Read(text, AzMud.Client.Logging.LogFormat.Ansi),
        });
        var ww = new MapperConfigWizardWindow { DataContext = wizard };
        ww.Show();
        Save(ww, "mapper-wizard.png");
        ww.Close();
    }

    [AvaloniaFact]
    public void Editor_details()
    {
        SkipUnlessAsked();
        var profile = new Profile();
        DemoPackage.AddTo(profile);
        var editor = new SettingsEditorViewModel(profile, _ => { }, () => { });
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1180, Height = 720 };
        window.Show();
        editor.SelectItem(profile.All<Trigger>().First(t => t.Comment == "Fight back"));
        Ui.Drain();
        editor.SelectTab(EditorTab.Test);
        Ui.Drain();
        Save(window, "editor-trigger-tester.png");
        editor.SelectItem(profile.All<Trigger>().First(t => t.Comment == "Drink a potion below @hpLow"));
        editor.SelectTab(EditorTab.Script);
        Ui.Drain();
        Save(window, "script-editor-hints.png");
        window.Close();
    }
}
