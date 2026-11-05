using System.Collections.ObjectModel;
using AzMud.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>A folder in the sessions list (or "..", the folder above).</summary>
public sealed class SessionFolderItemViewModel(string path, bool isParent, int count)
{
    /// <summary>The folder's path (<see cref="SessionListFolders"/>); for "..", the folder it leads to.</summary>
    public string Path { get; } = path;

    /// <summary>cMUD's "..": "a folder with a title of '..' ... represents the parent folder".</summary>
    public bool IsParent { get; } = isParent;

    public string Name => IsParent ? ".." : SessionListFolders.NameOf(Path);

    /// <summary>What the folder holds (under its name).</summary>
    public string Detail => IsParent ? "Up one folder" : count == 1 ? "1 session" : $"{count} sessions";

    public override string ToString() => Name;
}

/// <summary>
/// cMUD's folders in the sessions list: "create folders to organize your session icons"; drag a session over a folder to
/// put it in, "double-click the folder to open it"; ".." is the folder above (drop a session on it to move it out); "If
/// the Show All command in the View menu is selected, then all session icons, no matter what folder they are stored in,
/// will be displayed". A move, a new folder, a rename or a delete is saved at once (it is not part of a session's draft);
/// deleting a folder moves what it holds to the folder above (cMUD's help does not say what it does).
/// </summary>
public sealed partial class SessionsViewModel
{
    private readonly List<string> _folders = [];
    private object? _selectedFolder;

    /// <summary>The list shown: "..", the folders in <see cref="CurrentFolder"/>, then its sessions (every session with Show All).</summary>
    public ObservableCollection<object> Entries { get; } = [];

    /// <summary>The folder shown ("" at the top).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListTitle), nameof(IsInFolder))]
    public partial string CurrentFolder { get; private set; } = "";

    /// <summary>cMUD's View › Show All.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ListTitle))]
    public partial bool ShowAll { get; set; }

    public bool IsInFolder => CurrentFolder.Length > 0;

    public string ListTitle => ShowAll ? "All sessions" : CurrentFolder.Length == 0 ? "Sessions" : "Sessions › " + CurrentFolder.Replace("/", " › ");

    /// <summary>Saves the folder list and Show All (the preferences); set by whoever opens the list.</summary>
    public Action<IReadOnlyList<string>, bool>? SaveFolders { get; set; }

    /// <summary>Asks for a name (caption, initial text); null when cancelled. Set by the view.</summary>
    public Func<string, string, Task<string?>>? Prompt { get; set; }

    /// <summary>Starts the list with the saved folders and Show All.</summary>
    public void LoadFolders(IEnumerable<string> folders, bool showAll)
    {
        _folders.Clear();
        foreach (var f in folders.Select(SessionListFolders.Normalize).Where(f => f.Length > 0))
            if (!_folders.Contains(f, StringComparer.OrdinalIgnoreCase)) _folders.Add(f);
        _showAllLoading = true;
        ShowAll = showAll;
        _showAllLoading = false;
        RefreshEntries();
    }

    private bool _showAllLoading;

    /// <summary>The list's selection: a session (shown in the details) or a folder (nothing to edit).</summary>
    public object? SelectedEntry
    {
        get => _selectedFolder ?? SelectedProfile;
        set
        {
            if (_refreshing && value is null) return; // the list cleared its selection while it was rebuilt
            if (value is SessionFolderItemViewModel folder)
            {
                _selectedFolder = folder;
                SelectedProfile = null;
                if (SelectedProfile is not null) _selectedFolder = null; // unsaved edits kept the session selected
                OnPropertyChanged();
                return;
            }
            _selectedFolder = null;
            SelectedProfile = value as ProfileItemViewModel;
            OnPropertyChanged();
        }
    }

    /// <summary>Every folder: the saved ones, the ones sessions are in and the folders above them, sorted.</summary>
    public IReadOnlyList<string> AllFolders()
    {
        var all = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string path)
        {
            for (var p = path; p.Length > 0; p = SessionListFolders.Parent(p)) all.Add(p);
        }
        foreach (var f in _folders) Add(f);
        foreach (var p in Profiles) Add(SessionListFolders.Get(p.Profile));
        return all.Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Builds <see cref="Entries"/> again (the folder, Show All, or what is in the folders changed).</summary>
    public void RefreshEntries()
    {
        _refreshing = true;
        try { FillEntries(); }
        finally { _refreshing = false; }
        _selectedFolder = null;
        OnPropertyChanged(nameof(SelectedEntry));
    }

