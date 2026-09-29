using AMud.ZScript.Syntax;

namespace AMud.ZScript.Commands;

/// <summary>Attaches implementations to the command table. Each command group lives in its own file.</summary>
internal static partial class CommandRegistrations
{
    public static void RegisterAll()
    {
        RegisterFlow();
        RegisterVariables();
        RegisterSettings();
        RegisterOutput();
        RegisterMapper();
        RegisterConnection();
        RegisterMisc();
        RegisterFilesAndTimers();
        RegisterDialogs();
    }

    private static CommandInfo Reg(string name, CommandHandler handler, string? note = null)
    {
        var info = CommandTable.Get(name);
        info.Handler = handler;
        info.Status = note is null ? ImplementationStatus.Implemented : ImplementationStatus.Partial;
        info.Note = note;
        return info;
    }

    private static CommandInfo RegAsync(string name, AsyncCommandHandler handler, string? note = null)
    {
        var info = CommandTable.Get(name);
        info.AsyncHandler = handler;
        info.Status = note is null ? ImplementationStatus.Implemented : ImplementationStatus.Partial;
        info.Note = note;
        return info;
    }

    /// <summary>Marks a documented command as intentionally unsupported (with a reason for the coverage table).</summary>
    private static void Unsupported(string name, string note)
    {
        var info = CommandTable.Get(name);
        info.Note = note;
    }

    /// <summary>Joins all arguments from <paramref name="from"/> on into one raw text argument.</summary>
    private static void RestFrom(string name, int from) => CommandTable.Get(name).RestFrom = from;

    private static bool IsBlockLike(ArgToken t) => t.Form is ArgForm.Brace or ArgForm.Paren;
}
