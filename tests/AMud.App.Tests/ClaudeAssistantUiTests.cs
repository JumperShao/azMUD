using System.Text.Json.Nodes;
using AMud.App.Claude;
using AMud.App.Preferences;
using AMud.App.Tests.Support;
using AMud.App.ViewModels;
using AMud.App.Views;
using AMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.VisualTree;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AMud.App.Tests;

/// <summary>
/// The Claude assistant in the app, with a fake Claude (<see cref="FakeClaudeRunner"/>): Ask Claude in the package editor
/// (there only while Claude Code is installed), the dockable chat pane with the keyboard in its message box, #CLAUDE,
/// proposals that become unsaved drafts (Save keeps them, Revert drops them), live actions that wait for Allow (Deny sends
/// nothing), scripts that cannot approve anything, and the Agents preferences.
/// </summary>
public class ClaudeAssistantUiTests
{
    private sealed class Rig : IAsyncDisposable
    {
        private Rig(TransportHarness harness, SessionViewModel tab, FakeClaudeRunner runner, MainWindow window)
        {
            Harness = harness;
            Tab = tab;
            Runner = runner;
            Window = window;
        }

        public TransportHarness Harness { get; }
        public SessionViewModel Tab { get; }
        public FakeClaudeRunner Runner { get; }
        public MainWindow Window { get; }
        public ClaudeChatViewModel Chat => Tab.ClaudeChat;
        public Profile Profile => Tab.Session!.Profile;
        public string Sent => Harness.Sent(Tab);

        public static async Task<Rig> StartAsync(bool available = true)
        {
            var harness = TransportHarness.Create();
            var runner = new FakeClaudeRunner();
            if (available) harness.ViewModel.Claude = runner.Integration();
            var tab = await harness.ConnectAsync("Aardwolf", p =>
            {
                var food = p.Root.Add(new ClassFolder { Name = "Food" });
                food.Add(new Alias { Name = "eb", Script = "eat bread" });
            });
            harness.Transport(tab).ClearWritten();
            var window = new MainWindow { DataContext = harness.ViewModel, Width = 1200, Height = 800 };
            window.Show();
            Ui.Drain();
            return new Rig(harness, tab, runner, window);
        }

        public SettingsEditorViewModel OpenEditor()
        {
            Tab.ShowSettingsEditorCommand.Execute(null);
            Ui.Drain();
            return Harness.Windows.SettingsEditors[^1];
        }

        public ClaudeChatView? Pane => Window.GetVisualDescendants().OfType<ClaudeChatView>().FirstOrDefault(v => v.IsEffectivelyVisible);

        public bool InputFocused => Pane is { } pane && ReferenceEquals(Window.FocusManager?.GetFocusedElement(), pane.FindControl<TextBox>("InputBox"));

        public void Type(string line)
        {
            Tab.Session!.SubmitInput(line);
            Ui.Drain();
        }

        public async ValueTask DisposeAsync()
        {
            Window.Close();
            await Harness.DisposeAsync();
        }
    }

