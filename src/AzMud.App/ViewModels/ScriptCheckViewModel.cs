using System.Collections.ObjectModel;
using AzMud.App.Services;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// Tools › Check Scripts: cMUD's Compatibility Report over a session's settings and packages (every setting with a
/// syntax error, a warning or zMUD-only syntax; <see cref="ScriptCheck.CheckProfile"/>). Double-clicking an entry (or
/// Open) shows the setting in the package editor with the caret on the problem; Check Again re-reads the settings.
/// </summary>
public sealed partial class ScriptCheckViewModel : ViewModelBase
{
    private readonly Profile _profile;
    private readonly Action<ScriptProblem>? _open;

    /// <param name="profile">The session's profile (its own settings and loaded packages).</param>
    /// <param name="open">Shows a problem's setting in the package editor.</param>
    public ScriptCheckViewModel(Profile profile, Action<ScriptProblem>? open)
    {
        _profile = profile;
        _open = open;
        Recheck();
    }

    public string Title => $"Syntax and Compatibility Report — {(_profile.Name.Length > 0 ? _profile.Name : "Session")}";

    /// <summary>The problems shown (errors and zMUD syntax always; warnings with <see cref="ShowWarnings"/>).</summary>
    public ObservableCollection<ScriptProblem> Problems { get; } = [];

    /// <summary>Everything the last check found.</summary>
    public IReadOnlyList<ScriptProblem> All { get; private set; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial ScriptProblem? Selected { get; set; }

    /// <summary>List the parser's warnings too (unknown commands and functions...).</summary>
    [ObservableProperty] public partial bool ShowWarnings { get; set; } = true;

    partial void OnShowWarningsChanged(bool value) => Fill();

    [ObservableProperty] public partial string Summary { get; private set; } = "";

    [ObservableProperty] public partial string StatusText { get; set; } = "";

    public int SettingsChecked { get; private set; }

    /// <summary>Puts text on the clipboard (set by the view).</summary>
    public Action<string>? SetClipboard { get; set; }

    /// <summary>Asks where to save (set by the view).</summary>
    public Func<string, string, IReadOnlyList<FileFilter>, Task<string?>>? PickSaveFile { get; set; }

    public event EventHandler? CloseRequested;

    /// <summary>Checks every setting again (after fixing some in the editor).</summary>
    [RelayCommand]
    public void Recheck()
    {
        All = ScriptCheck.CheckProfile(_profile);
        SettingsChecked = ScriptCheck.CountChecked(_profile);
        Summary = ScriptCheck.Summary(All, SettingsChecked);
        Fill();
    }

    private void Fill()
    {
        var keep = Selected;
        Problems.Clear();
        foreach (var p in All.Where(p => ShowWarnings || p.Kind != ScriptProblemKind.Warning)) Problems.Add(p);
        Selected = keep is not null && Problems.Contains(keep) ? keep : null;
    }

    private bool CanOpen() => Selected?.Setting is not null && _open is not null;

    /// <summary>Shows the selected problem's setting in the package editor, at the problem.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    public void Open()
    {
        if (Selected is { Setting: not null } problem) _open?.Invoke(problem);
    }

    /// <summary>The report as text: <see cref="ScriptCheck.ToText"/>.</summary>
    public string ToText() => ScriptCheck.ToText(Title, All, SettingsChecked);

    [RelayCommand]
    private void Copy()
    {
        SetClipboard?.Invoke(ToText());
        StatusText = "Copied to the clipboard.";
    }

    [RelayCommand]
    private async Task Save()
    {
        if (PickSaveFile is null) return;
        var name = (_profile.Name.Length > 0 ? _profile.Name : "session") + "-script-check.txt";
        foreach (var bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
        var path = await PickSaveFile("Save report", name, [new FileFilter("Text", "*.txt"), new FileFilter("All files", "*")]);
        if (path is null) return;
        try
        {
            await File.WriteAllTextAsync(path, ToText());
            StatusText = $"Saved to {path}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = "Not saved: " + ex.Message;
        }
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke(this, EventArgs.Empty);
}
