using System.Text;
using AzMud.Import.Cmud;
using Microsoft.Data.Sqlite;

namespace AzMud.Import.Tests.Support;

/// <summary>Locates the local-only reference samples (testData/, a static snapshot of references/, is git-ignored and never committed).</summary>
internal static class Samples
{
    public static string? RepoRoot { get; } = FindRepoRoot();

    private static string? FindRepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "AzMud.slnx"))) d = d.Parent;
        return d?.FullName;
    }

    /// <summary>
    /// The nearest <c>testData</c> folder above the test binaries: the repository's own, or, in a git worktree that has
    /// none (worktrees live under the main checkout), the main checkout's.
    /// </summary>
    public static string? References { get; } = FindReferences();

    private static string? FindReferences()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "testData");
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static string? Dir(params string[] parts)
    {
        if (References is null) return null;
        var p = Path.Combine([References, .. parts]);
        return Directory.Exists(p) ? p : null;
    }

    public static string? PackagesDir => Dir("Packages");
    public static string? AardwolfDir => Dir("aardwolf");
    public static string? ForumXmlDir => Dir("extracted", "forum-xml");

    /// <summary>The user's 2021 cMUD data folder (<c>testData/new-cmud/CMUD</c>): session files, packages, the map.</summary>
    public static string? CmudFolder => Dir("new-cmud", "CMUD");

    /// <summary>The 2021 Aardwolf session directory inside <see cref="CmudFolder"/>.</summary>
    public static string? Aardwolf2021Dir => Dir("new-cmud", "CMUD", "Aardwolf");

    /// <summary>The 2021 shared packages (<c>CMUD/Packages</c>).</summary>
    public static string? Packages2021Dir => Dir("new-cmud", "CMUD", "Packages");

    /// <summary>All SQLite 3 sample packages (legacy SQLite 2 files excluded).</summary>
    public static IEnumerable<string> Sqlite3Packages()
    {
        foreach (var dir in new[] { PackagesDir, AardwolfDir, Packages2021Dir, Aardwolf2021Dir })
        {
            if (dir is null) continue;
            foreach (var f in Directory.GetFiles(dir, "*.pkg").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                if (Header(f).StartsWith("SQLite format 3", StringComparison.Ordinal)) yield return f;
        }
    }

    public static IEnumerable<string> LegacyFiles()
    {
        foreach (var dir in new[] { PackagesDir, AardwolfDir })
        {
            if (dir is null) continue;
            foreach (var f in Directory.GetFiles(dir).Where(f => f.EndsWith(".pkg") || f.EndsWith(".db")).OrderBy(f => f))
                if (Header(f).StartsWith("** This file contains an SQLite 2", StringComparison.Ordinal)) yield return f;
        }
    }

    public static string Header(string path)
    {
        var buf = new byte[48];
        using var fs = File.OpenRead(path);
        var n = fs.Read(buf, 0, buf.Length);
        return Encoding.Latin1.GetString(buf, 0, n);
    }

    public static string RelativeName(string path) => RepoRoot is null ? path : Path.GetRelativePath(RepoRoot, path);

    public static Dictionary<int, int> CountByKind(string pkg)
    {
        using var c = new SqliteConnection($"Data Source={pkg};Mode=ReadOnly;Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT kind, COUNT(*) FROM settings GROUP BY kind";
        var d = new Dictionary<int, int>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) d[r.GetInt32(0)] = r.GetInt32(1);
        return d;
    }

    /// <summary>All settings rows of a package keyed by id (as read by the importer's own row reader).</summary>
    public static Dictionary<long, CmudRow> Rows(string pkg)
    {
        using var c = new SqliteConnection($"Data Source={pkg};Mode=ReadOnly;Pooling=False");
        c.Open();
        return Package.CmudPackageReader.ReadTables(c).Settings.ToDictionary(r => r.Id);
    }
}

/// <summary>A [Fact] that is skipped when a reference directory is missing.</summary>
public sealed class SamplesFactAttribute : FactAttribute
{
    public SamplesFactAttribute(string relativeDir)
    {
        if (Samples.Dir(relativeDir.Split('/')) is null) Skip = $"testData/{relativeDir} not present (local-only samples).";
    }
}
