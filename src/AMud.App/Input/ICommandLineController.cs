namespace AMud.App.Input;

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

    /// <summary>Tab / Shift+Tab: complete the word before the caret; repeated presses cycle candidates.</summary>
    CommandLineEdit? Complete(string text, int caret, bool backwards);

    /// <summary>The user edited the text by other means; reset history / completion cycling.</summary>
    void TextEdited();
}
