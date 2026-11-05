using AzMud.App.Spelling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.Controls;

/// <summary>
/// The package editor's Editor menu switches (cMUD's Syntax Highlighting, Show code completion, Show syntax tips, Show
/// line numbers, Show folding, Word wrap, Auto spell checking) for every <see cref="ScriptEditor"/> of a window: set on
/// the window with the inherited <see cref="ScriptEditor.SettingsProperty"/>. They last while azMUD runs; auto spell
/// checking is the <c>SpellCheckEditor</c> preference (<see cref="ScriptSpellingRenderer.Enabled"/>) and is saved.
/// </summary>
public sealed partial class ScriptEditorSettings : ObservableObject
{
    /// <summary>Saves the <c>SpellCheckEditor</c> preference when Auto spell checking is switched (null: not saved).</summary>
    public Action<bool>? SaveSpellChecking { get; init; }

    [ObservableProperty] public partial bool SyntaxHighlighting { get; set; } = true;

    /// <summary>Off: the completion list opens only with Ctrl+Space, not while typing.</summary>
    [ObservableProperty] public partial bool ShowCompletion { get; set; } = true;

    /// <summary>The hint line under the script (the syntax of the command or function at the caret).</summary>
    [ObservableProperty] public partial bool ShowSyntaxTips { get; set; } = true;

    [ObservableProperty] public partial bool ShowLineNumbers { get; set; } = true;

    [ObservableProperty] public partial bool ShowFolding { get; set; } = true;

    [ObservableProperty] public partial bool WordWrap { get; set; }

    /// <summary>Misspelled words in quoted text and comments are underlined (application-wide, as cMUD's preference).</summary>
    public bool AutoSpellChecking
    {
        get => ScriptSpellingRenderer.Enabled;
        set
        {
            if (ScriptSpellingRenderer.Enabled == value) return;
            ScriptSpellingRenderer.Enabled = value;
            SaveSpellChecking?.Invoke(value);
            OnPropertyChanged();
        }
    }

    [RelayCommand] private void ToggleSyntaxHighlighting() => SyntaxHighlighting = !SyntaxHighlighting;

    [RelayCommand] private void ToggleShowCompletion() => ShowCompletion = !ShowCompletion;

    [RelayCommand] private void ToggleShowSyntaxTips() => ShowSyntaxTips = !ShowSyntaxTips;

    [RelayCommand] private void ToggleShowLineNumbers() => ShowLineNumbers = !ShowLineNumbers;

    [RelayCommand] private void ToggleShowFolding() => ShowFolding = !ShowFolding;

    [RelayCommand] private void ToggleWordWrap() => WordWrap = !WordWrap;

    [RelayCommand] private void ToggleAutoSpellChecking() => AutoSpellChecking = !AutoSpellChecking;
}
