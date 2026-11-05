using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using AzMud.App.Services;
using AzMud.Import.Package;
using AzMud.Mapper.UI;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using AzMud.Mapper.Tracking;
using AzMud.Mapper.Services;
using MenuItem = Avalonia.Controls.MenuItem;
using Button = Avalonia.Controls.Button;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using System.Text.Json.Nodes;
using AzMud.App.Claude;

namespace AzMud.App.Tests.DocShots;

/// <summary>
/// The tutorials' screenshots (pages/docs/images/shots/tut-*.png, listed in pages/SHOTS.md), taken in the default
/// Loopback Town world by typing what each tutorial says. Opt-in with <c>AZMUD_DOCSHOTS=1</c> like <see cref="DocShotTests"/>.
/// </summary>
[Trait("Category", "DocShots")]
public sealed class DocTutorialShotTests
{
    private static void SkipUnlessAsked() =>
        Assert.SkipWhen(DocShotTests.OutDir is null, "set AZMUD_DOCSHOTS=1 to render the documentation's screenshots");

    private static void Save(TopLevel window, string name) => DocShotTests.Save(window, name);

    private static Task<LoopbackHarness> StartAsync(Action<Profile>? configure = null) => LoopbackHarness.StartAsync(configure: configure);

    private static MainWindow ShowMain(LoopbackHarness h, bool map = true, int width = 1280, int height = 800)
    {
        var window = new MainWindow { DataContext = h.ViewModel, Width = width, Height = height };
        window.Show();
        h.ViewModel.IsMapperVisible = map;
        Ui.Drain();
        return window;
    }

    private static void FrameMap(LoopbackHarness h, double scale = 0.3)
    {
        var view = h.MapperView.View;
        view.Scale = scale;
        view.CenterOnCurrentRoom();
        view.Invalidate();
        Ui.Drain();
    }

    private static async Task Type(LoopbackHarness h, params string[] lines)
    {
        foreach (var line in lines)
        {
            h.ViewModel.Active!.Input.Submit(line);
            await Task.Delay(120);
        }
        Ui.Drain();
    }

    private static async Task Settle(int ms = 400)
    {
        await Task.Delay(ms);
        Ui.Drain();
    }

    /// <summary>View › (kind): the session's package editor in a window, showing only that kind.</summary>
    private static SettingsEditorWindow OpenEditor(LoopbackHarness h, SettingKind? kind, int width = 1180, int height = 720)
    {
        h.ViewModel.Active!.ShowSettingsEditorCommand.Execute(null);
        Ui.Drain();
        var editor = h.Windows.SettingsEditors[^1];
        var window = new SettingsEditorWindow { DataContext = editor, Width = width, Height = height };
        window.Show();
        Ui.Drain();
        if (kind is { } k) editor.KindFilters.First(f => f.Kind == k).Toggle();
        Ui.Drain();
        return window;
    }

    private static SettingsEditorViewModel EditorOf(SettingsEditorWindow w) => (SettingsEditorViewModel)w.DataContext!;

    // ------------------------------------------------------------------ your first alias

    [AvaloniaFact]
    public async Task First_alias()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var window = ShowMain(h);
        await Type(h, "#ALIAS tt {n;n}", "tt");
        await Ui.WaitUntil(() => h.CurrentVnum == 1003, what: "the temple");
        await Settle();
        FrameMap(h, 0.25);
        Save(window, "tut-first-alias-temple.png");
        window.Close();

