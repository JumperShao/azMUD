using AzMud.App.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// A text report in its own window (the Compatibility Report of a zMUD import, cMUD KB 2786): read, copied or saved.
/// </summary>
public sealed partial class ReportViewModel(string title, string text, string suggestedFileName) : ViewModelBase
{
    public string Title { get; } = title;

    public string Text { get; } = text;

    /// <summary>The file name Save… proposes.</summary>
    public string SuggestedFileName { get; } = suggestedFileName;

    /// <summary>Puts text on the clipboard (set by the view).</summary>
    public Action<string>? SetClipboard { get; set; }

    /// <summary>Asks where to save (set by the view): the path, or null when cancelled.</summary>
    public Func<string, string, IReadOnlyList<FileFilter>, Task<string?>>? PickSaveFile { get; set; }

    /// <summary>What Copy, Save and failures report under the text.</summary>
    [ObservableProperty] public partial string StatusText { get; set; } = "";

    /// <summary>The file the report was last saved to.</summary>
    public string? SavedPath { get; private set; }

    public event EventHandler? CloseRequested;

    [RelayCommand]
    private void Copy()
    {
        SetClipboard?.Invoke(Text);
        StatusText = "Copied to the clipboard.";
    }

    [RelayCommand]
    private async Task Save()
    {
        if (PickSaveFile is null) return;
        var path = await PickSaveFile("Save report", SuggestedFileName, [new FileFilter("Text", "*.txt"), new FileFilter("All files", "*")]);
        if (path is null) return;
        await SaveToAsync(path);
    }

    /// <summary>Writes the report to <paramref name="path"/>.</summary>
    public async Task<bool> SaveToAsync(string path)
    {
        try
        {
            await File.WriteAllTextAsync(path, Text);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = $"Could not save the report: {ex.Message}";
            return false;
        }
        SavedPath = path;
        StatusText = $"Saved to {path}.";
        return true;
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
