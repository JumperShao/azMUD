using AzMud.Core.Model;
using AzMud.ZScript;

namespace AzMud.App.Services;

/// <summary>How a package's scripts run: as the file decides (Auto), with every cMUD 3.34 bug, or as azMUD.</summary>
public enum PackageMode
{
    /// <summary>A package read from a cMUD file runs with cMUD's bugs until azMUD saves it.</summary>
    Auto,
    Cmud,
    AzMud,
}

/// <summary>
/// A package's cMUD compatibility mark. A package loaded from a file azMUD did not write runs with every cMUD 3.34 bug
/// that has a switch on the cMUD Compatibility page (<see cref="ZScriptEngine.CmudBugs"/>); one azMUD saved, or created,
/// runs as azMUD. The package's properties can force either. The marks are the module's extensions
/// (<see cref="ZScriptEngine.CmudBugs.SavedExtension"/>, <see cref="ZScriptEngine.CmudBugs.ModeExtension"/>), which an
/// azMUD package and a module's own cMUD XML keep; the package file's options carry them for a package azMUD wraps in a
/// module, and the session remembers them per file for formats that keep neither (a cMUD .pkg).
/// </summary>
public static class PackageCompat
{
    /// <summary>The package file's options that carry the marks of a package wrapped in a module.</summary>
    public const string FileSavedOption = "azmud.package.saved";

    public const string FileModeOption = "azmud.package.mode";

    private const string SessionPrefix = "azmud.package.compat:";

    public static PackageMode ModeOf(ClassFolder module) =>
        module.GetExtension(ZScriptEngine.CmudBugs.ModeExtension)?.Trim().ToLowerInvariant() switch
        {
            "cmud" => PackageMode.Cmud,
            "azmud" => PackageMode.AzMud,
            _ => PackageMode.Auto,
        };

    public static bool IsSaved(ClassFolder module) => module.GetExtension(ZScriptEngine.CmudBugs.SavedExtension) is not null;

    /// <summary>The package's scripts run with cMUD 3.34's bugs.</summary>
    public static bool RunsAsCmud(ClassFolder module) => ZScriptEngine.CmudBugs.PackageRunsAsCmud(module);

    /// <summary>Forces the package's mode (Auto: as its file decides). <paramref name="session"/> remembers it for its file.</summary>
    public static void SetMode(ClassFolder module, PackageMode mode, Profile? session)
    {
        module.SetExtension(ZScriptEngine.CmudBugs.ModeExtension, mode == PackageMode.Auto ? null : mode.ToString().ToLowerInvariant());
        Remember(module, session);
    }

    /// <summary>azMUD wrote the package: it runs as azMUD unless its mode says otherwise.</summary>
    public static void MarkSaved(ClassFolder module, Profile? session)
    {
        module.SetExtension(ZScriptEngine.CmudBugs.SavedExtension, "1");
        Remember(module, session);
    }

    /// <summary>
    /// A package was just loaded from <paramref name="file"/>: marks its module did not bring come from the file's
    /// options, else from what <paramref name="session"/> remembers for the file.
    /// </summary>
    public static void OnLoad(ClassFolder module, Profile fromFile, Profile? session, string file)
    {
        if (!IsSaved(module) && fromFile.Options.ContainsKey(FileSavedOption)) module.SetExtension(ZScriptEngine.CmudBugs.SavedExtension, "1");
        if (ModeOf(module) == PackageMode.Auto && fromFile.Options.TryGetValue(FileModeOption, out var mode))
            module.SetExtension(ZScriptEngine.CmudBugs.ModeExtension, mode);
        if (session?.Options.TryGetValue(SessionPrefix + Path.GetFullPath(file), out var remembered) != true) return;
        var parts = remembered!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Contains("saved")) module.SetExtension(ZScriptEngine.CmudBugs.SavedExtension, "1");
        if (ModeOf(module) == PackageMode.Auto && parts.FirstOrDefault(p => p is "cmud" or "azmud") is { } m)
            module.SetExtension(ZScriptEngine.CmudBugs.ModeExtension, m);
    }

    /// <summary>The marks as they go into a package file azMUD writes for <paramref name="module"/>: saved by azMUD, and the mode.</summary>
    public static void WriteInto(ClassFolder module, Profile package)
    {
        package.Options[FileSavedOption] = "1";
        if (ModeOf(module) is not PackageMode.Auto and var mode) package.Options[FileModeOption] = mode.ToString().ToLowerInvariant();
        else package.Options.Remove(FileModeOption);
    }

    private static void Remember(ClassFolder module, Profile? session)
    {
        if (session is null || module.GetExtension(PackageLoader.PackageExtension) is not { } file) return;
        var key = SessionPrefix + Path.GetFullPath(file);
        var marks = new List<string>();
        if (IsSaved(module)) marks.Add("saved");
        if (ModeOf(module) is not PackageMode.Auto and var mode) marks.Add(mode.ToString().ToLowerInvariant());
        if (marks.Count == 0) session.Options.Remove(key);
        else session.Options[key] = string.Join(",", marks);
    }
}
