using System.Text;
using AzMud.Core.Model;
using AzMud.ZScript.Functions;
using AzMud.ZScript.Syntax;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// Evaluates expressions, expands text templates and pre-processes arguments according to their parameter kind.
/// </summary>
/// <remarks>
/// Operator semantics (docs/reference/zscript-language.md §5): "if all parameters of the operation are numeric,
/// then a numeric operation is used, otherwise a string operation is used". Integer operands give integer results
/// (<c>5/2</c> = 2); a float operand gives a float result. <c>+</c> concatenates when either side is not numeric.
/// A quoted literal is never numeric (cMUD 3.34). String comparisons are case-sensitive. <c>AND</c>/<c>OR</c>
/// short-circuit and give 1 or 0.
/// </remarks>
internal sealed class Evaluator
{
    private readonly ZScriptEngine _engine;

    public Evaluator(ZScriptEngine engine) => _engine = engine;

    /// <summary>The sub-expression values of the expression being evaluated (for %exp), or null.</summary>
    private ZValue?[]? _recording;

    // ================================================================== expressions

    public ZValue Eval(Expr expr, ExecutionFrame f) => Eval(expr, f, textContext: false);

    /// <summary>Evaluates an expression. In a text context, inline functions (#VARFUNC) return their expanded text.</summary>
    public ZValue Eval(Expr expr, ExecutionFrame f, bool textContext)
    {
        StackGuard.Ensure();
        switch (expr)
        {
            case LiteralExpr l:
                return l.Value;
            case ConstantWordExpr cw:
                return ZValue.FromBool(cw.Value);
            case WordExpr w:
                return ZValue.FromString(w.Word);
            case TemplateExpr t:
                return TemplateValue(t.Template, f);
            case ConcatExpr c:
                var sb = new StringBuilder();
                foreach (var part in c.Parts) sb.Append(Eval(part, f, textContext: true).AsString());
                return ZValue.FromString(sb.ToString());
            case UnaryExpr u:
                return Unary(u.Op, Eval(u.Operand, f));
            case BinaryExpr b:
                return Binary(b, f);
            case SubExpressionExpr se:
            {
                var value = Eval(se.Inner, f);
                if (_recording is { } rec && se.Index < rec.Length) rec[se.Index] = value;
                return value;
            }
            case RecordedExpr re:
            {
                var saved = _recording;
                var values = new ZValue?[re.Count + 1];
                _recording = values;
                try
                {
                    var value = Eval(re.Inner, f, textContext);
                    values[0] = value;
                    f.RecordExpression(values);
                    return value;
                }
                finally
                {
                    _recording = saved;
                }
            }
            case VariableExpr v when v.Path.Length > 0 && char.IsAsciiDigit(v.Path[0]):
                return ReadRecordNumber(v, f, textContext);
            case VariableExpr v:
                return ApplyKeys(ReadVariable(v.Path, f, textContext), v.Keys, f);
            case DbFieldExpr { MidWord: true } db when !_engine.CmudBug(ZScriptEngine.CmudBugs.AmpersandFields, f):
                return ZValue.FromString("&" + db.Field + KeysText(db.Keys, f)); // R&D is text
            case DbFieldExpr db:
                // With no database open &field is "" (cMUD 3.34); an unknown field stays as written.
                return ScriptServices.For(_engine).Database.TryGetField(db.Field, out var field)
                    ? ApplyKeys(field, db.Keys, f)
                    : ScriptServices.For(_engine).Database.Open.Count == 0 ? ZValue.Empty
                    : ZValue.FromString("&" + db.Field + KeysText(db.Keys, f));
            case IndirectVariableExpr iv:
                return ApplyKeys(ReadVariable(Render(iv.Name, f).Trim(), f, textContext), iv.Keys, f);
            case LocalExpr lo when textContext && !f.HasLocals:
                // Text with no locals in reach ("say costs $text" typed at the command line): kept as written. cMUD
                // expands only the locals a script defines.
                return ZValue.FromString("$" + lo.Name + KeysText(lo.Keys, f));
            case LocalExpr lo:
                return ApplyKeys(ReadLocal(lo.Name, f), lo.Keys, f);
            case ParamExpr p:
                return ReadParam(p.Index, p.Rest, f);
            case PredefinedExpr { Name: "gmcp" } gm:
                // %gmcp.char.vitals.hp: only the packages on the literal path are decoded; a missing key is empty.
                return ApplyTableKeys(_engine.Predefined.Gmcp(f, LiteralPath(gm.Keys)), gm.Keys, f);
            case PredefinedExpr { Name: "gmcp_errors" } ge:
                return ApplyTableKeys(_engine.Predefined.Get(ge.Name, f), ge.Keys, f);
            case PredefinedExpr pd:
                return ApplyKeys(_engine.Predefined.Get(pd.Name, f), pd.Keys, f);
            case FunctionCallExpr fc:
                return ApplyKeys(CallBuiltin(fc, f), fc.Keys, f);
            case UserFunctionCallExpr uf:
                return ApplyKeys(_engine.CallUserFunction(uf.Path, uf.Args, f, textContext), uf.Keys, f);
            default:
                throw new ZScriptRuntimeException($"Cannot evaluate {expr.GetType().Name}");
        }
    }

    /// <summary>
    /// Keys into a data table (<c>%gmcp</c>): as <see cref="ApplyKeys"/>, but a key that is not there gives an empty
    /// value rather than the text of the rest of the chain.
    /// </summary>
    private ZValue ApplyTableKeys(ZValue value, IReadOnlyList<KeySegment> keys, ExecutionFrame f)
    {
        for (var i = 0; i < keys.Count; i++)
        {
            if (value.Kind == ZValueKind.Null) return ZValue.Null;
            value = ApplyKeys(value, [keys[i]], f);
        }
        return value;
    }

