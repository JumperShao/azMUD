using AzMud.App.Scripting;
using AzMud.App.Services;
using AzMud.App.Spelling;
using AzMud.Core.Model;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The package editor's Editor menu for the selected setting's script (cMUD's Load script from file, Save script to
/// file, Reformat script, Check spelling, Execute script). Changes to the script are drafts like any other edit.
/// </summary>
public sealed partial class SettingsEditorViewModel
{
    private static readonly FileFilter[] ScriptFilters =
        [new("Scripts", "*.txt", "*.zsc", "*.cmd", "*.lua"), new("All files", "*")];

    private bool HasScript() => Selected is ScriptedNodeViewModel;

    /// <summary>Editor › Load script from file: the file's text replaces the script (a <c>.lua</c> file makes it Lua).</summary>
    [RelayCommand(CanExecute = nameof(HasScript))]
    private async Task LoadScriptFromFile()
    {
        if (PickFile is null || Selected is not ScriptedNodeViewModel) return;
        var path = await PickFile("Load Script", ScriptFilters);
        if (path is not null) LoadScriptFrom(path);
    }

    public bool LoadScriptFrom(string path)
    {
        if (Selected is not ScriptedNodeViewModel node) return false;
        try
        {
            node.Script = File.ReadAllText(path).ReplaceLineEndings("\n");
            if (Path.GetExtension(path).Equals(".lua", StringComparison.OrdinalIgnoreCase)) node.Language = ScriptLanguage.Lua;
            StatusText = $"Script loaded from {Path.GetFileName(path)}: not saved yet.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = $"Could not read {Path.GetFileName(path)}: {ex.Message}";
            return false;
        }
    }

    /// <summary>Editor › Save script to file: the script as edited, as a text file (<c>.lua</c> for Lua).</summary>
    [RelayCommand(CanExecute = nameof(HasScript))]
    private async Task SaveScriptToFile()
    {
        if (PickSaveFile is null || Selected is not ScriptedNodeViewModel node) return;
        var suggested = AppPaths.SafeName(node.Label) + (node.Language == ScriptLanguage.Lua ? ".lua" : ".txt");
        var path = await PickSaveFile("Save Script", suggested, ScriptFilters);
        if (path is not null) SaveScriptTo(path);
    }

    public bool SaveScriptTo(string path)
    {
        if (Selected is not ScriptedNodeViewModel node) return false;
        try
        {
            File.WriteAllText(path, node.Script);
            StatusText = $"Script saved to {path}.";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusText = "The script could not be saved: " + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Editor › Reformat script: the zScript laid out as indented multi-line code (<see cref="ScriptFormatter"/>), with the
    /// pretty-printing preferences (<see cref="SettingsEditorOptions.FormatOptions"/>).
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasScript))]
    public void ReformatScript()
    {
        if (Selected is not ScriptedNodeViewModel node) return;
        if (node.Language != ScriptLanguage.ZScript)
        {
            StatusText = "Reformat works on zScript scripts.";
            return;
        }
        if (ScriptFormatter.Format(node.Script, Options.FormatOptions?.Invoke()) is not { } formatted)
        {
            StatusText = "The script has syntax errors (Check syntax shows them), so it was not reformatted.";
            return;
        }
        if (formatted == node.Script)
        {
            StatusText = "The script is already formatted.";
            return;
        }
        node.Script = formatted;
        StatusText = "Script reformatted: not saved yet.";
    }

    /// <summary>
    /// Editor › Check spelling: each misspelled word of the script's quoted text and comments in turn (what Auto spell
    /// checking underlines), with the dictionary's suggestions to replace it or Ignore.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasScript))]
    private async Task CheckSpelling()
    {
        if (Selected is not ScriptedNodeViewModel node) return;
        var checker = Options.SpellChecker?.Invoke() ?? SpellCheckers.Default;
        var text = node.Script;
        var words = ScriptSpellingRenderer.Misspelled(text, checker);
        if (words.Count == 0)
        {
            StatusText = "No spelling mistakes in the script's text and comments.";
            return;
        }
        var changed = 0;
        // From the end, so the earlier words keep their positions as later ones are replaced.
        foreach (var (offset, length) in words.OrderByDescending(w => w.Offset))
        {
            if (Pick is null) break;
            var word = text.Substring(offset, length);
            var suggestions = checker.Suggest(word).Take(12).ToList();
            var picked = await Pick($"\"{word}\" is not in the dictionary. Replace it with:", [.. suggestions, "(Ignore)"]);
            if (picked is null) break; // cancelled: stop checking
            if (picked < 0 || picked >= suggestions.Count) continue;
            text = text[..offset] + suggestions[picked.Value] + text[(offset + length)..];
            changed++;
        }
        if (changed > 0) node.Script = text;
        StatusText = changed == 0 ? "Spell check finished: nothing changed." : $"Spell check finished: {changed} word{(changed == 1 ? "" : "s")} replaced (not saved yet).";
    }

    /// <summary>Editor › Execute script: runs the script as edited in the session (it need not be saved first).</summary>
    [RelayCommand(CanExecute = nameof(HasScript))]
    private void ExecuteScript()
    {
        if (Selected is not ScriptedNodeViewModel node) return;
        if (Options.RunScript is not { } run)
        {
            StatusText = "Open a session to run scripts.";
            return;
        }
        if (node.Script.Trim().Length == 0)
        {
            StatusText = "The script is empty.";
            return;
        }
        run(node.Script, node.Language);
        StatusText = $"Ran the script of {node.Label}.";
    }
}
