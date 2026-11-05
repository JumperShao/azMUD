using AzMud.App.Controls;
using AzMud.Core.Model;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// cMUD's quick-create shortcuts (help, "Keyboard shortcuts": Ctrl-A make alias, Ctrl-Y make trigger, Ctrl-T trigger
/// wizard, Ctrl-K define macro, Ctrl-E start recording a path): a trigger or an alias made from the selected output
/// text (the output's right-click menu, Tools menu), Define Macro (press a key, type its command) and Record Path
/// (#MARK, then the path saved as a #PATH setting). On macOS the plain Ctrl letters belong to macros, so these are menu
/// commands.
/// </summary>
public sealed partial class SessionViewModel
{
    /// <summary>The text selected in the output (not the command line), set by the view.</summary>
    public Func<string>? OutputSelectionProvider { get; set; }

    private DispatcherTimer? _pathTimer;

    /// <summary>A path is being recorded (Actions › Record Path, #MARK).</summary>
    [ObservableProperty] public partial bool IsRecordingPath { get; private set; }

    /// <summary>"Recording path: .3n2e" while recording, for the status bar.</summary>
    [ObservableProperty] public partial string RecordingPathText { get; private set; } = "";

    private AzMud.ZScript.ZScriptEngine? QuickEngine => Client?.Scripting?.ZScript;

    // ------------------------------------------------------------------ triggers and aliases from text

    /// <summary>
    /// The right-click menu's quick-create entries: a trigger (the pattern wizard, filled in) and an alias from the
    /// selection, or a trigger from the line right-clicked when nothing is selected.
    /// </summary>
    internal IReadOnlyList<OutputMenuEntry> QuickCreateEntries(OutputClick? click)
    {
        if (_session is null) return [];
        var selection = FirstLine(OutputSelectionProvider?.Invoke() ?? "");
        if (selection.Length > 0)
            return
            [
                new OutputMenuEntry("Create Trigger from Selection…", () => CreateTriggerFrom(selection),
                    ToolTip: "A new trigger in the package editor, with the Pattern Wizard filled in with the selection"),
                new OutputMenuEntry("Create Alias from Selection…", () => CreateAliasFrom(selection),
                    ToolTip: "A new alias in the package editor that sends the selection"),
            ];
        if (click?.Line is { Length: > 0 } line && line.Trim().Length > 0)
            return [new OutputMenuEntry("Create Trigger from This Line…", () => CreateTriggerFrom(line),
                ToolTip: "A new trigger in the package editor, with the Pattern Wizard filled in with this line")];
        return [];
    }

    /// <summary>
    /// Makes a new trigger in the package editor from a line of MUD text (cMUD's Ctrl-Y / trigger wizard): the Pattern
    /// Wizard shows it with the text as its sample and pattern, ready to mark the parts that change. Nothing is saved
    /// until the editor's Save. False without a session.
    /// </summary>
    public bool CreateTriggerFrom(string text)
    {
        if (OpenSettingsEditor() is not { } editor) return false;
        editor.Selected = null; // into the session's settings, not into whatever was selected
        editor.Add(SettingKind.Trigger);
        editor.SelectTab(EditorTab.Pattern);
        if (editor.PatternWizard is { } wizard)
        {
            wizard.SampleText = FirstLine(text);
            wizard.UseText();
        }
        editor.StatusText = "New trigger from the selection: mark the parts that change in the Pattern Wizard, then Save.";
        return true;
    }

    /// <summary>Makes a new alias in the package editor whose script is <paramref name="text"/> (cMUD's Ctrl-A make alias); it needs a name before Save.</summary>
    public bool CreateAliasFrom(string text)
    {
        if (OpenSettingsEditor() is not { } editor) return false;
        editor.Selected = null;
        editor.Add(SettingKind.Alias);
        if (editor.Selected is AliasNodeViewModel alias) alias.Script = text.Trim();
        editor.SelectTab(EditorTab.Script);
        editor.StatusText = "New alias from the selection: give it a name, then Save.";
        return true;
    }

    /// <summary>Actions › Make Trigger…: from the output's selection (the last line from the MUD when nothing is selected).</summary>
    [RelayCommand]
    private void MakeTrigger() => CreateTriggerFrom(SelectionOrLastLine());

    /// <summary>Actions › Make Alias…: from the command line's text, else the output's selection.</summary>
    [RelayCommand]
    private void MakeAlias()
    {
        var text = Input.Text.Trim().Length > 0 ? Input.Text : FirstLine(OutputSelectionProvider?.Invoke() ?? "");
        CreateAliasFrom(text);
    }

    private string SelectionOrLastLine()
    {
        var selection = FirstLine(OutputSelectionProvider?.Invoke() ?? "");
        if (selection.Length > 0) return selection;
        for (var i = Output.EndIndex - 1; i >= Output.FirstIndex; i--)
            if (Output[i] is { IsLocal: false, Text: { Length: > 0 } t } && t.Trim().Length > 0) return t;
        return "";
    }

