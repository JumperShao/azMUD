using System.Runtime.CompilerServices;

namespace AzMud.App.Tests.Support;

/// <summary>
/// Points <c>AZMUD_HOME</c> at a temporary folder before any test runs, so nothing in this test assembly can read or
/// write the real <c>~/.azMUD</c> (code paths that fall back to <see cref="AzMud.App.Services.AppPaths.Home"/>, such as a
/// demo session's folder). The legacy-data migration is skipped whenever <c>AZMUD_HOME</c> is set.
/// </summary>
internal static class TestHome
{
    /// <summary>The temporary <c>AZMUD_HOME</c> of this test run.</summary>
    public static string Path { get; private set; } = "";

#pragma warning disable CA2255 // a test assembly: the initializer must run before any test touches AppPaths
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"azmud-app-tests-home-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
        Environment.SetEnvironmentVariable(AzMud.App.Services.AppPaths.HomeVariable, Path);
        // The data-directory choice and the "is this a fresh install?" check both use the user profile, outside
        // AZMUD_HOME. Keep tests away from the real user's data and saved choice (Program.Main normally isolates it).
        var profile = System.IO.Path.Combine(Path, "profile");
        Directory.CreateDirectory(profile);
        AzMud.App.Services.DataLocation.UserProfileOverride = profile;
        AzMud.App.Services.DataLocation.LocationFileOverride =
            System.IO.Path.Combine(Path, AzMud.App.Services.DataLocation.LocationFileName);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Path, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        };
    }
}
