using AzMud.ZScript.Commands;
using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Functions;

/// <summary>Attaches implementations to the function table. Each function group lives in its own file.</summary>
internal static partial class FunctionRegistrations
{
    public static void RegisterAll()
    {
        RegisterStrings();
        RegisterMath();
        RegisterLists();
        RegisterTime();
        RegisterEnvironment();
        RegisterMap();
        RegisterDialogs();
        RegisterUi();
        RegisterDatabase();
        RegisterPlugins();
    }

    private static FunctionInfo F(string name, FunctionHandler handler, string? note = null)
    {
        var info = FunctionTable.Find(name) ?? FunctionTable.AddExtension(name, "String?");
        info.Handler = handler;
        info.Status = note is null ? ImplementationStatus.Implemented : ImplementationStatus.Partial;
        info.Note = note;
        return info;
    }

    /// <summary>Adds an azMUD extension function (not documented by cMUD).</summary>
    private static FunctionInfo Ext(string name, string parameters, FunctionHandler handler, string note, char repeat = '-')
    {
        var info = FunctionTable.AddExtension(name, parameters, repeat);
        info.Handler = handler;
        info.Status = ImplementationStatus.Implemented;
        info.Note = note;
        return info;
    }

    /// <summary>
    /// Marks a documented function as impossible on this platform (COM, DDE...): calling it reports "not supported on
    /// this platform: <paramref name="reason"/>" and returns null.
    /// </summary>
    private static void NotApplicable(string name, string reason)
    {
        var info = FunctionTable.Get(name);
        info.Handler = null;
        info.Status = ImplementationStatus.NotApplicable;
        info.Note = reason;
    }

    private static ZValue B(bool b) => ZValue.FromBool(b);
}
