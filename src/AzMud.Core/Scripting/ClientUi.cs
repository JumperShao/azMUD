using AzMud.Core.Text;

namespace AzMud.Core.Scripting;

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
/// task (as with #WAIT) without blocking the thread, which in azMUD is usually the UI thread.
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

    // ------------------------------------------------------------------ named windows and sessions (added for zScript)

    /// <summary>
    /// Opens (or reconfigures) a named window with cMUD #MAKEWINDOW options (<c>scrolling</c>, <c>internal</c>,
    /// <c>floating</c>, <c>align</c>, <c>top</c>, <c>left</c>, <c>width</c>, <c>height</c>, <c>title</c>, <c>persistant</c>,
    /// <c>force</c>; keys lower case, values as written, flags with an empty value). The default just opens the window.
    /// </summary>
    void OpenWindow(string window, IReadOnlyDictionary<string, string> options) => WindowText(window, null);

    /// <summary>Closes a named window (#CLOSE name, #MAKEWINDOW name close).</summary>
    void CloseWindow(string window) { }

    /// <summary>Clears a named window (#CLR inside #EXECWIN name or name:command).</summary>
    void ClearWindow(string window) { }

    /// <summary>
    /// Sends all further MUD output to a named window (#MAKEWINDOW name redirect); null sends it back to the session's
    /// main window (<c>_top</c>, <c>_previous</c>).
    /// </summary>
    void RedirectOutput(string? window) { }

    /// <summary>
    /// Names of the open windows: session windows and named (child) windows (<c>%window</c>, <c>%names</c>, the
    /// <c>name:command</c> focus syntax). Empty when unknown.
    /// </summary>
    IReadOnlyList<string> WindowNames => Array.Empty<string>();

    /// <summary>
    /// Runs commands in another <b>session</b> window, as though typed there (#EXECWIN, <c>name:command</c>,
    /// <c>:name:command</c>). <paramref name="focus"/> also gives that window the keyboard focus. Returns false when
    /// <paramref name="window"/> is not another session (the engine then runs the commands in this session with their
    /// output going to the named window).
    /// </summary>
    bool ExecuteInWindow(string window, string commands, bool focus) => false;

    /// <summary>
    /// Runs commands in every session window, this one included (#ALL). Returns false when the UI has only this
    /// session (the engine then runs them here).
    /// </summary>
    bool ExecuteInAllSessions(string commands) => false;

    /// <summary>
    /// Opens a new session window (#SESSION): <paramref name="port"/> null = <paramref name="hostOrSession"/> is a
    /// saved session/character name, otherwise a host name. Returns false if it could not be opened.
    /// </summary>
    bool OpenSession(string hostOrSession, int? port) => false;

    /// <summary>Renames the current session window (#NAME); the name is used by <c>name:command</c> and %window.</summary>
    void RenameWindow(string name) { }

    /// <summary>Gives the keyboard focus back to the session's own window (<c>::command</c>).</summary>
    void FocusWindow(string? window) { }

    /// <summary>
    /// %autohide(window, state): the auto-hide state of a docked window (1 shown, 0 hidden). A non-null
    /// <paramref name="newState"/> sets it first (-1 shows the window for a few seconds). Null when unknown.
    /// </summary>
    int? AutoHide(string window, int? newState) => null;

    // ------------------------------------------------------------------ user-interface state (added for zScript)

    /// <summary>%curwin: the name of the window with the keyboard focus, or null for this session's window.</summary>
    string? ActiveWindow => null;

    /// <summary>%windowid, %curwinid, %sessionnum: this session window's unique number.</summary>
    int SessionNumber => 1;

    /// <summary>%selected: the text selected in the output or on the command line.</summary>
    string SelectedText => "";

    /// <summary>%selline: the output line last right-clicked.</summary>
    string ClickedLine => "";

    /// <summary>%selword: the word last right-clicked.</summary>
    string ClickedWord => "";

    /// <summary>%selpos: the (1-based) column last right-clicked.</summary>
    int ClickedColumn => 0;

    /// <summary>%caption: the caption of the menu item (MXP/speed menu) whose command is running.</summary>
    string MenuCaption => "";

    /// <summary>
    /// #AFK: locks the user interface until <paramref name="password"/> is entered. The default asks with
    /// <see cref="PromptAsync"/> until the password matches or the dialog is cancelled.
    /// </summary>
    async Task LockAsync(string password)
    {
        while (true)
        {
            var entered = await PromptAsync("azMUD is locked. Enter the password to unlock it.", null, password: true);
            if (entered is null || entered == password) return;
        }
    }

    /// <summary>Opens the settings editor on a setting (#EDITOR). Returns false if the UI has no editor.</summary>
    bool EditSetting(Model.SettingItem item) => false;

    /// <summary>#FREEZE: splits the output (the scrollback stays still while text keeps arriving) or unsplits it.</summary>
    void SetFrozen(bool frozen) { }

    /// <summary>#WRAP: turns word wrap on or off; <paramref name="column"/> 0 = wrap at the window width.</summary>
    void SetWordWrap(bool enabled, int column) { }

    /// <summary>#IMAGE: shows an image file in a popup window; null closes the popup.</summary>
    void ShowImage(string? path) { }

    /// <summary>#SHOWPIC: shows an image file in its own floating window (drag to move, double-click to close); an empty path closes it.</summary>
    void ShowPicture(string path) { }

    /// <summary>#INSERTPIC: inserts an image inline at the current output position; an http(s) URL is downloaded and drawn by the client, a local path is shown from disk.</summary>
    void InsertPicture(string source) { }

    /// <summary>#PKU_FULLME: downloads and joins the PKUXKX (北侠) verification pictures for a filename number.</summary>
    void PkuFullme(string filename) { }

    /// <summary>%iconstate: the application icon state (1 normal, 2 green, 3 red, 4 yellow).</summary>
    void SetIconState(int state) { }

    /// <summary>The clipboard text (%clip); null when the UI cannot read it. Setting it copies the text.</summary>
    string? ClipboardText { get => null; set { } }

    /// <summary>#LAUNCH: starts a program with a command line. Returns false if not allowed or not possible.</summary>
    bool LaunchProgram(string commandLine) => false;

    /// <summary>
    /// %pref(id, value): a user-interface preference (cMUD preference ids such as <c>Clock</c>, <c>OutputFontName</c>).
    /// Returns its value before the change, or null when the UI does not know the preference. A non-null
    /// <paramref name="newValue"/> changes it. The UI is asked first: a preference it knows is its own (it stores and
    /// applies it); for other ids the engine uses its own preferences, else keeps the value as <c>pref.id</c>.
    /// </summary>
    string? Preference(string id, string? newValue) => null;

    /// <summary>#HELP: shows the help contents (null) or the help on a command or topic. Returns false if the UI has no help.</summary>
    bool ShowHelp(string? topic) => false;

    /// <summary>
    /// azMUD's #CLAUDE: brings the Claude assistant's pane to the front with the keyboard in its message box, and with
    /// <paramref name="text"/> sends it to Claude as the next message. It only opens the conversation: whatever Claude then
    /// wants to run in the session still needs the user's Allow. Returns false when Claude Code is not installed.
    /// </summary>
    bool AskClaude(string? text) => false;

    /// <summary>
    /// #STYLE n definition: changes a system style (0 default text, 1 information messages, 2 command echo,
    /// 3 timestamps, 4 URLs). <paramref name="definition"/> has the keys <c>fore</c>, <c>back</c> (colour names or
    /// #RRGGBB), <c>font</c>, <c>size</c>, and the flags <c>bold</c>, <c>italic</c>, <c>underlined</c>, <c>eolfilled</c> ("1").
    /// </summary>
    void SetSystemStyle(int style, IReadOnlyDictionary<string, string> definition) { }

    /// <summary>
    /// Replaces a line already shown in the main window (#PCOL/#PSUB with YStart/YEnd): <paramref name="linesBack"/>
    /// 1 is the most recent line shown (the <see cref="IClientHost.RecentLines"/> entry <c>[^1]</c>).
    /// </summary>
    void ReplaceLine(int linesBack, Text.StyledLine line) { }

    /// <summary>
    /// #ECHO: shows a line in the session window that has the keyboard focus when that is another session's (cMUD: "it
    /// will echo to the window the user is currently viewing"), where triggers see it as they see #SAY text. False when
    /// this session's window has the focus or the UI cannot tell; the line is then shown here.
    /// </summary>
    bool EchoToFocusedWindow(Text.StyledLine line) => false;

    /// <summary>Removes the most recent <paramref name="count"/> lines from the main window (#GAG -n).</summary>
    void RemoveLines(int count) { }

    /// <summary>
    /// Removes one line already shown in the main window (#GAG outside a trigger: the last line received from the MUD);
    /// <paramref name="linesBack"/> as for <see cref="ReplaceLine"/>.
    /// </summary>
    void RemoveLine(int linesBack)
    {
        if (linesBack == 1) RemoveLines(1);
    }

    // ------------------------------------------------------------------ packages (added for zScript)

    /// <summary>#LOAD: loads a package file (already resolved to a full path) into the session. Returns false on failure.</summary>
    bool LoadPackage(string path) => false;

    /// <summary>#UNLOAD: unloads a package by name. Returns false if it is not loaded.</summary>
    bool UnloadPackage(string name) => false;

    /// <summary>%packages: the packages enabled for a window (null = the current window), or null when unknown.</summary>
    IReadOnlyList<string>? GetPackages(string? window) => null;

    /// <summary>%packages(window, list): sets the packages enabled for a window. Returns false if not supported.</summary>
    bool SetPackages(string? window, IReadOnlyList<string> packages) => false;

    // ------------------------------------------------------------------ script debugger (added for zScript)

    /// <summary>#DEBUG with no message: shows (true), hides (false) or toggles (null) the debugger window.</summary>
    void ShowDebugger(bool? show) { }

    /// <summary>Writes a line to the debugger window (#DEBUG message, #WATCH changes; "-" is a separator bar).</summary>
    void DebugMessage(string text) { }
}
