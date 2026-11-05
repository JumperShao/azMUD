using AzMud.App.Mapping;
using AzMud.App.Preferences;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Mapping;
using AzMud.Mapper.Model;
using AzMud.Mapper.Services;
using AzMud.Mapper.Tracking;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Role = AzMud.Mapper.Services.ConfigLineRole;

namespace AzMud.App.Tests;

/// <summary>
/// The mapper configuration wizard (cMUD's Config › New configuration and Reconfigure, help topics 2772 and 2773): the
/// proposal on Aardwolf-like text, Finish storing the settings and Cancel changing nothing, the live capture's single
/// move, the offline mode (pasted text, a log file), and the Map Preferences options added with it (Auto Connect, the
/// room hint, Output room info when offline).
/// </summary>
public class MapperConfigWizardTests
{
    /// <summary>An Aardwolf-like room as the MUD sends it (ANSI colours): the name in bold cyan, the description, a blank line, the exits, a mob, the prompt.</summary>
    private const string AardwolfText =
        "\e[1;36mThe Aylor Grand Bazaar (G)\e[0m\n" +
        "   Merchants from every corner of the realm crowd this square, shouting\n" +
        "their prices over the din of the crowd.\n" +
        "\n" +
        "[ Exits: north east south west ]\n" +
        "A town crier is here, shouting the news.\n" +
        "[ 1000/1000hp 500/500mn 800/800mv 0qt 1234tnl ] >";

    /// <summary>A map panel on a session with no connection (a map shown offline).</summary>
    private static (MapperViewModel Panel, SessionMapper Mapper, FakeWindowService Windows) Offline(Action<MapperSettings>? configure = null)
    {
        var profile = AzMud.App.Session.LoopbackMud.CreateProfile();
        var settings = new MapperSettings();
        configure?.Invoke(settings);
        settings.Save(profile.Options);
        var mapper = new SessionMapper(profile);
        var windows = new FakeWindowService();
        var panel = new MapperViewModel { Dialogs = windows };
        panel.Attach(mapper);
        return (panel, mapper, windows);
    }

    private static Role[] Roles(MapperConfigWizardViewModel w) => w.Lines.Select(l => l.Role).ToArray();

    [AvaloniaFact]
    public void Choosing_GMCP_skips_the_text_and_turns_on_vnum_matching()
    {
        var current = new MapperSettings { UseVnumMatching = false };
        var room = new AzMud.Mapper.Tracking.RoomObservation { Name = "Sn00bie HQ", Vnum = 32418, Zone = "aylor" };
        var w = new MapperConfigWizardViewModel(current, reconfigure: true,
            new MapperConfigWizardHost { GmcpRooms = true, LastGmcpRoom = () => room });
        Assert.Equal(RoomCaptureMethod.Auto, w.Method);
        Assert.Contains("Sn00bie HQ", w.GmcpRoomText);
        Assert.Contains("32418", w.GmcpRoomText);
        w.Method = RoomCaptureMethod.Gmcp;
        Assert.False(w.UsesText);
        w.NextCommand.Execute(null);
        Assert.True(w.IsSettingsStep); // nothing to mark
        Assert.True(w.CheckOk);
        Assert.Contains(w.Changes, c => c.Label == "Room data from" && c.After == "Gmcp");
        Assert.Contains(w.Changes, c => c.Label == "Use vNum to match rooms" && c.After == "on");
        w.BackCommand.Execute(null);
        Assert.True(w.IsTextStep);
        w.NextCommand.Execute(null);
        w.FinishCommand.Execute(null);
        Assert.Equal((RoomCaptureMethod.Gmcp, true), (w.Result!.CaptureMethod, w.Result.UseVnumMatching));
    }