    /// <summary>The leading literal keys of a key chain (<c>.char.vitals.hp</c>), or null when it starts with a dynamic key.</summary>
    private static List<string>? LiteralPath(IReadOnlyList<KeySegment> keys)
    {
        List<string>? path = null;
        foreach (var k in keys)
        {
            if (k.Literal is null || k.Args is not null) break;
            (path ??= new()).Add(k.Literal);
        }
        return path;
    }

    /// <summary>
    /// %expand(text, N): how many more variable lookups may run (cMUD's ExpandLimit). At 1 a variable gives its stored
    /// text; above 1 the lookup uses one up and the variable is read as usual. 0 means no limit.
    /// </summary>
    internal int ExpandBudget { get; set; }

    private ZValue ReadVariable(string path, ExecutionFrame f, bool textContext)
    {
        var v = _engine.Variables.Find(path, f);
        if (v is null) return ZValue.Null;
        if (ExpandBudget == 1) return ZValue.FromString(v.Value ?? "");
        if (ExpandBudget > 1)
        {
            ExpandBudget--;
            try
            {
                return ReadVariableValue(v, f, textContext);
            }
            finally
            {
                ExpandBudget++;
            }
        }
        return ReadVariableValue(v, f, textContext);
    }

    /// <summary>True when stored text holds the variable or parameter character: cMUD expands a String (expanded) value again only then.</summary>
    private bool HasReferences(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        var s = _engine.Profile.Syntax;
        return value.IndexOf(s.VariableChar) >= 0 || value.IndexOf(s.ParamChar) >= 0;
    }

    private ZValue ReadVariableValue(Variable v, ExecutionFrame f, bool textContext)
    {
        return v.Type switch
        {
            // azMUD expression variable: evaluated on each read.
            VariableType.Expression => _engine.CallVariableFunction(v, [], f, textContext),
            // cMUD "String (expanded)": @var and %func() in the value are expanded on each read.
            VariableType.ExpandedString => HasReferences(v.Value) ? _engine.CallVariableFunction(v, [], f, textContext: true) : _engine.Variables.Read(v),
            // cMUD reads Auto (and non-numeric Integer/Float) values by their look: see VariableStore.ClassifyAuto.
            VariableType.Auto or VariableType.Integer or VariableType.Float => _engine.CallVariableFunction(v, [], f, textContext),
            _ => _engine.Variables.Read(v),
        };
    }

    /// <summary>
    /// <c>@20.Hit</c>, <c>@19eq</c>: a record of the database module (cMUD: "you cannot use variable names that start
    /// with a number when also using the Database Module"). Without an open database the text is kept.
    /// </summary>
    private ZValue ReadRecordNumber(VariableExpr v, ExecutionFrame f, bool textContext)
    {
        if (_engine.Variables.Find(v.Path, f) is not null) return ApplyKeys(ReadVariable(v.Path, f, textContext), v.Keys, f);
        if (ScriptServices.For(_engine).Database.TryGetRecord(v.Path, out var record)) return ApplyKeys(record, v.Keys, f);
        return ZValue.FromString("@" + v.Path + KeysText(v.Keys, f));
    }

    /// <summary>The key segments as text (<c>.key</c>, <c>.method(args)</c>), for references that are kept literally.</summary>
    private string KeysText(IReadOnlyList<KeySegment> keys, ExecutionFrame f, bool withArgs = true)
    {
        if (keys.Count == 0) return "";
        var sb = new StringBuilder();
        foreach (var k in keys)
        {
            sb.Append('.').Append(k.Literal ?? Eval(k.Dynamic!, f).AsString());
            if (withArgs && k.ArgsText is { } args) sb.Append('(').Append(Render(_engine.GetTemplate(args), f)).Append(')');
        }
        return sb.ToString();
    }

    public ZValue ReadLocal(string name, ExecutionFrame f)
    {
        if (f.TryGetLocal(name, out var value)) return value;
        // $RRGGBB colours (#CW $FF8000) look like locals.
        if (name.Length == 6 && name.All(char.IsAsciiHexDigit)) return "$" + name;
        _engine.WarnOnce("local:" + name, $"Local variable ${name} is not defined");
        return ZValue.Null;
    }

    public static ZValue ReadParam(int index, bool rest, ExecutionFrame f)
    {
        var args = f.Args;
        if (rest)
        {
            if (f.RestArgs is { } r) return index < r.Count ? r[index] : "";
            if (index >= args.Count) return "";
            return string.Join(' ', args.Skip(Math.Max(1, index)));
        }
        // In a pattern trigger, %0 is the captured text, not the whole match (cMUD 3.34: empty for a pattern without
        // parentheses, %1 for ^PT2 (*)$). With several captures they are joined with spaces, as an alias's %0.
        if (index == 0 && f.Context.Source is Trigger { TriggerType: TriggerConditionType.Pattern, PatternType: TriggerPatternType.ZMud })
            return string.Join(' ', args.Skip(1));
        return index < args.Count ? ZValue.FromString(args[index]) : ZValue.Empty;
    }

