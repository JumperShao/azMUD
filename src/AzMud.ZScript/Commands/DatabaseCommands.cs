using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Commands;

/// <summary>
/// Objects (#COM), SQL scripting (#SQLDB, #SQLCLOSE) and the database module (#DBLOAD... #NEW, #QUERY, #VIEW,
/// #LOOPVIEW, #FIND). See <see cref="RecordDatabaseModule"/>, <see cref="SqlConnectionObject"/> and <see cref="ScriptObject"/>.
/// </summary>
internal static partial class CommandRegistrations
{
    private static void RegisterDatabase()
    {
        // ---------------------------------------------------------------- objects
        Reg("COM", Com);

        // ---------------------------------------------------------------- SQL
        Reg("SQLDB", SqlDb);
        Reg("SQLCLOSE", c =>
        {
            if (!ScriptServices.For(c.Engine).Sql.Close(c.Text(0))) c.Warn($"SQL database \"{c.Text(0)}\" is not defined");
            return Flow.Normal;
        });

        // ---------------------------------------------------------------- database module
        Reg("DBLOAD", c =>
        {
            if (!c.HasValue(0)) c.Error("no database name given");
            else Db(c).Load(c.Text(0));
            return Flow.Normal;
        });
        Reg("DBCLOSE", c =>
        {
            var db = c.HasValue(0) ? Db(c).FindOpen(c.Text(0)) : Db(c).CurrentDb;
            if (db is null) c.Warn(c.HasValue(0) ? $"database \"{c.Text(0)}\" is not open" : "no database is open");
            else Db(c).Close(db, save: !(c.HasValue(1) && c.Expr(1).AsBool()));
            return Flow.Normal;
        });
        Reg("DBSAVE", c =>
        {
            if (!c.HasValue(0)) Db(c).SaveAll();
            else if (Db(c).CurrentDb is { } db) Db(c).SaveAs(db, c.Text(0));
            else c.Warn("no database is open");
            return Flow.Normal;
        });
        Reg("DBGET", c =>
        {
            var (db, num) = RecordArg(c, 0);
            if (!db.Records.ContainsKey(num)) throw new ZScriptRuntimeException($"database record {db.Ref(num)} does not exist");
            Db(c).SetCurrent(db, num);
            db.Position = Db(c).Records(db, db.CurrentView, c.Frame).IndexOf(num);
            return Flow.Normal;
        });
        Reg("DBPUT", c =>
        {
            if (c.Count == 0) return Flow.Normal;
            RecordDatabase db;
            int num;
            var start = 1;
            if (!Db(c).TryParseRef(c.Text(0), out db, out num))
            {
                db = Db(c).CurrentDb ?? throw new ZScriptRuntimeException("no database is open (use #DBLOAD)");
                num = db.Current ?? throw new ZScriptRuntimeException("there is no current database record");
                start = 0;
            }
            Db(c).Put(db, num, KeyValues(c, start));
            return Flow.Normal;
        });
        Reg("DBDELETE", c =>
        {
            var (db, num) = RecordArg(c, 0);
            Db(c).Delete(db, num);
            return Flow.Normal;
        });
        Reg("DBFIRST", c => Move(c, first: true, step: 0));
        Reg("DBNEXT", c => Move(c, first: false, step: 1));
        Reg("DBPREV", c => Move(c, first: false, step: -1));
        Reg("DBRESET", c =>
        {
            var (db, view) = Db(c).ResolveView(c.TextValue(0));
            view.QuickFilter = null;
            if (ReferenceEquals(view, db.CurrentView))
            {
                var nums = Db(c).Records(db, view, c.Frame);
                Db(c).SetCurrent(db, nums.Count > 0 ? nums[0] : null);
                db.Position = nums.Count > 0 ? 0 : -1;
            }
            return Flow.Normal;
        });
        // azMUD has no database window: the mode is kept, and both behave the same (scripts never change a UI).
        Reg("DBONLINE", c =>
        {
            Db(c).Online = true;
            return Flow.Normal;
        });
        Reg("DBOFFLINE", c =>
        {
            Db(c).Online = false;
            return Flow.Normal;
        });
        Reg("NEW", New);
        Reg("QUERY", c =>
        {
            var formula = FormulaArg(c, 0);
            if (formula.Length == 0) throw new ZScriptRuntimeException("no query expression given");
            var (db, view) = Db(c).ResolveView(c.TextValue(1));
            view.QuickFilter = Db(c).QueryFilter(formula);
            ShowResults(c, db, view, c.HasValue(2) && c.Expr(2).AsBool());
            return Flow.Normal;
        });
        Reg("FIND", c =>
        {
            if (c.Count == 0) return FindCurrentRoom(c);
            var (db, view) = Db(c).ResolveView(c.TextValue(1));
            view.QuickFilter = RecordDatabaseModule.FindFilter(db, view, c.Text(0), c.HasValue(2) ? c.Text(2) : null);
            ShowResults(c, db, view, c.HasValue(3) && c.Expr(3).AsBool());
            return Flow.Normal;
        });
        Reg("VIEW", View);
        RegAsync("LOOPVIEW", LoopView);
    }