    [AvaloniaFact]
    public void Entering_Map_mode_the_first_time_on_an_unconfigured_session_offers_the_wizard_once()
    {
        var profile = AzMud.App.Session.LoopbackMud.CreateProfile();
        var mapper = new SessionMapper(profile);
        var windows = new FakeWindowService();
        var panel = new MapperViewModel { Dialogs = windows };
        panel.Attach(mapper);
        panel.Mode = MapperMode.Map;
        Assert.Single(windows.ConfigWizards); // cMUD's Automapper Setup Wizard; cancelled here
        Assert.Equal("1", profile.Options[MapperViewModel.WizardOfferedOptionKey]);
        panel.Mode = MapperMode.Follow;
        panel.Mode = MapperMode.Map;
        Assert.Single(windows.ConfigWizards); // once

        var (configured, _, configuredWindows) = Offline(); // a session with mapper settings of its own
        configured.Mode = MapperMode.Map;
        Assert.Empty(configuredWindows.ConfigWizards);
    }

    [AvaloniaFact]
    public async Task Pasted_Aardwolf_text_is_proposed_by_the_name_colour_the_exits_and_the_prompt_and_Finish_stores_it()
    {
        var (panel, mapper, windows) = Offline();
        var saved = 0;
        panel.SaveProfile = () => saved++;
        windows.UseConfigWizard = w =>
        {
            Assert.Equal("New Mapper Configuration", w.Title);
            Assert.False(w.IsConnected);
            Assert.False(w.SendAndCaptureCommand.CanExecute(null)); // offline: nothing can be sent
            w.Text = AardwolfText;
            Assert.DoesNotContain("\e[", w.Text, StringComparison.Ordinal); // pasted ANSI: the colours are kept, the codes not shown
            Assert.StartsWith("The Aylor Grand Bazaar (G)\n", w.Text);
            w.NextCommand.Execute(null);
            Assert.True(w.IsMarkStep);
            Assert.Equal([Role.Name, Role.Description, Role.Description, Role.None, Role.Exits, Role.None, Role.Prompt], Roles(w));
            Assert.Equal("The Aylor Grand Bazaar (G)", w.Lines[0].Line.Text);
            Assert.NotNull(w.Lines[0].Foreground); // shown in the MUD's colour
            Assert.StartsWith("Name: The Aylor Grand Bazaar (G) · Description: 2 lines · Exits: [ Exits: north east south west ]", w.MarkSummary);
            w.NextCommand.Execute(null);
            Assert.True(w.IsSettingsStep);
            Assert.True(w.CheckOk, w.CheckText);
            Assert.Contains(w.Changes, c => c is { Label: "Room name colour", After: "bold cyan" });
            Assert.Contains(w.Changes, c => c is { Label: "A blank line ends the room", Before: "on", After: "off" });
            Assert.Equal(new MapperSettings().NameColor, mapper.Settings.NameColor); // nothing is stored before Finish
            w.FinishCommand.Execute(null);
            return Task.CompletedTask;
        };
        Assert.True(await panel.NewConfigurationAsync());
        Assert.Equal("bold cyan", mapper.Settings.NameColor);
        Assert.False(mapper.Settings.BlankLineEndsParagraph);
        Assert.Equal("bold cyan", mapper.Profile.Options["azmud.mapper.capture.name.color"]);
        Assert.Equal(1, saved);
        Assert.Equal("Mapper configured from the room text.", panel.ActionText);

        // The stored settings capture the room from the text as the session receives it.
        var capture = new ParagraphRoomCapture(mapper.Settings.ToTextCaptureOptions(s =>
            AzMud.Client.Ansi.CmudColors.TryParse(s, AzMud.Client.Ansi.AnsiPalette.ZMud, out var c) ? c : null));
        RoomObservation? room = null;
        capture.RoomDetected += (_, r) => room = r;
        foreach (var line in AzMud.Client.Logging.LogReader.Read(AardwolfText, AzMud.Client.Logging.LogFormat.Ansi)) capture.ProcessLine(line);
        Assert.Equal("The Aylor Grand Bazaar (G)", room!.Name);
        Assert.Equal(["north", "east", "south", "west"], room.Exits!.Select(e => e.Direction));
    }

