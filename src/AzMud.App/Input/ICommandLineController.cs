namespace AzMud.App.Input;

/// <summary>What the command line should show after a submit.</summary>
public readonly record struct SubmitResult(string Text, bool SelectAll);

/// <summary>A proposed edit of the command line (text + caret position).</summary>
public readonly record struct CommandLineEdit(string Text, int Caret);

/// <summary>
/// Behaviour behind the command line, implemented by <c>CommandInputViewModel</c>. The
/// <c>CommandTextBox</c> control only translates keys into these calls, so the logic is reusable
/// by other front-ends (e.g. a future iPad UI) and testable without a UI.
/// </summary>
public interface ICommandLineController
{
    /// <summary>Enter pressed.</summary>
    SubmitResult Submit(string text);

    /// <summary>Up / Down (<paramref name="older"/> = Up). Null = leave the text unchanged.</summary>
    string? NavigateHistory(string current, bool older);

    /// <summary>Ctrl/Cmd+Up / Down: search history for entries starting with the typed prefix.</summary>
    string? SearchHistory(string current, bool older);

    /// <summary>
    /// Tab / Shift+Tab: complete the word before the caret; repeated presses cycle the candidates. As in cMUD, Tab uses
    /// the tab-completion words and the MUD output, Shift+Tab (<paramref name="outputOnly"/>) the MUD output only.
    /// </summary>
    CommandLineEdit? Complete(string text, int caret, bool outputOnly);

    /// <summary>The user edited the text by other means; reset history / completion cycling.</summary>
    void TextEdited();

    /// <summary>The command-line text changed (by the user or by the controller); <paramref name="text"/> is the new text.</summary>
    void TextChanged(string text) { }

    /// <summary>Alt+Down (cMUD): stores the typed text in the history without sending it. Returns the new text (null: unchanged).</summary>
    string? StoreInHistory(string current) => null;

    /// <summary>The caret moved (the status bar's column number, F1's word).</summary>
    void CaretMoved(int caret) { }

    /// <summary>
    /// Ctrl+Shift+Enter (⌘⇧↩ on macOS): opens cMUD's command editor on <paramref name="text"/>. False when there is no
    /// editor (the key then does what Shift+Enter does).
    /// </summary>
    bool OpenEditor(string text) => false;
}

/// <summary>A request from the controller to replace the command-line text (#INPUT, macros).</summary>
/// <param name="Caret">Where the caret goes (null: the end).</param>
public readonly record struct CommandLineReplace(string Text, bool SelectAll, int? Caret = null);

/// <summary>A controller that can change the command line itself; the <c>CommandTextBox</c> applies the requests.</summary>
public interface ICommandLineEditor
{
    event EventHandler<CommandLineReplace>? TextReplaceRequested;
}

/// <summary>
/// The command line as seen by key macros and scripts: its current text, replacing it (<c>#INPUT</c>, Append macros)
/// and submitting text as if typed (daisy-chained macros).
/// </summary>
public interface ICommandLineText
{
    string Text { get; }

    void SetText(string text, bool selectAll = false);

    /// <summary>Submits <paramref name="text"/> as if typed and Enter pressed (history, then the command line resets).</summary>
    void SubmitText(string text);
}
