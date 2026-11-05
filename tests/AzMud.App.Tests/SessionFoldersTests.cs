using AzMud.App.Services;
using AzMud.App.Tests.Support;
using AzMud.App.ViewModels;
using AzMud.App.Views;
using AzMud.Core.Model;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.VisualTree;

namespace AzMud.App.Tests;

/// <summary>
/// cMUD's folders in the sessions list: New Folder, a session dropped on a folder goes in it (saved at once), a
/// double-click opens a folder and ".." goes up, Show All lists every session, and the folders are kept.
/// </summary>
public class SessionFoldersTests
{
    private static (ProfileLibrary Library, MemoryProfileStore Store, Profile Aard, Profile Alt) Library()
    {
        var store = new MemoryProfileStore();
        var library = new ProfileLibrary(store);
        var aard = library.Add(new Profile { Name = "Aard", Host = "aardmud.org", Port = 4000 });
        var alt = library.Add(new Profile { Name = "Aard alt", Host = "aardmud.org", Port = 4000 });
        return (library, store, aard, alt);
    }

    [Fact]
    public void Folder_paths_are_normalised_and_rebased()
    {
        Assert.Equal("A/B", SessionListFolders.Normalize(" A / /B "));
        Assert.Equal("A", SessionListFolders.Parent("A/B"));
        Assert.Equal("", SessionListFolders.Parent("A"));
        Assert.Equal("B", SessionListFolders.NameOf("A/B"));
        Assert.True(SessionListFolders.IsWithin("A/B", "A"));
        Assert.False(SessionListFolders.IsWithin("AB", "A"));
        Assert.Equal("C/B", SessionListFolders.Rebase("A/B", "A", "C"));
        Assert.Equal("B", SessionListFolders.Rebase("A/B", "A", ""));
    }

    [AvaloniaFact]
    public void Sessions_go_into_folders_and_the_list_shows_one_folder_at_a_time()
    {
        var (library, store, aard, alt) = Library();
        var vm = new SessionsViewModel(library, aard);
        IReadOnlyList<string>? saved = null;
        vm.SaveFolders = (folders, _) => saved = folders;
        Assert.Contains(vm.Entries, e => ReferenceEquals((e as ProfileItemViewModel)?.Profile, alt));

        var folder = vm.CreateFolder("Alts");
        Assert.Equal(["Alts"], saved);
        var folderEntry = Assert.Single(vm.Entries.OfType<SessionFolderItemViewModel>());
        Assert.Equal(("Alts", "0 sessions"), (folderEntry.Name, folderEntry.Detail));

        // The drop: the session is in the folder, saved at once, and leaves the top of the list.
        var writes = store.Saved.Count;
        vm.MoveToFolder(vm.Profiles.Single(p => p.Profile == alt), folder);
        Assert.Equal("Alts", alt.Options[SessionListFolders.Key]);
        Assert.True(store.Saved.Count > writes);
        Assert.DoesNotContain(vm.Entries, e => ReferenceEquals((e as ProfileItemViewModel)?.Profile, alt));
        Assert.Equal("1 session", vm.Entries.OfType<SessionFolderItemViewModel>().Single().Detail);

        // Opening the folder: "..", then its sessions.
        vm.OpenFolder(vm.Entries.OfType<SessionFolderItemViewModel>().Single());
        Assert.Equal("Sessions › Alts", vm.ListTitle);
        var parent = Assert.IsType<SessionFolderItemViewModel>(vm.Entries[0]);
        Assert.True(parent.IsParent);
        Assert.Equal("..", parent.Name);
        Assert.Equal(alt, Assert.Single(vm.Entries.OfType<ProfileItemViewModel>()).Profile);
        // A new session goes in the folder shown.
        vm.AddCommand.Execute(null);
        Assert.Equal("Alts", SessionListFolders.Get(vm.SelectedProfile!.Profile));
        vm.RevertCommand.Execute(null);
        // Dropped on "..": out of the folder.
        vm.MoveToFolder(vm.Profiles.Single(p => p.Profile == alt), parent.Path);
        Assert.False(alt.Options.ContainsKey(SessionListFolders.Key));

        // Show All lists every session, wherever it is.
        vm.MoveToFolder(vm.Profiles.Single(p => p.Profile == alt), "Alts");
        vm.ShowAll = true;
        Assert.Equal(vm.Profiles.Count, vm.Entries.Count);
        Assert.All(vm.Entries, e => Assert.IsType<ProfileItemViewModel>(e));
        vm.ShowAll = false;

        // Rename and delete: the sessions follow, and deleting moves them to the folder above.
        vm.MoveFolder("Alts", "Characters");
        Assert.Equal("Characters", SessionListFolders.Get(alt));
        Assert.Contains("Characters", vm.AllFolders());
        Assert.DoesNotContain("Alts", vm.AllFolders());
        vm.CreateFolder("Characters/Old");
        vm.RemoveFolder("Characters");
        Assert.Equal("", SessionListFolders.Get(alt));
        Assert.Equal(["Old"], vm.AllFolders());
    }