    [AvaloniaFact]
    public async Task Cancel_changes_nothing_and_marks_can_be_moved()
    {
        var (panel, mapper, windows) = Offline();
        var before = new Dictionary<string, string>(mapper.Profile.Options);
        windows.UseConfigWizard = w =>
        {
            w.Text = AardwolfText;
            w.NextCommand.Execute(null);
            // The user marks the mob as not part of the room and the second line as the name: the one name moves.
            w.SelectedLine = w.Lines[5];
            w.MarkCommand.Execute("Description");
            Assert.Equal(Role.Description, w.Lines[5].Role);
            w.MarkLine(1, Role.Name);
            Assert.Equal(Role.None, w.Lines[0].Role);
            Assert.Equal(Role.Name, w.Lines[1].Role);
            w.ProposeCommand.Execute(null); // back to the proposal
            Assert.Equal(Role.Name, w.Lines[0].Role);
            w.MarkLine(4, Role.None); // no exit line: Next is not possible
            Assert.False(w.NextCommand.CanExecute(null));
            w.MarkLine(4, Role.Exits);
            w.NextCommand.Execute(null);
            w.BackCommand.Execute(null);
            Assert.True(w.IsMarkStep);
            w.CancelCommand.Execute(null);
            return Task.CompletedTask;
        };
        Assert.False(await panel.ReconfigureAsync());
        Assert.Equal(before, mapper.Profile.Options);
        Assert.Equal("Mapper configuration cancelled: nothing changed.", panel.ActionText);
        Assert.False(windows.ConfigWizards[0].Accepted);
        Assert.Null(windows.ConfigWizards[0].Result);
    }

    [AvaloniaFact]
    public async Task No_text_and_no_exit_line_stop_the_wizard_with_a_reason()
    {
        var (panel, _, windows) = Offline();
        windows.UseConfigWizard = w =>
        {
            w.NextCommand.Execute(null);
            Assert.True(w.IsTextStep);
            Assert.Contains("no room text", w.Error, StringComparison.Ordinal);
            w.Text = "Hello there.\nNobody is here.";
            w.NextCommand.Execute(null);
            Assert.True(w.IsMarkStep);
            Assert.DoesNotContain(w.Lines, l => l.IsExits);
            Assert.False(w.NextCommand.CanExecute(null));
            w.CancelCommand.Execute(null);
            return Task.CompletedTask;
        };
        Assert.False(await panel.NewConfigurationAsync());
    }

    [AvaloniaFact]
    public async Task Reconfigure_starts_from_the_current_settings_and_proposes_what_they_find()
    {
        // The loopback MUD's rooms: the name in bold yellow, the exits in green, then the prompt.
        const string loopback = "\e[1;33mMarket Street\e[0m\nColourful stalls line both sides of the street.\n\e[32m[Exits: east west north]\e[0m\n\e[35m<100hp 80m 120mv>\e[0m";
        var (panel, mapper, windows) = Offline(s =>
        {
            s.NameColor = "bold yellow";
            s.CaptureDescription = false; // a MUD in brief mode: Reconfigure keeps that preselected
            s.FailurePatterns = ["^You bump into a wall"];
        });
        windows.UseConfigWizard = w =>
        {
            Assert.Equal("Reconfigure Mapper", w.Title);
            Assert.True(w.DetectName);
            Assert.False(w.DetectDescription);
            w.Text = loopback;
            w.NextCommand.Execute(null);
            Assert.Equal([Role.Name, Role.None, Role.Exits, Role.Prompt], Roles(w));
            w.NextCommand.Execute(null);
            Assert.True(w.CheckOk, w.CheckText);
            Assert.True(w.HasNoChanges); // the settings already fit
            w.FinishCommand.Execute(null);
            return Task.CompletedTask;
        };
        Assert.True(await panel.ReconfigureAsync());
        Assert.Equal("bold yellow", mapper.Settings.NameColor);
        Assert.False(mapper.Settings.CaptureDescription);
        Assert.Equal(["^You bump into a wall"], mapper.Settings.FailurePatterns);
    }

