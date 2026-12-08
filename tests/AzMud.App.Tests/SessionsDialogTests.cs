using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace AzMud.App.Tests;

/// <summary>
/// The sessions dialog edits a draft: nothing is saved until Save, Revert throws edits away, and switching sessions,
/// closing or connecting with unsaved edits asks Save / Discard / Cancel. New and Duplicate are drafts until saved;
/// Delete asks.
/// </summary>
public class SessionsDialogTests
{
    private sealed class Rig
    {
        public Rig()
        {
            Library = new ProfileLibrary(Store);
            A = Library.Add(new Profile { Name = "Alpha", Host = "alpha.invalid", Port = 4000 });
            B = Library.Add(new Profile { Name = "Beta", Host = "beta.invalid", Port = 5000 });
            Store.Saved.Clear();
            Vm = new SessionsViewModel(Library, A)
            {
                Ask = (question, buttons) =>
                {
                    Questions.Add((question, string.Join("|", buttons)));
                    return Task.FromResult(Answers.Count > 0 ? Answers.Dequeue() : null);
                },
            };
            Vm.CloseRequested += p => Closed.Add(p);
        }

        public MemoryProfileStore Store { get; } = new();
        public ProfileLibrary Library { get; }
        public Profile A { get; }
        public Profile B { get; }
        public SessionsViewModel Vm { get; }
        public List<(string Question, string Buttons)> Questions { get; } = new();

        /// <summary>Button indexes to answer with, in order; empty = the question window was closed (cancel).</summary>
        public Queue<int?> Answers { get; } = new();

        /// <summary>What <see cref="SessionsViewModel.CloseRequested"/> was raised with.</summary>
        public List<Profile?> Closed { get; } = new();

        public ProfileItemViewModel Item(Profile p) => Vm.Profiles.Single(i => ReferenceEquals(i.Profile, p));

        public ProfileItemViewModel Selected => Vm.SelectedProfile!;
    }

    private const int Save = 0, Discard = 1, Cancel = 2;

    [AvaloniaFact]
    public void Edits_AreADraft_UntilSave()
    {
        var rig = new Rig();
        var item = rig.Selected;
        Assert.Same(rig.A, item.Profile);
        Assert.False(item.HasChanges);
        Assert.False(rig.Vm.SaveCommand.CanExecute(null));
        Assert.False(rig.Vm.RevertCommand.CanExecute(null));

        item.Host = "new.invalid";
        item.Name = "Alpha 2";
        item.Port = 4444;
        item.Character = "Zugg";
        item.Password = "pw";
        Assert.True(item.HasChanges);
        Assert.True(rig.Vm.SaveCommand.CanExecute(null));
        Assert.Equal("new.invalid:4444", item.Address);
        Assert.Equal(("Alpha", "alpha.invalid", 4000, null, null), (rig.A.Name, rig.A.Host, rig.A.Port, rig.A.Character, rig.A.Password));
        Assert.Empty(rig.Store.Saved);

        rig.Vm.SaveCommand.Execute(null);
        Assert.Equal(("Alpha 2", "new.invalid", 4444, "Zugg", "pw"), (rig.A.Name, rig.A.Host, rig.A.Port, rig.A.Character, rig.A.Password));
        Assert.Same(rig.A, Assert.Single(rig.Store.Saved));
        Assert.False(item.HasChanges);
        Assert.False(rig.Vm.SaveCommand.CanExecute(null));
        Assert.Equal("Saved Alpha 2.", rig.Vm.StatusText);
    }

    [AvaloniaFact]
    public void ChangingAFieldBack_LeavesNothingToSave_AndRevertRestoresTheDraft()
    {
        var rig = new Rig();
        var item = rig.Selected;
        item.Host = "other.invalid";
        Assert.True(rig.Vm.SaveCommand.CanExecute(null));
        item.Host = "alpha.invalid";
        Assert.False(item.HasChanges);
        Assert.False(rig.Vm.SaveCommand.CanExecute(null));

        item.Encoding = "cp437";
        item.MapFile = "/maps/alpha.dbm";
        item.AutoLogin = false;
        Assert.True(rig.Vm.RevertCommand.CanExecute(null));
        rig.Vm.RevertCommand.Execute(null);
        Assert.Equal(("utf-8", null, true), (item.Encoding, item.MapFile, item.AutoLogin));
        Assert.False(item.HasChanges);
        Assert.Empty(rig.Store.Saved);
        Assert.Empty(rig.A.Options);
    }