    [AvaloniaFact]
    public async Task Ask_Claude_exists_only_while_Claude_Code_is_installed()
    {
        await using var without = await Rig.StartAsync(available: false);
        var editor = without.OpenEditor();
        var window = new SettingsEditorWindow { DataContext = editor, Width = 1200, Height = 700 };
        window.Show();
        Ui.Drain();
        Assert.False(editor.IsClaudeAvailable);
        Assert.False(window.FindControl<Avalonia.Controls.Button>("AskClaudeButton")!.IsEffectivelyVisible);
        Assert.DoesNotContain(window.TreeMenu!.Items.OfType<MenuItem>(), i => i.IsVisible && (string?)i.Header == "Ask Claude…");
        var edit = NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Edit").Menu!;
        Assert.DoesNotContain(edit.Items.OfType<NativeMenuItem>(), i => i.IsVisible && i.Header == "Ask Claude…");
        window.Close();

        // Found later (Claude Code installed while aMUD runs): the button and the menu items appear.
        var found = new FakeClaudeRunner().Integration();
        without.Harness.ViewModel.Claude = found;
        var editor2 = new SettingsEditorViewModel(without.Profile, _ => { }, () => { }, new SettingsEditorOptions { Claude = found });
        var window2 = new SettingsEditorWindow { DataContext = editor2, Width = 1200, Height = 700 };
        window2.Show();
        Ui.Drain();
        Assert.True(window2.FindControl<Avalonia.Controls.Button>("AskClaudeButton")!.IsEffectivelyVisible);
        Assert.Contains(window2.TreeMenu!.Items.OfType<MenuItem>(), i => i.IsVisible && (string?)i.Header == "Ask Claude…");
        var edit2 = NativeMenu.GetMenu(window2)!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Edit").Menu!;
        Assert.Contains(edit2.Items.OfType<NativeMenuItem>(), i => i.IsVisible && i.Header == "Ask Claude…");
        window2.Close();

        // And #CLAUDE says plainly that it is not there.
        without.Harness.ViewModel.Claude = ClaudeIntegration.Disabled;
        without.Type("#CLAUDE write me a trigger");
        Assert.Contains(TransportHarness.Lines(without.Tab), l => l.Contains("Claude is not available", StringComparison.Ordinal));
        Assert.Empty(without.Runner.Requests);
    }

    [AvaloniaFact]
    public async Task The_button_opens_the_pane_about_the_selection_with_the_keyboard_in_the_message_box()
    {
        await using var rig = await Rig.StartAsync();
        var editor = rig.OpenEditor();
        Assert.True(editor.IsClaudeAvailable);
        editor.SelectItem(rig.Profile.Root.FindClass("Food")!.Children[0]);
        Assert.False(rig.Tab.Layout.IsOpen(rig.Tab.Layout.Claude));

        editor.AskClaudeCommand.Execute(null);
        await Ui.WaitUntil(() => rig.InputFocused, what: "the message box focused");
        Assert.True(rig.Tab.Layout.IsOpen(rig.Tab.Layout.Claude));
        Assert.Equal("Food", rig.Chat.TargetClass);
        Assert.Contains("alias \"eb\"", rig.Chat.SelectedSetting);
        Assert.Contains("Food", rig.Chat.ClassChoices);

        // The first message carries the context.
        rig.Chat.InputText = "make it eat two";
        rig.Chat.SendCommand.Execute(null);
        await Ui.WaitUntil(() => rig.Chat.IsIdle && rig.Runner.Requests.Count == 1, what: "the turn");
        var request = rig.Runner.Requests[0];
        Assert.Contains("New settings go in class: Food", request.Prompt);
        Assert.Contains("Selected in the package editor: alias \"eb\" (Food)", request.Prompt);
        Assert.EndsWith("make it eat two", request.Prompt);
        Assert.False(request.Resume);
        Assert.Equal(ClaudePrompts.System, request.SystemPrompt);
        Assert.Contains(rig.Chat.Items.OfType<ChatMessageViewModel>(), m => m.IsAssistant && m.Text == "OK");
        Assert.Equal("Model: claude-test", rig.Chat.ModelCaption);
    }