    /// <summary>
    /// Applies <c>.key</c> segments: record fields, list items (1-based), nested to any depth, and the properties and
    /// methods of objects (<c>@row.Item("Title")</c>, <c>@u.Get</c>).
    /// </summary>
    public ZValue ApplyKeys(ZValue value, IReadOnlyList<KeySegment> keys, ExecutionFrame f)
    {
        if (keys.Count == 0) return value;
        var original = value;
        for (var i = 0; i < keys.Count; i++)
        {
            var k = keys[i];
            var key = k.Literal ?? Eval(k.Dynamic!, f).AsString();
            if (value.AsObject() is { } obj)
            {
                value = obj.Get(key, ObjectPaths.Arguments(this, k, f));
                continue;
            }
            if (TryGetMember(value, key, out var member))
            {
                if (k.ArgsText is null)
                {
                    value = member;
                    continue;
                }
                // "@rec.name(s)" on a record: the parentheses are text.
                return ZValue.FromString(member.AsString() + "(" + Render(_engine.GetTemplate(k.ArgsText), f) + ")" + KeysText(keys.Skip(i + 1).ToList(), f));
            }
            // Not a record or list. cMUD 3.34: a value with a key it does not have is "" (@zv.x with zv = hi), and an
            // empty or undefined one keeps the key as text without a method's arguments (@nomsg.Add(2,3) is ".Add").
            return original.IsEmpty ? ZValue.FromString(KeysText(keys, f, withArgs: false)) : ZValue.Empty;
        }
        return value;
    }

    /// <summary>Reads a record field or a (1-based) list item.</summary>
    public static bool TryGetMember(ZValue value, string key, out ZValue member)
    {
        member = ZValue.Null;
        if (value.Kind == ZValueKind.Record || value.LooksLikeRecord)
        {
            member = value.AsRecord()[key];
            return true;
        }
        if (int.TryParse(key, out var index) && (value.Kind == ZValueKind.List || value.LooksLikeList || value.Kind == ZValueKind.String && !value.IsEmpty))
        {
            var list = value.AsList();
            member = index >= 1 && index <= list.Count ? list[index - 1] : ZValue.Null;
            return true;
        }
        return false;
    }

    private ZValue CallBuiltin(FunctionCallExpr fc, ExecutionFrame f)
    {
        var info = fc.Function;
        if (info is null)
        {
            _engine.WarnOnce("func:" + fc.Name, $"Unknown function %{fc.Name}");
            return ZValue.Null;
        }
        if (info.Handler is null)
        {
            _engine.WarnOnce("func:" + info.Name, info.Status == Commands.ImplementationStatus.NotApplicable
                ? $"%{info.Name} is not supported on this platform: {info.Note}"
                : $"%{info.Name} is not implemented yet");
            return ZValue.Null;
        }
        return info.Handler(new FunctionContext(_engine, this, f, info, fc.Args));
    }

    // ================================================================== operators

    public static ZValue Unary(UnaryOp op, ZValue v)
    {
        if (op == UnaryOp.Not) return ZValue.FromBool(!v.AsBool());
        var n = v.AsNumber();
        return n.IsFloat ? ZValue.FromFloat(-n.Float) : ZValue.FromInteger(unchecked(-n.Integer));
    }

    private ZValue Binary(BinaryExpr b, ExecutionFrame f)
    {
        // abc+1+2: cMUD 3.34 joined the numbers when it compiled the line ("abc3"); left to right it is "abc12".
        if (b.Unfolded is { } unfolded && !_engine.CmudBug(ZScriptEngine.CmudBugs.FoldSums, f)) return Eval(unfolded, f);
        switch (b.Op)
        {
            // When the left side decides, cMUD 3.34 gives the left side itself: `abc or 0` is abc, `"" and 1` is "".
            case BinaryOp.And:
            {
                var l = Eval(b.Left, f);
                return IsTrue(l, f) ? ZValue.FromBool(IsTrue(Eval(b.Right, f), f)) : l;
            }
            case BinaryOp.Or:
            {
                var l = Eval(b.Left, f);
                return IsTrue(l, f) ? l : ZValue.FromBool(IsTrue(Eval(b.Right, f), f));
            }
            case BinaryOp.Match or BinaryOp.NotMatch:
            {
                // cMUD 3.34: =~ gives the position of the match (1-based), 0 when it does not match.
                var position = Match(Eval(b.Left, f).AsString(), Eval(b.Right, f).AsString(), f);
                return b.Op == BinaryOp.Match ? ZValue.FromInteger(position) : ZValue.FromBool(position == 0);
            }
            case not (BinaryOp.Xor or BinaryOp.And or BinaryOp.Or) when IsQuotedLiteral(b.Left) || IsQuotedLiteral(b.Right):
                return ApplyQuoted(b, Eval(b.Left, f), Eval(b.Right, f), RulesAt(f));
        }
        return Apply(b.Op, Eval(b.Left, f), Eval(b.Right, f), f);
    }

    /// <summary>
    /// <see cref="Apply(BinaryOp, ZValue, ZValue, OperatorRules)"/> with the operator rules of the script at
    /// <paramref name="f"/> (the cMUD Compatibility switches), and cMUD 3.34's big-number arithmetic when that switch is on.
    /// </summary>
    public ZValue Apply(BinaryOp op, ZValue l, ZValue r, ExecutionFrame f)
    {
        if (op is BinaryOp.Add or BinaryOp.Subtract or BinaryOp.Multiply
            && l.TryGetNumber(out var ln) && !ln.IsFloat && r.TryGetNumber(out var rn) && !rn.IsFloat
            && _engine.CmudBug(ZScriptEngine.CmudBugs.BigNumbers, f))
            return CmudBigInteger(op, ln.Integer, rn.Integer);
        return Apply(op, l, r, RulesAt(f));
    }

