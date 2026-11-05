using Microsoft.Data.Sqlite;

namespace AzMud.Mapper.Tests;

/// <summary>
/// Builds small synthetic cMUD map files with raw SQL, independently of the mapper's own writer. The DDL is the
/// 2009 (cMUD 3.1x) variant with a different column order in ObjectTbl and an extra unknown column, to prove that
/// columns are addressed by name and unknown columns survive.
/// </summary>
internal static class TestMaps
{
    public static string TempPath(string name = "map") =>
        Path.Combine(Path.GetTempPath(), "azmud-mapper-tests", $"{name}-{Guid.NewGuid():N}.dbm");

    public static SqliteConnection Open(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        c.Open();
        // A throwaway test map: no flush to disk per statement. The builders insert row by row, each its own commit, and
        // a flush costs ~0.1 s on CI's Windows machines (the map tests took 12 minutes there instead of 40 s).
        Exec(c, "PRAGMA synchronous=OFF");
        Exec(c, "PRAGMA journal_mode=MEMORY");
        return c;
    }

    public static void Exec(SqliteConnection c, string sql, params (string, object?)[] args)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public static object? Scalar(string path, string sql)
    {
        using var c = Open(path);
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    /// <summary>Creates the schema. ObjectTbl has its columns shuffled and an extra <c>Terrain</c> column.</summary>
    public static void CreateSchema(SqliteConnection c)
    {
        string[] ddl =
        [
            "CREATE TABLE DirTbl ([DirId] INTEGER PRIMARY KEY,[DirName] VARCHAR(80),[DirRef] INTEGER DEFAULT 0,[RevId] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[Dz] INTEGER DEFAULT 0)",
            "CREATE TABLE DrawTbl ([DrawId] INTEGER PRIMARY KEY,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[Name] VARCHAR(255),[Hint] VARCHAR(255),[MetaID] INTEGER DEFAULT -1,[StyleID] INTEGER DEFAULT 0,[ZoneID] INTEGER DEFAULT -1,[Flags] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
            "CREATE TABLE ExitKindTbl ([ExitKindId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[Desc] VARCHAR(255),[Script] TEXT,[Style] INTEGER DEFAULT 0,[Color] INTEGER DEFAULT 536870911,[InnerWidth] INTEGER DEFAULT 0,[InnerColor] INTEGER DEFAULT 536870911,[FillColor] INTEGER DEFAULT 536870911,[DoorColor] INTEGER DEFAULT 536870911,[Flags] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[MetaID] INTEGER DEFAULT -1,[IconID] INTEGER DEFAULT -1,[UserID] INTEGER DEFAULT 0,[ParentID] INTEGER DEFAULT -1,[DrawDef] BOOLEAN DEFAULT TRUE,[Modified] TIMESTAMP)",
            "CREATE TABLE ExitTbl ([ExitId] INTEGER PRIMARY KEY,[ExitIdTo] INTEGER DEFAULT -1,[FromID] INTEGER DEFAULT -1,[ToID] INTEGER DEFAULT -1,[ExitKindID] INTEGER DEFAULT 0,[Name] VARCHAR(80),[Param] VARCHAR(80),[Label] VARCHAR(80),[X0] INTEGER DEFAULT 0,[Y0] INTEGER DEFAULT 0,[Z0] INTEGER DEFAULT 0,[X1] INTEGER DEFAULT 0,[Y1] INTEGER DEFAULT 0,[Z1] INTEGER DEFAULT 0,[Distance] INTEGER DEFAULT 0,[Script] TEXT,[Color] INTEGER DEFAULT 536870911,[MetaID] INTEGER DEFAULT -1,[DrawRev] BOOLEAN DEFAULT FALSE,[DirType] INTEGER DEFAULT 0,[DirToType] INTEGER DEFAULT 0,[Tested] BOOLEAN DEFAULT TRUE,[Flags] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
            "CREATE TABLE FavTbl ([FavId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[KindID] INTEGER DEFAULT -1,[ParentID] INTEGER DEFAULT -1,[ObjID] INTEGER DEFAULT -1)",
            "CREATE TABLE IconTbl ([IconId] INTEGER PRIMARY KEY,[Bitmap] BLOB,[Filename] VARCHAR(255),[UID1] INTEGER DEFAULT 0,[UID2] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
            "CREATE TABLE KindTbl ([KindId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[Desc] VARCHAR(255),[IconID] INTEGER DEFAULT -1,[Color] INTEGER DEFAULT 536870911,[MetaID] INTEGER DEFAULT -1,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[Ref] INTEGER DEFAULT 0,[Flags] INTEGER DEFAULT 0,[Script] TEXT,[UserID] INTEGER DEFAULT 0,[StyleID] INTEGER DEFAULT 0,[ParentID] INTEGER DEFAULT -1,[DrawDef] BOOLEAN DEFAULT TRUE,[Pen] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
            "CREATE TABLE MetaTbl ([MetaId] INTEGER PRIMARY KEY,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[Label] VARCHAR(255),[DrawData] BLOB,[HasData] BOOLEAN DEFAULT FALSE,[Ref] INTEGER DEFAULT 0,[UID1] INTEGER DEFAULT 0,[UID2] INTEGER DEFAULT 0,[IconID] INTEGER DEFAULT -1,[ZoneID] INTEGER DEFAULT -1,[Color] INTEGER DEFAULT 536870911,[Flags] INTEGER DEFAULT 0,[ParentID] INTEGER DEFAULT -1,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
            "CREATE TABLE NoteTbl ([NoteId] INTEGER PRIMARY KEY,[ObjID] INTEGER DEFAULT -1,[Note] TEXT,[Category] INTEGER DEFAULT 0,[Flags] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Deleted] BOOLEAN DEFAULT FALSE,[Modified] TIMESTAMP)",
            // Shuffled column order + an unknown column "Terrain".
            "CREATE TABLE ObjectTbl ([ZoneID] INTEGER DEFAULT 1,[Name] VARCHAR(255),[ObjId] INTEGER PRIMARY KEY,[IDName] VARCHAR(255),[Hint] VARCHAR(255),[Desc] TEXT,[KindID] INTEGER DEFAULT 0,[IconID] INTEGER DEFAULT -1,[RefNum] INTEGER DEFAULT 0,[fKey] INTEGER DEFAULT 0,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[ExitX] INTEGER DEFAULT 0,[ExitY] INTEGER DEFAULT 0,[ExitZ] INTEGER DEFAULT 0,[Cost] INTEGER DEFAULT 0,[Color] INTEGER DEFAULT 536870911,[MetaID] INTEGER DEFAULT -1,[StyleID] INTEGER DEFAULT 0,[LabelDir] INTEGER DEFAULT 11,[Enabled] BOOLEAN DEFAULT TRUE,[Script] TEXT,[Param] VARCHAR(80),[UserStr] VARCHAR(255),[UserInt] INTEGER DEFAULT 0,[Content] TEXT,[Flags] INTEGER DEFAULT 0,[Deleted] BOOLEAN DEFAULT FALSE,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP,[DateAdded] TIMESTAMP,[ServerID] INTEGER DEFAULT -1,[Terrain] VARCHAR(40))",
            "CREATE TABLE PortalTbl ([PortalId] INTEGER PRIMARY KEY,[ToID] INTEGER DEFAULT 0,[Cost] INTEGER DEFAULT 0,[ZoneID] INTEGER DEFAULT -1,[Name] VARCHAR(255),[Flags] INTEGER DEFAULT 0,[Enable] BOOLEAN DEFAULT TRUE,[Modified] TIMESTAMP)",
            "CREATE TABLE StyleTbl ([StyleId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[ParentID] INTEGER DEFAULT -1,[FontName] VARCHAR(80),[FontSize] INTEGER DEFAULT 10,[FontStyle] INTEGER DEFAULT 0,[Color] INTEGER DEFAULT 536870911,[Color2] INTEGER DEFAULT 536870911,[Flags] INTEGER DEFAULT 0,[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP)",
            "CREATE TABLE VersTbl ([VersId] INTEGER PRIMARY KEY,[VersNum] INTEGER DEFAULT 0,[IconID] INTEGER DEFAULT 1,[MetaID] INTEGER DEFAULT 1,[DrawID] INTEGER DEFAULT 1,[KindID] INTEGER DEFAULT 1,[FavID] INTEGER DEFAULT 1,[ZoneID] INTEGER DEFAULT 1,[ObjID] INTEGER DEFAULT 1,[ExitKindID] INTEGER DEFAULT 1,[NoteID] INTEGER DEFAULT 1,[StyleID] INTEGER DEFAULT 1,[ExitID] INTEGER DEFAULT 1,[PortalID] INTEGER DEFAULT 1,[DirID] INTEGER DEFAULT 1)",
            "CREATE TABLE ZoneTbl ([ZoneId] INTEGER PRIMARY KEY,[Name] VARCHAR(80),[ZoneFile] VARCHAR(80),[UserID] INTEGER DEFAULT 0,[Modified] TIMESTAMP,[Script] TEXT,[Desc] TEXT,[X] INTEGER DEFAULT 0,[Y] INTEGER DEFAULT 0,[Z] INTEGER DEFAULT 0,[Dx] INTEGER DEFAULT 0,[Dy] INTEGER DEFAULT 0,[MinX] INTEGER DEFAULT 0,[MinY] INTEGER DEFAULT 0,[MinZ] INTEGER DEFAULT 0,[MaxX] INTEGER DEFAULT 0,[MaxY] INTEGER DEFAULT 0,[MaxZ] INTEGER DEFAULT 0,[Background] VARCHAR(80),[XScale] INTEGER DEFAULT 0,[YScale] INTEGER DEFAULT 0,[XOffset] INTEGER DEFAULT 0,[YOffset] INTEGER DEFAULT 0,[Divisor] INTEGER DEFAULT 1,[Multiplier] INTEGER DEFAULT 1,[DefSize] INTEGER DEFAULT 0,[DefSizeY] INTEGER DEFAULT 0,[Res] INTEGER DEFAULT 0,[Color] INTEGER DEFAULT 536870911,[GridXInc] INTEGER DEFAULT 120,[GridYInc] INTEGER DEFAULT 120,[GridXOff] INTEGER DEFAULT 0,[GridYOff] INTEGER DEFAULT 0,[GridCol] INTEGER DEFAULT 0,[Flags] INTEGER DEFAULT 0,[Parent] INTEGER DEFAULT -1)",
            // A table the mapper does not know about: must survive saves untouched.
            "CREATE TABLE ExtraTbl ([Id] INTEGER PRIMARY KEY,[Data] TEXT)",
        ];
        foreach (var d in ddl) Exec(c, d);
        (int id, string name, int chr, int rev, int dx, int dy, int dz)[] dirs =
        [
            (1, "north", 'n', 5, 0, -200, 0), (2, "ne", 'j', 6, 200, -200, 0), (3, "east", 'e', 7, 200, 0, 0), (4, "se", 'l', 8, 200, 200, 0),
            (5, "south", 's', 1, 0, 200, 0), (6, "sw", 'k', 2, -200, 200, 0), (7, "west", 'w', 3, -200, 0, 0), (8, "nw", 'h', 4, -200, -200, 0),
            (9, "up", 'u', 10, 0, 0, 100), (10, "down", 'd', 9, 0, 0, -100),
        ];
        foreach (var d in dirs)
            Exec(c, "INSERT INTO DirTbl VALUES (@a,@b,@c,@d,@e,@f,@g)", ("@a", d.id), ("@b", d.name), ("@c", d.chr), ("@d", d.rev), ("@e", d.dx), ("@f", d.dy), ("@g", d.dz));
        Exec(c, "INSERT INTO ExitKindTbl (ExitKindId,Name,Script,Flags,FillColor,DrawDef) VALUES (0,'Normal Exit',NULL,0,536870911,'Y')");
        // %1 = the door's direction, %2 = its name (cMUD): this map's MUD opens doors by name.
        Exec(c, "INSERT INTO ExitKindTbl (ExitKindId,Name,Script,Flags,FillColor,DrawDef) VALUES (1,'Door','open %2',1,16777215,'Y')");
        Exec(c, "INSERT INTO ExitKindTbl (ExitKindId,Name,Script,Flags,FillColor,DrawDef) VALUES (2,'Locked Door','unlock %1;open %1',3,0,'Y')");
        Exec(c, "INSERT INTO KindTbl (KindId,Name,Color,DrawDef) VALUES (0,'Room',536870911,'Y')");
        Exec(c, "INSERT INTO StyleTbl (StyleId,Name,FontName,FontSize,Color) VALUES (0,'Default','MS Sans Serif',8,12632256)");
        Exec(c, "INSERT INTO ExtraTbl VALUES (1,'keep me')");
    }

    public static void Zone(SqliteConnection c, int id, string name) =>
        Exec(c, "INSERT INTO ZoneTbl (ZoneId,Name,DefSize,DefSizeY) VALUES (@i,@n,120,120)", ("@i", id), ("@n", name));

    public static void Room(SqliteConnection c, int id, string name, int zone, int x, int y, int z = 0, int? vnum = null,
        int cost = 0, string enabled = "Y", string? terrain = null, string desc = "", string shortName = "", int color = 536870911) =>
        Exec(c, "INSERT INTO ObjectTbl (ObjId,Name,IDName,Desc,ZoneID,X,Y,Z,RefNum,Cost,Enabled,Deleted,Terrain,Color,Modified) " +
                "VALUES (@i,@n,@s,@d,@zn,@x,@y,@z,@v,@c,@e,'N',@t,@col,'2009-01-01 10:00:00')",
            ("@i", id), ("@n", name), ("@s", shortName), ("@d", desc), ("@zn", zone), ("@x", x), ("@y", y), ("@z", z), ("@v", vnum ?? id),
            ("@c", cost), ("@e", enabled), ("@t", terrain), ("@col", color));

    public static void Exit(SqliteConnection c, int id, int from, int to, int dir, int dirTo, int reverseId = -1,
        string? name = null, int kind = 0, string? door = null, int distance = 0, string tested = "Y", int flags = 1, int metaId = -1) =>
        Exec(c, "INSERT INTO ExitTbl (ExitId,ExitIdTo,FromID,ToID,ExitKindID,Name,Param,Distance,DirType,DirToType,Tested,Flags,MetaID,DrawRev) " +
                "VALUES (@i,@r,@f,@t,@k,@n,@p,@dist,@d,@dt,@tst,@fl,@m,'N')",
            ("@i", id), ("@r", reverseId), ("@f", from), ("@t", to), ("@k", kind), ("@n", name), ("@p", door), ("@dist", distance),
            ("@d", dir), ("@dt", dirTo), ("@tst", tested), ("@fl", flags), ("@m", metaId));

    /// <summary>Two-way link as two paired rows.</summary>
    public static void Link(SqliteConnection c, int idA, int idB, int from, int to, int dir, int kind = 0, string? door = null)
    {
        var rev = dir switch { < 8 => (dir + 4) % 8, 8 => 9, 9 => 8, _ => 11 };
        Exit(c, idA, from, to, dir, rev, idB, kind: kind, door: door);
        Exit(c, idB, to, from, rev, dir, idA, kind: kind, door: door);
    }

    public static void Versions(SqliteConnection c, int objId, int exitId, int zoneId, int noteId = 1, int drawId = 1, int portalId = 1, int metaId = 1) =>
        Exec(c, "INSERT INTO VersTbl VALUES (1,42,1,@m,@dr,1,1,@z,@o,3,@n,1,@e,@p,11)",
            ("@m", metaId), ("@dr", drawId), ("@z", zoneId), ("@o", objId), ("@n", noteId), ("@e", exitId), ("@p", portalId));

    /// <summary>
    /// A 3x3 grid (zone 1) plus a second zone:
    /// <code>
    ///  1 - 2 - 3
    ///  |   |   |
    ///  4 - 5 - 6        10 (zone 2, reached from 6 via "enter portal", one-way)
    ///  |       |
    ///  7 - 8 - 9        room 5 has a door east (to 6); 8 is Do-Not-Enter
    /// </code>
    /// </summary>
    public static string Grid()
    {
        var path = TempPath("grid");
        using var c = Open(path);
        CreateSchema(c);
        Zone(c, 1, "Town");
        Zone(c, 2, "Tower");
        var id = 1;
        for (var row = 0; row < 3; row++)
            for (var col = 0; col < 3; col++, id++)
                Room(c, id, $"Room {id}", 1, col * 240, row * 240, vnum: 100 + id, terrain: id == 1 ? "city" : null,
                    cost: id == 8 ? int.MaxValue : 0, desc: $"Description of room {id}.\r\nSecond line.");
        Room(c, 10, "Tower Top", 2, 0, 0, vnum: 500);
        var e = 1;
        Link(c, e++, e++, 1, 2, 2);
        Link(c, e++, e++, 2, 3, 2);
        Link(c, e++, e++, 4, 5, 2);
        Link(c, e++, e++, 5, 6, 2, kind: 1, door: "gate");
        Link(c, e++, e++, 7, 8, 2);
        Link(c, e++, e++, 8, 9, 2);
        Link(c, e++, e++, 1, 4, 4);
        Link(c, e++, e++, 4, 7, 4);
        Link(c, e++, e++, 2, 5, 4);
        Link(c, e++, e++, 3, 6, 4);
        Link(c, e++, e++, 6, 9, 4);
        Exit(c, e++, 6, 10, 10, 11, name: "enter portal", flags: 3);
        Exit(c, e++, 3, 3, 0, 11, tested: "N"); // unexplored stub north of room 3
        Exec(c, "INSERT INTO NoteTbl (NoteId,ObjID,Note,Deleted) VALUES (1,5,'A shopkeeper'||char(13)||char(10)||'A cat','N')");
        Exec(c, "INSERT INTO DrawTbl (DrawId,X,Y,Z,Name,StyleID,ZoneID) VALUES (1,-120,-240,0,'Town Square',0,1)");
        Exec(c, "INSERT INTO MetaTbl (MetaId,DrawData,HasData) VALUES (1,CAST(X'25302530253025302530253025302530874A25302530C87725302530' AS TEXT),'Y')");
        Versions(c, 11, e, 3, noteId: 2, drawId: 2, metaId: 2);
        return path;
    }

    /// <summary>
    /// A large synthetic map (the size of a real MUD's: <paramref name="zones"/> × <paramref name="side"/>² rooms, 24,300
    /// by default) written with prepared statements in one transaction: zones 1.. of <paramref name="side"/> ×
    /// <paramref name="side"/> rooms on a 240-unit grid, linked east-west and north-south, every zone's east edge linked
    /// to the next zone's west edge (zone links), one room in seven labelled (short name "Lbl{key}", east), an up/down
    /// pair and a door per row, and the room names, descriptions and stamps repeating as in a real map (a few dozen
    /// distinct names). Room keys run zone by zone, row by row: key = (zone - 1) * side² + row * side + col + 1.
    /// </summary>
    public static string LargeWorld(int zones = 12, int side = 45)
    {
        var path = TempPath("large");
        using var c = Open(path);
        CreateSchema(c);
        using var tx = c.BeginTransaction();
        SqliteCommand Prepare(string sql, params string[] names)
        {
            var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            foreach (var n in names) cmd.Parameters.Add(new SqliteParameter(n, null));
            return cmd;
        }
        using var zoneCmd = Prepare("INSERT INTO ZoneTbl (ZoneId,Name,DefSize,DefSizeY) VALUES (@i,@n,120,120)", "@i", "@n");
        using var roomCmd = Prepare("INSERT INTO ObjectTbl (ObjId,Name,IDName,Desc,ZoneID,X,Y,Z,RefNum,LabelDir,Enabled,Deleted,Modified,DateAdded) " +
                                    "VALUES (@i,@n,@s,@d,@zn,@x,@y,0,@i,@l,'Y','N',@m,@m)", "@i", "@n", "@s", "@d", "@zn", "@x", "@y", "@l", "@m");
        using var exitCmd = Prepare("INSERT INTO ExitTbl (ExitId,ExitIdTo,FromID,ToID,ExitKindID,DirType,DirToType,Tested,Flags,DrawRev,Modified) " +
                                    "VALUES (@i,@r,@f,@t,@k,@d,@dt,'Y',@fl,'N','2009-01-01 10:00:00')", "@i", "@r", "@f", "@t", "@k", "@d", "@dt", "@fl");
        string[] names = ["A dirt road", "Forest path", "Deep forest", "A clearing", "Riverbank", "Town square", "Market street", "Dark alley"];
        var exitId = 1;
        void Run(SqliteCommand cmd, params object?[] values)
        {
            for (var i = 0; i < values.Length; i++) cmd.Parameters[i].Value = values[i] ?? DBNull.Value;
            cmd.ExecuteNonQuery();
        }
        void Pair(int from, int to, int dir, int rev, int kind = 0, int flags = 1)
        {
            Run(exitCmd, exitId, exitId + 1, from, to, kind, dir, rev, flags);
            Run(exitCmd, exitId + 1, exitId, to, from, kind, rev, dir, flags);
            exitId += 2;
        }
        int Key(int zone, int row, int col) => (zone - 1) * side * side + row * side + col + 1;
        for (var z = 1; z <= zones; z++)
        {
            Run(zoneCmd, z, $"Zone {z}");
            for (var row = 0; row < side; row++)
                for (var col = 0; col < side; col++)
                {
                    var key = Key(z, row, col);
                    var labelled = key % 7 == 0;
                    Run(roomCmd, key, names[(row + col + z) % names.Length], labelled ? $"Lbl{key}" : "",
                        $"You are somewhere in zone {z}.\r\nPaths lead in several directions.", z, col * 240, row * 240,
                        labelled ? 2 : 11, $"2009-01-0{1 + key % 5} 10:00:00");
                }
            for (var row = 0; row < side; row++)
                for (var col = 0; col < side; col++)
                {
                    // East (2) / west (6) along the row (a door in the middle of each row), south (4) / north (0) down the column.
                    if (col + 1 < side) Pair(Key(z, row, col), Key(z, row, col + 1), 2, 6, kind: col == side / 2 ? 1 : 0);
                    if (row + 1 < side) Pair(Key(z, row, col), Key(z, row + 1, col), 4, 0);
                }
            // Up (8) / down (9) from the first room of every row to the second room of the next (drawn as markers).
            for (var row = 0; row + 1 < side; row++) Pair(Key(z, row, 0), Key(z, row + 1, 1), 8, 9);
            // Zone links: the east edge of this zone to the west edge of the next.
            if (z < zones)
                for (var row = 0; row < side; row += 3) Pair(Key(z, row, side - 1), Key(z + 1, row, 0), 2, 6, flags: 3);
        }
        tx.Commit();
        Versions(c, zones * side * side + 1, exitId, zones + 1);
        return path;
    }

    /// <summary>
    /// cMUD's 2009 Aardwolf map as it was downloaded (28,882 rooms). Not AardMap.dbm at the top: that is a snapshot of the
    /// user's live copy, which their sessions have changed.
    /// </summary>
    public const string AardMap2009 = "aardwolf/AardMap.dbm";

    /// <summary>
    /// A temporary copy of a test data file (a cMUD map, its <c>.ini</c> beside it) if it exists locally, or null.
    /// <c>testData/</c> is a static, read-only snapshot of the user's <c>references/</c> (local only, never committed: the
    /// maps and packages are the user's and Aardwolf's), so the expected counts never move while the user plays; the
    /// files are still never opened in place.
    /// </summary>
    public static string? Reference(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "testData", fileName);
            if (File.Exists(candidate)) return CopyOfReference(candidate);
            dir = dir.Parent;
        }
        return null;
    }

    /// <summary>
    /// Copies <paramref name="source"/> (and its <c>.ini</c>, if any) into a fresh temporary folder, removed when the run
    /// ends. The copies are new, writable files (a File.Copy would keep testData's read-only mode).
    /// </summary>
    public static string CopyOfReference(string source)
    {
        var folder = Path.Combine(Path.GetTempPath(), "azmud-mapper-tests", "refs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, Path.GetFileName(source));
        File.WriteAllBytes(copy, File.ReadAllBytes(source));
        var ini = Path.ChangeExtension(source, ".ini");
        if (!string.Equals(ini, source, StringComparison.OrdinalIgnoreCase) && File.Exists(ini)) File.WriteAllBytes(Path.ChangeExtension(copy, ".ini"), File.ReadAllBytes(ini));
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        };
        return copy;
    }
}
