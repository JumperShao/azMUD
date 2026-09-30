using System.Runtime.CompilerServices;

namespace AMud.App.Tests.Support;

/// <summary>
/// Points <c>AMUD_HOME</c> at a temporary folder before any test runs, so nothing in this test assembly can read or
/// write the real <c>~/.aMUD</c> (code paths that fall back to <see cref="AMud.App.Services.AppPaths.Home"/>, such as a
/// demo session's folder). The legacy-data migration is skipped whenever <c>AMUD_HOME</c> is set.
/// </summary>
internal static class TestHome
{
    /// <summary>The temporary <c>AMUD_HOME</c> of this test run.</summary>
    public static string Path { get; private set; } = "";

#pragma warning disable CA2255 // a test assembly: the initializer must run before any test touches AppPaths
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Initialize()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"amud-app-tests-home-{Environment.ProcessId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path);
        Environment.SetEnvironmentVariable(AMud.App.Services.AppPaths.HomeVariable, Path);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Path, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        };
    }
}