    /// <summary>The operator rules for the script at <paramref name="f"/>: cMUD 3.34's where its switches are on.</summary>
    public OperatorRules RulesAt(ExecutionFrame? f) => new(
        _engine.CmudBug(ZScriptEngine.CmudBugs.CaseCompare, f),
        _engine.CmudBug(ZScriptEngine.CmudBugs.DivideByZero, f),
        _engine.CmudBug(ZScriptEngine.CmudBugs.TextSubtract, f));

    /// <summary>
    /// cMUD 3.34's whole-number arithmetic: a result beyond 2^53 is worked out in floating point (so it loses its low
    /// digits), one beyond 2^63 is 0, and the digits past the 17th print as zeros.
    /// </summary>
    private static ZValue CmudBigInteger(BinaryOp op, long i, long j)
    {
        var exact = op switch { BinaryOp.Add => (Int128)i + j, BinaryOp.Subtract => (Int128)i - j, _ => (Int128)i * j };
        if (Int128.Abs(exact) <= 1L << 53) return ZValue.FromInteger((long)exact);
        double x = i, y = j;
        var d = op switch { BinaryOp.Add => x + y, BinaryOp.Subtract => x - y, _ => x * y };
        if (Math.Abs(d) >= 9223372036854775808.0) return ZValue.FromInteger(0);
        var a = Math.Abs(d);
        var e = (int)Math.Floor(Math.Log10(a));
        var m = a / Math.Pow(10, e);
        var sb = new System.Text.StringBuilder(d < 0 ? "-" : "");
        for (var k = 0; k <= e; k++)
        {
            if (k >= 17) { sb.Append('0'); continue; }
            var digit = (int)Math.Floor(m);
            sb.Append((char)('0' + digit));
            m = (m - digit) * 10;
        }
        return ZValue.FromString(sb.ToString());
    }

    private static bool IsQuotedLiteral(Expr e) => e switch
    {
        LiteralExpr l => l.IsQuoted,
        SubExpressionExpr s => IsQuotedLiteral(s.Inner),
        _ => false,
    };

    /// <summary>
    /// An operator with a quoted literal operand: the literal is text, never a number (cMUD 3.34). Comparisons compare the
    /// text (a number literal as written: <c>"2"=2.0</c> is 0), <c>+</c> concatenates (<c>1+"2"</c> is 12), and the other
    /// arithmetic operators read the literal as 0 (<c>"2"*"3"</c> and <c>"10"/"4"</c> are 0).
    /// </summary>
    private static ZValue ApplyQuoted(BinaryExpr b, ZValue l, ZValue r, OperatorRules rules)
    {
        static string Text(Expr e, ZValue v) => e is LiteralExpr { SourceText: { } s } ? s : v.AsString();
        static ZNumber Number(Expr e, ZValue v) => IsQuotedLiteral(e) ? new ZNumber(0) : v.AsNumber();
        if (b.Op == BinaryOp.Add) return ZValue.FromString(l.AsString() + r.AsString());
        if (b.Op is BinaryOp.Equal or BinaryOp.NotEqual or BinaryOp.Less or BinaryOp.Greater or BinaryOp.LessOrEqual or BinaryOp.GreaterOrEqual)
        {
            var cmp = string.Compare(Text(b.Left, l), Text(b.Right, r), rules.TextComparison);
            return ZValue.FromBool(b.Op switch
            {
                BinaryOp.Equal => cmp == 0,
                BinaryOp.NotEqual => cmp != 0,
                BinaryOp.Less => cmp < 0,
                BinaryOp.Greater => cmp > 0,
                BinaryOp.LessOrEqual => cmp <= 0,
                _ => cmp >= 0,
            });
        }
        if (b.Op == BinaryOp.Subtract && IsQuotedLiteral(b.Right) && rules.TextOnRightIsZero) return ZValue.FromInteger(0); // 7-"2" is 0
        return Arith(b.Op, Number(b.Left, l), Number(b.Right, r), rules);
    }

    /// <summary>Applies a binary operator to two values, by cMUD 3.34's rules.</summary>
    public static ZValue Apply(BinaryOp op, ZValue l, ZValue r) => Apply(op, l, r, OperatorRules.Cmud);

    /// <summary>Applies a binary operator to two values.</summary>
    public static ZValue Apply(BinaryOp op, ZValue l, ZValue r, OperatorRules rules)
    {
        switch (op)
        {
            case BinaryOp.Xor:
                return ZValue.FromBool(l.AsBool() ^ r.AsBool());
            case BinaryOp.And:
                return ZValue.FromBool(l.AsBool() && r.AsBool());
            case BinaryOp.Or:
                return ZValue.FromBool(l.AsBool() || r.AsBool());
            case BinaryOp.Equal:
                return ZValue.FromBool(CompareOperands(l, r, rules) == 0);
            case BinaryOp.NotEqual:
                return ZValue.FromBool(CompareOperands(l, r, rules) != 0);
            case BinaryOp.Less:
                return ZValue.FromBool(CompareOperands(l, r, rules) < 0);
            case BinaryOp.Greater:
                return ZValue.FromBool(CompareOperands(l, r, rules) > 0);
            case BinaryOp.LessOrEqual:
                return ZValue.FromBool(CompareOperands(l, r, rules) <= 0);
            case BinaryOp.GreaterOrEqual:
                return ZValue.FromBool(CompareOperands(l, r, rules) >= 0);
            case BinaryOp.Add:
                if (!l.TryGetNumber(out var la) || !r.TryGetNumber(out var ra))
                    return ZValue.FromString(l.AsString() + r.AsString());
                return Arith(op, la, ra, rules);
            case BinaryOp.Subtract when !r.IsNumeric && rules.TextOnRightIsZero:
                return ZValue.FromInteger(0); // cMUD 3.34: 5-abc is 0 (abc-5 is -5)
        }
        return Arith(op, l.AsNumber(), r.AsNumber(), rules);
    }