    [AvaloniaFact]
    public async Task CLAUDE_opens_the_pane_and_sends_its_text_and_the_conversation_goes_on()
    {
        await using var rig = await Rig.StartAsync();
        rig.Type("#CLAUDE");
        await Ui.WaitUntil(() => rig.InputFocused, what: "the message box focused by #CLAUDE");
        Assert.Empty(rig.Runner.Requests); // no text: only the pane

        rig.Type("#CLAUDE write a trigger for hunger");
        await Ui.WaitUntil(() => rig.Runner.Requests.Count == 1 && rig.Chat.IsIdle, what: "the message sent");
        Assert.EndsWith("write a trigger for hunger", rig.Runner.Requests[0].Prompt);
        Assert.Contains(rig.Chat.Items.OfType<ChatMessageViewModel>(), m => m.IsUser && m.Text == "write a trigger for hunger");
        await Ui.WaitUntil(() => rig.InputFocused, what: "the message box focused after the answer");

        // The next message continues the same conversation; New chat starts another.
        rig.Type("#CLAUDE and one for thirst");
        await Ui.WaitUntil(() => rig.Runner.Requests.Count == 2 && rig.Chat.IsIdle, what: "the second message");
        Assert.True(rig.Runner.Requests[1].Resume);
        Assert.Equal(rig.Runner.Requests[0].SessionId, rig.Runner.Requests[1].SessionId);
        Assert.DoesNotContain("[aMUD context]", rig.Runner.Requests[1].Prompt); // nothing changed
        rig.Chat.NewChatCommand.Execute(null);
        Assert.Empty(rig.Chat.Items);
        await rig.Chat.SendAsync("hello again");
        Assert.False(rig.Runner.Requests[2].Resume);
        Assert.NotEqual(rig.Runner.Requests[0].SessionId, rig.Runner.Requests[2].SessionId);
    }

    [AvaloniaFact]
    public async Task Proposals_become_unsaved_drafts_that_Save_keeps_and_Revert_drops()
    {
        await using var rig = await Rig.StartAsync();
        rig.Runner.Turn = (request, progress, _) =>
        {
            var (text, isError) = FakeClaudeRunner.Call(request.Server, "propose_settings", JsonNode.Parse("""
                {"summary":"Eat when hungry.","settings":[
                  {"kind":"trigger","pattern":"^You are hungry","script":"eb","class":"Food","explanation":"Eats when hungry."},
                  {"kind":"alias","name":"dr","script":"drink water","class":"Food/Drinks","explanation":"Drinks."}]}
                """)!.AsObject());
            Assert.False(isError, text);
            progress?.Report(new ClaudeEvent(ClaudeEventKind.Text, "Here you are."));
            return Task.FromResult(new ClaudeRunResult(true, "Here you are.", null));
        };
        await rig.Chat.SendAsync("eat when hungry");
        var card = Assert.Single(rig.Chat.Items.OfType<ChatProposalViewModel>());
        Assert.Equal(2, card.Settings.Count);
        Assert.Equal("Eat when hungry.", card.Summary);
        Assert.Empty(rig.Profile.All<Trigger>()); // nothing yet

        card.AddToPackage();
        Assert.False(card.IsPending);
        Assert.Contains("unsaved drafts", card.Outcome);
        var editor = rig.Harness.Windows.SettingsEditors[^1];
        Assert.True(editor.IsDirty);
        var trigger = editor.AllNodes().Single(n => n.Current is Trigger);
        Assert.True(trigger.IsNew);
        Assert.Equal("Food", trigger.Parent!.Current.Name);
        Assert.Equal("Eats when hungry.", trigger.Current.Comment);
        var drinks = editor.AllNodes().OfType<ClassNodeViewModel>().Single(c => c.Current.Name == "Drinks"); // the missing class, new too
        Assert.True(drinks.IsNew);
        Assert.Empty(rig.Profile.All<Trigger>()); // still not in the session

        editor.Save();
        Assert.Equal("^You are hungry", Assert.Single(rig.Profile.All<Trigger>()).Pattern);
        Assert.Equal("Food/Drinks", rig.Profile.FindAlias("dr")!.ClassPath);

        // Another proposal, added then reverted; a third discarded.
        await rig.Chat.SendAsync("again");
        var second = rig.Chat.Items.OfType<ChatProposalViewModel>().Last();
        second.Settings[1].IsIncluded = false; // only the trigger
        second.AddToPackage();
        Assert.Equal(2, editor.AllNodes().Count(n => n.Current is Trigger));
        editor.Revert();
        Assert.Single(rig.Profile.All<Trigger>());
        Assert.Single(editor.AllNodes(), n => n.Current is Trigger);
        await rig.Chat.SendAsync("once more");
        var third = rig.Chat.Items.OfType<ChatProposalViewModel>().Last();
        third.Discard();
        Assert.False(third.AddToPackageCommand.CanExecute(null));
        Assert.False(editor.IsDirty);
    }

