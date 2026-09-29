namespace AMud.ZScript;

/// <summary>
/// Events the engine raises through <see cref="AMud.Core.Scripting.IClientHost.RaiseEvent"/> for features that the host
/// contract has no dedicated member for. Hosts listen to them (e.g. <c>ClientSession.EventRaised</c>) to route text to
/// windows, feed the mapper and so on. Script event handlers can also use them.
/// </summary>
public static class ZScriptEvents
{
    /// <summary><c>#WINDOW name text</c> / <c>#CAPTURE</c>: args = window name, text (may contain ANSI).</summary>
    public const string WindowText = "aMUD.WindowText";

    /// <summary><c>#TAG kinds values...</c>: args = the comma-separated kinds (name, desc, exit, vnum, prompt...), then one value per kind.</summary>
    public const string MapTag = "aMUD.MapTag";

    /// <summary><c>#NOMAP</c>: the current line should be ignored by the mapper. args = the line text.</summary>
    public const string MapIgnoreLine = "aMUD.MapIgnoreLine";

    /// <summary><c>#MESSAGE text</c>: a popup message. args = text, seconds.</summary>
    public const string Message = "aMUD.Message";

    /// <summary><c>#INPUT text</c>: put text in the command line. args = text, highlight (0/1).</summary>
    public const string CommandLine = "aMUD.CommandLine";

    /// <summary><c>#URL url</c>: open a URL. args = url.</summary>
    public const string OpenUrl = "aMUD.OpenUrl";

    /// <summary><c>#CMD name</c>: run a UI command (Aliases, Exit, Reconnect...). args = name.</summary>
    public const string UiCommand = "aMUD.UiCommand";

    /// <summary><c>#WRITELOG text</c>: args = text to write to the session log.</summary>
    public const string WriteLog = "aMUD.WriteLog";

    /// <summary><c>#LOG [file] [new]</c>: start (or toggle, with no file) logging. args = file name, "new" or "".</summary>
    public const string Log = "aMUD.Log";

    /// <summary><c>#SAVE</c>: save the session's settings now.</summary>
    public const string Save = "aMUD.Save";

    /// <summary><c>#DEBUG message</c>: a message for the script debugger. args = message.</summary>
    public const string Debug = "aMUD.Debug";

    /// <summary><c>#MAP</c>, <c>#MOVE</c> with a non-standard direction, <c>#DOOR</c>, <c>#MAKEROOM</c>... args = command, arguments.</summary>
    public const string MapCommand = "aMUD.MapCommand";
}