    private bool _refreshing;

    private void FillEntries()
    {
        Entries.Clear();
        if (ShowAll)
        {
            foreach (var p in Profiles) Entries.Add(p);
        }
        else
        {
            if (CurrentFolder.Length > 0) Entries.Add(new SessionFolderItemViewModel(SessionListFolders.Parent(CurrentFolder), true, 0));
            foreach (var folder in AllFolders().Where(f => SessionListFolders.Parent(f).Equals(CurrentFolder, StringComparison.OrdinalIgnoreCase)))
                Entries.Add(new SessionFolderItemViewModel(folder, false,
                    Profiles.Count(p => SessionListFolders.IsWithin(SessionListFolders.Get(p.Profile), folder))));
            foreach (var p in Profiles.Where(p => SessionListFolders.Get(p.Profile).Equals(CurrentFolder, StringComparison.OrdinalIgnoreCase)))
                Entries.Add(p);
        }
    }

    partial void OnCurrentFolderChanged(string value) => RefreshEntries();

    partial void OnShowAllChanged(bool value)
    {
        RefreshEntries();
        if (!_showAllLoading) PersistFolders();
    }

    /// <summary>The selected session is shown: open its folder.</summary>
    private void RevealSelected()
    {
        if (_selected is { } item && !ShowAll && !SessionListFolders.Get(item.Profile).Equals(CurrentFolder, StringComparison.OrdinalIgnoreCase))
            CurrentFolder = SessionListFolders.Get(item.Profile);
    }

    /// <summary>Double-click on a folder (or ".."): show what it holds.</summary>
    [RelayCommand]
    public void OpenFolder(SessionFolderItemViewModel? folder)
    {
        if (folder is null) return;
        ShowAll = false;
        CurrentFolder = folder.Path;
    }

    /// <summary>"..": the folder above.</summary>
    [RelayCommand]
    private void UpFolder() => CurrentFolder = SessionListFolders.Parent(CurrentFolder);

    /// <summary>View › Show All.</summary>
    [RelayCommand]
    private void ToggleShowAll() => ShowAll = !ShowAll;

    /// <summary>New › Folder (cMUD's right-click New/Folder): asks for its name; it goes in the folder shown.</summary>
    [RelayCommand]
    private async Task NewFolder()
    {
        var name = Prompt is null ? "New Folder" : await Prompt("Name of the new folder:", "New Folder");
        if (string.IsNullOrWhiteSpace(name)) return;
        CreateFolder(SessionListFolders.Combine(ShowAll ? "" : CurrentFolder, name.Replace('/', '-')));
    }

    /// <summary>Adds the folder <paramref name="path"/> (and saves the list).</summary>
    public string CreateFolder(string path)
    {
        path = SessionListFolders.Normalize(path);
        if (path.Length == 0) return path;
        if (!AllFolders().Contains(path, StringComparer.OrdinalIgnoreCase)) _folders.Add(path);
        PersistFolders();
        RefreshEntries();
        StatusText = $"Folder {SessionListFolders.NameOf(path)} created.";
        return path;
    }

    /// <summary>Rename (the folder's right-click menu): asks for the new name.</summary>
    [RelayCommand]
    private async Task RenameFolder(SessionFolderItemViewModel? folder)
    {
        if (folder is not { IsParent: false }) return;
        var name = Prompt is null ? null : await Prompt("New name of the folder:", folder.Name);
        if (!string.IsNullOrWhiteSpace(name)) MoveFolder(folder.Path, SessionListFolders.Combine(SessionListFolders.Parent(folder.Path), name.Replace('/', '-')));
    }