    private static ZValue Arith(BinaryOp op, ZNumber a, ZNumber b, OperatorRules rules)
    {
        if (op is BinaryOp.Divide or BinaryOp.Modulo && (b.IsFloat ? b.AsDouble == 0 : b.Integer == 0) && !rules.DivideByZeroIsZero)
            throw new ZScriptRuntimeException("division by zero");
        if (a.IsFloat || b.IsFloat)
        {
            double x = a.AsDouble, y = b.AsDouble;
            return op switch
            {
                BinaryOp.Add => ZValue.FromFloat(x + y),
                BinaryOp.Subtract => ZValue.FromFloat(x - y),
                BinaryOp.Multiply => ZValue.FromFloat(x * y),
                // Dividing by zero gives 0, as cMUD 3.34 does (5/0, 5\0 and 5.0/0 are 0).
                BinaryOp.Divide => y == 0 ? ZValue.FromInteger(0) : ZValue.FromFloat(x / y),
                BinaryOp.Modulo => y == 0 ? ZValue.FromInteger(0) : ZValue.FromFloat(x % y),
                _ => ZValue.Null,
            };
        }
        long i = a.Integer, j = b.Integer;
        return op switch
        {
            BinaryOp.Add => ZValue.FromInteger(unchecked(i + j)),
            BinaryOp.Subtract => ZValue.FromInteger(unchecked(i - j)),
            BinaryOp.Multiply => ZValue.FromInteger(unchecked(i * j)),
            BinaryOp.Divide => j == 0 ? ZValue.FromInteger(0) : ZValue.FromInteger(j == -1 ? unchecked(-i) : i / j),
            BinaryOp.Modulo => j == 0 ? ZValue.FromInteger(0) : ZValue.FromInteger(j == -1 ? 0 : i % j),
            _ => ZValue.Null,
        };
    }

    /// <summary>
    /// The comparison operators: numerically when both values are numeric, else as strings, ignoring case unless cMUD
    /// 3.34's rule is on (there <c>abc=ABC</c> is 0, and <c>"a"&lt;"B"</c> is 0).
    /// </summary>
    public static int CompareOperands(ZValue l, ZValue r, OperatorRules rules)
    {
        if (l.TryGetNumber(out var a) && r.TryGetNumber(out var b))
        {
            if (!a.IsFloat && !b.IsFloat) return a.Integer.CompareTo(b.Integer);
            return a.AsDouble.CompareTo(b.AsDouble);
        }
        return string.Compare(l.AsString(), r.AsString(), rules.TextComparison);
    }

