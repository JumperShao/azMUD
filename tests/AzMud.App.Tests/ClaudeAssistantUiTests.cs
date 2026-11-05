using System.Text.Json.Nodes;
using AzMud.App.Claude;
using AzMud.App.Preferences;
using AzMud.App.Tests.Support;
using AzMud.App.Controls;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.VisualTree;
using MenuItem = Avalonia.Controls.MenuItem;

namespace AzMud.App.Tests;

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

        /// <summary>The window the Claude pane is in: the main window, or a floating one (beside the package editor).</summary>
        public Window PaneWindow => Tab.Layout.WindowOf(Tab.Layout.Claude)?.Host as Window ?? Window;

        public ClaudeChatView? Pane => PaneWindow.GetVisualDescendants().OfType<ClaudeChatView>().FirstOrDefault(v => v.IsEffectivelyVisible);

        public bool InputFocused => Pane is { } pane && ReferenceEquals(PaneWindow.FocusManager?.GetFocusedElement(), pane.FindControl<TextBox>("InputBox"));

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

        // Found later (Claude Code installed while azMUD runs): the button and the menu items appear.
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
        Assert.Equal("Food", rig.Chat.SelectedClass);
        Assert.Contains("alias \"eb\"", rig.Chat.SelectedSetting);

        // The first message carries the context.
        rig.Chat.InputText = "make it eat two";
        rig.Chat.SendCommand.Execute(null);
        await Ui.WaitUntil(() => rig.Chat.IsIdle && rig.Runner.Requests.Count == 1, what: "the turn");
        var request = rig.Runner.Requests[0];
        Assert.Contains("Class selected in the package editor: Food", request.Prompt);
        Assert.Contains("Setting selected in the package editor: alias \"eb\" (Food)", request.Prompt);
        Assert.EndsWith("make it eat two", request.Prompt);
        Assert.False(request.Resume);
        Assert.Equal(ClaudePrompts.SystemFor(ScriptLanguage.ZScript), request.SystemPrompt);
        Assert.Contains(rig.Chat.Items.OfType<ChatMessageViewModel>(), m => m.IsAssistant && m.Text == "OK");
        Assert.Equal("claude-test", rig.Chat.ModelCaption);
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
        Assert.DoesNotContain("[azMUD context]", rig.Runner.Requests[1].Prompt); // nothing changed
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

        card.Apply();
        Assert.False(card.IsPending);
        Assert.Contains("2 added, not saved yet", card.Outcome);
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
        second.Apply();
        Assert.Equal(2, editor.AllNodes().Count(n => n.Current is Trigger));
        editor.Revert();
        Assert.Single(rig.Profile.All<Trigger>());
        Assert.Single(editor.AllNodes(), n => n.Current is Trigger);
        await rig.Chat.SendAsync("once more");
        var third = rig.Chat.Items.OfType<ChatProposalViewModel>().Last();
        third.Discard();
        Assert.False(third.ApplyCommand.CanExecute(null));
        Assert.False(editor.IsDirty);
    }

    /// <summary>A turn that asks to send two commands and remembers what azMUD answered.</summary>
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
        // %pref reads and writes them (azMUD's own ids).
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
        Assert.Equal(["ClaudeModel", "ClaudeModelOther", "ClaudeEffort", "ClaudeLanguage", "ClaudeScrollback", "ClaudeTimeout"], prefs.VisibleItems.Select(i => i.Definition.Id));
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
        rig.Tab.Output.Append(new AzMud.Core.Text.StyledLine("scrollback text"));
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

    // ------------------------------------------------------------------ changes to existing settings

    /// <summary>A turn that proposes <paramref name="json"/> (the settings array).</summary>
    private static void Proposes(Rig rig, string json) =>
        rig.Runner.Turn = (request, progress, _) =>
        {
            var (text, isError) = FakeClaudeRunner.Call(request.Server, "propose_settings", JsonNode.Parse(json)!.AsObject());
            Assert.False(isError, text);
            progress?.Report(new ClaudeEvent(ClaudeEventKind.Text, "Here."));
            return Task.FromResult(new ClaudeRunResult(true, "Here.", null));
        };

    [AvaloniaFact]
    public async Task A_change_shows_its_before_and_after_and_Apply_makes_it_an_undoable_draft()
    {
        await using var rig = await Rig.StartAsync();
        var eb = (Alias)rig.Profile.Root.FindClass("Food")!.Children[0];
        Proposes(rig, $$"""
            {"settings":[{"action":"update","id":"{{eb.Id}}","script":"get bread bag\neat bread","explanation":"Takes the bread out of the bag first."}]}
            """);
        await rig.Chat.SendAsync("eb should take the bread out of my bag");
        var card = Assert.Single(rig.Chat.Items.OfType<ChatProposalViewModel>());
        Assert.Equal("Proposed: 1 change", card.Heading);
        Assert.Equal("Apply changes", card.ApplyCaption);
        var row = Assert.Single(card.Settings);
        Assert.Equal("Change", row.ActionLabel);
        Assert.Equal(
            [new DiffLine(DiffKind.Added, "get bread bag"), new DiffLine(DiffKind.Same, "eat bread")],
            row.ScriptDiff);
        Assert.Equal("eat bread", eb.Script); // nothing happens before Apply

        card.Apply();
        Assert.False(card.IsPending);
        Assert.Contains("1 changed", card.Outcome);
        var editor = rig.Harness.Windows.SettingsEditors[^1];
        var node = editor.AllNodes().Single(n => ReferenceEquals(n.Model, eb));
        Assert.True(node.IsModified);
        Assert.Equal("get bread bag\neat bread", ((Alias)node.Current).Script);
        Assert.Equal("eat bread", eb.Script); // a draft: the live alias changes on Save
        editor.Undo();
        Assert.False(editor.AllNodes().Single(n => ReferenceEquals(n.Model, eb)).IsModified);
        editor.Redo();
        editor.Save();
        Assert.Equal("get bread bag\neat bread", eb.Script);
    }

    [AvaloniaFact]
    public async Task A_deletion_is_an_unsaved_deletion_and_the_card_can_change_a_new_settings_class()
    {
        await using var rig = await Rig.StartAsync();
        var eb = (Alias)rig.Profile.Root.FindClass("Food")!.Children[0];
        Proposes(rig, $$"""
            {"settings":[
              {"action":"delete","id":"{{eb.Id}}","explanation":"The new trigger does it."},
              {"kind":"trigger","pattern":"^You are hungry","script":"eat bread","class":"Food","explanation":"Eats when hungry."}]}
            """);
        await rig.Chat.SendAsync("replace eb with a trigger");
        var card = Assert.Single(rig.Chat.Items.OfType<ChatProposalViewModel>());
        Assert.Equal("Proposed: 1 new, 1 deletion", card.Heading);
        Assert.False(card.Settings[0].CanEditClass);
        card.Settings[1].ClassPath = "Snacks/Hunger"; // the user's choice of class over Claude's
        card.Apply();
        var editor = rig.Harness.Windows.SettingsEditors[^1];
        Assert.DoesNotContain(editor.AllNodes(), n => ReferenceEquals(n.Model, eb));
        Assert.NotNull(rig.Profile.FindAlias("eb")); // until Save
        Assert.Equal("Snacks/Hunger", SettingsEditorViewModel.PathOf(editor.AllNodes().Single(n => n.Current is Trigger).Parent));
        editor.Save();
        Assert.Null(rig.Profile.FindAlias("eb"));
        Assert.Equal("Snacks/Hunger", Assert.Single(rig.Profile.All<Trigger>()).ClassPath);
    }

    // ------------------------------------------------------------------ conversations, model, effort, language

    [AvaloniaFact]
    public async Task Conversations_are_kept_and_can_be_switched_and_a_new_one_does_not_lose_the_old()
    {
        await using var rig = await Rig.StartAsync();
        await rig.Chat.SendAsync("first question about triggers");
        var first = rig.Chat.Current;
        Assert.Equal("first question about triggers", first.Title);
        Assert.Equal(first.Title, rig.Chat.Title);

        rig.Chat.NewChatCommand.Execute(null);
        Assert.Equal(2, rig.Chat.Conversations.Count);
        Assert.True(rig.Chat.Current.IsEmpty);
        Assert.Equal(ClaudeConversation.UntitledTitle, rig.Chat.Title);
        rig.Chat.NewChatCommand.Execute(null); // an empty one is reused
        Assert.Equal(2, rig.Chat.Conversations.Count);
        await rig.Chat.SendAsync("second question");
        Assert.Same(rig.Chat.Conversations[0], rig.Chat.Current); // the most recent first

        // Back to the first: its messages, and the next message continues its CLI conversation.
        rig.Chat.OpenConversationCommand.Execute(first);
        Assert.Same(first, rig.Chat.Current);
        Assert.Contains(rig.Chat.Items.OfType<ChatMessageViewModel>(), m => m.IsUser && m.Text == "first question about triggers");
        await rig.Chat.SendAsync("and a follow-up");
        Assert.Equal((first.Id, true), (rig.Runner.Requests[^1].SessionId, rig.Runner.Requests[^1].Resume));

        // The header's menu lists them, the current one ticked.
        var pane = rig.Pane ?? await OpenPane(rig);
        pane.BuildConversationsMenu();
        var items = pane.ConversationsMenu.Items.OfType<MenuItem>().ToList();
        Assert.Equal($"{first.Title}  ·  {first.WhenText}", items[0].Header); // the one used last first
        Assert.True(items.Single(i => i.ToggleType == MenuItemToggleType.Radio && ReferenceEquals(i.CommandParameter, first)).IsChecked);
        Assert.Contains(items, i => (string?)i.Header == "New conversation");

        // Kept with the session: a new pane (azMUD started again) has them, newest first.
        var again = new ClaudeChatViewModel(rig.Chat.Host);
        Assert.Equal(["first question about triggers", "second question"], again.Conversations.Select(c => c.Title));
        Assert.Contains(again.Conversations[0].Items.OfType<ChatMessageViewModel>(), m => m.IsUser && m.Text == "and a follow-up");

        rig.Chat.DeleteConversationCommand.Execute(first);
        Assert.DoesNotContain(first, rig.Chat.Conversations);
    }

    [AvaloniaFact]
    public async Task The_more_menu_sets_the_model_and_effort_and_the_language_preference_reaches_Claude()
    {
        await using var rig = await Rig.StartAsync();
        var pane = await OpenPane(rig);
        pane.BuildMoreMenu();
        var model = pane.MoreMenu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Model");
        var effort = pane.MoreMenu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Effort");
        Assert.True(model.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Default").IsChecked);
        model.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Sonnet").Command!.Execute(rig.Chat.ModelChoices.Single(m => m.Value == "sonnet"));
        rig.Chat.ChooseEffortCommand.Execute(ClaudeChatViewModel.EffortLevels.Single(e => e.Value == "high"));
        Assert.Equal("Sonnet · high effort", rig.Chat.ModelCaption);
        Assert.Equal(6, effort.Items.Count);
        // The drop-down under the message box shows the choice and offers the same menus.
        var picker = pane.FindControl<Avalonia.Controls.Button>("ModelButton")!;
        Assert.True(picker.IsEffectivelyVisible);
        Assert.Equal("Sonnet · high effort", pane.FindControl<TextBlock>("ModelCaptionText")!.Text);
        pane.BuildModelMenu();
        Assert.Equal(["Model", "Effort"], pane.ModelMenu.Items.OfType<MenuItem>().Select(i => (string?)i.Header));
        Assert.True(pane.ModelMenu.Items.OfType<MenuItem>().First().Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Sonnet").IsChecked);

        rig.Tab.Preference(AzMud.App.Preferences.PreferenceCatalog.ClaudeLanguageId, "lua");
        await rig.Chat.SendAsync("an alias please");
        var request = rig.Runner.Requests[^1];
        Assert.Equal(("sonnet", "high"), (request.Model, request.Effort));
        Assert.Contains("write new settings in Lua", request.SystemPrompt);
        rig.Tab.Preference(AzMud.App.Preferences.PreferenceCatalog.ClaudeLanguageId, "zscript");
        await rig.Chat.SendAsync("another");
        Assert.Contains("write new settings in zScript", rig.Runner.Requests[^1].SystemPrompt);
    }

    private static async Task<ClaudeChatView> OpenPane(Rig rig)
    {
        rig.Tab.AskClaude();
        await Ui.WaitUntil(() => rig.Pane is not null, what: "the pane");
        return rig.Pane!;
    }

    [AvaloniaFact]
    public async Task Claudes_Markdown_reply_is_rendered_and_its_text_can_be_selected_and_copied()
    {
        await using var rig = await Rig.StartAsync();
        rig.Runner.Turn = (_, progress, _) =>
        {
            progress?.Report(new ClaudeEvent(ClaudeEventKind.Text, "Use `eb` to **eat**.\n\n```zscript\nget bread bag\n```"));
            return Task.FromResult(new ClaudeRunResult(true, "", null));
        };
        var pane = await OpenPane(rig);
        await rig.Chat.SendAsync("how do I eat?");
        await Ui.WaitUntil(() => pane.GetVisualDescendants().OfType<MarkdownTextBlock>().Any(), what: "the reply rendered");
        var paragraph = pane.GetVisualDescendants().OfType<MarkdownTextBlock>().First(t => t.IsEffectivelyVisible);
        var shown = string.Concat(paragraph.Inlines!.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text));
        Assert.Equal("Use eb to eat.", shown); // no backticks, no asterisks
        Assert.Contains(pane.GetVisualDescendants().OfType<SelectableTextBlock>(), t => t.Text == "get bread bag");

        // The window's Edit › Select All and Copy act on the text that has the keyboard.
        paragraph.Focus();
        Ui.Drain();
        rig.Window.SelectAll();
        Assert.Equal("Use eb to eat.", paragraph.SelectedText);
        await rig.Window.CopyAsync();
        await Ui.WaitUntil(() => rig.Window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult() == "Use eb to eat.", what: "the reply's text copied");
        Assert.False(rig.Window.ActiveView!.Output.HasSelection);
    }
}
