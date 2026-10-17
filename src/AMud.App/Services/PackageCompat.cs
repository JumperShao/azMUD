using AMud.Core.Model;
using AMud.ZScript;

namespace AMud.App.Services;

/// <summary>How a package's scripts run: as the file decides (Auto), with every cMUD 3.34 bug, or as aMUD.</summary>
public enum PackageMode
{
    /// <summary>A package read from a cMUD file runs with cMUD's bugs until aMUD saves it.</summary>
    Auto,
    Cmud,
    Amud,
}

/// <summary>
/// A package's cMUD compatibility mark. A package loaded from a file aMUD did not write runs with every cMUD 3.34 bug
/// that has a switch on the cMUD Compatibility page (<see cref="ZScriptEngine.CmudBugs"/>); one aMUD saved, or created,
/// runs as aMUD. The package's properties can force either. The marks are the module's extensions
/// (<see cref="ZScriptEngine.CmudBugs.SavedExtension"/>, <see cref="ZScriptEngine.CmudBugs.ModeExtension"/>), which an
/// aMUD package and a module's own cMUD XML keep; the package file's options carry them for a package aMUD wraps in a
/// module, and the session remembers them per file for formats that keep neither (a cMUD .pkg).
/// </summary>
public static class PackageCompat
{
    /// <summary>The package file's options that carry the marks of a package wrapped in a module.</summary>
    public const string FileSavedOption = "amud.package.saved";

    public const string FileModeOption = "amud.package.mode";

    private const string SessionPrefix = "amud.package.compat:";

    public static PackageMode ModeOf(ClassFolder module) =>
        module.GetExtension(ZScriptEngine.CmudBugs.ModeExtension)?.Trim().ToLowerInvariant() switch
        {
            "cmud" => PackageMode.Cmud,
            "amud" => PackageMode.Amud,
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

    /// <summary>aMUD wrote the package: it runs as aMUD unless its mode says otherwise.</summary>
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
        if (ModeOf(module) == PackageMode.Auto && parts.FirstOrDefault(p => p is "cmud" or "amud") is { } m)
            module.SetExtension(ZScriptEngine.CmudBugs.ModeExtension, m);
    }

    /// <summary>The marks as they go into a package file aMUD writes for <paramref name="module"/>: saved by aMUD, and the mode.</summary>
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
