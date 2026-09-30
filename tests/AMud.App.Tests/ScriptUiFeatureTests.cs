using AMud.App.Controls;
using AMud.App.Services;
using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Model;
using AMud.Core.Scripting;
using AMud.Import.Package;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.VisualTree;
using Button = AMud.Core.Model.Button;
using MenuItem = AMud.Core.Model.MenuItem;

namespace AMud.App.Tests;

/// <summary>
/// The rest of <see cref="IClientUi"/> in the app: the Lua command line, the debugger, #HELP, %clip, #LAUNCH, the mouse
/// state, #STYLE, %iconstate, %autohide, %pref, #EDITOR, packages, buttons and gauges, and a binding-error check.
/// </summary>
public class ScriptUiFeatureTests
{
    private static IClientUi UiOf(SessionViewModel s) => s.Client!.Client.Ui!;

    [AvaloniaFact]
    public async Task LuaCommandLine_RunsLua_AndCtrlBacktickTogglesIt()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Lua");
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        window.KeyPress(Key.OemTilde, RawInputModifiers.Control, PhysicalKey.Backquote, "`");
        Ui.Drain();
        Assert.True(s.IsLuaMode);
        Assert.True(h.ViewModel.IsLuaMode);
        Assert.Contains("Lua", s.InputWatermark);
        Assert.Contains(window.ActiveView!.GetVisualDescendants().OfType<Border>(), b => b.Classes.Contains("luaBadge") && b.IsVisible);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "lua-command-line.png");

        s.Input.Submit("x = 20 + 1");
        s.Input.Submit("x * 2");
        s.Input.Submit("zs.cmd.var('fromlua', 'yes')");
        await Ui.WaitUntil(() => TransportHarness.Lines(s).Contains("42"), what: "the Lua result");
        Assert.Contains("lua> x * 2", TransportHarness.Lines(s));
        Assert.Equal("yes", s.Session!.Profile.FindVariable("fromlua")?.Value);
        Assert.DoesNotContain("x * 2", h.Sent(s)); // nothing went to the MUD

        window.KeyPress(Key.OemTilde, RawInputModifiers.Control, PhysicalKey.Backquote, "`");
        Ui.Drain();
        Assert.False(s.IsLuaMode);
        s.Input.Submit("look");
        await h.WaitSent(s, "look\r\n");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Debugger_ShowsDebugMessagesWatchesErrorsAndTriggers()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Debug");
        var debugger = s.Debugger;
        s.Input.Submit("#DEBUG");
        Ui.Drain();
        Assert.True(s.Layout.IsFloating(s.Layout.Debugger)); // a dock tool, in its own window by default
        Assert.True(debugger.IsVisible);
        Assert.True(debugger.IsEnabled);

        s.Input.Submit("#DEBUG checkpoint one");
        s.Input.Submit("#VAR hp 10;#WATCH @hp");
        s.Input.Submit("#VAR hp 25");
        s.Input.Submit("#TRIGGER {^(%w) attacks you} {#VAR attacker %1}");
        s.Input.Submit("#DEBUG -");
        h.ServerSend(s, "Orc attacks you!\r\n");
        await Ui.WaitUntil(() => debugger.Entries.Any(e => e.Kind == DebugKind.Trigger), what: "the trigger trace");
        s.Input.Submit("#NOSUCHCOMMAND");
        s.Client!.Scripting!.Lua.Execute("error('boom')", new ScriptContext());
        Ui.Drain();

        var entries = debugger.Entries.ToList();
        Assert.Contains(entries, e => e.Kind == DebugKind.Message && e.Text == "checkpoint one");
        Assert.Contains(entries, e => e.Kind == DebugKind.Watch && e.Text == "@hp = 25");
        Assert.Contains(entries, e => e.IsSeparator);
        var trace = entries.Single(e => e.Kind == DebugKind.Trigger);
        Assert.Contains("attacks you", trace.Text);
        Assert.Contains("%1=Orc", trace.Text);
        Assert.Contains(entries, e => e.Kind == DebugKind.Error && e.Text.Contains("NOSUCHCOMMAND", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(entries, e => e.Kind == DebugKind.Error && e.Text.Contains("boom"));

        // The debugger's view renders the entries.
        var view = new DebuggerView { DataContext = debugger };
        var window = new Window { Content = view, Width = 800, Height = 400 };
        window.Show();
        Ui.Drain();
        Assert.Equal(debugger.Entries.Count, view.Entries.ItemCount);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "debugger.png");
        window.Close();

        // #DEBUG again closes the tool.
        s.Input.Submit("#DEBUG");
        Ui.Drain();
        Assert.False(s.Layout.IsOpen(s.Layout.Debugger));
        Assert.False(debugger.IsVisible);
    }

    [AvaloniaFact]
    public async Task Help_ShowsTheCommandReference()
    {
        var library = HelpLibrary.Default;
        Assert.True(library.Topics.Count > 400, $"{library.Topics.Count} topics");
        Assert.Equal("#ALIAS", library.Find("#al")!.Title);
        Assert.Equal("#ALIAS", library.Find("alias")!.Title);
        Assert.Equal("#ALARM", library.Find("#ala")!.Title);
        Assert.Equal("%len", library.Find("%len")!.Title);
        Assert.Equal("%len", library.Find("len")!.Title);
        Assert.Contains("hoard", HelpLibrary.OnlineUri("hoard").ToString());

        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Helpful");
        s.Input.Submit("#HELP trigger");
        Ui.Drain();
        var help = Assert.Single(h.Windows.HelpShown);
        Assert.Equal("#TRIGGER", help.SelectedTopic!.Title);
        Assert.False(help.Show("zzznothing"));
        Assert.Equal("zzznothing", help.SearchText);
        help.OpenOnlineCommand.Execute(null);
        Assert.Contains(h.Windows.OpenedUris, u => u.ToString().StartsWith(HelpLibrary.OnlineUrl, StringComparison.Ordinal));

        help.Show("#VAR");
        var window = new HelpWindow { DataContext = help, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        Assert.NotEmpty(window.BodyPanel.Children);
        using (var frame = window.CaptureRenderedFrame()) TestShots.Save(frame!, "help.png");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Clipboard_Launch_MouseState_MenuCaption()
    {
        await using var h = TransportHarness.Create();
        var clipboard = new FakeClipboard { Text = "from the clipboard" };
        h.ViewModel.Clipboard = clipboard;
        var s = await h.ConnectAsync("Misc");
        var ui = UiOf(s);

        s.Input.Submit("#VAR c %clip;#CALL %clip(\"set by script\")");
        Ui.Drain();
        Assert.Equal("from the clipboard", s.Session!.Profile.FindVariable("c")!.Value);
        Assert.Equal("set by script", clipboard.Text);

        // #LAUNCH opens documents and URLs, never programs.
        Directory.CreateDirectory(s.ProfileDirectory);
        var notes = Path.Combine(s.ProfileDirectory, "notes.txt");
        await File.WriteAllTextAsync(notes, "hi");
        var script = Path.Combine(s.ProfileDirectory, "evil.sh");
        await File.WriteAllTextAsync(script, "#!/bin/sh");
        Assert.True(ui.LaunchProgram("notepad.exe notes.txt"));
        Assert.True(ui.LaunchProgram("https://www.zuggsoft.com"));
        Assert.False(ui.LaunchProgram("evil.sh"));
        Assert.False(ui.LaunchProgram("/bin/ls -la"));
        Ui.Drain();
        Assert.Contains(h.Windows.OpenedUris, u => u.IsFile && u.LocalPath == Path.GetFullPath(notes));
        Assert.Contains(h.Windows.OpenedUris, u => u.Host == "www.zuggsoft.com");
        Assert.DoesNotContain(h.Windows.OpenedUris, u => u.IsFile && u.LocalPath.EndsWith("evil.sh", StringComparison.Ordinal));

        // %selline, %selword, %selpos from the last right-click; %selected from the selection.
        s.LastClick = new OutputClick("You see a rusty sword here.", "rusty", 11);
        s.SelectedTextProvider = () => "a rusty sword";
        s.MenuCaption = "Examine";
        s.Input.Submit("#VAR l %selline;#VAR w %selword;#VAR p %selpos;#VAR sel %selected;#VAR cap %caption");
        Ui.Drain();
        var p = s.Session.Profile;
        Assert.Equal(("You see a rusty sword here.", "rusty", "11", "a rusty sword", "Examine"),
            (p.FindVariable("l")!.Value, p.FindVariable("w")!.Value, p.FindVariable("p")!.Value, p.FindVariable("sel")!.Value, p.FindVariable("cap")!.Value));
    }

    [AvaloniaFact]
    public void OutputView_RecordsTheRightClick()
    {
        var buffer = new AMud.App.Output.OutputBuffer();
        buffer.Append(new AMud.Core.Text.StyledLine("a goblin guard"));
        var view = new MudTextView { Buffer = buffer, FontSize = 13, FontFamily = FontFamily.Default };
        var window = new Window { Content = view, Width = 400, Height = 200 };
        window.Show();
        Ui.Drain();
        OutputClick? clicked = null;
        view.Clicked += (_, c) => clicked = c;
        var y = window.Bounds.Height - view.Padding.Bottom - view.RowHeight / 2;
        window.MouseDown(new Avalonia.Point(view.Padding.Left + 1, y), MouseButton.Right);
        window.MouseUp(new Avalonia.Point(view.Padding.Left + 1, y), MouseButton.Right);
        Assert.NotNull(clicked);
        Assert.Equal(new OutputClick("a goblin guard", "a", 1), clicked);
        window.MouseDown(new Avalonia.Point(390, y), MouseButton.Right); // after the end of the text: the last word
        window.MouseUp(new Avalonia.Point(390, y), MouseButton.Right);
        Assert.Equal(new OutputClick("a goblin guard", "guard", 15), clicked);
        Assert.Same(clicked, view.LastClick);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Style_IconState_AutoHide_Preference_Editor()
    {
        var prefs = new MemoryPreferencesStore();
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Styled");

        s.Input.Submit("#STYLE 0 {fore:yellow,back:#102030,font:Courier New,size:15};#STYLE 4 fore:red;#STYLE 1 fore:green;#STYLE 2 fore:#00FFFF");
        Ui.Drain();
        Assert.Equal(Color.FromRgb(0x10, 0x20, 0x30), ((ISolidColorBrush)s.OutputBackground!).Color);
        Assert.NotNull(s.OutputForeground);
        Assert.NotNull(s.LinkForeground);
        Assert.Equal("Courier New", s.OutputFont.Name);
        Assert.Equal(15, s.OutputFontSize);
        Assert.Equal(new AMud.Core.Text.RgbColor(0, 255, 255), s.Client!.Client.Options.LocalEchoStyle.Foreground);
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        Assert.Same(s.OutputBackground, window.ActiveView!.Output.Main.Background);

        s.Input.Submit("#CALL %iconstate(3)");
        Ui.Drain();
        Assert.Equal(3, s.IconState);
        Assert.True(s.HasIconState);
        Assert.NotNull(window.Icon);

        s.Input.Submit("#WIN chat {hello};#VAR was %autohide(chat, 0)");
        Ui.Drain();
        Assert.Equal("1", s.Session!.Profile.FindVariable("was")!.Value);
        Assert.True(s.FindNamedWindow("chat")!.IsHidden);
        Assert.False(s.HasNamedWindows);
        Assert.Null(UiOf(s).AutoHide("nosuchwindow", null));

        // %pref sets a session's (cMUD: the window's local) preference: saved with the session, the app's stays.
        s.Input.Submit("#VAR size %pref(OutputFontSize, 16)");
        Ui.Drain();
        Assert.Equal("16", s.Session.Profile.Options["pref.OutputFontSize"]);
        Assert.Equal(PlatformInfo.DefaultFontSize, h.ViewModel.Preferences.FontSize);
        Assert.Equal(PlatformInfo.DefaultFontSize.ToString(System.Globalization.CultureInfo.InvariantCulture), s.Session.Profile.FindVariable("size")!.Value);
        Assert.Equal(15, s.OutputFontSize); // #STYLE 0's size still wins for the session
        Assert.Null(UiOf(s).Preference("NoSuchPreference", null));

        s.Input.Submit("#ALIAS kk {kill %1}");
        s.Input.Submit("#EDITOR kk");
        Ui.Drain();
        var editor = Assert.Single(h.Windows.SettingsEditors);
        Assert.Equal("kk", ((Alias)editor.Selected!.Model).Name);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Packages_LoadUnloadAndList()
    {
        await using var h = TransportHarness.Create();
        var source = new Profile();
        var cls = source.Root.Add(new ClassFolder { Name = "Combat" });
        cls.Add(new Alias { Name = "kk", Script = "kill %1" });
        var s = await h.ConnectAsync("Pkg");
        var data = s.Client!.Scripting!.DataDirectory; // #LOAD reads zScript's data folder
        Directory.CreateDirectory(data);
        var pkg = Path.Combine(data, "combat.pkg");
        CmudPackageWriter.Write(source, pkg);

        s.Input.Submit("#LOAD combat.pkg");
        Ui.Drain();
        var profile = s.Session!.Profile;
        var module = Assert.Single(PackageLoader.Loaded(profile));
        Assert.Equal("combat", module.Name);
        Assert.Equal(ClassObjectType.Module, module.ObjectType);
        Assert.True(module.Transient);
        Assert.Contains(Path.GetFullPath(pkg), PackageLoader.GetPaths(profile));
        s.Input.Submit("kk orc");
        await h.WaitSent(s, "kill orc\r\n");

        s.Input.Submit("#VAR pk %packages()");
        Ui.Drain();
        Assert.Equal("combat", profile.FindVariable("pk")!.Value);
        Assert.True(UiOf(s).SetPackages(null, []));
        Assert.False(module.Enabled);
        Assert.Equal([], UiOf(s).GetPackages(null)!);

        s.Input.Submit("#UNLOAD combat");
        Ui.Drain();
        Assert.Empty(PackageLoader.Loaded(profile));
        Assert.Empty(PackageLoader.GetPaths(profile));

        // A profile's packages are loaded when its session opens.
        var withPackages = new Profile { Name = "Pkg2", Host = "pkg2.invalid" };
        PackageLoader.SetPaths(withPackages, [pkg]);
        var s2 = await h.ConnectAsync(withPackages);
        Assert.Single(PackageLoader.Loaded(s2.Session!.Profile));
    }

    [AvaloniaFact]
    public void Buttons_MultiStateCycles_AndCaptionsExpand()
    {
        var profile = new Profile();
        profile.Root.Add(new Variable { Name = "stance", Value = "1" });
        var multi = profile.Root.Add(new Button
        {
            Caption = "Stance", Type = ButtonType.MultiState, OffCaption = "Defensive|Normal|{Berserk|Mad}",
            OffScript = "stance defensive|stance normal|stance berserk", Variable = "stance",
        });
        var ran = new List<string>();
        var variables = new Dictionary<string, string>();
        var b = new ButtonBarItemViewModel(multi, (script, _) => ran.Add(script), t => t.Replace("@hp", "42"), (n, v) => variables[n] = v);
        Assert.Equal(3, b.StateCount);
        // cMUD: "the default state has a value of zero, with the selectable menu items starting with a value of one".
        Assert.Equal(1, b.State); // from the variable
        Assert.Equal("Defensive", b.Caption);
        b.ClickCommand.Execute(null);
        Assert.Equal("Normal", b.Caption);
        b.ClickCommand.Execute(null);
        Assert.Equal("Berserk|Mad", b.Caption);
        Assert.Equal(["stance normal", "stance berserk"], ran);
        Assert.Equal("3", variables["stance"]);
        b.ClickCommand.Execute(null); // wraps to the first state
        Assert.Equal("Defensive", b.Caption);
        b.OnVariableChanged(new Variable { Name = "stance", Value = "2" });
        Assert.Equal("Normal", b.Caption);
        b.OnVariableChanged(new Variable { Name = "stance", Value = "0" });
        Assert.Equal("Stance", b.Caption); // the master caption
        ran.Clear();

        var toggle = profile.Root.Add(new Button { Caption = "HP @hp", Type = ButtonType.Toggle, OffCaption = "Off", Script = "on", OffScript = "off", Variable = "t" });
        var t = new ButtonBarItemViewModel(toggle, (script, _) => ran.Add(script), x => x.Replace("@hp", "42"), (n, v) => variables[n] = v);
        Assert.Equal("HP 42", t.Caption);
        t.ClickCommand.Execute(null);
        Assert.Equal("1", variables["t"]);
        Assert.Equal("Off", t.Caption);

        var menu = profile.Root.Add(new MenuItem { Caption = "Heal @hp", Script = "cast heal" });
        string? caption = null;
        var items = ButtonMenuItemViewModel.ForClass(profile.Root, (s, _) => ran.Add(s), 0, x => x.Replace("@hp", "42"), c => caption = c);
        Assert.Equal("Heal 42", items.Single(i => i.Model == menu).Caption);
        items.Single(i => i.Model == menu).ClickCommand.Execute(null);
        Assert.Equal("Heal 42", caption);
    }

    [AvaloniaFact]
    public async Task GaugeCaptions_AreExpanded()
    {
        await using var h = TransportHarness.Create();
        var s = await h.ConnectAsync("Gauges");
        s.Input.Submit("#VAR who Frodo;#VAR hp 30;#GAUGE hpbar {@who HP} @hp 100");
        await Ui.WaitUntil(() => s.StatusStrip.Gauges.Count == 1, what: "the gauge");
        s.RefreshStatusStrip();
        Assert.StartsWith("Frodo HP", s.StatusStrip.Gauges[0].Text);
    }

    /// <summary>The main window with two tabs, the find bar, named windows, the docked mapper and the dialogs bind cleanly.</summary>
    [AvaloniaFact]
    public async Task Windows_BindWithoutErrors()
    {
        var sink = new CapturingLogSink();
        var previous = Logger.Sink;
        Logger.Sink = sink;
        try
        {
            await using var h = TransportHarness.Create();
            h.ViewModel.IsMapperVisible = true;
            var window = new MainWindow { DataContext = h.ViewModel, Width = 1100, Height = 700 };
            window.Show();
            Ui.Drain();
            var one = await h.ConnectAsync("One");
            var two = await h.ConnectAsync("Two");
            two.Input.Submit("#WIN chat {hello};#GAUGE hp HP 50 100;#BUTTON 1 {Look} {look}");
            two.Find.Open();
            two.Find.Query = "hello";
            Ui.Drain();
            // Dock tools: the map floated and docked again, a named window floated, the debugger in its window.
            two.Layout.Float(two.Layout.Map);
            Ui.Drain();
            two.Layout.Float(two.Layout.WindowTool(two.FindNamedWindow("chat")!)!);
            Ui.Drain();
            two.ShowDebugger(true);
            Ui.Drain();
            two.Layout.DockBack(two.Layout.Map);
            Ui.Drain();
            h.ViewModel.Activate(one);
            Ui.Drain();
            h.ViewModel.IsMapperVisible = false;
            Ui.Drain();
            h.ViewModel.Activate(two);
            Ui.Drain();
            two.Layout.Reset();
            Ui.Drain();

            var sessions = new SessionsWindow { DataContext = new SessionsViewModel(h.ViewModel.Library) };
            sessions.Show();
            Ui.Drain();
            sessions.Close();
            var help = new HelpWindow { DataContext = new HelpViewModel(HelpLibrary.Default, _ => { }) };
            help.Show();
            Ui.Drain();
            help.Close();
            window.Close();
        }
        finally
        {
            Logger.Sink = previous;
        }
        Assert.True(sink.Errors.Count == 0, string.Join("\n", sink.Errors.Distinct()));
    }

    private sealed class CapturingLogSink : ILogSink
    {
        public List<string> Errors { get; } = [];

        public bool IsEnabled(LogEventLevel level, string area) =>
            level >= LogEventLevel.Warning && area is LogArea.Binding or LogArea.Property;

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
            Log(level, area, source, messageTemplate, []);

        public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
        {
            if (IsEnabled(level, area))
                lock (Errors) Errors.Add($"[{area}] {messageTemplate} ({string.Join(", ", propertyValues)}) on {source}");
        }
    }
}
