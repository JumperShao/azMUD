using System.Reflection;

namespace AzMud.App.Services;

/// <summary>Product name and version, from the assembly attributes (the version is set once, in Directory.Build.props).</summary>
public static class AppInfo
{
    /// <summary>The version as released, e.g. <c>0.1.0</c> or <c>0.2.0-beta.1</c> (no build metadata).</summary>
    public static string Version { get; }

    /// <summary>The source revision the build came from (short commit hash), when the build knew it.</summary>
    public static string? Revision { get; }

    /// <summary><c>0.1.0 (1a2b3c4)</c>, or just the version.</summary>
    public static string DisplayVersion => Revision is null ? Version : $"{Version} ({Revision})";

    static AppInfo()
    {
        var assembly = typeof(AppInfo).Assembly;
        // InformationalVersion is "<Version>+<commit sha>" when the SDK knows the git revision.
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                            ?? assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        var plus = informational.IndexOf('+');
        Version = plus < 0 ? informational : informational[..plus];
        if (plus >= 0 && plus + 1 < informational.Length)
        {
            var sha = informational[(plus + 1)..];
            Revision = sha.Length > 7 ? sha[..7] : sha;
        }
    }
}
