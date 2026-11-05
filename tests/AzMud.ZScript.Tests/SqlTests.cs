using Microsoft.Data.Sqlite;

namespace AzMud.ZScript.Tests;

/// <summary>SQL scripting (#SQLDB, #SQLCLOSE, %sqldb, %sql and the connection and query objects) on SQLite files.</summary>
public sealed class SqlTests : ScriptTestBase, IDisposable
{
    private readonly string _dir;

    public SqlTests() : this(Directory.CreateTempSubdirectory("azmud-sql-").FullName) { }

    private SqlTests(string dir) : base(new ZScriptOptions { DataDirectory = dir }) => _dir = dir;

    public void Dispose()
    {
        Run("#SQLCLOSE sessions;#SQLCLOSE muds");
        try
        {
            Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>Creates sessions.db with the chardb table used by the cMUD help examples.</summary>
    private void CreateSessions()
    {
        using var con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(_dir, "sessions.db"), Pooling = false }.ToString());
        con.Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE chardb (id INTEGER PRIMARY KEY, Title TEXT, Level INTEGER);
            INSERT INTO chardb (Title, Level) VALUES ('Zugg', 10), ('Bob', 20), ('Alice', 30);
            """;
        cmd.ExecuteNonQuery();
    }

    private List<string> Column(string sql, string file = "sessions.db")
    {
        using var con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(_dir, file), Pooling = false }.ToString());
        con.Open();
        using var cmd = con.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var result = new List<string>();
        while (r.Read()) result.Add(Convert.ToString(r.GetValue(0), System.Globalization.CultureInfo.InvariantCulture) ?? "");
        return result;
    }

    [Fact]
    public void HelpExample_LoopThroughAQuery()
    {
        CreateSessions();
        Run("""
            #SQLDB sessions.db
            row = %sql(sessions, "SELECT * FROM chardb")
            #WHILE (!@row.Eof()) {#SHOW @row.Item("Title");#CALL @row.Next}
            #SQLCLOSE sessions
            """);
        Assert.Equal(["Zugg", "Bob", "Alice"], Host.Shown);
        AssertNoErrors();
    }

    [Fact]
    public void HelpExample_LoopWithCount()
    {
        CreateSessions();
        Run("""
            #SQLDB sessions.db
            row = %sql(sessions, "SELECT * FROM chardb")
            #LOOP 2 {
              #SHOW "Title: " @row.Item("Title")
              #CALL @row.Next
            }
            """);
        Assert.Equal(["Title:  Zugg", "Title:  Bob"], Host.Shown);
        AssertNoErrors();
    }

    [Fact]
    public void QueryProperties()
    {
        CreateSessions();
        Run("#SQLDB sessions;row = %sql(sessions, \"SELECT Title, Level FROM chardb ORDER BY Level\")");
        Assert.Equal("3", EvalText("@row.RecordCount"));
        Assert.Equal("2", EvalText("@row.FieldCount"));
        Assert.Equal("1", EvalText("@row.Position"));
        Assert.Equal("1", EvalText("@row.Bof"));
        Assert.Equal("Zugg", EvalText("@row.Item(0)"));
        Assert.Equal("10", EvalText("@row.Item(1)"));
        Assert.Equal("{\"Title\":\"Zugg\",\"Level\":10}", EvalText("@row.Data"));
        Assert.Equal("Title=Zugg|Level=10", EvalText("@row.List"));
        Assert.Equal("Zugg", EvalText("@row.List.Title"));
        Run("#CALL @row.Last");
        Assert.Equal("Alice", EvalText("@row.Item(\"title\")"));
        Assert.Equal("1", EvalText("@row.Eof"));
        Run("#CALL @row.Prior");
        Assert.Equal("Bob", EvalText("@row.Item(Title)"));
        Run("#CALL @row.First;#CALL @row.Moveby(2)");
        Assert.Equal("Alice", EvalText("@row.Item(Title)"));
        Run("row.Position = 2");
        Assert.Equal("Bob", EvalText("@row.Item(Title)"));
        Assert.Equal("SELECT Title, Level FROM chardb ORDER BY Level", EvalText("@row.Text"));
        Assert.Equal("com", EvalText("%vartype(row)"));
        AssertNoErrors();
    }

    [Fact]
    public void FilterAndFiltered()
    {
        CreateSessions();
        Run("#SQLDB sessions;row = %sql(sessions, \"SELECT * FROM chardb\");row.Filter = \"Level >= 20\";row.Filtered = 1");
        Assert.Equal("2", EvalText("@row.RecordCount"));
        Assert.Equal("Bob", EvalText("@row.Item(Title)"));
        Run("row.Filtered = 0");
        Assert.Equal("3", EvalText("@row.RecordCount"));
        AssertNoErrors();
    }

    [Fact]
    public void ChangingFields()
    {
        CreateSessions();
        Run("""
            #SQLDB sessions.db
            row = %sql(sessions, "SELECT * FROM chardb")
            row.Item("Title") = "New value"
            #CALL @row.Next
            #CALL @row.Edit
            row.Item("Title") = "value1"
            row.Item("Level") = 21
            #CALL @row.Post
            #CALL @row.Next
            #CALL @row.Edit
            row.Item("Title") = "cancelled"
            #CALL @row.Cancel
            """);
        Assert.Equal(["New value", "value1", "Alice"], Column("SELECT Title FROM chardb ORDER BY id"));
        Assert.Equal("21", Column("SELECT Level FROM chardb WHERE id = 2")[0]);
        Assert.Equal("Alice", EvalText("@row.Item(Title)"));
        AssertNoErrors();
    }

    [Fact]
    public void ListAssignment()
    {
        CreateSessions();
        Run("""
            #SQLDB sessions.db
            row = %sql(sessions, "SELECT * FROM chardb")
            rec = @row.List
            rec.Title = Changed
            rec.Level = 99
            row.List = @rec
            """);
        Assert.Equal(["Changed", "99"], Column("SELECT Title || '|' || Level FROM chardb WHERE id = 1")[0].Split('|'));
        AssertNoErrors();
    }

    [Fact]
    public void InsertAndDelete()
    {
        CreateSessions();
        Run("""
            #SQLDB sessions.db
            row = %sql(sessions, "SELECT * FROM chardb")
            #CALL @row.Insert
            row.Item("Title") = "Dave"
            row.Item("Level") = 5
            #CALL @row.Post
            """);
        Assert.Equal(["Zugg", "Bob", "Alice", "Dave"], Column("SELECT Title FROM chardb ORDER BY id"));
        Assert.Equal("4", EvalText("@row.RecordCount"));
        Assert.Equal("Dave", EvalText("@row.Item(Title)"));
        Run("#CALL @row.First;#CALL @row.Delete");
        Assert.Equal(["Bob", "Alice", "Dave"], Column("SELECT Title FROM chardb ORDER BY id"));
        Assert.Equal("Bob", EvalText("@row.Item(Title)"));
        Run("#CALL @row.Refresh");
        Assert.Equal("3", EvalText("@row.RecordCount"));
        AssertNoErrors();
    }

    [Fact]
    public void QueriesThatCannotBeEdited()
    {
        CreateSessions();
        Run("#SQLDB sessions;row = %sql(sessions, \"SELECT count(*) AS n FROM chardb\")");
        Assert.Equal("3", EvalText("@row.Item(n)"));
        Run("row.Item(n) = 5");
        Assert.Contains(Host.Errors, e => e.Contains("cannot be changed"));
    }

    [Fact]
    public void ConnectionObject()
    {
        Run("""
            db = %sqldb("muds", "muds.db")
            #SHOW @db.Connected
            #CALL @db.Open
            #SHOW @db.Connected
            #CALL @db.Execute("CREATE TABLE mudlist (Title TEXT)")
            #CALL @db.StartTransaction
            #SHOW @db.InTransaction
            #CALL @db.Execute("INSERT INTO mudlist VALUES ('one')")
            #CALL @db.Rollback
            #CALL @db.StartTransaction
            #CALL @db.Execute("INSERT INTO mudlist VALUES ('two')")
            #CALL @db.Commit
            row = %sql(muds, "SELECT * FROM mudlist")
            #SHOW @row.RecordCount @row.Item(Title) @db.InTransaction
            """);
        Assert.Equal(["0", "1", "1", "1 two 0"], Host.Shown);
        Assert.True(File.Exists(Path.Combine(_dir, "muds.db")));
        Assert.Equal("[SQL connection muds]", EvalText("%sqldb(muds)"));
        Run("#SQLDB");
        Assert.Contains("muds: muds.db (sqlite) open", Host.Echoes);
        Run("db.Connected = 0");
        Assert.Equal("0", EvalText("@db.Connected"));
        AssertNoErrors();
    }

    [Fact]
    public void ReadOnlyConnections()
    {
        CreateSessions();
        Run("db = %sqldb(sessions, sessions.db);db.ReadOnly = 1;#CALL @db.Open;row = %sql(sessions, \"SELECT * FROM chardb\")");
        Assert.Equal("3", EvalText("@row.RecordCount"));
        Run("#CALL @db.Execute(\"DELETE FROM chardb\")");
        Assert.Contains(Host.Errors, e => e.Contains("SQL error"));
        Assert.Equal(3, Column("SELECT Title FROM chardb").Count);
    }

    [Fact]
    public void RemoteProtocolsAreNotSupported()
    {
        Run("#SQLDB mydb dbname mysql hostname.com 3305 root passwd");
        Assert.Contains(Host.Errors, e => e.Contains("\"mysql\" database protocol is not supported"));
        // %sqldb creates the connection without opening it (help example: set LoginPrompt, then Open).
        Host.Errors.Clear();
        Run("db = %sqldb(\"MyDB\", \"dbname\", \"mysql\", \"server.com\", 3305);db.LoginPrompt = 1");
        AssertNoErrors();
        Assert.Equal("server.com 3305 1", EvalText("%concat(@db.Server,\" \",@db.Port,\" \",@db.LoginPrompt)"));
        Run("#CALL @db.Open");
        Assert.Contains(Host.Errors, e => e.Contains("not supported"));
    }

    [Fact]
    public void FilesStayInTheDataDirectory()
    {
        Run("#SQLDB ../outside.db");
        Assert.Contains(Host.Errors, e => e.Contains("outside the data directory"));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(_dir)!, "outside.db")));
    }

    [Fact]
    public void AttachingOtherFilesIsRefused()
    {
        var outside = Path.Combine(Path.GetDirectoryName(_dir)!, "azmud-attach-" + Guid.NewGuid().ToString("N") + ".db");
        Run($"#SQLDB muds;#CALL %sqldb(muds).Execute(\"ATTACH DATABASE '{outside}' AS x\")");
        Assert.Contains(Host.Errors, e => e.Contains("too many attached databases"));
        Host.Errors.Clear();
        Run($"#CALL %sqldb(muds).Execute(\"VACUUM INTO '{outside}'\")");
        Assert.True(Host.Errors.Any(e => e.Contains("SQL error")), string.Join(" | ", Host.Errors));
        Assert.False(File.Exists(outside));
    }

    [Fact]
    public void SqlErrorsAreReported()
    {
        Run("#SQLDB sessions;row = %sql(sessions, \"SELECT * FROM missing_table\")");
        Assert.True(Host.Errors.Any(e => e.Contains("no such table")), string.Join(" | ", Host.Errors));
        Host.Errors.Clear();
        Run("row = %sql(unknown, \"SELECT 1\")");
        Assert.Contains(Host.Errors, e => e.Contains("not defined"));
    }
}
