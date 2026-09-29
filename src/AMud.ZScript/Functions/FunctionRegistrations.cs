using AMud.ZScript.Commands;
using AMud.ZScript.Runtime;

namespace AMud.ZScript.Functions;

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
    }

    private static FunctionInfo F(string name, FunctionHandler handler, string? note = null)
    {
        var info = FunctionTable.Find(name) ?? FunctionTable.AddExtension(name, "String?");
        info.Handler = handler;
        info.Status = note is null ? ImplementationStatus.Implemented : ImplementationStatus.Partial;
        info.Note = note;
        return info;
    }

    /// <summary>Adds an aMUD extension function (not documented by cMUD).</summary>
    private static FunctionInfo Ext(string name, string parameters, FunctionHandler handler, string note, char repeat = '-')
    {
        var info = FunctionTable.AddExtension(name, parameters, repeat);
        info.Handler = handler;
        info.Status = ImplementationStatus.Implemented;
        info.Note = note;
        return info;
    }

    private static void Unsupported(string name, string note) => FunctionTable.Get(name).Note = note;

    private static ZValue B(bool b) => ZValue.FromBool(b);
}