    [AvaloniaFact]
    public async Task Offline_the_wizard_reads_the_last_lines_of_a_log_file_with_their_colours()
    {
        using var dir = new TempDir();
        var log = dir.File("aardwolf.log");
        var lines = Enumerable.Range(1, 400).Select(i => $"Some chatter {i}.").Append(AardwolfText.Replace("\n", "\r\n"));
        await File.WriteAllTextAsync(log, string.Join("\r\n", lines));
        var (panel, mapper, windows) = Offline();
        string? title = null;
        panel.PickFile = (t, _) =>
        {
            title = t;
            return Task.FromResult<string?>(log);
        };
        windows.UseConfigWizard = async w =>
        {
            Assert.True(w.CanLoadLogFile);
            await w.LoadLogFileCommand.ExecuteAsync(null);
            Assert.Equal("Load Log File", title);
            Assert.StartsWith($"Read the last {MapperConfigWizardViewModel.MaxLogLines} of", w.CaptureStatus);
            Assert.DoesNotContain("\e[", w.Text, StringComparison.Ordinal); // the colours are kept aside, not shown as codes
            Assert.EndsWith("[ 1000/1000hp 500/500mn 800/800mv 0qt 1234tnl ] >", w.Text);
            w.NextCommand.Execute(null);
            Assert.Equal(MapperConfigWizardViewModel.MaxLogLines, w.Lines.Count);
            var name = w.Lines.Single(l => l.IsName);
            Assert.Equal("The Aylor Grand Bazaar (G)", name.Line.Text);
            Assert.NotNull(name.Line.Color);
            w.NextCommand.Execute(null);
            Assert.True(w.CheckOk, w.CheckText);
            w.FinishCommand.Execute(null);
        };
        Assert.True(await panel.NewConfigurationAsync());
        Assert.Equal("bold cyan", mapper.Settings.NameColor);
    }