    private static string FirstLine(string text)
    {
        var t = text.Replace("\r", "");
        var nl = t.IndexOf('\n');
        return (nl >= 0 ? t[..nl] : t).TrimEnd();
    }

    // ------------------------------------------------------------------ colour picker

    /// <summary>
    /// Actions › Pick Colour… (cMUD's Ctrl-I "pick color"): the colour's name, or <c>$RRGGBB</c> for an unnamed one, goes
    /// in on the command line where the caret is (for <c>#COLOR</c>, <c>#CW</c>, <c>%ansi</c>…). The colour under the caret
    /// is the one first shown.
    /// </summary>
    [RelayCommand]
    public async Task PickColor()
    {
        var picker = new ColorPickerViewModel(WordAtCaret(Input.Text, Input.Caret));
        if (await Shell.Windows.PickColorAsync(picker) is { Length: > 0 } value)
        {
            Input.InsertAtCaret(value);
            StatusText = $"Colour {value} inserted.";
        }
    }

    /// <summary>The word (letters, digits, <c>$</c>, <c>#</c>) the caret is at or just after.</summary>
    private static string WordAtCaret(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        static bool Part(char c) => char.IsLetterOrDigit(c) || c is '$' or '#';
        var start = caret;
        while (start > 0 && Part(text[start - 1])) start--;
        var end = caret;
        while (end < text.Length && Part(text[end])) end++;
        return text[start..end];
    }

    // ------------------------------------------------------------------ Define Macro

    /// <summary>Actions › Define Macro Key…: press a key, type its command, Save (cMUD's Ctrl-K).</summary>
    [RelayCommand]
    public async Task DefineMacro()
    {
        if (_session?.Profile is not { } profile) return;
        var dialog = new DefineMacroViewModel(profile, macro =>
        {
            OnSettingsChanged(macro);
            SaveProfile();
            StatusText = $"Macro {macro.Key} saved: {macro.Script}";
        }, macro => EditSetting(macro));
        await Shell.Windows.ShowDefineMacroAsync(dialog);
    }

    // ------------------------------------------------------------------ Record Path

    /// <summary>
    /// Actions › Record Path (cMUD's Ctrl-E "start recording a path"): the first time starts recording the directions
    /// walked (#MARK); the second asks for the path's name and saves it as a #PATH setting (<c>.name</c> walks it).
    /// </summary>
    [RelayCommand]
    public async Task RecordPath()
    {
        if (QuickEngine is not { } engine) return;
        if (!engine.IsRecordingPath)
        {
            StartRecordingPath();
            return;
        }
        var path = engine.RecordedPath;
        if (path.Length == 0)
        {
            StopRecordingPath();
            StatusText = "Path recording stopped: no directions were walked.";
            return;
        }
        var name = Dialogs is { } dialogs ? (await dialogs.PromptAsync($"Save the path .{path} as:", "", password: false))?.Trim() : null;
        if (string.IsNullOrEmpty(name))
        {
            StatusText = "Still recording the path (Record Path again saves it).";
            return;
        }
        SaveRecordedPath(name);
    }

    /// <summary>Starts recording the directions walked (#MARK).</summary>
    public void StartRecordingPath()
    {
        if (QuickEngine is not { } engine) return;
        engine.StartPathRecording();
        StatusText = "Recording a path: walk to the destination, then choose Record Path again to save it.";
        UpdatePathRecording();
        _pathTimer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(500), DispatcherPriority.Background, (_, _) => UpdatePathRecording());
        _pathTimer.Start();
    }

    /// <summary>Saves the recorded directions as the path <paramref name="name"/> (#PATH name) and stops recording.</summary>
    public PathSetting? SaveRecordedPath(string name)
    {
        if (QuickEngine is not { } engine || _session?.Profile is not { } profile) return null;
        var path = engine.RecordedPath;
        _ = engine.ExecuteCommandAsync("PATH", [name, path]);
        StopRecordingPath();
        var saved = profile.All<PathSetting>().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (saved is not null)
        {
            OnSettingsChanged(saved);
            SaveProfile();
        }
        StatusText = saved is null ? $"Could not save the path {name}." : $"Path .{name} saved: .{saved.Speedwalk}";
        return saved;
    }

    /// <summary>Stops recording without saving.</summary>
    public void StopRecordingPath()
    {
        QuickEngine?.StopPathRecording();
        UpdatePathRecording();
    }

    /// <summary>Follows the engine (a script's #MARK starts recording too).</summary>
    internal void UpdatePathRecording()
    {
        var engine = QuickEngine;
        IsRecordingPath = engine?.IsRecordingPath == true;
        RecordingPathText = IsRecordingPath ? $"Recording path: .{engine!.RecordedPath}" : "";
        if (!IsRecordingPath) _pathTimer?.Stop();
    }
}
