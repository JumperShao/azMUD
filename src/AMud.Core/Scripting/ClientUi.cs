using AMud.Core.Text;

namespace AMud.Core.Scripting;

/// <summary>An entry of a pick list (#PICK, %pick).</summary>
/// <param name="Caption">The text shown.</param>
/// <param name="Value">The value returned (for #PICK: the command executed).</param>
/// <param name="Selected">Pre-selected (a leading <c>*</c> in cMUD).</param>
public sealed record PickItem(string Caption, string Value, bool Selected = false);

/// <summary>A button of a question dialog (#YESNO, %yesno).</summary>
/// <param name="Caption">The button text.</param>
/// <param name="IsDefault">The default button (a leading <c>*</c> in cMUD; Yes normally).</param>
public sealed record DialogButton(string Caption, bool IsDefault = false);

/// <summary>
/// User-interface services for scripts, implemented by the application and exposed as <see cref="IClientHost.Ui"/>.
/// Every member has a harmless default (dialogs are cancelled), so a UI can implement them one at a time.
/// </summary>
/// <remarks>
/// All members are called on the session's script thread. Dialogs are asynchronous: the script waits for the returned
/// task (as with #WAIT) without blocking the thread, which in aMUD is usually the UI thread.
/// </remarks>
public interface IClientUi
{
    // ------------------------------------------------------------------ windows and output

    /// <summary>
    /// Shows a line in a named window (#WINDOW, #CAPTURE, #C+, MXP &lt;DEST&gt;), creating the window if needed. With a null
    /// <paramref name="line"/> the window is only opened.
    /// </summary>
    void WindowText(string window, StyledLine? line) { }

    /// <summary>A transient popup message (#MESSAGE).</summary>
    void ShowMessage(string text, TimeSpan duration) { }

    /// <summary>Replaces the command-line text (#INPUT), optionally selecting it.</summary>
    void SetCommandLine(string text, bool select) { }

    /// <summary>Opens a URL in the browser (#URL).</summary>
    void OpenUrl(string url) { }

    /// <summary>Runs a UI command or menu item by name (#CMD, the execute form of #MENU). Returns false if it is unknown.</summary>
    bool ExecuteCommand(string command) => false;

    // ------------------------------------------------------------------ dialogs

    /// <summary>
    /// Asks the user for a value (#PROMPT, %prompt). Returns the text entered, or null if the dialog was cancelled.
    /// </summary>
    /// <param name="caption">The question.</param>
    /// <param name="defaultValue">The initial text.</param>
    /// <param name="password">Hide the typed text.</param>
    Task<string?> PromptAsync(string caption, string? defaultValue = null, bool password = false) =>
        Task.FromResult<string?>(null);

    /// <summary>
    /// Shows a pick list (#PICK, %pick). Returns the indexes of the selected items, or null if the dialog was cancelled.
    /// </summary>
    Task<IReadOnlyList<int>?> PickAsync(string? caption, IReadOnlyList<PickItem> items, bool multiple) =>
        Task.FromResult<IReadOnlyList<int>?>(null);

    /// <summary>
    /// Asks a question with buttons (#YESNO, %yesno). Returns the index of the button pressed, or null for Escape.
    /// </summary>
    Task<int?> YesNoAsync(string question, IReadOnlyList<DialogButton> buttons) => Task.FromResult<int?>(null);

    // ------------------------------------------------------------------ status bar and gauges

    /// <summary>Sets the text of a status-bar item (#STATUS, #STWIN); <paramref name="id"/> "" is the default item.</summary>
    void SetStatusItem(string id, string text) { }

    /// <summary>Updates a gauge (a <see cref="Model.Gauge"/> setting, #GAUGE or MXP &lt;GAUGE&gt;).</summary>
    void UpdateGauge(string id, string caption, double value, double max, string? color) { }

    // ------------------------------------------------------------------ logging

    /// <summary>True while the session is being logged.</summary>
    bool IsLogging => false;

    /// <summary>
    /// Starts logging (#LOG file [new]). A null <paramref name="path"/> uses the UI's default log file (or asks).
    /// Returns false if logging could not start.
    /// </summary>
    bool StartLog(string? path, bool append = true) => false;

    /// <summary>Stops logging (#LOG with no arguments while logging).</summary>
    void StopLog() { }

    /// <summary>Writes text to the session log without displaying it (#WRITELOG).</summary>
    void WriteLog(string text) { }

    /// <summary>Saves the session's settings now (#SAVE).</summary>
    void SaveSettings() { }
}