    [AvaloniaFact]
    public async Task Send_and_Capture_sends_the_move_once_and_captures_the_room_up_to_the_prompt()
    {
        var mud = new AzMud.App.Session.LoopbackMud { UseGmcp = false };
        await using var h = await LoopbackHarness.StartAsync(mud: mud, configure: p =>
        {
            new MapperSettings { CaptureMethod = RoomCaptureMethod.Text, NameColor = "bold yellow" }.Save(p.Options);
            p.Options[SessionMapper.RoomOptionKey] = MapDatabase.Load(p.MapFile!).RoomsByVnum(1001).Single().Id.ToString();
        });
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "located in the town square");
        // The location comes from the profile at once: wait for the MUD's own room text too, or the capture could take it.
        await Ui.WaitUntil(() => Enumerable.Range(0, h.ViewModel.Output.Count).Any(i => h.ViewModel.Output[h.ViewModel.Output.FirstIndex + i].Text.Contains("Exits:")),
            what: "the start room shown");
        var map = h.Mapper.Map!;
        // Map mode, and the room east of the square missing from the map: the wizard's move must not map it.
        h.MapperView.Mode = MapperMode.Map;
        map.Editor.DeleteRoom(h.Key(1004));
        var rooms = map.NumRooms;
        var sent = new List<string>();
        h.Windows.UseConfigWizard = async w =>
        {
            Assert.True(w.IsConnected);
            Assert.Equal("south", w.MoveCommand); // cMUD's default
            Assert.False(w.NextCommand.CanExecute(null) && w.IsCapturing);
            w.MoveCommand = "east";
            await w.SendAndCaptureCommand.ExecuteAsync(null);
            sent.AddRange(mud.Received);
            Assert.StartsWith("Sent “east”: captured", w.CaptureStatus);
            Assert.Contains("Market Street", w.Text, StringComparison.Ordinal);
            w.NextCommand.Execute(null);
            Assert.Equal("Market Street", w.Lines.Single(l => l.IsName).Line.Text);
            Assert.StartsWith("[Exits:", w.Lines.Single(l => l.IsExits).Line.Text);
            Assert.True(w.Lines.Single(l => l.IsPrompt).Line.IsPrompt); // it came with GA
            w.NextCommand.Execute(null);
            Assert.True(w.CheckOk, w.CheckText);
            w.FinishCommand.Execute(null);
        };
        Assert.True(await h.MapperView.NewConfigurationAsync());
        Assert.Single(sent, c => c == "east"); // one command, sent once
        Assert.Equal("bold yellow", h.Mapper.Settings.NameColor);
        Assert.Equal("east", h.Profile.Options[MapperViewModel.WizardCommandOptionKey]);
        await Task.Delay(100);
        Ui.Drain();
        Assert.Equal(rooms, map.NumRooms); // Map mode: nothing was mapped from the wizard's move
        Assert.Equal(1, mud.Received.Count(c => c == "east")); // and nothing was sent again
    }

    [AvaloniaFact]
    public async Task In_Follow_mode_the_map_follows_the_wizards_move()
    {
        var mud = new AzMud.App.Session.LoopbackMud { UseGmcp = false };
        await using var h = await LoopbackHarness.StartAsync(mud: mud, configure: p =>
        {
            new MapperSettings { CaptureMethod = RoomCaptureMethod.Text, NameColor = "bold yellow" }.Save(p.Options);
            p.Options[SessionMapper.RoomOptionKey] = MapDatabase.Load(p.MapFile!).RoomsByVnum(1001).Single().Id.ToString();
        });
        await Ui.WaitUntil(() => h.CurrentVnum == 1001, what: "located in the town square");
        Assert.Equal(MapperMode.Follow, h.MapperView.Mode);
        var rooms = h.Mapper.Map!.NumRooms;
        h.Windows.UseConfigWizard = async w =>
        {
            w.MoveCommand = "east";
            await w.SendAndCaptureCommand.ExecuteAsync(null);
            w.CancelCommand.Execute(null);
        };
        Assert.False(await h.MapperView.ReconfigureAsync());
        await Ui.WaitUntil(() => h.CurrentVnum == 1004, what: "the map followed the move");
        Assert.Equal(rooms, h.Mapper.Map.NumRooms);
        Assert.False(h.Profile.Options.ContainsKey(MapperViewModel.WizardCommandOptionKey)); // Cancel stores nothing
    }

    [AvaloniaFact]
    public async Task The_window_shows_each_step_without_binding_errors()
    {
        using var errors = new BindingErrors();
        var wizard = new MapperConfigWizardViewModel(new MapperSettings(), reconfigure: false, new MapperConfigWizardHost
        {
            ParseText = text => AzMud.Client.Logging.LogReader.Read(text, AzMud.Client.Logging.LogFormat.Ansi),
        });
        var window = new MapperConfigWizardWindow { DataContext = wizard };
        window.Show();
        try
        {
            Ui.Drain();
            Assert.Equal("New Mapper Configuration", window.Title);
            wizard.Text = AardwolfText;
            void Shots(string step)
            {
                foreach (var theme in new[] { Avalonia.Styling.ThemeVariant.Dark, Avalonia.Styling.ThemeVariant.Light })
                {
                    window.RequestedThemeVariant = theme;
                    Ui.Drain();
                    using var frame = window.CaptureRenderedFrame()!;
                    TestShots.Save(frame, $"map-wizard-{step}-{theme}.png");
                }
            }
            Shots("1-text");
            wizard.NextCommand.Execute(null);
            Ui.Drain();
            Assert.Equal(7, window.FindControl<ListBox>("LinesList")!.ItemCount);
            Shots("2-mark");
            wizard.NextCommand.Execute(null);
            Ui.Drain();
            Assert.True(wizard.IsSettingsStep);
            Shots("3-settings");
            var closed = (bool?)null;
            window.Closed += (_, _) => closed = true;
            wizard.CloseRequested += ok => window.Close(ok);
            wizard.CancelCommand.Execute(null);
            Ui.Drain();
            Assert.True(closed);
        }
        finally
        {
            window.Close();
        }
        Assert.Empty(errors.Errors);
        await Task.CompletedTask;
    }

    // ------------------------------------------------------------------ Auto Connect, hint and offline room info

    [AvaloniaFact]
    public async Task Map_Preferences_store_Auto_Connect_and_keyboard_creation_links_the_neighbours()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var map = h.Mapper.Map!;
        var panel = h.MapperView;
        h.Windows.EditMapPreferences = vm =>
        {
            vm.ShowPage("Interface");
            var choice = (ChoicePreferenceItem)vm.Item("AutoConnect")!;
            Assert.Equal("None", choice.Selected!.Value); // the loopback map has no .ini: cMUD's default
            Assert.Equal(["All directions", "Not diagonals", "None"], choice.Choices.Select(c => c.Caption));
            choice.Selected = choice.Choices.Single(c => c.Value == "NotDiagonals");
            ((BoolPreferenceItem)vm.Item("ConnectStub")!).IsChecked = false;
            Assert.True(((BoolPreferenceItem)vm.Item("AutoConnectKeypad")!).IsChecked);
        };
        await panel.ShowMapPreferencesAsync("Interface");
        var ini = File.ReadAllText(Path.ChangeExtension(map.Database.FilePath!, ".ini"));
        Assert.Contains("AutoConnect=1", ini);
        Assert.DoesNotContain("AutoDiag=1", ini); // only the changed keys are written (AutoDiag stays 0: not diagonals)
        Assert.Contains("ConnectStub=0", ini);
        Assert.Equal(AutoConnectMode.NotDiagonals, map.Tracker.Options.AutoConnect);

        // Keyboard creation from the square (1001) north-west: a new room west of North Road (1002), linked east to it.
        h.Mapper.Teleport(h.Key(1001));
        panel.KeyboardCreation = true;
        var square = map.Database.GetRoom(h.Key(1001))!;
        var target = RoomTracker.Offset(square, square.Zone!, AzMud.Mapper.Model.MapDir.NorthWest);
        Assert.Empty(map.Database.RoomsAt(square.ZoneId, target.X, target.Y, target.Z));
        Assert.True(panel.KeyboardMove(AzMud.Mapper.Model.MapDir.NorthWest));
        var made = map.Database.GetRoom(map.CurrentRoomId)!;
        Assert.Equal((target.X, target.Y), (made.X, made.Y));
        var east = map.Database.ExitsFrom(made.Id).Single(e => e.Direction == AzMud.Mapper.Model.MapDir.East);
        Assert.Equal(h.Key(1002), east.ToId);
        Assert.False(east.Tested);
        // One undo step takes back the room and its links.
        Assert.True(map.Editor.Undo());
        Assert.True(map.Database.GetRoom(made.Id) is null or { IsDeleted: true });
        Assert.DoesNotContain(map.Database.ExitsFrom(h.Key(1002)), e => e.Direction == AzMud.Mapper.Model.MapDir.West);
    }

    [AvaloniaFact]
    public async Task The_room_hint_template_is_the_rooms_tooltip_with_the_sessions_variables()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var room = h.Mapper.Map!.Database.GetRoom(h.Key(1004))!;
        Assert.Null(h.MapperView.View.RoomHint); // no template: azMUD's own tooltip
        h.ViewModel.Input.Submit("#VAR hp 87");
        await Ui.WaitUntil(() => h.Scripting!.Expand("@hp") == "87", what: "the variable");
        h.Windows.EditMapPreferences = vm => ((TextPreferenceItem)vm.Item("RoomHint")!).Text = @"<name>\n#<id> (hp @hp)";
        await h.MapperView.ShowMapPreferencesAsync("Interface");
        Assert.Equal(@"<name>\n#<id> (hp @hp)", h.Mapper.Map.Preferences.RoomHint);
        Assert.Equal($"Market Street\n#{room.Id} (hp 87)", h.MapperView.View.RoomHint!(room));
    }

    [AvaloniaFact]
    public async Task Offline_moving_on_the_map_shows_the_room_in_the_session_window()
    {
        await using var h = await LoopbackHarness.StartAsync();
        var shown = new List<string>();
        h.Client.LineAdded += (_, line) => { if (line.IsLocal) shown.Add(line.Text); };
        h.Mapper.Teleport(h.Key(1004));
        Assert.DoesNotContain("Market Street", shown); // connected: the MUD shows its rooms
        h.Session.Disconnect();
        await Ui.WaitUntil(() => !h.Client.IsConnected, what: "disconnected");
        shown.Clear();
        h.Mapper.Teleport(h.Key(1005));
        Assert.Equal(["Spice Market", "The air is thick with cinnamon and pepper."], shown.Take(2));
        Assert.StartsWith("Exits: ", shown[2]);

        // Output room info when offline off (ShowOutput=0): nothing is shown.
        var prefs = h.Mapper.Map!.Preferences.Clone();
        prefs.ShowOutput = false;
        h.Mapper.Map.ApplyPreferences(prefs);
        shown.Clear();
        h.Mapper.Teleport(h.Key(1004));
        Assert.Empty(shown);
    }
}
