namespace AzMud.ZScript;

/// <summary>
/// Events the engine raises through <see cref="AzMud.Core.Scripting.IClientHost.RaiseEvent"/>. Most of them are
/// <b>fallbacks</b>: when the host has a user interface (<see cref="AzMud.Core.Scripting.IClientHost.Ui"/>) the engine
/// calls <see cref="AzMud.Core.Scripting.IClientUi"/> instead and raises nothing. The mapper events (<see cref="MapTag"/>,
/// <see cref="MapIgnoreLine"/>, <see cref="MapCommand"/>) and <see cref="Debug"/> have no Core API and are always raised.
/// Hosts listen to them (e.g. <c>ClientSession.EventRaised</c>); script event handlers can also use them.
/// </summary>
public static class ZScriptEvents
{
    /// <summary><c>#WINDOW name text</c> / <c>#CAPTURE</c> / <c>#C+</c> without a UI (else <c>IClientUi.WindowText</c>): args = window name, text (may contain ANSI).</summary>
    public const string WindowText = "azMUD.WindowText";

    /// <summary><c>#TAG kinds values...</c>: args = the comma-separated kinds (name, desc, exit, vnum, prompt...), then one value per kind.</summary>
    public const string MapTag = "azMUD.MapTag";

    /// <summary><c>#NOMAP</c>: the current line should be ignored by the mapper. args = the line text.</summary>
    public const string MapIgnoreLine = "azMUD.MapIgnoreLine";

    /// <summary><c>#MESSAGE text</c> without a UI (else <c>IClientUi.ShowMessage</c>): a popup message. args = text, seconds.</summary>
    public const string Message = "azMUD.Message";

    /// <summary><c>#INPUT text</c> without a UI (else <c>IClientUi.SetCommandLine</c>): args = text, highlight (0/1).</summary>
    public const string CommandLine = "azMUD.CommandLine";

    /// <summary><c>#URL url</c> without a UI (else <c>IClientUi.OpenUrl</c>): args = url.</summary>
    public const string OpenUrl = "azMUD.OpenUrl";

    /// <summary><c>#CMD name</c> / <c>#MENU command</c> without a UI (else <c>IClientUi.ExecuteCommand</c>): args = name.</summary>
    public const string UiCommand = "azMUD.UiCommand";

    /// <summary><c>#WRITELOG text</c> without a UI (else <c>IClientUi.WriteLog</c>): args = text to write to the session log.</summary>
    public const string WriteLog = "azMUD.WriteLog";

    /// <summary><c>#LOG [file] [new]</c> without a UI (else <c>IClientUi.StartLog</c>/<c>StopLog</c>): args = file name, "new" or "".</summary>
    public const string Log = "azMUD.Log";

    /// <summary><c>#SAVE</c> without a UI (else <c>IClientUi.SaveSettings</c>): save the session's settings now.</summary>
    public const string Save = "azMUD.Save";

    /// <summary><c>#DEBUG message</c>: a message for the script debugger. args = message.</summary>
    public const string Debug = "azMUD.Debug";

    /// <summary>
    /// The other user-interface commands without a UI (else the <c>IClientUi</c> member of the same name): args = the
    /// <c>IClientUi</c> member (<c>OpenWindow</c>, <c>CloseWindow</c>, <c>ClearWindow</c>, <c>RedirectOutput</c>,
    /// <c>ExecuteInWindow</c>, <c>ExecuteInAllSessions</c>, <c>OpenSession</c>, <c>RenameWindow</c>, <c>FocusWindow</c>,
    /// <c>LockAsync</c>, <c>EditSetting</c>, <c>SetFrozen</c>, <c>SetWordWrap</c>, <c>ShowImage</c>, <c>ShowPicture</c>, <c>SetIconState</c>,
    /// <c>LaunchProgram</c>, <c>LoadPackage</c>, <c>UnloadPackage</c>, <c>SetPackages</c>, <c>ShowDebugger</c>,
    /// <c>ShowHelp</c>, <c>SetSystemStyle</c>, <c>RemoveLines</c>, <c>InsertPicture</c>), then its arguments as text.
    /// </summary>
    public const string Ui = "azMUD.Ui";

    /// <summary><c>#MAP</c>, <c>#MOVE</c> with a non-standard direction, <c>#DOOR</c>, <c>#MAKEROOM</c>... args = command, arguments.</summary>
    public const string MapCommand = "azMUD.MapCommand";
}
