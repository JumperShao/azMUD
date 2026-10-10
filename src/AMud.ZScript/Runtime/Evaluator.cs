using System.Text;
using AMud.Core.Model;
using AMud.ZScript.Functions;
using AMud.ZScript.Syntax;

namespace AMud.ZScript.Runtime;

/// <summary>
/// Evaluates expressions, expands text templates and pre-processes arguments according to their parameter kind.
/// </summary>
/// <remarks>
/// Operator semantics (docs/reference/zscript-language.md §5): "if all parameters of the operation are numeric,
/// then a numeric operation is used, otherwise a string operation is used". Integer operands give integer results
/// (<c>5/2</c> = 2); a float operand gives a float result. <c>+</c> concatenates when either side is not numeric.
/// String comparisons are case-insensitive. <c>AND</c>/<c>OR</c> short-circuit and give 1 or 0.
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
            case DbFieldExpr db:
                return ScriptServices.For(_engine).Database.TryGetField(db.Field, out var field)
                    ? ApplyKeys(field, db.Keys, f)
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

    private ZValue ReadVariable(string path, ExecutionFrame f, bool textContext)
    {
        var v = _engine.Variables.Find(path, f);
        if (v is null) return ZValue.Null;
        return v.Type switch
        {
            // aMUD expression variable: evaluated on each read.
            VariableType.Expression => _engine.CallVariableFunction(v, [], f, textContext),
            // cMUD "String (expanded)": @var and %func() in the value are expanded on each read.
            VariableType.ExpandedString => _engine.CallVariableFunction(v, [], f, textContext: true),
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
    private string KeysText(IReadOnlyList<KeySegment> keys, ExecutionFrame f)
    {
        if (keys.Count == 0) return "";
        var sb = new StringBuilder();
        foreach (var k in keys)
        {
            sb.Append('.').Append(k.Literal ?? Eval(k.Dynamic!, f).AsString());
            if (k.ArgsText is { } args) sb.Append('(').Append(Render(_engine.GetTemplate(args), f)).Append(')');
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
            // Not a record or list: the dot was ordinary text (e.g. "@name.How are you").
            return ZValue.FromString(original.AsString() + KeysText(keys, f));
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
        switch (b.Op)
        {
            case BinaryOp.And:
                return ZValue.FromBool(Eval(b.Left, f).AsBool() && Eval(b.Right, f).AsBool());
            case BinaryOp.Or:
                return ZValue.FromBool(Eval(b.Left, f).AsBool() || Eval(b.Right, f).AsBool());
            case BinaryOp.Equal or BinaryOp.NotEqual when b.Left is ConstantWordExpr || b.Right is ConstantWordExpr:
            {
                var l = Eval(b.Left, f);
                var r = Eval(b.Right, f);
                var equal = WordEquals(b.Left, l, b.Right, r) ?? Compare(l, r) == 0;
                return ZValue.FromBool(b.Op == BinaryOp.Equal ? equal : !equal);
            }
            case BinaryOp.Match or BinaryOp.NotMatch:
                var matched = Match(Eval(b.Left, f).AsString(), Eval(b.Right, f).AsString(), f);
                return ZValue.FromBool(b.Op == BinaryOp.Match ? matched : !matched);
        }
        return Apply(b.Op, Eval(b.Left, f), Eval(b.Right, f));
    }

    /// <summary>
    /// A constant word (<c>on</c>, <c>yes</c>...) compared with a text that is not a number: equal when the text is a word of
    /// the same group. Null when the numeric comparison applies.
    /// </summary>
    private static bool? WordEquals(Expr leftExpr, ZValue left, Expr rightExpr, ZValue right)
    {
        var (word, other) = leftExpr is ConstantWordExpr lw ? (lw, right) : rightExpr is ConstantWordExpr rw ? (rw, left) : (null, left);
        if (word is null || other.IsNumeric || other.Kind is not (ZValueKind.String or ZValueKind.Null)) return null;
        var text = other.AsString();
        return word.Value ? ConstantWordExpr.IsTrueWord(text) : ConstantWordExpr.IsFalseWord(text);
    }

    /// <summary>Applies a binary operator to two values.</summary>
    public static ZValue Apply(BinaryOp op, ZValue l, ZValue r)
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
                return ZValue.FromBool(Compare(l, r) == 0);
            case BinaryOp.NotEqual:
                return ZValue.FromBool(Compare(l, r) != 0);
            case BinaryOp.Less:
                return ZValue.FromBool(Compare(l, r) < 0);
            case BinaryOp.Greater:
                return ZValue.FromBool(Compare(l, r) > 0);
            case BinaryOp.LessOrEqual:
                return ZValue.FromBool(Compare(l, r) <= 0);
            case BinaryOp.GreaterOrEqual:
                return ZValue.FromBool(Compare(l, r) >= 0);
            case BinaryOp.Add:
                if (!l.TryGetNumber(out var la) || !r.TryGetNumber(out var ra))
                    return ZValue.FromString(l.AsString() + r.AsString());
                return Arith(op, la, ra);
        }
        return Arith(op, l.AsNumber(), r.AsNumber());
    }

    private static ZValue Arith(BinaryOp op, ZNumber a, ZNumber b)
    {
        if (a.IsFloat || b.IsFloat)
        {
            double x = a.AsDouble, y = b.AsDouble;
            return op switch
            {
                BinaryOp.Add => ZValue.FromFloat(x + y),
                BinaryOp.Subtract => ZValue.FromFloat(x - y),
                BinaryOp.Multiply => ZValue.FromFloat(x * y),
                BinaryOp.Divide => y == 0 ? throw new ZScriptRuntimeException("Division by zero") : ZValue.FromFloat(x / y),
                BinaryOp.Modulo => y == 0 ? throw new ZScriptRuntimeException("Division by zero") : ZValue.FromFloat(x % y),
                _ => ZValue.Null,
            };
        }
        long i = a.Integer, j = b.Integer;
        return op switch
        {
            BinaryOp.Add => ZValue.FromInteger(unchecked(i + j)),
            BinaryOp.Subtract => ZValue.FromInteger(unchecked(i - j)),
            BinaryOp.Multiply => ZValue.FromInteger(unchecked(i * j)),
            BinaryOp.Divide => j == 0 ? throw new ZScriptRuntimeException("Division by zero") : ZValue.FromInteger(j == -1 ? unchecked(-i) : i / j),
            BinaryOp.Modulo => j == 0 ? throw new ZScriptRuntimeException("Division by zero") : ZValue.FromInteger(j == -1 ? 0 : i % j),
            _ => ZValue.Null,
        };
    }

    /// <summary>Compares numerically when both values are numeric, else as case-insensitive strings.</summary>
    public static int Compare(ZValue l, ZValue r)
    {
        if (l.TryGetNumber(out var a) && r.TryGetNumber(out var b))
        {
            if (!a.IsFloat && !b.IsFloat) return a.Integer.CompareTo(b.Integer);
            return a.AsDouble.CompareTo(b.AsDouble);
        }
        return string.Compare(l.AsString(), r.AsString(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary><c>=~</c>: matches a zScript pattern, saving captures for <c>%pat</c>.</summary>
    private bool Match(string text, string pattern, ExecutionFrame f)
    {
        var regex = _engine.Patterns.CompileZMud(pattern, caseSensitive: false);
        var m = regex.Match(text);
        if (!m.Success) return false;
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
        return true;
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
                case ExprPart { Expression: VariableExpr v } when mud && IsUndefined(v, f):
                    // Text sent to the MUD keeps an @name that is no variable, as cMUD does: "say someone@example.com" sends
                    // just that (a #command's arguments still expand it to nothing).
                    sb.Append(_engine.Profile.Syntax.VariableChar).Append(v.Path).Append(KeysText(v.Keys, f));
                    break;
                case ExprPart e:
                    sb.Append(Eval(e.Expression, f, textContext: true).AsString());
                    break;
            }
        }
    }

    /// <summary>No variable (local or session) and no function answers to <paramref name="v"/>'s name.</summary>
    private bool IsUndefined(VariableExpr v, ExecutionFrame f) =>
        v.Path.Length > 0 && !char.IsAsciiDigit(v.Path[0]) && _engine.Variables.Find(v.Path, f) is null && _engine.FindFunction(v.Path, f) is null;

    /// <summary>The value of a template: the typed value of a single reference, else the expanded string.</summary>
    public ZValue TemplateValue(TextTemplate t, ExecutionFrame f)
    {
        if (t.SingleExpression is { } single) return Eval(single, f, textContext: true);
        if (t.Parts is [BracedPart b]) return TemplateValue(b.Inner, f);
        return ZValue.FromString(Render(t, f));
    }

    // ================================================================== command arguments

    /// <summary>A text-kind argument (String, Name, List...): expanded, not evaluated; quoted text literal.</summary>
    public string ArgText(Arg a, ExecutionFrame f) => a.Form switch
    {
        ArgForm.Value => a.Raw,
        ArgForm.Quoted => ScriptParser.DecodeQuoted(a.Content, 0, a.Content.Length, '~'),
        ArgForm.Brace => Render(a.ContentTemplate, f),
        _ => Render(a.Template, f),
    };

    /// <summary>Like <see cref="ArgText"/> but keeps the type of a single reference (e.g. a list variable).</summary>
    public ZValue ArgValue(Arg a, ExecutionFrame f) => a.Form switch
    {
        ArgForm.Value => ZValue.FromString(a.Raw),
        ArgForm.Quoted => ZValue.FromString(ArgText(a, f)),
        ArgForm.Brace => TemplateValue(a.ContentTemplate, f),
        _ => TemplateValue(a.Template, f),
    };

    /// <summary>
    /// An expression-kind argument: <c>(expr)</c> and bare words are evaluated, <c>{...}</c> is expanded but not
    /// evaluated, and <c>"..."</c> is literal.
    /// </summary>
    public ZValue ArgExpr(Arg a, ExecutionFrame f)
    {
        switch (a.Form)
        {
            case ArgForm.Value:
                return ZValue.FromString(a.Raw);
            case ArgForm.Quoted:
            case ArgForm.Brace:
                return ArgValue(a, f);
            case ArgForm.Paren:
                if (a.Expression is { } pe)
                {
                    var value = Eval(pe, f);
                    if (pe is not RecordedExpr) f.RecordExpression([value]); // (expr) arguments: %exp is its value
                    return value;
                }
                return ZValue.FromString(Render(a.Template, f));
            default:
                if (a.Expression is { } e) return Eval(e, f);
                return ArgValue(a, f);
        }
    }

    public bool ArgBool(Arg a, ExecutionFrame f) => ArgExpr(a, f).AsBool();

    /// <summary>A raw-kind argument (Pattern, Literal, VarName...): the text inside braces/quotes, unexpanded.</summary>
    public static string ArgRaw(Arg a) => a.Form switch
    {
        ArgForm.Quoted => ScriptParser.DecodeQuoted(a.Content, 0, a.Content.Length, '~'),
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
            return a.IsQuoted ? ScriptParser.DecodeQuoted(a.Raw, 1, a.Raw.Length - 1, '~') : a.Raw;
        if (a.IsQuoted) return ScriptParser.DecodeQuoted(a.Raw, 1, a.Raw.Length - 1, '~');
        if (kind.IsExpression())
        {
            if (a.Expression is { } e) return Eval(e, f);
            return ZValue.FromString(Render(a.Template, f));
        }
        return TemplateValue(a.Template, f);
    }
}
