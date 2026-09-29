using System.Text;
using AMud.Import.Cmud;
using Microsoft.Data.Sqlite;

namespace AMud.Import.Tests.Support;

/// <summary>Locates the local-only reference samples (references/ is git-ignored and never copied into tests).</summary>
internal static class Samples
{
    public static string? RepoRoot { get; } = FindRepoRoot();

    private static string? FindRepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "AMud.slnx"))) d = d.Parent;
        return d?.FullName;
    }

    public static string? References => RepoRoot is null ? null : Path.Combine(RepoRoot, "references");

    public static string? Dir(params string[] parts)
    {
        if (References is null) return null;
        var p = Path.Combine([References, .. parts]);
        return Directory.Exists(p) ? p : null;
    }

    public static string? PackagesDir => Dir("Packages");
    public static string? AardwolfDir => Dir("aardwolf");
    public static string? ForumXmlDir => Dir("extracted", "forum-xml");

    /// <summary>All SQLite 3 sample packages (legacy SQLite 2 files excluded).</summary>
    public static IEnumerable<string> Sqlite3Packages()
    {
        foreach (var dir in new[] { PackagesDir, AardwolfDir })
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
        if (Samples.Dir(relativeDir.Split('/')) is null) Skip = $"references/{relativeDir} not present (local-only samples).";
    }
}