    [AvaloniaFact]
    public void SwitchingSessions_WithUnsavedEdits_AsksSaveDiscardOrCancel()
    {
        var rig = new Rig();
        var a = rig.Selected;
        var b = rig.Item(rig.B);

        // Cancel: the edited session stays selected, with its edits.
        a.Host = "edited.invalid";
        rig.Vm.SelectedProfile = b;
        Ui.Drain();
        Assert.Equal(("Save the changes to “Alpha”?", "Save|Discard|Cancel"), Assert.Single(rig.Questions));
        Assert.Same(a, rig.Vm.SelectedProfile);
        Assert.Equal("edited.invalid", a.Host);

        // Discard: the edits are thrown away and the other session is shown.
        rig.Answers.Enqueue(Discard);
        rig.Vm.SelectedProfile = b;
        Ui.Drain();
        Assert.Same(b, rig.Vm.SelectedProfile);
        Assert.Equal("alpha.invalid", a.Host);
        Assert.Equal("alpha.invalid", rig.A.Host);
        Assert.Empty(rig.Store.Saved);

        // Save: saved, then switched.
        b.Port = 5555;
        rig.Answers.Enqueue(Save);
        rig.Vm.SelectedProfile = a;
        Ui.Drain();
        Assert.Same(a, rig.Vm.SelectedProfile);
        Assert.Equal(5555, rig.B.Port);
        Assert.Same(rig.B, Assert.Single(rig.Store.Saved));

        // No edits: no question.
        rig.Vm.SelectedProfile = b;
        Assert.Equal(3, rig.Questions.Count);
    }

    [AvaloniaFact]
    public async Task Close_WithUnsavedEdits_Asks()
    {
        var rig = new Rig();
        rig.Selected.Host = "edited.invalid";
        Assert.False(rig.Vm.CanCloseNow);

        await rig.Vm.CloseCommand.ExecuteAsync(null); // cancelled
        Assert.Empty(rig.Closed);
        Assert.Single(rig.Questions);

        rig.Answers.Enqueue(Discard);
        await rig.Vm.CloseCommand.ExecuteAsync(null);
        Assert.Equal([null], rig.Closed);
        Assert.Equal("alpha.invalid", rig.A.Host);
        Assert.True(rig.Vm.CanCloseNow);

        // Nothing unsaved: closes without asking.
        var again = new Rig();
        await again.Vm.CloseCommand.ExecuteAsync(null);
        Assert.Equal([null], again.Closed);
        Assert.Empty(again.Questions);
    }

    [AvaloniaFact]
    public async Task Connect_WithUnsavedEdits_Asks_AndSaveConnectsToTheSavedSession()
    {
        var rig = new Rig();
        rig.Selected.Host = "edited.invalid";
        await rig.Vm.ConnectCommand.ExecuteAsync(null);
        Assert.Empty(rig.Closed); // cancelled

        rig.Answers.Enqueue(Save);
        await rig.Vm.ConnectCommand.ExecuteAsync(null);
        Assert.Same(rig.A, Assert.Single(rig.Closed));
        Assert.Equal("edited.invalid", rig.A.Host);
        Assert.Same(rig.A, Assert.Single(rig.Store.Saved));
    }

    [AvaloniaFact]
    public async Task New_starts_with_the_default_packages()
    {
        var rig = new Rig();
        rig.Vm.DefaultPackages = ["combat", "/Users/me/walks.pkg"];
        await rig.Vm.AddCommand.ExecuteAsync(null);
        Assert.Equal(["combat", "/Users/me/walks.pkg"], PackageLoader.GetPaths(rig.Selected.Profile));
        Assert.Empty(PackageLoader.GetPaths(rig.A)); // existing sessions are left alone
    }

    [AvaloniaFact]
    public async Task New_IsADraft_UntilSaved()
    {
        var rig = new Rig();
        var count = rig.Library.Profiles.Count;
        await rig.Vm.AddCommand.ExecuteAsync(null);
        var draft = rig.Selected;
        Assert.True(draft.IsNew);
        Assert.True(draft.HasChanges);
        Assert.Equal("New Session", draft.Name);
        Assert.Contains(draft, rig.Vm.Profiles);
        Assert.Equal(count, rig.Library.Profiles.Count);
        Assert.False(rig.Vm.ConnectCommand.CanExecute(null)); // no host yet

        // Revert drops it.
        rig.Vm.RevertCommand.Execute(null);
        Assert.DoesNotContain(draft, rig.Vm.Profiles);
        Assert.NotNull(rig.Vm.SelectedProfile);

        // Switching away asks; Discard drops it too.
        await rig.Vm.AddCommand.ExecuteAsync(null);
        draft = rig.Selected;
        rig.Answers.Enqueue(Discard);
        rig.Vm.SelectedProfile = rig.Item(rig.B);
        Ui.Drain();
        Assert.StartsWith("Save the new session", rig.Questions[^1].Question);
        Assert.DoesNotContain(draft, rig.Vm.Profiles);
        Assert.Same(rig.B, rig.Selected.Profile);
        Assert.Equal(count, rig.Library.Profiles.Count);

        // Saved: it joins the library.
        await rig.Vm.AddCommand.ExecuteAsync(null);
        draft = rig.Selected;
        draft.Name = "Gamma";
        draft.Host = "gamma.invalid";
        rig.Vm.SaveCommand.Execute(null);
        Assert.False(draft.IsNew);
        Assert.False(draft.HasChanges);
        Assert.Equal(count + 1, rig.Library.Profiles.Count);
        Assert.Equal(("Gamma", "gamma.invalid"), (draft.Profile.Name, draft.Profile.Host));
        Assert.Same(draft.Profile, rig.Library.Find("Gamma"));
    }

