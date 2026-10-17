using AMud.ZScript.Runtime;

namespace AMud.ZScript.Functions;

/// <summary>String list and record (database variable) functions.</summary>
internal static partial class FunctionRegistrations
{
    private static void RegisterLists()
    {
        F("item", c =>
        {
            var v = c.Value(0);
            var n = c.Int(1);
            // A record's item is its key=value text (cMUD 3.34: %item("Name=Zugg|Race=Dwarf",2) is Race=Dwarf).
            var list = v.Kind == ZValueKind.Record || v.LooksLikeRecord ? ZFormat.ParseList(v.AsString()) : v.AsList();
            return n >= 1 && n <= list.Count ? list[(int)n - 1] : ZValue.Empty;
        });
        F("numitems", c =>
        {
            if (c.Has(1))
            {
                var parts = c.Text(0).Split(c.Text(1), c.Has(2) && c.Bool(2) ? StringSplitOptions.RemoveEmptyEntries : StringSplitOptions.None);
                return c.Text(0).Length == 0 ? 0 : parts.Length;
            }
            var v = c.Value(0);
            return v.Kind == ZValueKind.Record || v.LooksLikeRecord ? v.AsRecord().Count : v.AsList().Count;
        });
        F("ismember", c => c.Value(1).AsList().IndexOf(c.Text(0)));
        F("additem", c =>
        {
            var list = c.Value(1).AsList().Clone();
            list.Add(c.Value(0));
            return ZValue.FromList(list);
        });
        F("push", c =>
        {
            var list = c.Value(1).AsList().Clone();
            list.Insert(0, c.Value(0));
            return ZValue.FromList(list);
        });
        F("delitem", c =>
        {
            var list = c.Value(1).AsList().Clone();
            var i = list.IndexOf(c.Text(0));
            if (i > 0) list.RemoveAt(i - 1);
            return ZValue.FromList(list);
        });
        F("delnitem", c =>
        {
            var list = c.Value(0).AsList().Clone();
            var n = c.Int(1);
            if (n >= 1 && n <= list.Count) list.RemoveAt((int)n - 1);
            return ZValue.FromList(list);
        });
        F("replaceitem", c =>
        {
            var list = c.Value(2).AsList().Clone();
            var n = c.Int(1);
            // cMUD 3.34: item 0 goes in front, and an item past the end pads the list with empty items.
            if (n >= 1 && n <= list.Count) list[(int)n - 1] = c.Value(0);
            else if (n == 0) list.Insert(0, c.Value(0));
            else if (n > list.Count && n <= 100_000)
            {
                while (list.Count < n - 1) list.Add(ZValue.Empty);
                list.Add(c.Value(0));
            }
            return ZValue.FromList(list);
        });
        F("pop", c =>
        {
            var name = c.Raw(0).Trim().TrimStart('@');
            var value = name.StartsWith('$') ? c.Evaluator.ReadLocal(name[1..], c.Frame) : c.Engine.GetVariable(name);
            var list = value.AsList().Clone();
            if (list.Count == 0) return ZValue.Empty;
            var first = list[0];
            list.RemoveAt(0);
            c.Engine.Interpreter.AssignTarget(name, ZValue.FromList(list), c.Frame);
            return first;
        });
        F("sort", c =>
        {
            // cMUD 3.34 reads whole-number items as numbers (008 becomes 8) but still sorts as text: {10|9|100} gives 10|100|9.
            var items = c.Value(0).AsList()
                .Select(i => ZNumber.TryParse(i.AsString(), out var n) && !n.IsFloat ? ZValue.FromInteger(n.Integer) : i)
                .OrderBy(i => i.AsString(), StringComparer.OrdinalIgnoreCase);
            var sorted = c.Has(1) && c.Bool(1) ? items.Reverse() : items;
            return ZValue.FromList(new ZList(sorted.ToList()));
        });
        F("dups", c =>
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return ZValue.FromList(new ZList(c.Value(0).AsList().Where(i => seen.Add(i.AsString()))));
        });
        F("countlist", c =>
        {
            var counts = new ZRecord();
            foreach (var item in c.Value(0).AsList())
            {
                var key = item.AsString();
                counts[key] = counts[key].AsInteger() + 1;
            }
            return ZValue.FromRecord(counts);
        });
        F("expandlist", c => string.Join(c.Has(1) ? c.Text(1) : " ", c.Value(0).AsList().Strings));
        // %sum and %db are in DatabaseFunctions (they also take a database column and a database record).
        F("addkey", c =>
        {
            var rec = c.Value(0).IsEmpty ? new ZRecord() : c.Value(0).AsRecord().Clone();
            for (var i = 1; i + 1 < c.Count; i += 2) rec[c.Text(i)] = c.Value(i + 1);
            if (c.Count == 2) foreach (var (k, v) in c.Value(1).AsRecord()) rec[k] = v;
            return ZValue.FromRecord(rec);
        });
        F("delkey", c =>
        {
            var rec = c.Value(0).AsRecord().Clone();
            rec.Remove(c.Text(1));
            return ZValue.FromRecord(rec);
        });
        F("iskey", c =>
        {
            var rec = RecordArg(c, 0);
            var index = rec.IndexOfKey(c.Text(1));
            if (index == 0 || !c.Engine.CmudBug(ZScriptEngine.CmudBugs.IskeyOrder, c.Frame)) return index;
            // cMUD 3.34 keeps tables in a SuperObject hash tree and %iskey counts along it, so the
            // number is the key's place in descending hash order, not its place in the table.
            var hash = SuperObjectHash(rec.Keys.ElementAt(index - 1));
            return 1 + rec.Keys.Count(k => SuperObjectHash(k) > hash);
        });
        F("isvalue", c =>
        {
            var rec = c.Value(0).AsRecord();
            var target = c.Text(1);
            var i = 0;
            foreach (var (_, v) in rec)
            {
                i++;
                if (string.Equals(v.AsString(), target, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return 0;
        });
        F("numkeys", c => RecordArg(c, 0).Count);
        F("dbkeys", c => ZValue.FromList(new ZList(c.Value(0).AsRecord().Keys)));
        F("dbvalues", c => ZValue.FromList(new ZList(c.Value(0).AsRecord().Values)));
        F("dbitems", c => ZValue.FromList(new ZList(c.Value(0).AsRecord().SelectMany(kv => new[] { ZValue.FromString(kv.Key), kv.Value }))));
        F("dbkey", c =>
        {
            var rec = c.Value(0).AsRecord();
            var n = c.Int(1);
            return n >= 1 && n <= rec.Count ? rec.At((int)n - 1).Key : ZValue.Empty;
        });
        F("expanddb", c =>
        {
            var delim = c.Has(1) ? c.Text(1) : "|";
            var valueDelim = c.Has(2) ? c.Text(2) : "=";
            return string.Join(delim, c.Value(0).AsRecord().Select(kv => kv.Key + valueDelim + kv.Value.AsString()));
        });
    }

    /// <summary>SuperObject's key hash, over the lower-cased key as cMUD stores table keys.</summary>
    private static uint SuperObjectHash(string key)
    {
        uint h = 0;
        foreach (var ch in key.ToLowerInvariant()) h = unchecked(h * 129 + ch + 0x9e370001);
        return h;
    }
}
