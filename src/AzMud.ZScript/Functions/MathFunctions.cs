using AzMud.ZScript.Runtime;

namespace AzMud.ZScript.Functions;

/// <summary>Arithmetic, logic and bit functions.</summary>
internal static partial class FunctionRegistrations
{
    private static void RegisterMath()
    {
        F("abs", c =>
        {
            var n = c.Value(0).AsNumber();
            return n.IsFloat ? Math.Abs(n.Float) : n.Integer == long.MinValue ? long.MaxValue : Math.Abs(n.Integer);
        });
        F("min", c => MinMax(c, max: false));
        F("max", c => MinMax(c, max: true));
        F("mod", c => c.Evaluator.Apply(Syntax.BinaryOp.Modulo, c.Value(0), c.Value(1), c.Frame));
        F("sqrt", c => Math.Sqrt(c.Value(0).AsDouble()));
        F("round", c =>
        {
            var v = c.Value(0).AsDouble();
            // Banker's rounding, as cMUD 3.34 (Delphi Round): %round(2.5) is 2 and %round(3.5) is 4.
            if (c.Has(1)) return Math.Round(v, (int)Math.Clamp(c.Int(1), 0, 15), MidpointRounding.ToEven);
            return (long)Math.Round(v, MidpointRounding.ToEven);
        });
        Ext("trunc", "Expression", c => c.Value(0).AsInteger(), "azMUD extension (zMUD compatibility): same as %int");
        // Rounded to 6 places in single precision, as cMUD 3.34 gives it: %norm(1.0/3.0) is 0.333332985639572.
        F("norm", c => (double)(float)Math.Round(c.Value(0).AsDouble(), 6));
        F("random", c =>
        {
            var rnd = c.Engine.Options.Random;
            if (!c.Has(0)) return rnd.Next(0, 100);
            long min = 0, max = c.Int(0);
            if (c.Has(1))
            {
                min = c.Int(0);
                max = c.Int(1);
            }
            if (max < min) (min, max) = (max, min);
            return rnd.NextInt64(min, max + 1);
        });
        F("if", c => c.Evaluator.IsTrue(c.Lazy(0), c.Frame) ? c.Lazy(1) : c.Lazy(2));
        F("case", c =>
        {
            var n = c.Lazy(0).AsInteger();
            return n >= 1 && n < c.Count ? c.Lazy((int)n) : ZValue.Empty;
        });
        F("switch", c =>
        {
            for (var i = 0; i + 1 < c.Count; i += 2)
                if (c.Evaluator.IsTrue(c.Lazy(i), c.Frame)) return c.Lazy(i + 1);
            return ZValue.Empty;
        });
        F("bitand", c => c.Int(0) & c.Int(1));
        F("bitor", c => c.Int(0) | c.Int(1));
        F("bitxor", c => c.Int(0) ^ c.Int(1));
        F("bitnot", c => ~c.Int(0));
        F("bitshift", c =>
        {
            var v = c.Int(0);
            var n = (int)Math.Clamp(c.Int(1), -63, 63);
            // A right shift is logical (cMUD 3.34: %bitshift(-1,-60) is 15).
            return n >= 0 ? v << n : (long)((ulong)v >> -n);
        });
        F("bitset", c =>
        {
            var v = c.Int(0);
            var bit = (int)Math.Clamp(c.Int(1, 1) - 1, 0, 63);
            var set = !c.Has(2) || c.Bool(2);
            return set ? v | (1L << bit) : v & ~(1L << bit);
        });
        F("bittest", c =>
        {
            var bit = (int)Math.Clamp(c.Int(1, 1) - 1, 0, 63);
            return B((c.Int(0) & (1L << bit)) != 0);
        });
    }

    /// <summary>%min/%max. A single argument that expands to a comma or | separated list is split (<c>%max(%replace(@l,"|",","))</c>).</summary>
    private static ZValue MinMax(FunctionContext c, bool max)
    {
        var values = new List<ZValue>();
        foreach (var v in c.ValuesFrom(0))
        {
            var s = v.AsString();
            if (!v.IsNumeric && (s.Contains(',') || s.Contains('|')))
            {
                foreach (var part in s.Split(',', '|'))
                {
                    var t = part.Trim();
                    var e = c.Engine.GetExpression(t);
                    values.Add(e is null ? ZValue.FromString(t) : c.Evaluator.Eval(e, c.Frame));
                }
            }
            else values.Add(v);
        }
        if (values.Count == 0) return ZValue.Null;
        var best = values[0];
        foreach (var v in values.Skip(1))
        {
            var cmp = Evaluator.Compare(v, best);
            if (max ? cmp > 0 : cmp < 0) best = v;
        }
        return best;
    }
}