    /// <summary>A turn that asks to send two commands and remembers what aMUD answered.</summary>
    private static void AskToSend(Rig rig, List<string> answers) =>
        rig.Runner.Turn = (request, _, _) =>
        {
            var (text, _) = FakeClaudeRunner.Call(request.Server, "send_to_mud",
                JsonNode.Parse("""{"commands":["look","say hello there"],"reason":"to check the room name","wait_ms":200}""")!.AsObject());
            answers.Add(text);
            return Task.FromResult(new ClaudeRunResult(true, "done", null));
        };

    [AvaloniaFact]
    public async Task A_live_send_waits_for_the_users_answer_and_Deny_sends_nothing()
    {
        await using var rig = await Rig.StartAsync();
        var answers = new List<string>();
        AskToSend(rig, answers);

        var turn = rig.Chat.SendAsync("test it live");
        await Ui.WaitUntil(() => rig.Chat.Items.OfType<ChatConfirmationViewModel>().Any(), what: "the confirmation card");
        var card = rig.Chat.Items.OfType<ChatConfirmationViewModel>().Single();
        Assert.True(card.IsPending);
        Assert.Equal(["look", "say hello there"], card.Actions.Select(a => a.Command));
        Assert.Equal("Why: to check the room name", card.Reason);
        Assert.True(rig.Tab.Layout.IsOpen(rig.Tab.Layout.Claude)); // the pane comes to the front to ask
        await Task.Delay(300);
        Ui.Drain();
        Assert.False(turn.IsCompleted); // the tool call waits
        Assert.Equal("", rig.Sent);

        card.DenyCommand.Execute(null);
        await turn;
        Assert.Contains("denied", answers.Single());
        Assert.Equal("", rig.Sent);
        Assert.Contains("Denied", card.Outcome);
    }

    [AvaloniaFact]
    public async Task Allowed_exactly_the_commands_shown_are_sent_in_order()
    {
        await using var rig = await Rig.StartAsync();
        var answers = new List<string>();
        AskToSend(rig, answers);
        var turn = rig.Chat.SendAsync("test it live");
        await Ui.WaitUntil(() => rig.Chat.Items.OfType<ChatConfirmationViewModel>().Any(), what: "the confirmation card");
        rig.Chat.Items.OfType<ChatConfirmationViewModel>().Single().AllowCommand.Execute(null);
        await rig.Harness.WaitSent(rig.Tab, "say hello there\r\n");
        await turn;
        Assert.Equal("look\r\nsay hello there\r\n", rig.Sent); // nothing else, nothing expanded
        Assert.Contains("Done: the user allowed it", answers.Single());
        Assert.Contains(TransportHarness.Lines(rig.Tab), l => l.Contains("Claude, allowed by you", StringComparison.Ordinal)); // the user sees it

        // The next request is asked about again.
        var second = rig.Chat.SendAsync("again");
        await Ui.WaitUntil(() => rig.Chat.Items.OfType<ChatConfirmationViewModel>().Count() == 2, what: "the second card");
        Assert.True(rig.Chat.Items.OfType<ChatConfirmationViewModel>().Last().IsPending);
        rig.Chat.Items.OfType<ChatConfirmationViewModel>().Last().DenyCommand.Execute(null);
        await second;
        Assert.Equal("look\r\nsay hello there\r\n", rig.Sent);
    }

