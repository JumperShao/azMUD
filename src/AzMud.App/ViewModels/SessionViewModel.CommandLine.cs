using AzMud.App.Scripting;
using AzMud.ZScript;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzMud.App.ViewModels;

/// <summary>
/// The command line's cMUD features that need the session: the parse toggle (cMUD's Ctrl-R, <c>#VERBATIM</c>,
/// <c>%pref(DoParse)</c>) and its indicator, F1 help on the word at the caret, <c>!k</c> + Tab and <c>name:</c> + Tab
/// (the engine's history and window names), and the bell column's beep.
/// </summary>
public sealed partial class SessionViewModel
{
    private ZScriptEngine? _parseEngine;

    /// <summary>
    /// The command line is parsed as script (cMUD's default). Off (Ctrl+R, <c>#VERBATIM</c>, <c>%pref(DoParse,0)</c>), a
    /// typed line goes to the MUD exactly as typed; the "No parse" badges show it.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVerbatim), nameof(InputWatermark))]
    public partial bool IsParsing { get; private set; } = true;

    /// <summary>The inverse of <see cref="IsParsing"/>, for the badges.</summary>
    public bool IsVerbatim => !IsParsing;

    /// <summary>Ctrl+R (cMUD's "toggle parsing"): parse the command line, or send it as typed.</summary>
    [RelayCommand]
    public void ToggleParsing()
    {
        if (_parseEngine is { } engine)
        {
            engine.ParsingEnabled = !engine.ParsingEnabled; // ParsingChanged updates IsParsing
            LocalLine(engine.ParsingEnabled ? "Command parsing on." : "Command parsing off: lines are sent as typed (Ctrl+R turns it on again).");
        }
        else StatusText = "Parsing applies to a connected session's command line.";
    }

    /// <summary>
    /// Ctrl+K on the command line (cMUD's syntax check): the line is parsed as the engine would parse it (the session's
    /// special characters; Lua in the Lua command line). The status bar shows the first problem; returns its offset, for
    /// the caret, or null when the line is fine.
    /// </summary>
    public int? CheckCommandLineSyntax()
    {
        var text = Input.Text;
        if (text.Trim().Length == 0)
        {
            StatusText = "Syntax check: the command line is empty.";
            return null;
        }
        var profile = _session?.Profile;
        var problems = ScriptCheck.CheckScript(text, IsLuaMode ? AzMud.Core.Model.ScriptLanguage.Lua : AzMud.Core.Model.ScriptLanguage.ZScript,
            profile is null ? null : AzMud.ZScript.Syntax.SyntaxChars.From(profile.Syntax), profile is not null && ZScriptEngine.IsZMudCompatible(profile));
        StatusText = ScriptCheck.StatusLine(problems);
        return problems.OrderBy(p => p.Kind).ThenBy(p => p.Offset).FirstOrDefault() is { } first ? first.Offset : null;
    }

    /// <summary>The Syntax and Compatibility Report of this session's settings and packages; null without a session.</summary>
    public ScriptCheckViewModel? CreateScriptCheck() =>
        _session?.Profile is { } profile ? new ScriptCheckViewModel(profile, problem => OpenProblem(problem)) : null;

    /// <summary>Shows a report entry's setting in the package editor, the caret at the problem.</summary>
    public bool OpenProblem(ScriptProblem problem)
    {
        if (problem.Setting is null || OpenSettingsEditor() is not { } editor) return false;
        return editor.ShowProblem(problem);
    }

    /// <summary>
    /// Ctrl+Shift+Enter (⌘⇧↩): cMUD's command editor on the command line's text. Send sends it through the command line (a
    /// line per command, into the history; the command line then shows what Enter leaves); Cancel changes nothing.
    /// </summary>
    public Task OpenCommandEditorAsync(string? text = null)
    {
        var editor = new CommandEditorViewModel(text ?? Input.Text, Input.SubmitText);
        return Shell.Windows.ShowCommandEditorAsync(editor);
    }

    /// <summary>F1: the command reference for the word at the command line's caret (or its first word).</summary>
    public bool ShowHelpForCommandLine() => Shell.ShowHelp(Input.HelpTopicAtCaret());

    private void AttachCommandLine(SessionScripting? scripting)
    {
        DetachCommandLine();
        Input.FocusWindow = name =>
        {
            if (Shell.FindSession(name) is not { } target) return false;
            Shell.Activate(target);
            return true;
        };
        Input.Bell = () => _sound?.Beep();
        if (scripting?.ZScript is not { } engine) return;
        _parseEngine = engine;
        engine.ParsingChanged += OnParsingChanged;
        IsParsing = engine.ParsingEnabled;
        Input.ResolveHistory = spec => engine.History.Resolve(spec);
        Input.HistoryChar = engine.HistoryChar;
        Input.FocusChar = engine.FocusChar;
    }

    private void DetachCommandLine()
    {
        if (_parseEngine is { } engine) engine.ParsingChanged -= OnParsingChanged;
        _parseEngine = null;
        Input.ResolveHistory = null;
        IsParsing = true;
    }

    private void OnParsingChanged(object? sender, EventArgs e)
    {
        if (sender is ZScriptEngine engine) Avalonia.Threading.Dispatcher.UIThread.Post(() => IsParsing = engine.ParsingEnabled);
    }

    /// <summary>The engine's special characters changed: the command line's Tab expansions follow.</summary>
    private void ApplyCommandLineCharacters()
    {
        if (_parseEngine is not { } engine) return;
        Input.HistoryChar = engine.HistoryChar;
        Input.FocusChar = engine.FocusChar;
    }
}