    private static RecordDatabaseModule Db(CommandContext c) => ScriptServices.For(c.Engine).Database;

    // ==================================================================== objects

    /// <summary>#COM varname method args: calls a method of the object held by a variable.</summary>
    private static Flow Com(CommandContext c)
    {
        var obj = ObjectPaths.Resolve(c.Engine, c.Raw(0), () => c.TextValue(0), c.Frame);
        if (obj is null)
        {
            c.Error($"\"{c.Raw(0)}\" does not hold an object");
            return Flow.Normal;
        }
        var args = Enumerable.Range(2, Math.Max(0, c.Count - 2)).Select(c.TextValue).ToList();
        obj.Get(c.Text(1).Trim(), args);
        return Flow.Normal;
    }

    // ==================================================================== SQL

    /// <summary>#SQLDB [filename] | #SQLDB name dbname protocol server port user pass: defines and opens a connection.</summary>
    private static Flow SqlDb(CommandContext c)
    {
        var sql = ScriptServices.For(c.Engine).Sql;
        if (!c.HasValue(0))
        {
            var any = false;
            foreach (var con in sql.All)
            {
                any = true;
                var file = con.FilePath is { } p ? System.IO.Path.GetFileName(p) : con.Database;
                c.Echo($"{con.Name}: {file} ({(con.Protocol.Length > 0 ? con.Protocol : "sqlite")}) {(con.Connected ? "open" : "closed")}");
            }
            if (!any) c.Echo("No SQL databases are defined.");
            return Flow.Normal;
        }
        SqlConnectionObject connection;
        if (c.Count == 1)
        {
            var file = c.Text(0).Trim();
            var name = System.IO.Path.GetFileNameWithoutExtension(file);
            if (!System.IO.Path.HasExtension(file)) file += ".db";
            connection = sql.Find(name) is { } existing && existing.Database == file ? existing : sql.Create(name, file, "sqlite");
        }
        else
        {
            connection = sql.Create(c.Text(0), c.Text(1), c.Text(2), c.Text(3), c.Text(4), c.Text(5), c.Text(6));
        }
        connection.Open();
        return Flow.Normal;
    }

    // ==================================================================== database module

    /// <summary>A record reference argument (<c>20</c>, <c>20eq</c>).</summary>
    private static (RecordDatabase Db, int Num) RecordArg(CommandContext c, int i)
    {
        var text = c.Text(i).Trim();
        if (Db(c).CurrentDb is null && Db(c).Open.Count == 0) throw new ZScriptRuntimeException("no database is open (use #DBLOAD)");
        return Db(c).TryParseRef(text, out var db, out var num) ? (db, num) : throw new ZScriptRuntimeException($"\"{text}\" is not a database record");
    }

    /// <summary>
    /// Field values from argument <paramref name="start"/> on: a database variable, <c>Name=Value</c> items
    /// (<c>{Name=Blue|Spell=Heal}</c>, <c>Name=Blue Spell=Heal</c>) or name/value pairs (<c>Name Zugg Class Warrior</c>).
    /// </summary>
    private static ZRecord KeyValues(CommandContext c, int start)
    {
        var rec = new ZRecord();
        for (var i = start; i < c.Count;)
        {
            var v = c.TextValue(i);
            if (v.Kind == ZValueKind.Record || v.LooksLikeRecord)
            {
                foreach (var (k, value) in v.AsRecord()) rec[k] = value;
                i++;
                continue;
            }
            var key = v.AsString().Trim();
            if (key.Length > 0) rec[key] = i + 1 < c.Count ? c.TextValue(i + 1) : ZValue.Empty;
            i += 2;
        }
        return rec;
    }

    /// <summary>#DBFIRST, #DBNEXT, #DBPREV: moves the current record through the current view (null past either end).</summary>
    private static Flow Move(CommandContext c, bool first, int step)
    {
        var db = Db(c).CurrentDb ?? throw new ZScriptRuntimeException("no database is open (use #DBLOAD)");
        var nums = Db(c).Records(db, db.CurrentView, c.Frame);
        int pos;
        if (first) pos = 0;
        else
        {
            var at = db.Current is { } cur ? nums.IndexOf(cur) : -1;
            pos = (at >= 0 ? at : db.Position) + step;
        }
        pos = Math.Clamp(pos, -1, nums.Count);
        db.Position = pos;
        Db(c).SetCurrent(db, pos >= 0 && pos < nums.Count ? nums[pos] : null);
        return Flow.Normal;
    }

    /// <summary>A formula argument (query or filter): the text inside quotes, braces or parentheses, unexpanded.</summary>
    private static string FormulaArg(CommandContext c, int i)
    {
        if (!c.Has(i)) return "";
        var a = c.Args[i];
        return (a.Form is ArgForm.Bare ? c.Text(i) : a.Form == ArgForm.Paren ? a.Raw : c.Raw(i)).Trim();
    }

