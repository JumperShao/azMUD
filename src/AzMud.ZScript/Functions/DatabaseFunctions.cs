using AzMud.ZScript.Runtime;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Functions;

/// <summary>Objects (%comget, %comset), SQL (%sql, %sqldb), URLs (%url) and the database module functions.</summary>
internal static partial class FunctionRegistrations
{
    private static void RegisterDatabase()
    {
        // ---------------------------------------------------------------- objects
        F("comget", c =>
        {
            var obj = ObjectArg(c);
            return obj.Get(c.Text(1).Trim(), c.ValuesFrom(2).ToList());
        });
        F("comset", c =>
        {
            var obj = ObjectArg(c);
            obj.Set(c.Text(1).Trim(), c.ValuesFrom(3).ToList(), c.Value(2));
            return ZValue.Null;
        });
        NotApplicable("comcreate", "COM (OLE Automation) objects exist only on Windows");
        NotApplicable("comactive", "COM (OLE Automation) objects exist only on Windows");

        // ---------------------------------------------------------------- SQL and URL objects
        F("sqldb", c =>
        {
            var sql = ScriptServices.For(c.Engine).Sql;
            var name = c.Text(0).Trim();
            if (c.Count <= 1)
            {
                if (sql.Find(name) is { } existing) return ZValue.FromObject(existing);
                c.Engine.WarnOnce("sqldb:" + name, $"%sqldb: SQL database \"{name}\" is not defined");
                return ZValue.Null;
            }
            return ZValue.FromObject(sql.Create(name, c.Text(1), c.Text(2), c.Text(3), c.Text(4), c.Text(5), c.Text(6)));
        });
        F("sql", c =>
        {
            var target = c.Value(0);
            var connection = target.AsObject() as SqlConnectionObject ?? ScriptServices.For(c.Engine).Sql.Find(target.AsString())
                ?? throw new ZScriptRuntimeException($"%sql: SQL database \"{target.AsString()}\" is not defined (use #SQLDB)");
            return ZValue.FromObject(connection.Query(c.Text(1)));
        });
        F("url", c => ZValue.FromObject(new UrlObject(c.Engine, c.Text(0))));

        // ---------------------------------------------------------------- database module
        F("db", c =>
        {
            // %db(,Name) and %db(20eq,Name): the current record, or a record number.
            var v = c.Has(0) ? c.Value(0) : Db(c).CurrentRecordValue;
            var key = c.Text(1);
            if (v.AsObject() is { } obj) return obj.Get(key, []);
            if (v.Kind == ZValueKind.String && Db(c).TryGetRecord(v.AsString().Trim(), out var record)) v = record;
            return Evaluator.TryGetMember(v, key, out var member) ? member : v.AsRecord()[key];
        });
        F("dbget", c =>
        {
            if (!c.Has(0)) return Db(c).CurrentRecordValue;
            return Db(c).TryGetRecord(c.Text(0), out var record) ? record : ZValue.Null;
        });
        DbF("query", c =>
        {
            var formula = c.Raw(0).Trim();
            var (db, view) = Db(c).ResolveView(c.Value(1));
            var filter = Db(c).QueryFilter(formula);
            return Refs(db, Db(c).Records(db, view, c.Frame).Where(n => filter(db.Value(n), c.Frame)));
        });
        DbF("find", c =>
        {
            var (db, view) = Db(c).ResolveView(c.Value(1));
            var filter = RecordDatabaseModule.FindFilter(db, view, c.Text(0), c.Has(2) ? c.Text(2) : null);
            return Refs(db, Db(c).Records(db, view, c.Frame).Where(n => filter(db.Value(n), c.Frame)));
        });
        DbF("numrec", c =>
        {
            var (db, view) = Db(c).ResolveView(c.Value(0));
            return Db(c).Records(db, view, c.Frame).Count;
        });
        DbF("viewrec", c =>
        {
            var (db, view) = Db(c).ResolveView(c.Value(1));
            var nums = Db(c).Records(db, view, c.Frame);
            var n = c.Int(0);
            return n >= 0 && n < nums.Count ? ZValue.FromRecord(db.Value(nums[(int)n])) : ZValue.Null;
        });
        DbF("count", c => Column(c).Count(v => !v.Value.IsEmpty));
        DbF("dblist", c => ZValue.FromList(new ZList(Column(c).Where(v => !v.Value.IsEmpty).Select(v => v.Value)))); // "Blank values are not included"
        DbF("average", c =>
        {
            var values = Numbers(c);
            return values.Count == 0 ? 0 : (long)Math.Round(values.Average() * 100, MidpointRounding.AwayFromZero);
        });
        DbF("stdev", c =>
        {
            var values = Numbers(c);
            if (values.Count < 2) return 0;
            var mean = values.Average();
            var sd = Math.Sqrt(values.Sum(x => (x - mean) * (x - mean)) / (values.Count - 1));
            return (long)Math.Round(sd * 100, MidpointRounding.AwayFromZero);
        });
        DbF("dbmax", c => Extreme(c, max: true));
        DbF("dbmin", c => Extreme(c, max: false));
        DbF("sum", c => // with no database open even %sum(1|2|3) is "" in cMUD 3.34
        {
            if (IsColumnForm(c))
            {
                ZValue sum = 0;
                foreach (var (_, v) in Column(c)) sum = Evaluator.Apply(BinaryOp.Add, sum, v.IsNumeric ? v : 0);
                return sum;
            }
            // %sum(list): the items of a string list.
            ZValue total = 0;
            foreach (var v in c.Value(0).AsList()) total = Evaluator.Apply(BinaryOp.Add, total, v.IsNumeric ? v : 0);
            return total;
        });
    }