    [AvaloniaFact]
    public async Task Duplicate_IsADraftCopy_UntilSaved()
    {
        var rig = new Rig();
        rig.Vm.SelectedProfile = rig.Item(rig.B);
        var count = rig.Library.Profiles.Count;
        await rig.Vm.DuplicateCommand.ExecuteAsync(null);
        var copy = rig.Selected;
        Assert.True(copy.IsNew);
        Assert.Equal(("Beta (copy)", "beta.invalid:5000"), (copy.Name, copy.Address));
        Assert.Equal(count, rig.Library.Profiles.Count);

        // Connecting a draft asks to save it first.
        rig.Answers.Enqueue(Save);
        await rig.Vm.ConnectCommand.ExecuteAsync(null);
        Assert.Equal(count + 1, rig.Library.Profiles.Count);
        Assert.Same(copy.Profile, Assert.Single(rig.Closed));
    }

    [AvaloniaFact]
    public async Task Delete_AsksFirst()
    {
        var rig = new Rig();
        rig.Vm.SelectedProfile = rig.Item(rig.B);
        await rig.Vm.DeleteCommand.ExecuteAsync(null); // cancelled
        Assert.Equal("Delete|Cancel", Assert.Single(rig.Questions).Buttons);
        Assert.StartsWith("Delete the session “Beta”?", rig.Questions[0].Question);
        Assert.Contains(rig.B, rig.Library.Profiles);

        rig.Answers.Enqueue(0);
        await rig.Vm.DeleteCommand.ExecuteAsync(null);
        Assert.DoesNotContain(rig.B, rig.Library.Profiles);
        Assert.DoesNotContain(rig.Vm.Profiles, i => ReferenceEquals(i.Profile, rig.B));
        Assert.NotNull(rig.Vm.SelectedProfile);

        // A draft that was never saved is just dropped.
        await rig.Vm.AddCommand.ExecuteAsync(null);
        var questions = rig.Questions.Count;
        await rig.Vm.DeleteCommand.ExecuteAsync(null);
        Assert.Equal(questions, rig.Questions.Count);
        Assert.DoesNotContain(rig.Vm.Profiles, i => i.IsNew);
    }

    [AvaloniaFact]
    public async Task TheWindow_AsksWithAnInAppDialog_BeforeClosingWithUnsavedEdits()
    {
        var library = new ProfileLibrary(new MemoryProfileStore());
        var alpha = library.Add(new Profile { Name = "Alpha", Host = "alpha.invalid", Port = 4000 });
        library.Add(new Profile { Name = "Beta", Host = "beta.invalid", Port = 4000 });
        var main = new MainWindow { Width = 900, Height = 600 };
        main.DataContext = new MainWindowViewModel(library, new FakeSessionFactory(p => new FakeMudSession(p)), new FakeWindowService(),
            new UnavailableImportService(), new MemoryPreferencesStore());
        main.Show();
        var service = new WindowService(main, library);
        var shown = service.ShowSessionsAsync();
        Ui.Drain();
        var dialog = Assert.IsType<SessionsWindow>(Assert.Single(main.OwnedWindows));
        var vm = (SessionsViewModel)dialog.DataContext!;
        vm.SelectedProfile = vm.Profiles.Single(i => ReferenceEquals(i.Profile, alpha));
        Ui.Drain();
        var save = dialog.GetLogicalDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "SaveButton");
        Assert.False(save.IsEffectivelyEnabled);
        vm.SelectedProfile!.Host = "edited.invalid";
        Ui.Drain();
        Assert.True(save.IsEffectivelyEnabled);

        // Clicking another session in the list asks; Cancel keeps the edited one selected in the list.
        var list = dialog.GetLogicalDescendants().OfType<ListBox>().Single(l => l.Name == "ProfileList");
        var edited = vm.SelectedProfile;
        list.SelectedItem = vm.Profiles.First(i => !ReferenceEquals(i, edited));
        Ui.Drain();
        Click(Assert.Single(dialog.OwnedWindows), "Button2");
        Ui.Drain();
        Assert.Same(edited, list.SelectedItem);
        Assert.Same(edited, vm.SelectedProfile);
        Assert.Equal("edited.invalid", edited!.Host);

        // The close button: a Save / Discard / Cancel question, owned by the sessions window.
        dialog.Close();
        Ui.Drain();
        var question = Assert.Single(dialog.OwnedWindows);
        Assert.Contains("Save the changes to “Alpha”?", question.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text));
        Click(question, "Button2"); // Cancel
        Ui.Drain();
        Assert.True(dialog.IsVisible);
        Assert.Empty(dialog.OwnedWindows);

        dialog.Close();
        Ui.Drain();
        Click(Assert.Single(dialog.OwnedWindows), "Button1"); // Discard
        Ui.Drain();
        Assert.Null(await shown);
        Assert.False(dialog.IsVisible);
        Assert.Equal("alpha.invalid", alpha.Host);
        main.Close();
    }

    private static void Click(Window window, string name)
    {
        var button = window.GetLogicalDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == name);
        button.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
    }
}
