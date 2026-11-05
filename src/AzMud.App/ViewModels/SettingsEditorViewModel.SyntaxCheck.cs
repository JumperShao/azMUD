using AzMud.Core.Model;
using AzMud.ZScript;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>Where the script editor's caret should go: the script (<c>script</c>, <c>OnEnable</c>, <c>OnDisable</c>...) and the offset.</summary>
public sealed record EditorCaretRequest(string Field, int Offset);

/// <summary>
/// cMUD's syntax check in the package editor (Ctrl-K, "check syntax"): the selected setting's scripts and patterns are
/// checked (<see cref="ScriptCheck.CheckSetting"/>, the draft when it has unsaved edits), the status bar shows the first
/// problem and the caret moves to it. The Syntax and Compatibility Report opens a setting here the same way
/// (<see cref="ShowProblem"/>).
/// </summary>
public sealed partial class SettingsEditorViewModel
{
    /// <summary>Asks the view to put the script editor's caret at an offset (the Script Text tab is shown first).</summary>
    public event EventHandler<EditorCaretRequest>? CaretRequested;

    /// <summary>What the last Ctrl-K found for the selected setting.</summary>
    public IReadOnlyList<ScriptProblem> LastCheck { get; private set; } = [];

    /// <summary>Ctrl-K (the toolbar's Check Syntax): checks the selected setting.</summary>
    [RelayCommand]
    private void CheckSyntax() => RunSyntaxCheck();

    /// <summary>Checks the selected setting (<see cref="CheckSyntaxCommand"/>); true when it has no problems.</summary>
    public bool RunSyntaxCheck()
    {
        if (Selected is not { } node)
        {
            StatusText = "Select a setting to check its syntax.";
            LastCheck = [];
            return true;
        }
        LastCheck = ScriptCheck.CheckSetting(node.Current, ZScriptEngine.IsZMudCompatible(Profile));
        StatusText = ScriptCheck.StatusLine(LastCheck);
        if (LastCheck.OrderBy(p => p.Kind).ThenBy(p => p.Offset).FirstOrDefault() is { } first) GoTo(first.Field, first.Offset);
        return LastCheck.Count == 0;
    }

    /// <summary>Shows a problem of the Syntax and Compatibility Report: its setting selected, the caret at the problem.</summary>
    public bool ShowProblem(ScriptProblem problem)
    {
        if (problem.Setting is not { } item || !SelectItem(item)) return false;
        StatusText = $"{problem.Where}: {problem.KindText}: {problem.Message}";
        GoTo(problem.Field, problem.Offset);
        return true;
    }

    private void GoTo(string field, int offset)
    {
        if (field.Contains("pattern", StringComparison.Ordinal) && Selected is TriggerNodeViewModel && !field.StartsWith("state", StringComparison.Ordinal))
            SelectTab(EditorTab.Pattern);
        else if (!field.StartsWith("state", StringComparison.Ordinal) && field != "name")
            SelectTab(EditorTab.Script);
        CaretRequested?.Invoke(this, new EditorCaretRequest(field, offset));
    }
}