    private static RecordDatabaseModule Db(FunctionContext c) => ScriptServices.For(c.Engine).Database;

    /// <summary>A database-module function: cMUD 3.34 returns "" when no database is open, and the script carries on.</summary>
    private static FunctionInfo DbF(string name, FunctionHandler handler) =>
        F(name, c => Db(c).Open.Count == 0 ? ZValue.Empty : handler(c));

    /// <summary>
    /// Argument <paramref name="i"/> as a record: a database record number (<c>%iskey("1sa",Level)</c>,
    /// <c>%numkeys("1sa")</c>) is that record of the database module; anything else is the value itself.
    /// </summary>
    private static ZRecord RecordArg(FunctionContext c, int i)
    {
        var v = c.Value(i);
        if (v.Kind == ZValueKind.String && v.AsString().Trim() is [>= '0' and <= '9', ..] text && Db(c).TryGetRecord(text, out var record)) v = record;
        // A variable's name (cMUD 3.34: %iskey(kt,level) reads the table in kt, as %iskey(@kt,level) does).
        else if (v.Kind == ZValueKind.String && !v.LooksLikeRecord && c.Engine.Variables.Find(c.Raw(i).Trim(), c.Frame) is { } variable)
            v = c.Engine.Variables.Read(variable);
        return v.AsRecord();
    }

    private static ScriptObject ObjectArg(FunctionContext c) =>
        ObjectPaths.Resolve(c.Engine, c.Raw(0), () => c.ValueAs(0, ParamKind.Expression), c.Frame)
        ?? throw new ZScriptRuntimeException($"%{c.Info.Name}: \"{c.Raw(0)}\" does not hold an object");

    private static ZValue Refs(RecordDatabase db, IEnumerable<int> nums) => ZValue.FromList(new ZList(nums.Select(n => db.Ref(n))));

    /// <summary>The values of the column (argument 0) in the view (argument 1).</summary>
    private static List<(int Num, ZValue Value)> Column(FunctionContext c)
    {
        var (db, view) = Db(c).ResolveView(c.Value(1));
        return Db(c).Column(db, view, c.Text(0).Trim(), c.Frame);
    }

    private static List<double> Numbers(FunctionContext c) =>
        Column(c).Where(v => v.Value.IsNumeric).Select(v => v.Value.AsDouble()).ToList();

    /// <summary>%dbmax/%dbmin: the largest/smallest value of a column; its record becomes the current record.</summary>
    private static ZValue Extreme(FunctionContext c, bool max)
    {
        var (db, view) = Db(c).ResolveView(c.Value(1));
        (int Num, ZValue Value)? best = null;
        foreach (var item in Db(c).Column(db, view, c.Text(0).Trim(), c.Frame).Where(v => !v.Value.IsEmpty))
        {
            if (best is null) best = item;
            else
            {
                var cmp = Evaluator.Compare(item.Value, best.Value.Value);
                if (max ? cmp > 0 : cmp < 0) best = item;
            }
        }
        if (best is null) return ZValue.Null;
        Db(c).SetCurrent(db, best.Value.Num);
        return best.Value.Value;
    }

    /// <summary>%sum(column[,view]) when a database is open and the argument names a column rather than holding a list.</summary>
    private static bool IsColumnForm(FunctionContext c)
    {
        if (Db(c).CurrentDb is null) return false;
        if (c.Count >= 2) return true;
        var v = c.Value(0);
        if (v.Kind != ZValueKind.String || v.IsNumeric || v.LooksLikeList) return false;
        var name = v.AsString().Trim();
        return name.Length > 0 && Scan.IsNameStart(name[0]) && name.All(Scan.IsNameChar);
    }
}
