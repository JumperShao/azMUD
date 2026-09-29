namespace AMud.App.Services;

/// <summary>Per-user storage locations (ApplicationData/aMUD: ~/Library/Application Support/aMUD on macOS, %APPDATA%\aMUD on Windows, ~/.config/aMUD on Linux).</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "aMUD");

    public static string ProfilesDirectory => Path.Combine(DataDirectory, "profiles");

    public static string PreferencesFile => Path.Combine(DataDirectory, "preferences.json");

    /// <summary>Writes a file atomically (temp file + move) so a crash never leaves a half-written profile.</summary>
    public static void WriteAllTextAtomic(string path, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, contents);
        File.Move(tmp, path, overwrite: true);
    }
}

public static class PlatformInfo
{
    public static bool IsMacOS { get; } = OperatingSystem.IsMacOS();
    public static bool IsWindows { get; } = OperatingSystem.IsWindows();

    /// <summary>Default monospace font list (first installed wins).</summary>
    public static string DefaultMonospaceFont { get; } =
        IsMacOS ? "Menlo, Monaco, Courier New"
        : IsWindows ? "Consolas, Cascadia Mono, Courier New"
        : "DejaVu Sans Mono, Liberation Mono, Noto Sans Mono, monospace";

    public static double DefaultFontSize { get; } = IsMacOS ? 13 : 12;

    /// <summary>Label of the primary shortcut modifier (for tooltips and menus).</summary>
    public static string CommandKeyLabel { get; } = IsMacOS ? "⌘" : "Ctrl+";
}