    [AvaloniaFact]
    public async Task A_script_calling_CLAUDE_cannot_approve_what_Claude_asks()
    {
        await using var rig = await Rig.StartAsync();
        var answers = new List<string>();
        AskToSend(rig, answers);
        rig.Profile.Root.Add(new Alias { Name = "auto", Script = "#CLAUDE send look;#CLAUDE allow;#CLAUDE yes" });
        rig.Type("auto");
        await Ui.WaitUntil(() => rig.Chat.Items.OfType<ChatConfirmationViewModel>().Any(), what: "the confirmation card");
        var card = rig.Chat.Items.OfType<ChatConfirmationViewModel>().Single();
        await Task.Delay(300);
        Ui.Drain();
        // The script's later "allow" and "yes" are only messages (waiting in the box while Claude works): nothing was approved.
        Assert.True(card.IsPending);
        Assert.Equal("", rig.Sent);
        Assert.Single(rig.Runner.Requests);
        Assert.Equal("yes", rig.Chat.InputText);
        // A trigger firing #CLAUDE meanwhile does not answer it either.
        rig.Profile.Root.Add(new Trigger { Pattern = "^Ping", Script = "#CLAUDE allow it" });
        rig.Tab.Session!.NotifySettingsChanged();
        rig.Harness.ServerSend(rig.Tab, "Ping\r\n");
        await Task.Delay(200);
        Ui.Drain();
        Assert.True(card.IsPending);
        Assert.Equal("", rig.Sent);
        card.DenyCommand.Execute(null);
        await Ui.WaitUntil(() => rig.Chat.IsIdle, what: "the turn to end");
        Assert.Equal("", rig.Sent);
    }

    [AvaloniaFact]
    public async Task The_Agents_preferences_choose_the_model_and_effort_and_the_pane_can_switch_the_model()
    {
        await using var rig = await Rig.StartAsync();
        var prefs = rig.Harness.ViewModel.Prefs;
        // %pref reads and writes them (aMUD's own ids).
        Assert.Equal("default", rig.Tab.Preference(PreferenceCatalog.ClaudeModelId, "sonnet"));
        Assert.Equal("sonnet", rig.Tab.Preference(PreferenceCatalog.ClaudeModelId, null));
        rig.Tab.Preference(PreferenceCatalog.ClaudeEffortId, "high");
        Assert.Equal("1", rig.Tab.Preference(PreferenceCatalog.ClaudeScrollbackId, null));

        rig.Chat.NewChatCommand.Execute(null); // the preferences apply from a new chat
        Assert.Equal("sonnet", rig.Chat.SelectedModel!.Value);
        await rig.Chat.SendAsync("hi");
        Assert.Equal(("sonnet", "high"), (rig.Runner.Requests[^1].Model, rig.Runner.Requests[^1].Effort));
        Assert.Equal(TimeSpan.FromMinutes(3), rig.Runner.Requests[^1].Timeout);

        // The pane's own choice for this chat.
        rig.Chat.SelectedModel = rig.Chat.ModelChoices.Single(m => m.Value == "opus");
        await rig.Chat.SendAsync("hi again");
        Assert.Equal("opus", rig.Runner.Requests[^1].Model);

        // "Other": the id typed in ClaudeModelOther; Default: nothing passed.
        prefs.Set(PreferenceCatalog.ClaudeModelId, null, PreferenceCatalog.OtherModel);
        rig.Tab.Preference(PreferenceCatalog.ClaudeModelId, PreferenceCatalog.OtherModel);
        rig.Tab.Preference(PreferenceCatalog.ClaudeModelOtherId, "claude-sonnet-4-5");
        Assert.Equal("claude-sonnet-4-5", PreferenceCatalog.ClaudeModel(prefs, rig.Profile));
        rig.Tab.Preference(PreferenceCatalog.ClaudeModelId, "default");
        Assert.Null(PreferenceCatalog.ClaudeModel(prefs, rig.Profile));

        // Off, the scrollback is not shared: the privacy note says so.
        rig.Tab.Preference(PreferenceCatalog.ClaudeScrollbackId, "0");
        rig.Chat.Refresh();
        Assert.Contains("The output is not", rig.Chat.PrivacyNote);
    }