    /// <summary>Orders values (sorting, %min/%max): numerically when both are numeric, else as case-insensitive strings.</summary>
    public static int Compare(ZValue l, ZValue r)
    {
        if (l.TryGetNumber(out var a) && r.TryGetNumber(out var b))
        {
            if (!a.IsFloat && !b.IsFloat) return a.Integer.CompareTo(b.Integer);
            return a.AsDouble.CompareTo(b.AsDouble);
        }
        return string.Compare(l.AsString(), r.AsString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary><c>=~</c>: matches a zScript pattern, saving captures for <c>%pat</c>. Returns the 1-based match position, or 0.</summary>
    private int Match(string text, string pattern, ExecutionFrame f)
    {
        var regex = _engine.Patterns.CompileZMud(pattern, caseSensitive: false);
        var m = regex.Match(text);
        if (!m.Success) return 0;
        var captures = new List<string>();
        for (var g = 0; g < m.Groups.Count; g++)
        {
            var group = m.Groups[g];
            if (!int.TryParse(group.Name, out var n)) continue;
            while (captures.Count <= n) captures.Add("");
            captures[n] = group.Success ? group.Value : "";
        }
        f.PatCaptures = captures;
        _engine.AssignPatternCaptures(m, f);
        return m.Index + 1;
    }

    // ================================================================== templates

    /// <summary>
    /// Expands a template. In argument context (<paramref name="mud"/> false) quotes and braces of pieces are
    /// removed; in MUD text they are kept.
    /// </summary>
    public string Render(TextTemplate t, ExecutionFrame f, bool mud = false)
    {
        var parts = t.Parts;
        if (parts.Count == 1 && parts[0] is LiteralPart only) return only.Text;
        var sb = new StringBuilder();
        RenderInto(sb, t, f, mud);
        return sb.ToString();
    }

    private void RenderInto(StringBuilder sb, TextTemplate t, ExecutionFrame f, bool mud)
    {
        foreach (var part in t.Parts)
        {
            switch (part)
            {
                case LiteralPart l:
                    sb.Append(l.Text);
                    break;
                case QuotedPart q:
                    if (mud) sb.Append('"').Append(q.Content.Replace("\"", "\"\"")).Append('"');
                    else sb.Append(q.Content);
                    break;
                case BracedPart b:
                    if (mud) sb.Append('{');
                    RenderInto(sb, b.Inner, f, mud);
                    if (mud) sb.Append('}');
                    break;
                case ExprPart { Expression: DbFieldExpr db } when mud && ScriptServices.For(_engine).Database.Open.Count == 0:
                    // Text sent to the MUD keeps &xxx when no database is open (cMUD 3: "keeps &xxx text").
                    sb.Append('&').Append(db.Field).Append(KeysText(db.Keys, f));
                    break;
                case ExprPart { Expression: VariableExpr v } when mud && IsUndefined(v, f):
                    // Text sent to the MUD keeps an @name that is no variable, as cMUD does: "say someone@example.com" sends
                    // just that (a #command's arguments still expand it to nothing).
                    sb.Append(_engine.Profile.Syntax.VariableChar).Append(v.Path).Append(KeysText(v.Keys, f));
                    break;
                case ExprPart e:
                    _templateDepth++;
                    try
                    {
                        sb.Append(Eval(e.Expression, f, textContext: true).AsString());
                    }
                    finally
                    {
                        _templateDepth--;
                    }
                    break;
            }
        }
    }

    /// <summary>No variable (local or session) and no function answers to <paramref name="v"/>'s name.</summary>
    private bool IsUndefined(VariableExpr v, ExecutionFrame f) =>
        v.Path.Length > 0 && !char.IsAsciiDigit(v.Path[0]) && _engine.Variables.Find(v.Path, f) is null && _engine.FindFunction(v.Path, f) is null;

    /// <summary>The value of a template: the typed value of a single reference, else the expanded string.</summary>
    /// <summary>
    /// True while a reference inside text is evaluated (<c>#WRITE 1 {[%literal(@x)]}</c>), as opposed to an expression
    /// (<c>zr = %literal(@x)</c>). cMUD 3.34's %literal and %expand(text,-1) differ between the two.
    /// </summary>
    public bool InText => _templateDepth > 0;

    private int _templateDepth;

    public ZValue TemplateValue(TextTemplate t, ExecutionFrame f)
    {
        if (t.SingleExpression is { } single)
        {
            _templateDepth++;
            try
            {
                return Eval(single, f, textContext: true);
            }
            finally
            {
                _templateDepth--;
            }
        }
        if (t.Parts is [BracedPart b]) return BracedValue(b.Inner, f);
        return ZValue.FromString(Render(t, f));
    }

    /// <summary>
    /// cMUD 3.34 expands the result of a function call again when it is stored (<c>zr = %upper("@zv")</c> stores zv's
    /// value, <c>zr = %upper("%1")</c> stores ""), and trims its end. Only with that switch on.
    /// </summary>
    public ZValue ReexpandStored(Arg a, ZValue value, ExecutionFrame f)
    {
        if (a.Form != ArgForm.Bare || a.Expression is not FunctionCallExpr { Keys.Count: 0 } || value.Kind != ZValueKind.String
            || !_engine.CmudBug(ZScriptEngine.CmudBugs.ReexpandResults, f)) return value;
        return ZValue.FromString(Render(_engine.GetTemplate(value.AsString()), f).TrimEnd());
    }

    /// <summary>The value of <c>{...}</c>: its contents, or cMUD 3.34's list-in-place result when that switch is on.</summary>
    private ZValue BracedValue(TextTemplate inner, ExecutionFrame f) =>
        ListInPlace(inner, f) is { } inPlace ? ZValue.FromString(inPlace) : TemplateValue(inner, f);

    /// <summary>
    /// cMUD 3.34's list aliasing: a braced string list with a keyed reference among its items (<c>{X|@t.hp}</c>,
    /// <c>{X|@list.1}</c>) adds the other items to that member in place, so the member becomes <c>50|X</c> and so does
    /// the list. Null when the switch is off or the braces are not such a list.
    /// </summary>
    private string? ListInPlace(TextTemplate inner, ExecutionFrame f)
    {
        if (!inner.Parts.Any(p => p is LiteralPart l && l.Text.Contains('|'))) return null;
        var items = new List<List<TextPart>> { new() };
        foreach (var part in inner.Parts)
        {
            if (part is not LiteralPart l)
            {
                items[^1].Add(part);
                continue;
            }
            var pieces = l.Text.Split('|');
            for (var i = 0; i < pieces.Length; i++)
            {
                if (i > 0) items.Add([]);
                if (pieces[i].Length > 0) items[^1].Add(new LiteralPart(pieces[i]));
            }
        }
        var refIndex = items.FindIndex(p => p is [ExprPart { Expression: VariableExpr { Keys.Count: > 0 } }]);
        if (refIndex < 0 || !_engine.CmudBug(ZScriptEngine.CmudBugs.ListInPlace, f)) return null;
        var target = (VariableExpr)((ExprPart)items[refIndex][0]).Expression;
        var list = new ZList();
        list.Add(Eval(target, f));
        for (var i = 0; i < items.Count; i++)
            if (i != refIndex) list.Add(ZValue.FromString(Render(new TextTemplate(items[i]), f)));
        var value = ZValue.FromList(list);
        _engine.Interpreter.AssignTarget(target.Path + KeysText(target.Keys, f), value, f);
        return value.AsString();
    }

    // ================================================================== command arguments

    /// <summary>A text-kind argument (String, Name, List...): expanded, not evaluated; quoted text literal.</summary>
    public string ArgText(Arg a, ExecutionFrame f) => a.Form switch
    {
        ArgForm.Value => a.Raw,
        ArgForm.Quoted => ScriptParser.DecodeQuoted(a.Content, 0, a.Content.Length),
        ArgForm.Brace => ListInPlace(a.ContentTemplate, f) ?? Render(a.ContentTemplate, f),
        ArgForm.Paren => ParenWord(a.Content, f).AsString(),
        _ => InBareArg(a, true, () => RenderParenWords(a.Raw, f) is { } text ? ZValue.FromString(text) : ZValue.FromString(Render(a.Template, f))).AsString(),
    };

    /// <summary>
    /// A <c>(...)</c> word in a command's text argument: its value as an expression (cMUD 3.34: <c>#SHOW (1+2)</c> shows
    /// 3), or the text inside when it is no expression (<c>#SHOW (abc)</c> shows abc).
    /// </summary>
    private ZValue ParenWord(string inner, ExecutionFrame f) =>
        _engine.GetExpression(inner) is { } e ? Eval(e, f) : ZValue.FromString(Render(_engine.GetTemplate(inner), f));

    /// <summary>
    /// Renders bare command text in which <c>(...)</c> groups that stand alone as words (space or the text's ends on both
    /// sides, outside quotes and braces) are worked out, as cMUD does: <c>#SHOW a (1+2) b</c> shows <c>a 3 b</c>. Null
    /// when there is no such group. A group joined to other text is a parse error in cMUD; azMUD keeps it as text.
    /// </summary>
    private string? RenderParenWords(string raw, ExecutionFrame f)
    {
        if (raw.IndexOf('(') < 0) return null;
        var escape = _engine.Profile.Syntax.EscapeChar;
        List<(int Start, int End)>? groups = null;
        var quoted = false;
        var braces = 0;
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (c == escape && !quoted)
            {
                i++;
                continue;
            }
            if (c == '"' && braces == 0) quoted = !quoted;
            else if (quoted) continue;
            else if (c == '{') braces++;
            else if (c == '}' && braces > 0) braces--;
            else if (c == '(' && braces == 0 && (i == 0 || char.IsWhiteSpace(raw[i - 1])))
            {
                var depth = 0;
                var inQuote = false;
                var j = i;
                for (; j < raw.Length; j++)
                {
                    var d = raw[j];
                    if (d == '"') inQuote = !inQuote;
                    else if (inQuote) continue;
                    else if (d == '(') depth++;
                    else if (d == ')' && --depth == 0) break;
                }
                if (j < raw.Length && (j + 1 == raw.Length || char.IsWhiteSpace(raw[j + 1])))
                {
                    (groups ??= new()).Add((i, j));
                    i = j;
                }
            }
        }
        if (groups is null) return null;
        var sb = new System.Text.StringBuilder();
        var at = 0;
        foreach (var (start, end) in groups)
        {
            if (start > at) sb.Append(Render(_engine.GetTemplate(raw[at..start]), f));
            sb.Append(ParenWord(raw[(start + 1)..end], f).AsString());
            at = end + 1;
        }
        if (at < raw.Length) sb.Append(Render(_engine.GetTemplate(raw[at..]), f));
        return sb.ToString();
    }

    /// <summary>Like <see cref="ArgText"/> but keeps the type of a single reference (e.g. a list variable).</summary>
    public ZValue ArgValue(Arg a, ExecutionFrame f, bool commandArg = true) => a.Form switch
    {
        ArgForm.Value => ZValue.FromString(a.Raw),
        ArgForm.Quoted => ZValue.FromString(ArgText(a, f)),
        ArgForm.Brace => BracedValue(a.ContentTemplate, f),
        ArgForm.Paren when commandArg => ParenWord(a.Content, f),
        _ => InBareArg(a, commandArg, () => commandArg && RenderParenWords(a.Raw, f) is { } text ? ZValue.FromString(text) : TemplateValue(a.Template, f)),
    };

    /// <summary>
    /// An expression-kind argument: <c>(expr)</c> and bare words are evaluated, <c>{...}</c> is expanded but not
    /// evaluated, and <c>"..."</c> is literal.
    /// </summary>
    public ZValue ArgExpr(Arg a, ExecutionFrame f, bool commandArg = true)
    {
        switch (a.Form)
        {
            case ArgForm.Value:
                return ZValue.FromString(a.Raw);
            case ArgForm.Quoted:
            case ArgForm.Brace:
                return ArgValue(a, f, commandArg);
            case ArgForm.Paren:
                if (a.Expression is { } pe)
                {
                    var value = Eval(pe, f);
                    if (pe is not RecordedExpr) f.RecordExpression([value]); // (expr) arguments: %exp is its value
                    return value;
                }
                // Not an expression: the text inside the parentheses (cMUD 3.34: zr = (1 & 0) stores "1 & 0").
                return ZValue.FromString(Render(_engine.GetTemplate(a.Content), f));
            default:
                if (a.Expression is { } e) return InBareArg(a, commandArg, () => Eval(e, f));
                return ArgValue(a, f, commandArg);
        }
    }

    public bool ArgBool(Arg a, ExecutionFrame f)
    {
        _conditionDepth++;
        try
        {
            return IsTrue(ArgExpr(a, f), f);
        }
        finally
        {
            _conditionDepth--;
        }
    }

    /// <summary>
    /// The truth of a condition's value: any value but 0 and "" is true. A profile that opts in to cMUD 3.34's bug
    /// (<see cref="ZScriptEngine.CmudBugs.Truth32"/>) tests only the low 32 bits of a whole number, so 4294967296 is false.
    /// </summary>
    public bool IsTrue(ZValue v, ExecutionFrame f) =>
        _engine.CmudBug(ZScriptEngine.CmudBugs.Truth32, f) && v.Kind is ZValueKind.Integer or ZValueKind.String && v.IsInteger
            ? unchecked((int)v.AsInteger()) != 0
            : v.AsBool();

    /// <summary>True while a condition (#IF, #WHILE...) is evaluated: cMUD 3.34's %literal keeps its text there.</summary>
    public bool InCondition => _conditionDepth > 0;

    private int _conditionDepth;

    /// <summary>A raw-kind argument (Pattern, Literal, VarName...): the text inside braces/quotes, unexpanded.</summary>
    public static string ArgRaw(Arg a) => a.Form switch
    {
        ArgForm.Quoted => ScriptParser.DecodeQuoted(a.Content, 0, a.Content.Length),
        ArgForm.Brace => a.Content,
        _ => a.Raw,
    };

    /// <summary>Evaluates an argument according to its declared kind.</summary>
    public ZValue ArgByKind(Arg a, ExecutionFrame f) => a.Kind switch
    {
        var k when k.IsExpression() => ArgExpr(a, f),
        var k when k.IsRaw() => ZValue.FromString(ArgRaw(a)),
        _ => ArgValue(a, f),
    };

    // ================================================================== function arguments

    /// <summary>Evaluates a function argument according to a parameter kind.</summary>
    public ZValue FuncArgValue(FuncArg a, ParamKind kind, ExecutionFrame f)
    {
        if (a.Raw.Length == 0) return ZValue.Null;
        if (kind.IsRaw())
            return a.IsQuoted ? ScriptParser.DecodeQuoted(a.Raw, 1, a.Raw.Length - 1) : a.Raw;
        if (a.IsQuoted) return ScriptParser.DecodeQuoted(a.Raw, 1, a.Raw.Length - 1);
        if (kind.IsExpression())
        {
            if (a.Expression is { } e) return Eval(e, f);
            return ZValue.FromString(Render(a.Template, f));
        }
        // A text argument that is one (...) group is worked out, as in cMUD 3.34: %concat((1+2),x) is 3x.
        if (kind.IsText() && WholeParenGroup(a.Raw) is { } inner) return ParenWord(inner, f);
        if (_bareCommandArg == 0 && kind.IsText() && HasLooseSpace(a.Template, kind == ParamKind.List))
            return ZValue.FromString(RenderWithoutSpaces(a.Template, f, kind == ParamKind.List));
        return TemplateValue(a.Template, f);
    }

    /// <summary>The text inside <paramref name="raw"/> when all of it (trimmed) is one balanced <c>(...)</c> group.</summary>
    private static string? WholeParenGroup(string raw)
    {
        var s = raw.Trim();
        if (s.Length < 2 || s[0] != '(' || s[^1] != ')') return null;
        var depth = 0;
        var quoted = false;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '"') quoted = !quoted;
            else if (quoted) continue;
            else if (c == '(') depth++;
            else if (c == ')' && --depth == 0 && i < s.Length - 1) return null;
        }
        return depth == 0 ? s[1..^1] : null;
    }

    /// <summary>
    /// Depth of bare command arguments being evaluated. cMUD 3.34 parses an unquoted function argument as an
    /// expression, so the spaces in its text go (<c>%upper(a b)</c> is "AB", and in a list argument
    /// <c>{kill orc|b c}</c> is "killorc|bc"), except in a bare command argument (<c>#VAR v %upper(a b)</c> is "A B").
    /// </summary>
    private int _bareCommandArg;

    /// <summary>
    /// True if the template has whitespace in its literal text outside parentheses (and, for a list, inside a braced
    /// list). Text in parentheses keeps its spaces: <c>%pathexpand(.3n;.(port aylor)2e)</c>.
    /// </summary>
    private static bool HasLooseSpace(TextTemplate t, bool list)
    {
        var depth = 0;
        foreach (var p in t.Parts)
        {
            if (p is LiteralPart l)
            {
                foreach (var ch in l.Text)
                {
                    if (ch == '(') depth++;
                    else if (ch == ')' && depth > 0) depth--;
                    else if (depth == 0 && char.IsWhiteSpace(ch)) return true;
                }
            }
            else if (p is BracedPart b && list && IsBracedList(b) && HasLooseSpace(b.Inner, list)) return true;
        }
        return false;
    }

    private static bool IsBracedList(BracedPart b) => b.Inner.Parts.Any(i => i is LiteralPart il && il.Text.Contains('|'));

    private string RenderWithoutSpaces(TextTemplate t, ExecutionFrame f, bool list)
    {
        var sb = new StringBuilder();
        var depth = 0;
        foreach (var part in t.Parts)
        {
            switch (part)
            {
                case LiteralPart l:
                    foreach (var ch in l.Text)
                    {
                        if (ch == '(') depth++;
                        else if (ch == ')' && depth > 0) depth--;
                        else if (depth == 0 && char.IsWhiteSpace(ch)) continue;
                        sb.Append(ch);
                    }
                    break;
                case BracedPart b when list && IsBracedList(b):
                    sb.Append(RenderWithoutSpaces(b.Inner, f, list));
                    break;
                default:
                    RenderInto(sb, new TextTemplate([part]), f, mud: false);
                    break;
            }
        }
        return sb.ToString();
    }

    private ZValue InBareArg(Arg a, bool commandArg, Func<ZValue> evaluate)
    {
        if (!commandArg || a.Form != ArgForm.Bare) return evaluate();
        _bareCommandArg++;
        try
        {
            return evaluate();
        }
        finally
        {
            _bareCommandArg--;
        }
    }
}

/// <summary>
/// How operators treat the cases where cMUD 3.34 has a bug (the cMUD Compatibility switches): text comparisons that see
/// case, dividing by zero giving 0, and text on the right of <c>-</c> making the result 0.
/// </summary>
public readonly record struct OperatorRules(bool CaseSensitive, bool DivideByZeroIsZero, bool TextOnRightIsZero)
{
    /// <summary>cMUD 3.34's rules.</summary>
    public static OperatorRules Cmud { get; } = new(true, true, true);

    public StringComparison TextComparison => CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
}
