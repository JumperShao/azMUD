using AzMud.App.Localization;
using AzMud.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The "Application/Data directory" card in Preferences: pick where azMUD keeps sessions, packages and preferences,
/// copy the current data into the new folder, and save the choice for the next launch. The choice is written to the
/// bootstrap file (not the app preferences, which live inside the data folder); it takes effect on restart.
/// </summary>
public sealed partial class DataDirectoryViewModel : ViewModelBase
{
    private readonly Func<string, Task<string?>>? _pickFolder;
    private DataLocationSetting _saved;
    private DataLocationMode _mode;
    private string _customPath = "";

    public DataDirectoryViewModel(Func<string, Task<string?>>? pickFolder)
    {
        _pickFolder = pickFolder;
        _saved = DataLocation.Read();
        _mode = _saved.Mode;
        _customPath = _saved.CustomPath ?? "";
        Refresh();
    }

    // Captions go through UiLanguage so the card follows the interface language like the rest of the window.
    public string Intro => UiLanguage.T(
        "Where azMUD keeps sessions, packages, preferences and logs. The change takes effect the next time you start azMUD; " +
        "your current data is copied into the new folder (existing files are kept).");
    public string UserHomeCaption => UiLanguage.T("User home directory (default)");
    public string AppDirectoryCaption => UiLanguage.T("Application folder") + " › " + UiLanguage.T("data");
    public string CustomCaption => UiLanguage.T("Custom folder") + "…";
    public string BrowseCaption => UiLanguage.T("Browse") + "…";
    public string PathHint => UiLanguage.T("Folder path");
    public string CurrentCaption => UiLanguage.T("Data folder in use now");
    public string NewCaption => UiLanguage.T("Data folder after restarting");
    public string ApplyCaption => UiLanguage.T("Copy data and save");
    public string RevertCaption => UiLanguage.T("Revert");

    /// <summary>True when a folder picker is available (the desktop app; not headless tests).</summary>
    public bool CanBrowse => _pickFolder is not null;

    /// <summary>The folder in use now (this launch).</summary>
    public string CurrentFolder => AppPaths.Home;

    public bool UserHomeSelected
    {
        get => Mode == DataLocationMode.UserHome;
        set { if (value) Mode = DataLocationMode.UserHome; }
    }

    public bool AppDirectorySelected
    {
        get => Mode == DataLocationMode.AppDirectory;
        set { if (value) Mode = DataLocationMode.AppDirectory; }
    }

    public bool CustomSelected
    {
        get => Mode == DataLocationMode.Custom;
        set { if (value) Mode = DataLocationMode.Custom; }
    }

    public DataLocationMode Mode
    {
        get => _mode;
        set
        {
            if (!SetProperty(ref _mode, value)) return;
            OnPropertyChanged(nameof(UserHomeSelected));
            OnPropertyChanged(nameof(AppDirectorySelected));
            OnPropertyChanged(nameof(CustomSelected));
            NotifyStateChanged();
            Refresh();
        }
    }

    public string CustomPath
    {
        get => _customPath;
        set
        {
            if (!SetProperty(ref _customPath, value)) return;
            NotifyStateChanged();
            Refresh();
        }
    }

    /// <summary>The folder the current choice would use.</summary>
    [ObservableProperty] public partial string TargetFolder { get; set; } = "";

    /// <summary>Feedback after saving or an error (I/O, invalid folder).</summary>
    [ObservableProperty] public partial string Status { get; set; } = "";

    public bool HasChanges => Mode != _saved.Mode ||
        (Mode == DataLocationMode.Custom && !string.Equals(CustomPath.Trim(), _saved.CustomPath ?? "", StringComparison.OrdinalIgnoreCase));

    public bool CanApply => HasChanges && (Mode != DataLocationMode.Custom || CustomPath.Trim().Length > 0);

    /// <summary>
    /// RelayCommand does not re-evaluate CanExecute from property notifications alone (see PreferencePagesViewModel):
    /// tell both commands explicitly, or the buttons stay in their old enabled state after a choice changes.
    /// </summary>
    private void NotifyStateChanged()
    {
        OnPropertyChanged(nameof(HasChanges));
        OnPropertyChanged(nameof(CanApply));
        ApplyCommand?.NotifyCanExecuteChanged();
        RevertCommand?.NotifyCanExecuteChanged();
    }

    private void Refresh()
    {
        var choice = new DataLocationSetting(Mode, CustomPath.Trim());
        var path = Mode == DataLocationMode.Custom && CustomPath.Trim().Length == 0
            ? "Choose a folder…"
            : DataLocation.EffectivePath(choice);
        TargetFolder = path;
        if (Status.Length > 0) Status = "";
    }

    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task Browse()
    {
        if (_pickFolder is null) return;
        if (await _pickFolder(UiLanguage.T("Choose the data folder")) is { Length: > 0 } path)
            CustomPath = path;
    }

    /// <summary>Copies the current data into the chosen folder (without overwriting), then saves the choice for the next launch.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private void Apply()
    {
        if (!CanApply) return;
        var choice = new DataLocationSetting(Mode, CustomPath.Trim());
        var target = DataLocation.EffectivePath(choice);
        try
        {
            if (!string.Equals(target, AppPaths.Home, AppPaths.PathComparison))
            {
                var report = DataLocation.CopyData(AppPaths.Home, target);
                CopyExtras(AppPaths.Home, target);
                if (!report.Ok)
                {
                    Status = UiLanguage.T("Some files could not be copied") + ": " + string.Join("; ", report.Problems.Take(3));
                    return;
                }
            }
            DataLocation.Write(choice);
            _saved = choice;
            NotifyStateChanged();
            Status = UiLanguage.T("Saved. Restart azMUD to use the new data folder.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = UiLanguage.T("Could not save the choice") + ": " + ex.Message;
        }
    }

    /// <summary>
    /// On Linux's XDG layout the preferences and crash logs are outside <see cref="AppPaths.Home"/>. Copy them into the
    /// single-folder layout that an <c>AZMUD_HOME</c> override uses, so nothing is left behind when switching.
    /// </summary>
    private static void CopyExtras(string sourceHome, string target)
    {
        var prefs = AppPaths.PreferencesFile;
        if (!IsUnder(prefs, sourceHome) && File.Exists(prefs))
        {
            var to = Path.Combine(target, AppPaths.PreferencesFileName);
            if (!File.Exists(to)) File.Copy(prefs, to);
        }
        var crashes = AppPaths.CrashDirectory;
        if (!IsUnder(crashes, sourceHome) && Directory.Exists(crashes))
            foreach (var file in Directory.EnumerateFiles(crashes))
            {
                var to = Path.Combine(target, AppPaths.CrashFolderName, Path.GetFileName(file));
                if (!File.Exists(to)) { Directory.CreateDirectory(Path.GetDirectoryName(to)!); File.Copy(file, to); }
            }
    }

    private static bool IsUnder(string path, string directory) =>
        string.Equals(path, directory, AppPaths.PathComparison) ||
        Path.GetFullPath(path).StartsWith(Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, AppPaths.PathComparison);

    /// <summary>Undo the pending edits (back to the choice saved for the next launch).</summary>
    [RelayCommand]
    private void Revert()
    {
        Mode = _saved.Mode;
        CustomPath = _saved.CustomPath ?? "";
        NotifyStateChanged();
        Status = "";
    }
}