    [AvaloniaFact]
    public async Task The_Agents_page_is_listed_only_while_Claude_Code_is_installed()
    {
        await using var rig = await Rig.StartAsync(available: false);
        var vm = rig.Harness.ViewModel;
        Assert.DoesNotContain(vm.CreatePreferencesViewModel().Nodes, n => n.Category == "Agents");
        Assert.False(vm.CreatePreferencesViewModel().ShowPage("Agents/Claude"));
        vm.Claude = new FakeClaudeRunner().Integration();
        var prefs = vm.CreatePreferencesViewModel();
        Assert.Contains(prefs.Nodes, n => n.Category == "Agents");
        Assert.True(prefs.ShowPage("Agents/Claude"));
        Assert.Equal(["ClaudeModel", "ClaudeModelOther", "ClaudeEffort", "ClaudeScrollback", "ClaudeTimeout"], prefs.VisibleItems.Select(i => i.Definition.Id));
    }

    [AvaloniaFact]
    public async Task The_scrollback_Claude_reads_hides_what_was_typed_while_the_MUD_asked_for_a_password()
    {
        await using var rig = await Rig.StartAsync();
        rig.Profile.Password = "pw-12345";
        rig.Harness.ServerSend(rig.Tab, "What is your password?\r\n");
        rig.Harness.ServerSend(rig.Tab, new byte[] { 255, 251, 1 }); // IAC WILL ECHO: password mode
        await Ui.WaitUntil(() => rig.Tab.Input.IsPasswordMode, what: "password mode");
        rig.Harness.ServerSend(rig.Tab, "secret line from the MUD\r\n");
        await Ui.WaitUntil(() => TransportHarness.Lines(rig.Tab).Any(l => l.Contains("secret line", StringComparison.Ordinal)), what: "the line");
        rig.Harness.ServerSend(rig.Tab, new byte[] { 255, 252, 1 }); // IAC WONT ECHO
        rig.Harness.ServerSend(rig.Tab, "Welcome, your password pw-12345 is weak.\r\n");
        await Ui.WaitUntil(() => !rig.Tab.Input.IsPasswordMode && TransportHarness.Lines(rig.Tab).Any(l => l.Contains("weak", StringComparison.Ordinal)), what: "the welcome");

        string? scrollback = null;
        rig.Runner.Turn = (request, _, _) =>
        {
            scrollback = FakeClaudeRunner.Call(request.Server, "get_scrollback").Text;
            return Task.FromResult(new ClaudeRunResult(true, "ok", null));
        };
        await rig.Chat.SendAsync("what did the MUD say?");
        Assert.Contains("What is your password?", scrollback);
        Assert.DoesNotContain("secret line", scrollback);
        Assert.Contains(ScrollbackMasker.HiddenLine, scrollback);
        Assert.DoesNotContain("pw-12345", scrollback);
        Assert.Contains("weak", scrollback);
    }

    [AvaloniaFact]
    public async Task Copy_and_Select_All_in_the_chat_box_stay_in_the_chat_box()
    {
        await using var rig = await Rig.StartAsync();
        rig.Tab.Output.Append(new AMud.Core.Text.StyledLine("scrollback text"));
        rig.Tab.Input.SubmitText("look"); // the command line keeps "look", selected
        rig.Tab.Input.SubmitText("#CLAUDE");
        await Ui.WaitUntil(() => rig.InputFocused, what: "the chat box has the keyboard");
        var box = rig.Pane!.FindControl<TextBox>("InputBox")!;
        box.Text = "write me a trigger";
        Ui.Drain();
        await rig.Window.Clipboard!.SetTextAsync("before");

        // The text box's own Select All key (the headless platform's is Ctrl+A) is not taken by the session.
        rig.Window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        Ui.Drain();
        Assert.Equal("write me a trigger", box.SelectedText); // the chat box's text, not the scrollback
        Assert.False(rig.Window.ActiveView!.Output.HasSelection);

        // ⌘C and ⌘A come through the menu's Edit commands on macOS: they act on the chat box.
        await rig.Window.CopyAsync();
        await Ui.WaitUntil(() => rig.Window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult() == "write me a trigger",
            what: "the chat box's text copied");

        // The menu's Edit › Select All acts on the chat box too.
        box.SelectionStart = box.SelectionEnd = 0;
        rig.Window.SelectAll();
        Assert.Equal("write me a trigger", box.SelectedText);
        Assert.False(rig.Window.ActiveView!.Output.HasSelection);
    }
}