        await Type(h, "#ALIAS back {s;s}", "back");
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "the square");
        await Type(h, "#ALIAS greet {say Hello, %1;wave %1}");
        var ew = OpenEditor(h, SettingKind.Alias);
        EditorOf(ew).SelectItem(h.Profile.All<Alias>().First(a => a.Name == "tt"));
        Ui.Drain();
        Save(ew, "tut-first-alias-editor.png");
        ew.Close();
    }

    // ------------------------------------------------------------------ your first trigger

    [AvaloniaFact]
    public async Task First_trigger()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var window = ShowMain(h);
        await Type(h, "#TRIGGER {tells you} {#COLOR bold,red}", "#SHOW {Gandalf tells you, 'Have you seen my hat?'}");
        await Settle();
        FrameMap(h);
        Save(window, "tut-first-trigger-red.png");

        await Type(h, "#UNTRIGGER {tells you}", "#TRIGGER {^(%w) tells you, '(*)'} {#COLOR bold,red;reply Thanks, %1}");
        window.Close();
        var ew = OpenEditor(h, SettingKind.Trigger);
        var ed = EditorOf(ew);
        ed.SelectItem(h.Profile.All<Trigger>().First(t => t.Pattern.StartsWith("^(%w)")));
        Ui.Drain();
        Save(ew, "tut-first-trigger-editor.png");
        ed.SelectTab(EditorTab.Test);
        Ui.Drain();
        var tester = ed.TriggerTester!;
        tester.SampleText = "Mira tells you, 'Hello'";
        tester.Test();
        Ui.Drain();
        Save(ew, "tut-first-trigger-tester.png");
        ew.Close();
    }

    // ------------------------------------------------------------------ a chat window

    [AvaloniaFact]
    public async Task Chat_window()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var window = ShowMain(h);
        await Type(h, "#WINDOW Chat",
            "#TRIGGER {^(%w) tells you,} {#CAPTURE Chat;#GAG} Channels",
            "#TRIGGER {^~[Gossip~]} {#CAPTURE Chat;#GAG} Channels",
            "look",
            "#SHOW {Gandalf tells you, 'Have you seen my hat?'}",
            "#SHOW {[Gossip] Aragorn: anyone want to group for the dragon?}");
        await Settle(600);
        FrameMap(h);
        Save(window, "tut-chat-window-docked.png");
        window.Close();
    }

    // ------------------------------------------------------------------ buttons

    private static readonly string[] ButtonCommands =
    [
        "#BUTTON look {Look} {look}", "#BUTTON north {N} {n}", "#BUTTON south {S} {s}", "#BUTTON east {E} {e}", "#BUTTON west {W} {w}",
        "#BUTTON autoheal {Auto-heal: off} {#SAY Auto-heal is on} {Auto-heal: on} {#SAY Auto-heal is off} {} autoheal",
    ];

    [AvaloniaFact]
    public async Task Buttons()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var window = ShowMain(h);
        await Type(h, ButtonCommands);
        // The toggle is on: click it as the tutorial does.
        var toggle = h.Profile.All<AzMud.Core.Model.Button>().First(b => b.Name == "autoheal");
        h.ViewModel.Active!.Session!.SubmitInput("#VAR autoheal 1");
        await Settle(600);
        FrameMap(h);
        Save(window, "tut-buttons-bar.png");
        window.Close();

        var ew = OpenEditor(h, SettingKind.Button);
        EditorOf(ew).SelectItem(toggle);
        Ui.Drain();
        Save(ew, "tut-buttons-editor.png");
        ew.Close();
    }

    // ------------------------------------------------------------------ the status bar

    [AvaloniaFact]
    public async Task Status_bar()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var window = ShowMain(h, map: false);
        await Type(h, "#VAR hp 100;#VAR maxhp 100;#VAR mana 80;#VAR maxmana 80;#VAR moves 120",
            "#GAUGE hp {HP} @hp @maxhp {@maxhp/4} \"\" #2EA043 red #303030",
            "#GAUGE mana {Mana} @mana @maxmana {@maxmana/4} \"\" #3A7BD5 #D0A020 #303030",
            "#STATUS {Moves: @moves}",
            "#TRIGGER {^<(%d)hp (%d)m (%d)mv>} {#VAR hp %1;#VAR mana %2;#VAR moves %3} \"\" \"prompt|nocr\"",
            "look");
        await Settle(600);
        Save(window, "tut-status-gauges.png");
        await Type(h, "#SHOWPROMPT {<18hp 40m 90mv>}");
        await Settle(600);
        Save(window, "tut-status-low.png");
        window.Close();
    }

    // ------------------------------------------------------------------ auto-heal

    private const string HealTrigger =
        "#TRIGGER {^<(%d)hp (%d)m (%d)mv>} {#VAR hp %1;#IF (@hp < @healat and @healwait = 0 and @autoheal = 1) {quaff red;#VAR healwait 1;#ALARM {+10} {#VAR healwait 0}}} \"\" \"prompt|nocr\"";

    [AvaloniaFact]
    public async Task Auto_heal()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        await Type(h, "#VAR healat 40", "#VAR healwait 0", "#VAR autoheal 1", HealTrigger);
        var ew = OpenEditor(h, SettingKind.Trigger);
        var ed = EditorOf(ew);
        ed.SelectItem(h.Profile.All<Trigger>().First());
        Ui.Drain();
        ed.ReformatScript();
        Ui.Drain();
        Save(ew, "tut-auto-heal-trigger.png");
        ew.Close();

        var window = ShowMain(h, map: false);
        await Type(h, "look");
        await Settle();
        await Type(h, "#SHOWPROMPT {<35hp 80m 120mv>}");
        await Settle(600);
        Save(window, "tut-auto-heal-output.png");
        window.Close();
    }

    // ------------------------------------------------------------------ helpers for menus and the map

    private static MenuItem? FindMenu(Visual root, string header) =>
        root.GetVisualDescendants().OfType<MenuItem>().FirstOrDefault(m => m.Header as string == header);

    private static (MapHostWindow Window, MapperViewModel Map) ShowMap(LoopbackHarness h, int width = 900, int height = 640)
    {
        var window = new MapHostWindow { DataContext = h.MapperView, Width = width, Height = height };
        window.Show();
        Ui.Drain();
        return (window, h.MapperView);
    }

    private static void FrameMapOf(LoopbackHarness h, double scale)
    {
        var view = h.MapperView.View;
        view.Scale = scale;
        view.CenterOnCurrentRoom();
        view.Invalidate();
        Ui.Drain();
    }

    /// <summary>The window position of a map room (the map view centred on the current room).</summary>
    private static Point RoomAt(Window window, MapHostWindow host, LoopbackHarness h, int vnum)
    {
        var view = host.Panel.MapView;
        var room = h.Mapper.Map!.Database.GetRoom(h.Key(vnum))!;
        var vm = h.MapperView.View;
        var local = MapRenderer.ToScreen(new Point(room.X, room.Y), vm.State(view.Bounds.Size)!, view.Bounds.Size);
        return view.TranslatePoint(local, window) ?? local;
    }

    // ------------------------------------------------------------------ speedwalking

    [AvaloniaFact]
    public async Task Speedwalk_record()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        var window = ShowMain(h);
        await Type(h, "#MARK", "e", "e", "e", "s");
        await Ui.WaitUntil(() => h.CurrentVnum == 1007, what: "the docks");
        await Settle(900);
        FrameMap(h, 0.3);
        var actions = FindMenu(window, "Actions");
        Assert.NotNull(actions);
        actions!.IsSubMenuOpen = true;
        Ui.Drain();
        await Settle(200);
        Save(window, "tut-speedwalk-record.png");
        actions.IsSubMenuOpen = false;
        window.Close();
    }

    // ------------------------------------------------------------------ mapping a new area

    [AvaloniaFact]
    public async Task Map_first_room()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        await h.ViewModel.Active!.NewMapCommand.ExecuteAsync(null);
        Ui.Drain();
        h.MapperView.Mode = MapperMode.Map;
        h.MapperView.EditMode = true;
        var (window, _) = ShowMap(h);
        await Type(h, "look");
        await Settle(600);
        FrameMapOf(h, 0.5);
        Save(window, "tut-map-first-room.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Map_edit_fix()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        h.MapperView.EditMode = true;
        var (window, map) = ShowMap(h, 900, 700);
        map.FollowCurrentRoom = false;
        map.View.Scale = 0.4;
        var north = h.Mapper.Map!.Database.GetRoom(h.Key(1002))!;
        map.View.Center = new Point(north.X, north.Y);
        Ui.Drain();
        var temple = h.Key(1003);
        map.View.Select(temple);
        Ui.Drain();
        var from = RoomAt(window, window, h, 1003);
        var to = new Point(from.X + 14, from.Y + 9);
        window.MouseDown(new Point(2, window.Bounds.Height - 2), MouseButton.Middle);
        window.MouseUp(new Point(2, window.Bounds.Height - 2), MouseButton.Middle);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        window.MouseMove(to);
        window.MouseUp(to, MouseButton.Left);
        Ui.Drain();
        var now = RoomAt(window, window, h, 1003);
        window.MouseDown(new Point(2, window.Bounds.Height - 2), MouseButton.Middle);
        window.MouseUp(new Point(2, window.Bounds.Height - 2), MouseButton.Middle);
        window.MouseDown(now, MouseButton.Right);
        window.MouseUp(now, MouseButton.Right);
        Ui.Drain();
        await Settle(200);
        Save(window, "tut-map-edit-fix.png");
        window.Panel.MapView.ContextMenu?.Close();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Mapper_wizard()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        h.MapperView.Mode = MapperMode.Follow;
        h.Windows.UseConfigWizard = async wizard =>
        {
            wizard.Method = RoomCaptureMethod.Text;
            wizard.MoveCommand = "north";
            var w = new MapperConfigWizardWindow { DataContext = wizard };
            w.Show();
            Ui.Drain();
            wizard.SendAndCaptureCommand.Execute(null);
            await Ui.WaitUntil(() => !wizard.IsCapturing && wizard.Text.Length > 0, what: "the room text captured");
            Ui.Drain();
            Save(w, "tut-wizard-text.png");
            wizard.NextCommand.Execute(null);
            Ui.Drain();
            Save(w, "tut-wizard-mark.png");
            wizard.CancelCommand.Execute(null);
            w.Close();
        };
        await h.MapperView.RunConfigWizardAsync(reconfigure: false);
    }

    // ------------------------------------------------------------------ room types, portals

    [AvaloniaFact]
    public async Task Room_types()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        h.MapperView.EditMode = true;
        await Type(h, "#ROOMKIND city #5B8DB8");
        var map = h.Mapper.Map!;
        var kinds = new RoomKindsViewModel(map);
        kinds.Selected = kinds.Rows.FirstOrDefault(r => r.Name == "city");
        var kw = new RoomKindsWindow { DataContext = kinds };
        kw.Show();
        Ui.Drain();
        Save(kw, "tut-room-types-dialog.png");
        kw.Close();

        await Type(h, "#TRIGGER {^room\\.info$} {#IF (%maplocked() = 0 and %gmcp.room.info.terrain != \"\") {#IF (%roomkindnum(%gmcp.room.info.terrain) < 0) {#ROOMKIND %gmcp.room.info.terrain};#CALL %roomtype(, %gmcp.room.info.terrain)}} \"\" {gmcp|regex}");
        var (window, _) = ShowMap(h);
        await Type(h, "look", "e", "e", "w", "w");
        await Settle(600);
        FrameMapOf(h, 0.5);
        Save(window, "tut-room-types-map.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Portals()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        h.MapperView.EditMode = true;
        var portals = new PortalsViewModel(h.Mapper.Map!, h.Key(1001));
        portals.NewCommand = "recall";
        portals.AddCommand.Execute(null);
        portals.Rows[0].Cost = 1;
        var po = new PortalsWindow { DataContext = portals };
        po.Show();
        Ui.Drain();
        Save(po, "tut-portals-dialog.png");
        po.Close();
    }

    // ------------------------------------------------------------------ packages

    private static readonly string[] HealingCommands =
    [
        "#CLASS Healing", "#VAR healat 40", "#VAR healwait 0", "#VAR autoheal 1", HealTrigger, "#CLASS 0",
    ];

    private static Button? FindButton(Visual root, string name) => root.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == name);

    [AvaloniaFact]
    public async Task Packages()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync();
        await Type(h, HealingCommands);
        var ew = OpenEditor(h, null);
        var ed = EditorOf(ew);
        var healing = ed.AllNodes().OfType<ClassNodeViewModel>().First(c => c.Current.Name == "Healing");
        healing.IsExpanded = true;
        ed.SelectItem(h.Profile.All<Trigger>().First());
        Ui.Drain();
        Save(ew, "tut-packages-class.png");

        ed.SelectItem(healing.Current);
        Ui.Drain();
        var button = FindButton(ew, "PackagesButton")!;
        button.Flyout!.ShowAt(button);
        Ui.Drain();
        await Settle(200);
        Save(ew, "tut-packages-export.png");
        button.Flyout.Hide();
        ew.Close();
    }

    [AvaloniaFact]
    public async Task Packages_loaded()
    {
        SkipUnlessAsked();
        var dirPath = Directory.Exists("/tmp") ? "/tmp/azmud-docshots" : Path.Combine(Path.GetTempPath(), "azmud-docshots");
        Directory.CreateDirectory(dirPath);
        var pkgProfile = new Profile { Name = "healing" };
        var cls = pkgProfile.Root.Add(new ClassFolder { Name = "Healing" });
        cls.Add(new Variable { Name = "healat", Value = "40" });
        cls.Add(new Variable { Name = "healwait", Value = "0" });
        cls.Add(new Variable { Name = "autoheal", Value = "1" });
        cls.Add(new Trigger
        {
            Pattern = "^<(%d)hp (%d)m (%d)mv>",
            Script = "#VAR hp %1;#IF (@hp < @healat and @healwait = 0 and @autoheal = 1) {quaff red;#VAR healwait 1;#ALARM {+10} {#VAR healwait 0}}",
            Flags = TriggerFlags.OnPrompt,
        });
        var pkg = Path.Combine(dirPath, "healing.pkg");
        File.Delete(pkg);
        CmudPackageWriter.Write(pkgProfile, pkg);
        await using var h = await StartAsync(p =>
        {
            PackageLoader.Load(p, pkg);
            PackageLoader.SetPaths(p, [.. PackageLoader.GetPaths(p), pkg]);
        });
        var ew = OpenEditor(h, null);
        var ed = EditorOf(ew);
        ed.SelectedPackage = ed.Packages.FirstOrDefault(t => t.Name.Equals("healing", StringComparison.OrdinalIgnoreCase)) ?? ed.SelectedPackage;
        Ui.Drain();
        foreach (var c in ed.AllNodes().OfType<ClassNodeViewModel>()) c.IsExpanded = true;
        var trigger = h.Profile.All<Trigger>().FirstOrDefault(t => t.Pattern.StartsWith("^<(%d)hp"));
        if (trigger is not null) ed.SelectItem(trigger);
        Ui.Drain();
        Save(ew, "tut-packages-loaded.png");
        ew.Close();
        Directory.Delete(dirPath, recursive: true);
    }

    // ------------------------------------------------------------------ Lua

    [AvaloniaFact]
    public async Task Lua_trigger()
    {
        SkipUnlessAsked();
        await using var h = await StartAsync(p => p.Root.Add(new Trigger
        {
            Pattern = "^<(%d)hp (%d)m (%d)mv>",
            Language = ScriptLanguage.Lua,
            Flags = TriggerFlags.OnPrompt,
            Script = string.Join("\n",
                "local hp = tonumber(matches[1])",
                "azmud.vars.hp = hp",
                "",
                "local healat = tonumber(azmud.vars.healat) or 40",
                "local waiting = tonumber(azmud.vars.healwait) or 0",
                "local enabled = tonumber(azmud.vars.autoheal) or 0",
                "",
                "if hp < healat and waiting == 0 and enabled == 1 then",
                "  azmud.send(\"quaff red\")",
                "  azmud.vars.healwait = 1",
                "  azmud.after(10, function() azmud.vars.healwait = 0 end)",
                "end"),
        }));
        var ew = OpenEditor(h, SettingKind.Trigger);
        EditorOf(ew).SelectItem(h.Profile.All<Trigger>().First());
        Ui.Drain();
        Save(ew, "tut-lua-trigger.png");
        ew.Close();
    }

    // ------------------------------------------------------------------ Claude

    private static async Task<(LoopbackHarness H, FakeClaudeRunner Runner)> StartClaudeAsync()
    {
        var h = await StartAsync();
        var runner = new FakeClaudeRunner();
        h.ViewModel.Claude = runner.Integration();
        runner.Turn = (request, progress, _) =>
        {
            progress?.Report(new ClaudeEvent(ClaudeEventKind.Text, "I will add a trigger that copies tells into a window called Tells and removes them from the main output."));
            var (text, isError) = FakeClaudeRunner.Call(request.Server, "propose_settings", JsonNode.Parse("""
                {"summary":"Copy tells into a Tells window and remove them from the main output.","settings":[
                  {"kind":"trigger","pattern":"^(%w) tells you","script":"#CAPTURE Tells\n#GAG","class":"Channels","explanation":"Copies any tell into the Tells window, then removes the line from the main output."}]}
                """)!.AsObject());
            Assert.False(isError, text);
            return Task.FromResult(new ClaudeRunResult(true, "Done.", null));
        };
        return (h, runner);
    }

    [AvaloniaFact]
    public async Task Claude_proposal()
    {
        SkipUnlessAsked();
        var (h, _) = await StartClaudeAsync();
        await using var _h = h;
        var window = ShowMain(h);
        var tab = h.ViewModel.Active!;
        tab.ShowClaudePane();
        Ui.Drain();
        await tab.ClaudeChat.SendAsync("When anyone tells me something, copy the line into a window called Tells and remove it from the main output.");
        await Settle(600);
        Save(window, "tut-claude-proposal.png");
        Save(window, "claude.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Claude_draft()
    {
        SkipUnlessAsked();
        var (h, _) = await StartClaudeAsync();
        await using var _h = h;
        var tab = h.ViewModel.Active!;
        // Ask Claude… in the package editor opens the pane beside the editor.
        var window = ShowMain(h, map: false);
        tab.ShowSettingsEditorCommand.Execute(null);
        Ui.Drain();
        var editor = h.Windows.SettingsEditors[^1];
        editor.AskClaudeCommand.Execute(null);
        Ui.Drain();
        tab.ClaudeChat.SetContext(null, null); // the tutorial asks about no particular setting
        await Settle(300);
        await tab.ClaudeChat.SendAsync("When anyone tells me something, copy the line into a window called Tells and remove it from the main output.");
        await Settle(400);
        tab.ClaudeChat.Items.OfType<ChatProposalViewModel>().Single().Apply();
        Ui.Drain();
        await Settle(400);
        var host = tab.Layout.WindowOf(tab.Layout.Editor)?.Host as Window;
        Assert.NotNull(host);
        host!.Width = 1600;
        host.Height = 760;
        Ui.Drain();
        await Settle(300);
        Save(host, "tut-claude-draft.png");
        window.Close();
    }
}