    [AvaloniaFact]
    public void Selecting_a_session_in_a_folder_opens_its_folder_and_the_folders_are_loaded_back()
    {
        var (library, _, aard, alt) = Library();
        SessionListFolders.Set(alt, "Alts/Mages");
        var vm = new SessionsViewModel(library, alt);
        vm.LoadFolders(["Empty"], showAll: false);
        Assert.Equal("Alts/Mages", vm.CurrentFolder);
        Assert.Equal(["Alts", "Alts/Mages", "Empty"], vm.AllFolders());
        vm.SelectedEntry = vm.Entries[0]; // ".."
        Assert.Null(vm.SelectedProfile);
        vm.SelectedProfile = vm.Profiles.Single(p => p.Profile == aard);
        Assert.Equal("", vm.CurrentFolder);
        Assert.Equal(["Alts", "Empty"], vm.Entries.OfType<SessionFolderItemViewModel>().Select(f => f.Path));
    }

    [AvaloniaFact]
    public void File_Open_Recent_and_the_Dock_menu_list_the_sessions_connected_last_and_open_them()
    {
        var vm = Ui.CreateMainViewModel(new FakeSessionFactory(p => new FakeMudSession(p)));
        try
        {
            var older = vm.Library.Add(new Profile { Name = "Older", Host = "older.invalid", Port = 4000 });
            var newer = vm.Library.Add(new Profile { Name = "Newer", Host = "newer.invalid", Port = 4000 });
            vm.Library.Add(new Profile { Name = "Never", Host = "never.invalid", Port = 4000 });
            SessionPlayTime.SetLastConnected(older, new DateTimeOffset(2026, 9, 1, 12, 0, 0, TimeSpan.Zero));
            SessionPlayTime.SetLastConnected(newer, new DateTimeOffset(2026, 9, 30, 12, 0, 0, TimeSpan.Zero));
            Assert.Equal(["Newer", "Older"], vm.RecentSessions().Select(p => p.Name));

            var window = new MainWindow { DataContext = vm, Width = 900, Height = 500 };
            window.Show();
            Ui.Drain();
            var file = NativeMenu.GetMenu(window)!.Items.OfType<NativeMenuItem>().Single(i => i.Header == "File").Menu!;
            var recent = file.Items.OfType<NativeMenuItem>().Single(i => i.Header == "Open Recent").Menu!;
            Assert.Equal(["Newer", "Older"], recent.Items.OfType<NativeMenuItem>().Select(i => i.Header));
            var dock = MainMenu.BuildDockMenu(vm);
            Assert.Equal(["Newer", "Older", "Sessions…"], dock.Items.OfType<NativeMenuItem>().Where(i => i is not NativeMenuItemSeparator).Select(i => i.Header));

            var item = recent.Items.OfType<NativeMenuItem>().First();
            item.Command!.Execute(item.CommandParameter);
            Ui.Drain();
            Assert.Same(newer, vm.Active.Session?.Profile);
            window.Close();
        }
        finally { vm.Dispose(); }
    }

    [AvaloniaFact]
    public void The_window_lists_folders_and_a_session_dropped_on_one_goes_in_it()
    {
        var (library, _, aard, alt) = Library();
        var vm = new SessionsViewModel(library, aard);
        vm.CreateFolder("Alts");
        using var errors = new BindingErrors();
        var window = new SessionsWindow { DataContext = vm, Width = 820, Height = 620 };
        window.Show();
        Ui.Drain();
        var list = window.FindControl<ListBox>("ProfileList")!;
        var items = list.GetVisualDescendants().OfType<ListBoxItem>().ToList();
        var folderItem = items.Single(i => i.DataContext is SessionFolderItemViewModel);
        Assert.Contains(items, i => i.DataContext is ProfileItemViewModel p && p.Profile == alt);

        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(SessionsWindow.SessionFormat, "Aard alt"));
        var at = folderItem.TranslatePoint(new Point(20, folderItem.Bounds.Height / 2), window)!.Value;
        window.DragDrop(at, RawDragEventType.DragEnter, data, DragDropEffects.Move, RawInputModifiers.None);
        window.DragDrop(at, RawDragEventType.DragOver, data, DragDropEffects.Move, RawInputModifiers.None);
        window.DragDrop(at, RawDragEventType.Drop, data, DragDropEffects.Move, RawInputModifiers.None);
        Ui.Drain();
        Assert.Equal("Alts", SessionListFolders.Get(alt));

        window.FindControl<Avalonia.Controls.Primitives.ToggleButton>("ShowAllButton")!.IsChecked = true;
        Ui.Drain();
        Assert.True(vm.ShowAll);
        window.Close();
        Assert.True(errors.Errors.Count == 0, string.Join("\n", errors.Errors));
    }
}
