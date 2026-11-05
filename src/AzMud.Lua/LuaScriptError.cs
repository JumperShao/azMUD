using AzMud.Core.Model;

namespace AzMud.Lua;

/// <summary>Details of a Lua error, raised through <see cref="LuaScriptEngine.ScriptError"/> and reported via <c>IClientHost.Error</c>.</summary>
/// <param name="Message">The Lua error message without the chunk/line prefix.</param>
/// <param name="Source">The setting whose script was running, if any.</param>
/// <param name="Where">Human description of what was running, e.g. <c>trigger "^You are hungry"</c> or <c>timer</c>.</param>
/// <param name="Line">Line number within the setting's script, when the error occurred in it.</param>
/// <param name="Chunk">Chunk name reported by Lua when the error occurred in a different chunk (e.g. a required module), otherwise null.</param>
/// <param name="IsSyntaxError">True if the script failed to compile.</param>
/// <param name="IsLimitExceeded">True if the script was stopped by the instruction, time or memory limit.</param>
/// <param name="Traceback">Lua stack traceback, if available.</param>
public sealed record LuaScriptError(
    string Message,
    SettingItem? Source,
    string Where,
    int? Line,
    string? Chunk,
    bool IsSyntaxError,
    bool IsLimitExceeded,
    string? Traceback)
{
    /// <summary>The single-line text reported to the user, e.g. <c>Lua error in trigger "hp" line 3: attempt to ...</c>.</summary>
    public string FormattedMessage
    {
        get
        {
            var kind = IsSyntaxError ? "Lua syntax error" : "Lua error";
            var where = Where.Length > 0 ? " in " + Where : "";
            var loc = Line is { } l ? (Chunk is null ? $" line {l}" : $" ({Chunk}:{l})") : "";
            return $"{kind}{where}{loc}: {Message}";
        }
    }
}
