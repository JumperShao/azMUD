using System.Text.RegularExpressions;
using AzMud.ZScript.Commands;
using AzMud.ZScript.Functions;

namespace AzMud.ZScript.Tests;

/// <summary>
/// A guard for the test suites: every zScript command and function the engine knows (its own tables, cMUD's and azMUD's
/// extensions) must be exercised by name in at least one test, so a new command cannot arrive untested. A command
/// counts when a test's source names it in full (<c>#WALK</c>, any case), a function when it is called
/// (<c>%roomtype(</c>) or named as a value (<c>%walkroom</c>). This file and the coverage document's test, which list
/// the names, do not count.
/// </summary>
public sealed partial class EveryCommandAndFunctionIsTestedTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AzMud.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found");
    }

    /// <summary>The source of every test (all test projects), lower case.</summary>
    private static readonly Lazy<string> TestSources = new(() =>
    {
        var root = Path.Combine(RepoRoot(), "tests");
        var skip = new[] { nameof(EveryCommandAndFunctionIsTestedTests) + ".cs", nameof(CoverageDocumentTests) + ".cs" };
        return string.Join('\n', Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !skip.Contains(Path.GetFileName(f)))
            .Select(File.ReadAllText)).ToLowerInvariant();
    });

    [Fact]
    public void Every_command_is_exercised_by_a_test()
    {
        var sources = TestSources.Value;
        var missing = CommandTable.All
            .Where(c => !Regex.IsMatch(sources, Regex.Escape("#" + c.Name.ToLowerInvariant()) + "(?![a-z0-9])"))
            .Select(c => "#" + c.Name).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, $"{missing.Count} commands have no test that names them: {string.Join(" ", missing)}");
    }

    [Fact]
    public void Every_function_is_exercised_by_a_test()
    {
        var sources = TestSources.Value;
        var missing = FunctionTable.All
            .Where(f => !Regex.IsMatch(sources, Regex.Escape("%" + f.Name.ToLowerInvariant()) + "(?![a-z0-9_])"))
            .Select(f => "%" + f.Name).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, $"{missing.Count} functions have no test that names them: {string.Join(" ", missing)}");
    }
}
