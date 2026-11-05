using Microsoft.Data.Sqlite;

namespace AzMud.Import.Tests.Support;

/// <summary>
/// Builds a .pkg file with the exact cMUD 3.x schema by raw SQL, so tests exercise the reader against the on-disk encoding
/// (including '' vs NULL vs 0 cells) rather than against our own writer.
/// </summary>
internal sealed class SyntheticPackage : IDisposable
{
    public const long NoParent = 1048575;

    private readonly SqliteConnection _conn;

    public string Path { get; }

    public SyntheticPackage(string? path = null)
    {
        Path = path ?? TempFiles.NewPath(".pkg");
        _conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path, Pooling = false }.ToString());
        _conn.Open();
        Exec("PRAGMA page_size=1024");
        foreach (var s in new[]
                 {
                     "CREATE TABLE config (pid INTEGER PRIMARY KEY, id INTEGER, parent INTEGER, valint INTEGER, valstr TEXT)",
                     "CREATE INDEX configid ON config (id, parent)",
                     "CREATE TABLE settings (id INTEGER PRIMARY KEY, kind INTEGER, subkind INTEGER, valkind INTEGER, parent INTEGER, owner INTEGER, pkgid INTEGER, enabled INTEGER, priority INTEGER, flag INTEGER, opt INTEGER, state INTEGER, userint INTEGER, name TEXT, idname VARCHAR(64), val TEXT, userval TEXT, comment TEXT, options TEXT)",
                     "CREATE TABLE views (id INTEGER PRIMARY KEY, curid INTEGER, root INTEGER, hint VARCHAR(255), caption VARCHAR(255), filter VARCHAR(255), kindfilter VARCHAR(255), filterfield INTEGER, flags INTEGER, pkgview INTEGER, pkg INTEGER)",
                     "CREATE TABLE desc (id INTEGER PRIMARY KEY, pkgid INTEGER, flags INTEGER, name VARCHAR(255), version VARCHAR(64), desc TEXT)",
                     "CREATE INDEX settingname ON settings (kind, idname, parent)",
                     "CREATE INDEX settingclass ON settings (parent)",
                     "CREATE INDEX settingpkg ON settings (pkgid)",
                     "CREATE INDEX settingid ON settings (idname)",
                 })
            Exec(s);
        Config(0, null, 3, null);
    }

    public void Exec(string sql, params (string Name, object? Value)[] ps)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private long _pid;

    public SyntheticPackage Config(long id, long? parent, long? valint, string? valstr)
    {
        Exec("INSERT INTO config (pid,id,parent,valint,valstr) VALUES ($a,$b,$c,$d,$e)",
            ("$a", ++_pid), ("$b", id), ("$c", parent), ("$d", valint), ("$e", valstr));
        return this;
    }

    public SyntheticPackage Desc(string name, string? version, string desc, long pkgid = 0)
    {
        Exec("INSERT INTO desc (id,pkgid,flags,name,version,desc) VALUES (0,$p,0,$n,$v,$d)",
            ("$p", pkgid), ("$n", name), ("$v", version), ("$d", desc));
        return this;
    }

    /// <summary>Inserts a settings row. Integer cells accept long, "" (empty TEXT) or null.</summary>
    public SyntheticPackage Row(long id, int kind, long parent, string? name, string? val = "", object? subkind = null,
        object? opt = null, object? enabled = null, object? priority = null, string? idname = null, string? options = "",
        string? userval = "", string? comment = "", object? flag = null, object? userint = null, object? owner = null,
        object? valkind = null, object? pkgid = null)
    {
        Exec("INSERT INTO settings (id,kind,subkind,valkind,parent,owner,pkgid,enabled,priority,flag,opt,state,userint,name,idname,val,userval,comment,options) " +
             "VALUES ($id,$kind,$sub,$vk,$par,$own,$pkg,$en,$pri,$flag,$opt,0,$ui,$name,$idn,$val,$uv,$cm,$op)",
            ("$id", id), ("$kind", kind), ("$sub", subkind ?? 0L), ("$vk", valkind ?? 0L), ("$par", parent), ("$own", owner ?? parent),
            ("$pkg", pkgid ?? 0L), ("$en", enabled ?? -1L), ("$pri", priority ?? 0L), ("$flag", flag ?? 0L), ("$opt", opt ?? 0L),
            ("$ui", userint ?? 0L), ("$name", name), ("$idn", idname ?? name), ("$val", val), ("$uv", userval), ("$cm", comment),
            ("$op", options));
        return this;
    }

    public void Dispose() => _conn.Dispose();

    /// <summary>
    /// A package exercising every kind and the documented flag encodings: session window, module, child window, map object,
    /// classes (nested, disabled, class options), aliases (arglist), variables (every type, default value, record, string list),
    /// path, triggers (pattern/regex/ansi/prompt/command input/expression/alarm/id/long pattern/TrigColor/multi-state),
    /// macros, buttons, gauge, direction, menu, tab word, status, event, function, location, unknown kind.
    /// </summary>
    public static string BuildEverything(string? path = null)
    {
        using var p = new SyntheticPackage(path);
        p.Desc("Everything", "1.2", "<desc>All kinds &amp; flags</desc><minvers>300</minvers><maxvers>399</maxvers>");
        p.Config(294, 0, null, "Everything.dbm").Config(397, 0, null, "forestseer")
         .Config(350, 0, null, "fore:clSilver,back:clBlack,size:17,font:Courier").Config(290, 20, 434, null);

        // Top-level objects.
        p.Row(0, 0, NoParent, "Everything", "", opt: 512L, flag: 128L, priority: 0L, userval: "{E69A4DB3-220F-444B-B645-6764B9A3CEAE}",
            options: "<opt><host>mud.example.org</host><Port>4000</Port><height>902</height><width>1920</width></opt>", owner: NoParent);
        p.Row(20, 0, NoParent, "Chat", "", opt: 0L, flag: "", priority: "", userval: "{59F18210-C690-4CCC-831B-3FD86666C4AD}",
            options: "<opt><height>154</height><width>1028</width><dockuid>{E69A4DB3-220F-444B-B645-6764B9A3CEAE}</dockuid></opt>",
            owner: NoParent, pkgid: 20L, userint: "");
        p.Row(30, 0, NoParent, "Lib", "#say loaded", opt: 320L, flag: 128L, priority: "", userval: "{769F11FA-BFEE-4121-9CEA-68560BA6F820}",
            options: "<opt><host>*</host></opt>", owner: NoParent, pkgid: 30L);
        p.Row(40, 0, NoParent, "EverMap Map", "", opt: 2305L, priority: "", userval: "{AC2BB904-7E56-4AC4-A614-97BCEDF7149C}",
            options: "<opt><host>*</host><mapdb>Everything.dbm</mapdb></opt>", owner: NoParent, pkgid: 40L);

        // Classes.
        p.Row(1, 1, 0, "Combat", "", priority: "", comment: "fighting stuff");
        p.Row(2, 1, 1, "Healing", "", enabled: 0L, priority: "", opt: 1L);
        p.Row(3, 1, 0, "Opts", "", priority: "", opt: 6L);

        // Aliases.
        p.Row(4, 2, 1, "kk", "kill %1\r\nkick %1", priority: 40L, options: "<opt><arglist>$target, $amount</arglist></opt>");
        p.Row(5, 2, 0, "gg", "get all", priority: "", comment: "loot", valkind: 1L);

        // Variables of every type.
        long vid = 100;
        foreach (var (sub, val) in new (long, string)[]
                 {
                     (0, "auto"), (1, "42"), (2, "@a+1"), (3, "literal"), (4, "a|b|\"c|d\""), (5, "k=v|q=\"x|y\""),
                     (6, "arr"), (7, "3.5"), (8, "com"),
                 })
            p.Row(vid++, 3, 2, $"var{sub}", val, subkind: sub, priority: vid * 10);
        p.Row(vid++, 3, 0, "withDefault", "cur", userval: "def", priority: vid * 10);
        p.Row(vid++, 3, 0, "varfunc", "%1+%2", subkind: 2L, options: "<opt><arglist>$a,$b</arglist></opt>", priority: vid * 10);

        // Path.
        p.Row(120, 4, 0, "goshop", ".3n2ws", priority: 1200L);

        // Triggers.
        p.Row(200, 5, 1, "glaze over", "#sendprompt %char(8)", opt: 137L, priority: 2000L);
        p.Row(201, 5, 1, "What be thy name, adventurer? ", "#CH", opt: 158L, priority: 2010L);
        p.Row(202, 5, 1, "^\\{affoff\\}(\\d+)", "#gag\r\n#raiseevent onSpellOff %1", opt: 201L, priority: 2020L, idname: "RaiseSpellOff");
        p.Row(203, 5, 1, "^%e.{3,6}\\{chan ch=(\\w+)\\}(.*)$", "#gag", opt: 233L, priority: 2030L, idname: "RaiseChannel", enabled: 0L);
        p.Row(204, 5, 1, "^([neswud])([a-z])$", "shoot %1 %2", subkind: 3L, opt: 203L, priority: 2040L, idname: "laser");
        p.Row(205, 5, 1, "@hp < 10", "flee", subkind: 1L, opt: 137L, priority: 2050L);
        p.Row(206, 5, 1, "*5", "save", subkind: 2L, opt: 137L, priority: 2060L, idname: "saver");
        p.Row(207, 5, 1, "+30", "#echo once", subkind: 2L, opt: 137L, priority: 2070L);
        var longPattern = "\\b(((https?|ftp|telnet)://[\\w\\d:#@%/;$()~_?\\+\\-=&]+|www|ftp)(\\.[\\w\\d:#@%/;$()~_?\\+\\-=&]+)+)\\b";
        p.Row(208, 5, 0, longPattern, "#SUB {<A '%1'>%1</A>}", opt: 193L, priority: 2080L, idname: longPattern[..64],
            options: "<opt><TrigColor>red</TrigColor><MRU>\"http://www.zuggsoft. com\"</MRU></opt>");
        p.Row(209, 5, 0, "regex type", "", subkind: 13L, opt: 137L, priority: 2090L);
        // Multi-state trigger, laid out as cMUD 3.34 writes it (the user's 2021 package): each extra state's parent is the
        // trigger (210) and its owner the trigger's class (1); a state may have its own ID (idname).
        p.Row(210, 5, 1, "^You begin", "#echo start", opt: 137L, priority: 2100L, idname: "multi");
        p.Row(211, 5, 210, "^You finish", "#echo done", subkind: 11L, opt: 137L, userint: 5L, owner: 1L, priority: 2101L, idname: "finished");
        p.Row(212, 5, 210, "", "#echo waited", subkind: 5L, opt: 137L, userint: 2000L, owner: 1L, priority: 2102L);
        p.Row(213, 5, 210, "reparse me", "#echo loop", subkind: 7L, opt: 201L, userint: 3L, owner: 1L, priority: 2103L);
        // A GMCP trigger (subkind 17, cMUD 3.34): the pattern is the GMCP package name.
        p.Row(216, 5, 1, "room*", "#tag name %gmcp.room.info.name", subkind: 17L, opt: 137L, priority: 2160L);

        // Macros.
        p.Row(300, 6, 0, "F1", "rrun 1", subkind: 112L, opt: 2L, priority: 3000L, userint: "");
        p.Row(301, 6, 0, "KEY8", "n", subkind: 104L, opt: 3L, priority: 3010L, flag: 128L);
        p.Row(302, 6, 0, "CTRL-ALT-F1", "#echo combo", subkind: 112L | 0x4000 | 0x8000, opt: 2L, priority: 3020L);

        // Buttons.
        p.Row(400, 7, 0, "Look", "look", subkind: 0L, priority: 4000L);
        p.Row(401, 7, 0, "Auto", "#t+ auto", subkind: 1L, priority: 4010L, idname: "autobtn",
            options: "<opt><offcaption>Manual</offcaption><offcommand>#t- auto</offcommand></opt>");
        p.Row(402, 7, 0, "HP", "@hp", subkind: 3L, priority: 4020L, options: "<opt><gaugemax>@maxhp</gaugemax><color>red</color></opt>");
        p.Row(403, 7, 0, "-", "", subkind: 4L, priority: 4030L);

        // Directions.
        p.Row(500, 8, 3, "n", "n|north", subkind: 0L, opt: 115L, userint: 115L, priority: 5000L, flag: 128L);
        p.Row(501, 8, 3, "h", "nw|northwest", subkind: 7L, opt: 108L, userint: 108L, priority: 5010L, flag: 128L);
        p.Row(502, 8, 0, "x", "xyzzy", subkind: 10L, opt: 0L, userint: 0L, priority: 5020L);

        // Menu, tab word, status, function (no Core equivalents except status).
        p.Row(600, 9, 0, "Kill", "kill %selword", priority: 6000L);
        p.Row(601, 10, 0, "zugg", "", priority: 6010L);
        p.Row(602, 11, 0, "hpstat", "HP: @hp", priority: 6020L);
        p.Row(603, 13, 0, "MySum", "#RETURN ($a+$b)", options: "<opt><arglist>$a,$b</arglist></opt>", priority: 6030L);

        // Events.
        p.Row(700, 12, 30, "onChannel", "#say $channel $text", priority: 7000L, options: "<opt><arglist>$channel, $text</arglist></opt>");
        p.Row(701, 12, 30, "onLoad", "#echo loaded", priority: 7010L, options: "");

        // Location object + unknown kind.
        p.Row(800, 14, 0, "forestseer", "11916", subkind: 16711680L, priority: 170L, userval: "{AC2BB904-7E56-4AC4-A614-97BCEDF7149C}");
        p.Row(900, 42, 0, "mystery", "???", priority: 9000L);

        // A setting under the child window and the library module.
        p.Row(21, 2, 20, "chatalias", "#win Chat %-1", priority: 210L, pkgid: 20L);
        p.Row(31, 1, 30, "Data", "", priority: "", pkgid: 30L);
        p.Row(32, 3, 31, "libData", "InCombat=0|Enemy=Enemy", subkind: 5L, priority: 320L, pkgid: 30L);
        return p.Path;
    }
}

internal static class TempFiles
{
    private static readonly string Root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "azmud-import-tests");

    public static string NewPath(string extension)
    {
        Directory.CreateDirectory(Root);
        return System.IO.Path.Combine(Root, Guid.NewGuid().ToString("N") + extension);
    }

    public static string NewDirectory()
    {
        var d = System.IO.Path.Combine(Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(d);
        return d;
    }
}
