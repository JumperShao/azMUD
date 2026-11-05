using AzMud.App.Services;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>File › View Log… (the log viewer) and Options › MSP Sounds… (the sound list).</summary>
public sealed partial class MainWindowViewModel
{
    private static readonly FileFilter[] LogFilters =
    [
        new FileFilter("Logs", "*.log", "*.txt", "*.ans", "*.ansi", "*.htm", "*.html"),
        new FileFilter("All files", "*"),
    ];

    /// <summary>File › View Log…: opens a text, ANSI or HTML log in its colours (in a window of its own).</summary>
    [RelayCommand]
    private async Task ViewLog()
    {
        var path = await Windows.PickFileAsync("View log", LogFilters);
        if (path is not null) await ViewLogAsync(path);
    }

    /// <summary>Opens <paramref name="path"/> in the log viewer; returns its view model (null when it cannot be read).</summary>
    public async Task<LogViewerViewModel?> ViewLogAsync(string path)
    {
        LogViewerViewModel log;
        try
        {
            // ANSI colours in the active session's palette, as its output shows them.
            log = await LogViewerViewModel.LoadAsync(path, Display, _active.Client?.Client.Options.Ansi, Windows.OpenUri);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = $"Could not read the log: {ex.Message}";
            return null;
        }
        Windows.ShowLogViewer(log);
        StatusText = log.Summary;
        return log;
    }

    /// <summary>Options › MSP Sounds…: the active session's sound list (cMUD's MSP Sounds page).</summary>
    [RelayCommand]
    private async Task ShowSoundList()
    {
        if (_active.CreateSoundListViewModel() is not { } sounds)
        {
            StatusText = "Open a session to see its sounds.";
            return;
        }
        await Windows.ShowSoundListAsync(sounds);
        if (sounds.Saved && _active.Session?.Profile is { } profile) Library.MarkDirty(profile);
    }
}