    /// <summary>#NEW view key-values: a new record in the view's database; it becomes the current record.</summary>
    private static Flow New(CommandContext c)
    {
        var (db, view, name) = Db(c).FindView(c.TextValue(0));
        if (view is null) c.Warn($"view \"{name}\" not found in database {db.Name}; the record is created without the view's defaults");
        Db(c).New(db, view ?? db.Views[0], KeyValues(c, 1));
        return Flow.Normal;
    }

    private static void ShowResults(CommandContext c, RecordDatabase db, RecordView view, bool suppress)
    {
        var nums = Db(c).Records(db, view, c.Frame);
        if (ReferenceEquals(view, db.CurrentView) && db.Current is { } cur) db.Position = nums.IndexOf(cur);
        if (suppress) return;
        if (nums.Count == 0)
        {
            c.Echo("No matching records.");
            return;
        }
        foreach (var line in RecordDatabaseModule.Table(db, view, nums)) c.Echo(line);
    }

    /// <summary>
    /// #VIEW name [sortorder] [columns] [pivot] [filter]: selects, changes or creates a view. #VIEW [suppress]
    /// re-sorts and re-filters the current view, and displays it unless suppress is non-zero. The fifth argument (the
    /// view's record filter, an expression using &amp;Field) is an azMUD extension: cMUD designed filters in the database window.
    /// </summary>
    private static Flow View(CommandContext c)
    {
        var module = Db(c);
        if (!c.HasValue(0) || c.Count == 1 && c.Text(0).Trim() is var t && ZNumber.TryParse(t, out _))
        {
            var db = module.CurrentDb ?? throw new ZScriptRuntimeException("no database is open (use #DBLOAD)");
            var suppress = c.HasValue(0) && c.Expr(0).AsBool();
            ShowResults(c, db, db.CurrentView, suppress);
            return Flow.Normal;
        }
        var items = c.TextValue(0).AsList().Strings.ToList();
        var viewName = items[0].Trim();
        var target = items.Count > 1 && items[1].Trim().Length > 0
            ? module.FindOpen(items[1]) ?? throw new ZScriptRuntimeException($"database \"{items[1]}\" is not open")
            : module.CurrentDb ?? throw new ZScriptRuntimeException("no database is open (use #DBLOAD)");
        var view = target.FindView(viewName);
        if (view is null) target.Views.Add(view = new RecordView(viewName));
        if (c.HasValue(1))
        {
            var sort = c.TextValue(1);
            view.Sort.Clear();
            if (sort.AsString().Trim() != "-")
                foreach (var item in sort.AsList().Strings.Where(s => s.Trim().Length > 0)) view.Sort.Add(RecordDatabaseModule.ParseSortKey(item));
        }
        if (c.HasValue(2))
        {
            view.Columns.Clear();
            view.Columns.AddRange(c.TextValue(2).AsList().Strings.Select(s => s.Trim()).Where(s => s.Length > 0));
        }
        if (c.HasValue(3)) view.Pivot = c.Expr(3).AsBool();
        if (c.Has(4))
        {
            if (view.IsAll) c.Warn("the All view always shows all records");
            else view.Filter = FormulaArg(c, 4) is { Length: > 0 } filter ? filter : null;
        }
        target.CurrentView = view;
        target.Position = -1;
        target.Dirty = true;
        module.SetCurrent(target, target.Current);
        return Flow.Normal;
    }

    /// <summary>#LOOPVIEW [view] {commands}: runs the commands for each record of the view, as the current record.</summary>
    private static ValueTask<Flow> LoopView(CommandContext c)
    {
        if (c.Count == 0) return new ValueTask<Flow>(Flow.Normal);
        var bodyIndex = c.Count == 1 ? 0 : 1;
        var (db, view) = Db(c).ResolveView(c.Count == 1 ? ZValue.Null : c.TextValue(0));
        var nums = Db(c).Records(db, view, c.Frame);
        var module = Db(c);
        return Iterate(c, nums.Select(n => ZValue.FromString(db.Ref(n))).ToList(), c.Block(bodyIndex), (loop, value) =>
        {
            loop.Value = value;
            if (module.TryParseRef(value.AsString(), out var d, out var num)) module.SetCurrent(d, num);
        });
    }

    /// <summary>
    /// #FIND without arguments: the mapper's "find the current room" (look, then match the description). Not
    /// connected to the mapper yet.
    /// </summary>
    /// <summary>
    /// #FIND without arguments (the mapper's Find): sends the MUD's look command; the room text that comes back is
    /// located on the map (vnum, then a unique name and description, then a unique name) and becomes the current room.
    /// </summary>
    private static Flow FindCurrentRoom(CommandContext c)
    {
        if (RequireMap(c) is not { } map) return Flow.Normal;
        map.ExpectLook(Core.Mapping.MapLookMode.Find);
        c.Engine.SendCommand(map.LookCommand, c.Frame);
        return Flow.Normal;
    }
}
