using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Headless.XUnit;

namespace AzMud.App.Tests;

/// <summary>Unsaved package-editor edits are asked about (Save / Discard / Cancel) when their tab closes or azMUD quits.</summary>
public class UnsavedEditsTests
{
    private static async Task<(TransportHarness H, SessionViewModel Tab, SettingsEditorViewModel Editor, Alias Live)> EditedAsync()
    {
        var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Edited");
        tab.Session!.Profile.Root.Add(new Alias { Name = "kk", Script = "kill %1" });
        await tab.ShowSettingsEditor();
        var editor = h.Windows.SettingsEditors.Last();
        var node = editor.AllNodes().OfType<AliasNodeViewModel>().Single();
        node.Script = "kill %1;loot";
        Assert.True(tab.HasUnsavedEdits);
        return (h, tab, editor, (Alias)node.Model);
    }

    [AvaloniaFact]
    public async Task Closing_the_tab_asks_and_Cancel_keeps_it()
    {
        var (h, tab, editor, live) = await EditedAsync();
        await using var _ = h;
        h.Windows.DialogAnswers.Enqueue(2); // Cancel
        await h.ViewModel.CloseSessionCommand.ExecuteAsync(tab);
        Assert.Contains(tab, h.ViewModel.Sessions);
        Assert.True(tab.IsConnected);
        Assert.True(editor.IsDirty);
        var (kind, question, buttons) = h.Windows.Dialogs.Single();
        Assert.Equal("yesno", kind);
        Assert.Contains("unsaved changes to the settings of Edited", question);
        Assert.Equal("Save|Discard|Cancel", buttons);

        // Save: the edit reaches the live alias, then the tab closes (and the editor with its layout).
        h.Windows.DialogAnswers.Enqueue(0);
        await h.ViewModel.CloseSessionCommand.ExecuteAsync(tab);
        Assert.DoesNotContain(tab, h.ViewModel.Sessions);
        Assert.Equal("kill %1;loot", live.Script);
        Assert.True(tab.Layout.IsFrozen);
    }

    [AvaloniaFact]
    public async Task Discard_throws_the_edits_away_and_closes()
    {
        var (h, tab, editor, live) = await EditedAsync();
        await using var _ = h;
        h.Windows.DialogAnswers.Enqueue(1); // Discard
        tab.CloseTabCommand.Execute(null);
        await Ui.WaitUntil(() => !h.ViewModel.Sessions.Contains(tab), what: "the tab closed");
        Assert.Equal("kill %1", live.Script);
        Assert.False(editor.IsDirty);
    }

    [AvaloniaFact]
    public async Task A_tab_without_edits_closes_without_asking()
    {
        await using var h = TransportHarness.Create();
        var tab = await h.ConnectAsync("Clean");
        await tab.ShowSettingsEditor();
        h.ViewModel.CloseSessionCommand.Execute(tab);
        Assert.DoesNotContain(tab, h.ViewModel.Sessions); // at once: nothing to ask
        Assert.Empty(h.Windows.Dialogs);
    }

    [AvaloniaFact]
    public async Task Quit_asks_for_every_edited_tab()
    {
        var (h, tab, editor, live) = await EditedAsync();
        await using var _ = h;
        var other = await h.ConnectAsync("Other");
        Assert.Same(other, h.ViewModel.Active);
        h.Windows.DialogAnswers.Enqueue(2); // Cancel: azMUD keeps running
        await h.ViewModel.QuitCommand.ExecuteAsync(null);
        Assert.False(h.ViewModel.QuitConfirmed);
        Assert.Same(tab, h.ViewModel.Active); // the tab asking is shown
        Assert.Contains("before quitting", h.Windows.Dialogs.Single().Caption);

        h.Windows.DialogAnswers.Enqueue(0); // Save
        await h.ViewModel.QuitCommand.ExecuteAsync(null);
        Assert.True(h.ViewModel.QuitConfirmed);
        Assert.Equal("kill %1;loot", live.Script);
        Assert.False(h.ViewModel.HasUnsavedEdits);
    }

    [AvaloniaFact]
    public async Task Closing_the_main_window_asks_first()
    {
        var (h, tab, editor, live) = await EditedAsync();
        await using var _ = h;
        // The question is asked over the editor's window (its pane's own Ask): answered here by the fake dialogs.
        editor.Ask = (question, buttons) => h.Windows.YesNoAsync(question, buttons.Select((b, i) => new AzMud.Core.Scripting.DialogButton(b, i == 0)).ToList());
        var window = new MainWindow { DataContext = h.ViewModel, Width = 900, Height = 600 };
        window.Show();
        Ui.Drain();
        h.Windows.DialogAnswers.Enqueue(2); // Cancel
        window.Close();
        Ui.Drain();
        Assert.True(window.IsVisible);
        Assert.True(editor.IsDirty);

        h.Windows.DialogAnswers.Enqueue(1); // Discard
        window.Close();
        await Ui.WaitUntil(() => !window.IsVisible, what: "the window closed");
        Assert.True(h.ViewModel.QuitConfirmed);
        Assert.Equal("kill %1", live.Script);
    }
}
