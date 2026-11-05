using System.Text;
using Microsoft.Data.Sqlite;

namespace AzMud.Import.Package;

/// <summary>SQLite file header detection and connection helpers.</summary>
internal static class SqliteFiles
{
    public const string Sqlite3Magic = "SQLite format 3\0";
    public const string Sqlite2Prefix = "** This file contains an SQLite 2";

    public enum Kind { NotSqlite, Sqlite3, Sqlite2 }

    public static Kind Detect(string path, out string header)
    {
        header = "";
        var buf = new byte[48];
        int n;
        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            n = fs.Read(buf, 0, buf.Length);
        var text = Encoding.Latin1.GetString(buf, 0, n);
        if (text.StartsWith(Sqlite3Magic, StringComparison.Ordinal))
        {
            header = "SQLite format 3";
            return Kind.Sqlite3;
        }
        if (text.StartsWith(Sqlite2Prefix, StringComparison.Ordinal))
        {
            header = text.Split('\0')[0].Trim();
            return Kind.Sqlite2;
        }
        return Kind.NotSqlite;
    }

    public static SqliteConnection OpenReadOnly(string path)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false,
        }.ToString();
        var c = new SqliteConnection(cs);
        c.Open();
        return c;
    }

    public static SqliteConnection OpenCreate(string path)
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false,
        }.ToString();
        var c = new SqliteConnection(cs);
        c.Open();
        return c;
    }

    public static bool TableExists(SqliteConnection c, string table)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$n COLLATE NOCASE";
        cmd.Parameters.AddWithValue("$n", table);
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }

    /// <summary>Reads all rows of a table as dictionaries keyed by lower-case column name.</summary>
    public static List<Dictionary<string, object?>> ReadAll(SqliteConnection c, string table, string? orderBy = null)
    {
        var list = new List<Dictionary<string, object?>>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT * FROM [{table}]" + (orderBy is null ? "" : " ORDER BY " + orderBy);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < r.FieldCount; i++) d[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            list.Add(d);
        }
        return list;
    }
}
