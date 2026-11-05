using System.Globalization;
using AzMud.Mapper.Model;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace AzMud.Mapper.Storage;

/// <summary>
/// Reads and writes cMUD 3 map databases (<c>*.dbm</c>, SQLite 3). Columns are addressed by name (their order differs
/// between cMUD builds); unknown columns round-trip through <see cref="MapRecord.ExtraColumns"/>; saves are incremental
/// (only added/changed/removed rows are written) inside one transaction; <c>VersTbl</c> id counters are kept in step.
/// </summary>
public static class CmudMapStore
{
    /// <summary>Loads a map file.</summary>
    public static MapDatabase Load(string path)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full)) throw new FileNotFoundException("Map file not found.", full);
        var db = new MapDatabase { FilePath = full };
        using var conn = Open(full, SqliteOpenMode.ReadOnly);
        var tables = ExistingTables(conn);
        db.SuspendIndexing();
        // Repeated texts (room names, stamps, scripts) share one string for as long as the map is open.
        var strings = new StringPool();
        LoadTable(conn, db, CmudSchema.Rooms, tables, strings);
        LoadTable(conn, db, CmudSchema.Exits, tables, strings);
        LoadTable(conn, db, CmudSchema.Zones, tables, strings);
        LoadTable(conn, db, CmudSchema.RoomKinds, tables, strings);
        LoadTable(conn, db, CmudSchema.ExitKinds, tables, strings);
        LoadTable(conn, db, CmudSchema.Labels, tables, strings);
        LoadTable(conn, db, CmudSchema.Metas, tables, strings);
        LoadTable(conn, db, CmudSchema.Notes, tables, strings);
        LoadTable(conn, db, CmudSchema.Portals, tables, strings);
        LoadTable(conn, db, CmudSchema.Styles, tables, strings);
        LoadTable(conn, db, CmudSchema.Icons, tables, strings);
        LoadTable(conn, db, CmudSchema.Favorites, tables, strings);
        LoadTable(conn, db, CmudSchema.Directions, tables, strings);
        LoadVersion(conn, db, tables);
        db.RebuildIndexes();
        return db;
    }

    /// <summary>Creates an empty map file with the full cMUD 3.34 schema and seed rows, and returns the loaded map.</summary>
    public static MapDatabase CreateFile(string path)
    {
        var db = MapDatabase.CreateNew();
        SaveAs(db, path);
        return db;
    }

    /// <summary>Writes pending changes of <paramref name="db"/> to <paramref name="path"/>.</summary>
    public static void Save(MapDatabase db, string path)
    {
        var full = Path.GetFullPath(path);
        if (db.IsNewFile || !File.Exists(full))
        {
            SaveAs(db, full);
            return;
        }
        WriteChanges(db, full);
    }

    /// <summary>Saves the map under a new name (see <see cref="MapDatabase.SaveAs"/>).</summary>
    public static void SaveAs(MapDatabase db, string path)
    {
        var full = Path.GetFullPath(path);
        var source = db.FilePath;
        if (!db.IsNewFile && source is not null && File.Exists(source))
        {
            if (!string.Equals(Path.GetFullPath(source), full, StringComparison.Ordinal))
                File.Copy(source, full, overwrite: true);
            WriteChanges(db, full);
        }
        else
        {
            if (File.Exists(full)) File.Delete(full);
            CreateSchema(full);
            MarkAllNew(db);
            WriteChanges(db, full);
        }
        db.FilePath = full;
        db.IsNewFile = false;
    }

    // ------------------------------------------------------------------ connections

    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var cs = new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString();
        var conn = new SqliteConnection(cs);
        conn.Open();
        return conn;
    }

    private static HashSet<string> ExistingTables(SqliteConnection conn)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table'";
        using var r = cmd.ExecuteReader();
        while (r.Read()) set.Add(r.GetString(0));
        return set;
    }

    private static HashSet<string> TableColumns(SqliteConnection conn, string table, SqliteTransaction? tx = null)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = $"PRAGMA table_info([{table}])";
        using var r = cmd.ExecuteReader();
        while (r.Read()) set.Add(r.GetString(1));
        return set;
    }

    private static void CreateSchema(string path)
    {
        using var conn = Open(path, SqliteOpenMode.ReadWriteCreate);
        Exec(conn, null, "PRAGMA page_size=4096");
        using var tx = conn.BeginTransaction();
        foreach (var ddl in CmudSchema.TableDdl.Values) Exec(conn, tx, ddl);
        foreach (var ddl in CmudSchema.IndexDdl) Exec(conn, tx, ddl);
        tx.Commit();
    }

    private static void Exec(SqliteConnection conn, SqliteTransaction? tx, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    // ------------------------------------------------------------------ loading

    private static void LoadTable<T>(SqliteConnection conn, MapDatabase db, TableSchema<T> schema, HashSet<string> tables, StringPool strings)
        where T : MapRecord
    {
        if (!tables.Contains(schema.Table)) return;
        var table = schema.TableOf(db);
        using var stmt = Prepare(conn, $"SELECT * FROM [{schema.Table}]");
        var count = raw.sqlite3_column_count(stmt);
        var columns = new Column<T>?[count];
        var names = new string[count];
        var hasKey = false;
        for (var i = 0; i < count; i++)
        {
            names[i] = raw.sqlite3_column_name(stmt, i).utf8_to_string();
            columns[i] = schema.Find(names[i]);
            if (names[i].Equals(schema.Key, StringComparison.OrdinalIgnoreCase)) hasKey = true;
        }
        if (!hasKey) return;
        var conventions = db.Conventions;
        var row = new RawRow(stmt, strings);
        int rc;
        while ((rc = raw.sqlite3_step(stmt)) == raw.SQLITE_ROW)
        {
            var record = schema.Factory();
            for (var i = 0; i < count; i++)
            {
                var col = columns[i];
                if (col is not null) col.Read(record, row, i, raw.sqlite3_column_type(stmt, i), schema.Table, conventions);
                else record.LoadExtraColumn(names[i], row.Value(i));
            }
            table.Load(record);
        }
        if (rc != raw.SQLITE_DONE) throw new SqliteException($"Reading {schema.Table} failed: {raw.sqlite3_errmsg(conn.Handle).utf8_to_string()}", rc);
    }

    private static sqlite3_stmt Prepare(SqliteConnection conn, string sql)
    {
        var rc = raw.sqlite3_prepare_v2(conn.Handle, sql, out var stmt);
        if (rc != raw.SQLITE_OK) throw new SqliteException($"Preparing '{sql}' failed: {raw.sqlite3_errmsg(conn.Handle).utf8_to_string()}", rc);
        return stmt;
    }

    private static void LoadVersion(SqliteConnection conn, MapDatabase db, HashSet<string> tables)
    {
        if (!tables.Contains("VersTbl")) return;
        using var stmt = Prepare(conn, "SELECT * FROM VersTbl ORDER BY VersId LIMIT 1");
        if (raw.sqlite3_step(stmt) != raw.SQLITE_ROW) return;
        var row = new RawRow(stmt);
        for (var i = 0; i < raw.sqlite3_column_count(stmt); i++)
        {
            var name = raw.sqlite3_column_name(stmt, i).utf8_to_string();
            var value = row.Int(i, 1);
            if (name.Equals("VersId", StringComparison.OrdinalIgnoreCase)) db.Version.Id = value;
            else if (name.Equals("VersNum", StringComparison.OrdinalIgnoreCase)) db.Version.SchemaVersion = value;
            else db.Version.LoadCounter(name, value);
        }
        db.VersionTable.AcceptChanges();
    }

    // ------------------------------------------------------------------ saving

    private static void MarkAllNew(MapDatabase db)
    {
        db.Rooms.MarkAllNew();
        db.Exits.MarkAllNew();
        db.Zones.MarkAllNew();
        db.RoomKinds.MarkAllNew();
        db.ExitKinds.MarkAllNew();
        db.Labels.MarkAllNew();
        db.Metas.MarkAllNew();
        db.Notes.MarkAllNew();
        db.Portals.MarkAllNew();
        db.Styles.MarkAllNew();
        db.Icons.MarkAllNew();
        db.Favorites.MarkAllNew();
        db.DirectionRows.MarkAllNew();
        db.VersionTable.MarkAllNew();
    }

    private static void WriteChanges(MapDatabase db, string path)
    {
        using var conn = Open(path, SqliteOpenMode.ReadWrite);
        using var batch = db.BeginBatch();
        // Keep cMUD's cached zone bounds in step with moved/added rooms.
        var zones = db.Rooms.DirtyIds.Select(id => db.Rooms.Get(id)?.ZoneId ?? -1)
            .Concat(db.Labels.DirtyIds.Select(id => db.Labels.Get(id)?.ZoneId ?? -1)).Distinct().ToList();
        foreach (var zoneId in zones)
            if (db.Zones.Get(zoneId) is { } zone) db.RecomputeZoneBounds(zone);
        using (var tx = conn.BeginTransaction())
        {
            var existing = ExistingTables(conn);
            foreach (var (name, ddl) in CmudSchema.TableDdl)
                if (!existing.Contains(name)) Exec(conn, tx, ddl);

            var now = MapDatabase.Timestamp();
            WriteTable(conn, tx, db, CmudSchema.Rooms, now);
            WriteTable(conn, tx, db, CmudSchema.Exits, now);
            WriteTable(conn, tx, db, CmudSchema.Zones, now);
            WriteTable(conn, tx, db, CmudSchema.RoomKinds, now);
            WriteTable(conn, tx, db, CmudSchema.ExitKinds, now);
            WriteTable(conn, tx, db, CmudSchema.Labels, now);
            WriteTable(conn, tx, db, CmudSchema.Metas, now);
            WriteTable(conn, tx, db, CmudSchema.Notes, now);
            WriteTable(conn, tx, db, CmudSchema.Portals, now);
            WriteTable(conn, tx, db, CmudSchema.Styles, now);
            WriteTable(conn, tx, db, CmudSchema.Icons, now);
            WriteTable(conn, tx, db, CmudSchema.Favorites, now);
            WriteTable(conn, tx, db, CmudSchema.Directions, now);
            WriteVersion(conn, tx, db);
            tx.Commit();
        }
        db.Rooms.AcceptChanges();
        db.Exits.AcceptChanges();
        db.Zones.AcceptChanges();
        db.RoomKinds.AcceptChanges();
        db.ExitKinds.AcceptChanges();
        db.Labels.AcceptChanges();
        db.Metas.AcceptChanges();
        db.Notes.AcceptChanges();
        db.Portals.AcceptChanges();
        db.Styles.AcceptChanges();
        db.Icons.AcceptChanges();
        db.Favorites.AcceptChanges();
        db.DirectionRows.AcceptChanges();
        db.VersionTable.AcceptChanges();
    }

    private static void WriteTable<T>(SqliteConnection conn, SqliteTransaction tx, MapDatabase db, TableSchema<T> schema, string now)
        where T : MapRecord
    {
        var table = schema.TableOf(db);
        if (!table.HasChanges) return;
        var fileColumns = TableColumns(conn, schema.Table, tx);

        if (table.RemovedIds.Count > 0)
        {
            using var del = conn.CreateCommand();
            del.Transaction = tx;
            del.CommandText = $"DELETE FROM [{schema.Table}] WHERE [{schema.Key}] = @id";
            var p = del.Parameters.Add("@id", SqliteType.Integer);
            foreach (var id in table.RemovedIds)
            {
                p.Value = id;
                del.ExecuteNonQuery();
            }
        }

        var known = schema.Columns.Where(c => fileColumns.Contains(c.Name)).ToArray();
        var touchable = schema.Touch is not null && fileColumns.Contains("Modified");
        var cache = new Dictionary<string, (SqliteCommand Insert, SqliteCommand Update, string[] Extras)>();
        try
        {
            foreach (var id in table.DirtyIds.ToArray())
            {
                var record = table.Get(id);
                if (record is null) continue;
                if (touchable) schema.Touch!(record, now);

                var extras = record.ExtraColumns.Keys.Where(fileColumns.Contains).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToArray();
                var signature = string.Join("\u0001", extras);
                if (!cache.TryGetValue(signature, out var cmds))
                {
                    cmds = BuildCommands(conn, tx, schema, known, extras);
                    cache[signature] = cmds;
                }

                var isNew = table.IsNew(id);
                if (!isNew)
                {
                    Bind(cmds.Update, schema, known, extras, record, db.Conventions);
                    if (cmds.Update.ExecuteNonQuery() > 0) continue;
                }
                Bind(cmds.Insert, schema, known, extras, record, db.Conventions);
                cmds.Insert.ExecuteNonQuery();
            }
        }
        finally
        {
            foreach (var c in cache.Values)
            {
                c.Insert.Dispose();
                c.Update.Dispose();
            }
        }
    }

    private static (SqliteCommand Insert, SqliteCommand Update, string[] Extras) BuildCommands<T>(
        SqliteConnection conn, SqliteTransaction tx, TableSchema<T> schema, Column<T>[] known, string[] extras) where T : MapRecord
    {
        var names = new List<string>();
        var exprs = new List<string>();
        for (var i = 0; i < known.Length; i++)
        {
            names.Add(known[i].Name);
            exprs.Add(known[i].ParameterExpression("@c" + i));
        }
        for (var i = 0; i < extras.Length; i++)
        {
            names.Add(extras[i]);
            exprs.Add($"CASE @x{i}_t WHEN 1 THEN CAST(@x{i} AS TEXT) ELSE @x{i} END");
        }

        var insert = conn.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = $"INSERT INTO [{schema.Table}] ({string.Join(",", names.Select(n => "[" + n + "]"))}) VALUES ({string.Join(",", exprs)})";

        var update = conn.CreateCommand();
        update.Transaction = tx;
        var sets = names.Select((n, i) => (n, e: exprs[i]))
            .Where(p => !p.n.Equals(schema.Key, StringComparison.OrdinalIgnoreCase))
            .Select(p => $"[{p.n}]={p.e}");
        update.CommandText = $"UPDATE [{schema.Table}] SET {string.Join(",", sets)} WHERE [{schema.Key}]=@key";

        foreach (var cmd in new[] { insert, update })
        {
            for (var i = 0; i < known.Length; i++)
            {
                cmd.Parameters.Add(new SqliteParameter("@c" + i, null));
                if (known[i] is BlobColumn<T>) cmd.Parameters.Add(new SqliteParameter("@c" + i + "_t", null));
            }
            for (var i = 0; i < extras.Length; i++)
            {
                cmd.Parameters.Add(new SqliteParameter("@x" + i, null));
                cmd.Parameters.Add(new SqliteParameter("@x" + i + "_t", null));
            }
        }
        update.Parameters.Add(new SqliteParameter("@key", null));
        return (insert, update, extras);
    }

    private static void Bind<T>(SqliteCommand cmd, TableSchema<T> schema, Column<T>[] known, string[] extras, T record,
        StorageConventions conventions) where T : MapRecord
    {
        for (var i = 0; i < known.Length; i++)
        {
            var col = known[i];
            cmd.Parameters["@c" + i].Value = col.Write(record, schema.Table, conventions);
            if (col is BlobColumn<T> blob) cmd.Parameters["@c" + i + "_t"].Value = blob.IsText(record) ? 1L : 0L;
        }
        for (var i = 0; i < extras.Length; i++)
        {
            var value = record.ExtraColumns[extras[i]];
            object bound;
            long isText;
            switch (value)
            {
                case null:
                    bound = DBNull.Value;
                    isText = 0;
                    break;
                case string s:
                    bound = MapText.Encode(s, conventions.TextEncoding);
                    isText = 1;
                    break;
                case bool b:
                    bound = b ? 1L : 0L;
                    isText = 0;
                    break;
                case int n:
                    bound = (long)n;
                    isText = 0;
                    break;
                default:
                    bound = value;
                    isText = 0;
                    break;
            }
            cmd.Parameters["@x" + i].Value = bound;
            cmd.Parameters["@x" + i + "_t"].Value = isText;
        }
        if (cmd.Parameters.Contains("@key")) cmd.Parameters["@key"].Value = (long)record.Id;
    }

    private static void WriteVersion(SqliteConnection conn, SqliteTransaction tx, MapDatabase db)
    {
        if (!db.VersionTable.HasChanges) return;
        var fileColumns = TableColumns(conn, "VersTbl", tx);
        var v = db.Version;
        var counters = CmudSchema.VersionCounterColumns.Concat(v.CounterNames)
            .Distinct(StringComparer.OrdinalIgnoreCase).Where(fileColumns.Contains).ToArray();
        var names = new List<string> { "VersNum" };
        names.AddRange(counters);

        using var update = conn.CreateCommand();
        update.Transaction = tx;
        update.CommandText = $"UPDATE VersTbl SET {string.Join(",", names.Select((n, i) => $"[{n}]=@p{i}"))} WHERE VersId=@id";
        for (var i = 0; i < names.Count; i++)
            update.Parameters.AddWithValue("@p" + i, (long)(i == 0 ? v.SchemaVersion : v.GetCounter(names[i])));
        update.Parameters.AddWithValue("@id", (long)v.Id);
        if (update.ExecuteNonQuery() > 0) return;

        using var insert = conn.CreateCommand();
        insert.Transaction = tx;
        insert.CommandText = $"INSERT INTO VersTbl ([VersId],{string.Join(",", names.Select(n => "[" + n + "]"))}) VALUES (@id,{string.Join(",", names.Select((_, i) => "@p" + i))})";
        foreach (SqliteParameter p in update.Parameters) insert.Parameters.AddWithValue(p.ParameterName, p.Value);
        insert.ExecuteNonQuery();
    }

    // ------------------------------------------------------------------ queries

    /// <summary>
    /// Runs a cMUD <c>%mapquery</c> WHERE clause against the room table of a map file and returns matching room keys.
    /// </summary>
    public static IReadOnlyList<int> QueryRoomKeys(string path, string whereClause)
    {
        using var conn = Open(Path.GetFullPath(path), SqliteOpenMode.ReadOnly);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT ObjId FROM ObjectTbl WHERE ({whereClause}) AND (Deleted IS NULL OR Deleted NOT IN ('Y','y','1','True',1)) ORDER BY ObjId";
        var list = new List<int>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(Convert.ToInt32(r.GetValue(0), CultureInfo.InvariantCulture));
        return list;
    }
}