    /// <summary>Renames or moves the folder <paramref name="from"/> to <paramref name="to"/>, with the sessions and folders in it (saved).</summary>
    public void MoveFolder(string from, string to)
    {
        from = SessionListFolders.Normalize(from);
        to = SessionListFolders.Normalize(to);
        if (from.Length == 0 || from.Equals(to, StringComparison.OrdinalIgnoreCase) || SessionListFolders.IsWithin(to, from) && to.Length > from.Length) return;
        for (var i = 0; i < _folders.Count; i++)
            if (SessionListFolders.IsWithin(_folders[i], from)) _folders[i] = SessionListFolders.Rebase(_folders[i], from, to);
        if (to.Length > 0 && !_folders.Contains(to, StringComparer.OrdinalIgnoreCase)) _folders.Add(to);
        foreach (var item in Profiles.ToList())
        {
            var path = SessionListFolders.Get(item.Profile);
            if (path.Length > 0 && SessionListFolders.IsWithin(path, from)) Move(item, SessionListFolders.Rebase(path, from, to));
        }
        if (SessionListFolders.IsWithin(CurrentFolder, from) && CurrentFolder.Length > 0) CurrentFolder = SessionListFolders.Rebase(CurrentFolder, from, to);
        PersistFolders();
        RefreshEntries();
    }

    /// <summary>Delete (the folder's right-click menu): asks, then moves what it holds to the folder above.</summary>
    [RelayCommand]
    private async Task DeleteFolder(SessionFolderItemViewModel? folder)
    {
        if (folder is not { IsParent: false }) return;
        var answer = Ask is null ? 0
            : await Ask($"Delete the folder “{folder.Name}”? The sessions in it move to the folder above; none is deleted.", ["Delete Folder", "Cancel"]);
        if (answer == 0) RemoveFolder(folder.Path);
    }

    /// <summary>Removes the folder; its sessions and folders go to the folder above (saved).</summary>
    public void RemoveFolder(string path)
    {
        path = SessionListFolders.Normalize(path);
        var parent = SessionListFolders.Parent(path);
        _folders.RemoveAll(f => f.Equals(path, StringComparison.OrdinalIgnoreCase));
        for (var i = 0; i < _folders.Count; i++)
            if (SessionListFolders.IsWithin(_folders[i], path)) _folders[i] = SessionListFolders.Rebase(_folders[i], path, parent);
        foreach (var item in Profiles.ToList())
        {
            var folder = SessionListFolders.Get(item.Profile);
            if (folder.Length > 0 && SessionListFolders.IsWithin(folder, path)) Move(item, SessionListFolders.Rebase(folder, path, parent));
        }
        if (SessionListFolders.IsWithin(CurrentFolder, path) && CurrentFolder.Length > 0) CurrentFolder = parent;
        PersistFolders();
        RefreshEntries();
        StatusText = $"Folder {SessionListFolders.NameOf(path)} deleted.";
    }

    /// <summary>
    /// A session dropped on a folder (or "..", or chosen in Move to Folder): it is in <paramref name="folder"/> from now on,
    /// saved at once (a new session that was never saved keeps it for its Save).
    /// </summary>
    public void MoveToFolder(ProfileItemViewModel item, string folder)
    {
        folder = SessionListFolders.Normalize(folder);
        if (SessionListFolders.Get(item.Profile).Equals(folder, StringComparison.OrdinalIgnoreCase)) return;
        Move(item, folder);
        if (folder.Length > 0 && !AllFolders().Contains(folder, StringComparer.OrdinalIgnoreCase)) _folders.Add(folder);
        PersistFolders();
        RefreshEntries();
        StatusText = $"{item.Name} moved to {(folder.Length == 0 ? "the top of the list" : SessionListFolders.NameOf(folder))}.";
    }

    private void Move(ProfileItemViewModel item, string folder)
    {
        SessionListFolders.Set(item.Profile, folder);
        if (!item.IsNew) _library.Save(item.Profile);
    }

    /// <summary>The Move to Folder choices for a session: the top of the list and every folder.</summary>
    public IReadOnlyList<string> MoveTargets => ["", .. AllFolders()];

    private void PersistFolders()
    {
        // Folders sessions are in come back from the sessions; keep the empty ones too.
        SaveFolders?.Invoke(AllFolders(), ShowAll);
    }
}
