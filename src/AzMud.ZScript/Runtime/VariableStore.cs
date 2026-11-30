using System.Diagnostics;
using System.Runtime.CompilerServices;
using AzMud.Core.Model;

namespace AzMud.ZScript.Runtime;

/// <summary>
/// Global (session) variables, stored as <see cref="Variable"/> items in the profile's settings tree.
/// </summary>
/// <remarks>
/// <para><b>Paths</b> (docs/reference/zscript-language.md §7.3): <c>name</c>; <c>Class/Sub/name</c> (relative to the
/// current class, then from the root); <c>/name</c> (root); <c>./name</c> (current class); <c>../name</c>
/// (parent of the current class); <c>//Package/Class/name</c> (absolute).</para>
/// <para><b>Lookup</b> of a plain name: the running setting's class and its parents, then the default class and
/// its parents, then the first enabled variable of that name anywhere (variables in disabled classes are only
/// reachable by full path).</para>
/// <para>Setting names from old profiles may still carry a parameter list (<c>MySum($a,$b)</c>); lookups ignore it.
/// Parameters are now kept in <see cref="Variable.Parameters"/>.</para>
/// </remarks>
internal sealed class VariableStore
{
    private static readonly TimeSpan IndexLifetime = TimeSpan.FromSeconds(1);

    private readonly ZScriptEngine _engine;
    private readonly ConditionalWeakTable<Variable, ParsedCache> _parsed = new();
    private readonly ConditionalWeakTable<Variable, ParsedCache> _objects = new();
    private Dictionary<string, Variable>? _index;
    private Profile? _indexProfile;
    private long _indexBuilt;

    public VariableStore(ZScriptEngine engine) => _engine = engine;

    private Profile Profile => _engine.Profile;

    public void Invalidate() => _index = null;

    /// <summary>
    /// A variable changed (value, name, class or removal). The name index stays valid for value changes; it is
    /// rebuilt when the variable is new to it, was renamed or was removed.
    /// </summary>
    public void OnVariableChanged(Variable v)
    {
        if (_index is null) return;
        if (v.Parent is null || !_index.TryGetValue(BaseName(v.Name), out var hit) || !ReferenceEquals(hit, v) && !hit.IsEffectivelyEnabled)
        {
            _index = null;
            return;
        }
        if (ReferenceEquals(hit, v) && !v.IsEffectivelyEnabled) _index = null;
    }

    /// <summary>The setting name without any <c>(params)</c> suffix.</summary>
    public static string BaseName(string name)
    {
        var p = name.IndexOf('(');
        return p > 0 ? name[..p].TrimEnd() : name;
    }

    /// <summary>The named parameters declared in a setting name such as <c>MySum($a,$b)</c> (without <c>$</c>).</summary>
    public static List<string> DeclaredParameters(string name)
    {
        var p = name.IndexOf('(');
        var q = name.LastIndexOf(')');
        if (p < 0 || q < p) return [];
        return name[(p + 1)..q].Split(',', ' ').Select(s => s.Trim().TrimStart('$', '%', '@'))
            .Where(s => s.Length > 0).ToList();
    }

    private Dictionary<string, Variable> Index
    {
        get
        {
            if (_index is not null && ReferenceEquals(_indexProfile, Profile) &&
                Stopwatch.GetElapsedTime(_indexBuilt) < IndexLifetime) return _index;
            // A name in the root class first, then in the classes "starting with the last class created" (cMUD's help,
            // and cMUD 3.34: with zq3 in class A and later in class B, @zq3 is B's).
            var index = new Dictionary<string, Variable>(StringComparer.OrdinalIgnoreCase);
            void AddChildren(ClassFolder cls)
            {
                foreach (var child in cls.Children)
                    if (child is Variable { IsEffectivelyEnabled: true } v) index.TryAdd(BaseName(v.Name), v);
            }
            AddChildren(Profile.Root);
            foreach (var cls in Profile.All<ClassFolder>().Reverse()) AddChildren(cls);
            _index = index;
            _indexProfile = Profile;
            _indexBuilt = Stopwatch.GetTimestamp();
            return index;
        }
    }

    // ------------------------------------------------------------------ path resolution

    /// <summary>Splits a path into the class it names (if any) and the variable name.</summary>
    public (ClassFolder? Class, string Name, bool Explicit) SplitPath(string path, ExecutionFrame? frame)
    {
        var root = Profile.Root;
        if (path.StartsWith("//", StringComparison.Ordinal))
        {
            var rest = path[2..];
            var slash = rest.LastIndexOf('/');
            return slash < 0 ? (root, rest, true) : (root.ResolveClass(rest[..slash]), rest[(slash + 1)..], true);
        }
        if (path.StartsWith('/'))
        {
            var rest = path[1..];
            var slash = rest.LastIndexOf('/');
            return slash < 0 ? (root, rest, true) : (root.ResolveClass(rest[..slash]), rest[(slash + 1)..], true);
        }
        if (path.StartsWith("./", StringComparison.Ordinal) || path.StartsWith("../", StringComparison.Ordinal))
        {
            var cls = CurrentClass(frame);
            var rest = path;
            while (true)
            {
                if (rest.StartsWith("./", StringComparison.Ordinal)) rest = rest[2..];
                else if (rest.StartsWith("../", StringComparison.Ordinal))
                {
                    cls = cls.Parent ?? cls;
                    rest = rest[3..];
                }
                else break;
            }
            var slash = rest.LastIndexOf('/');
            return slash < 0 ? (cls, rest, true) : (cls.ResolveClass(rest[..slash]), rest[(slash + 1)..], true);
        }
        var s = path.LastIndexOf('/');
        if (s < 0) return (null, path, false);
        var classPath = path[..s];
        var name = path[(s + 1)..];
        var current = CurrentClass(frame);
        var found = current.ResolveClass(classPath) ?? root.ResolveClass(classPath);
        if (found is null)
        {
            var first = classPath.Split('/')[0];
            var named = Profile.FindClassByName(first);
            if (named is not null) found = classPath.Contains('/') ? named.ResolveClass(classPath[(first.Length + 1)..]) : named;
        }
        return (found, name, true);
    }

    /// <summary>The "current class" for <c>./</c> paths and new settings: the default class set by #CLASS, else the root.</summary>
    public ClassFolder CurrentClass(ExecutionFrame? frame) =>
        _engine.DefaultClass is { Parent: not null } c ? c : Profile.Root;

    /// <summary>Finds the variable a path refers to, or null.</summary>
    public Variable? Find(string path, ExecutionFrame? frame)
    {
        // cMUD 3.34's bug, when the profile opts in: //name starts only at a package, module or window, so
        // @//cls/var is "" for an ordinary top-level class cls.
        if (path.StartsWith("//", StringComparison.Ordinal) && path.IndexOf('/', 2) is var slash and > 2
            && _engine.CmudBug(ZScriptEngine.CmudBugs.PackagePaths, frame)
            && Profile.Root.Children.OfType<ClassFolder>().FirstOrDefault(c => string.Equals(c.Name, path[2..slash], StringComparison.OrdinalIgnoreCase)) is not { IsObject: true })
            return null;
        var (cls, name, isExplicit) = SplitPath(path, frame);
        if (isExplicit) return cls is null ? null : ChildVariable(cls, name);
        return FindByName(name, frame);
    }

    private Variable? FindByName(string name, ExecutionFrame? frame)
    {
        for (var c = frame?.Source?.Parent; c is not null && !c.IsRoot; c = c.Parent)
            if (ChildVariable(c, name) is { } v) return v;
        for (var c = _engine.DefaultClass; c is not null && !c.IsRoot; c = c.Parent)
            if (ChildVariable(c, name) is { } v) return v;
        if (Index.TryGetValue(name, out var hit))
        {
            if (hit.Parent is not null && hit.IsEffectivelyEnabled && string.Equals(BaseName(hit.Name), name, StringComparison.OrdinalIgnoreCase))
                return hit;
            _index = null;
            return Index.GetValueOrDefault(name);
        }
        return null;
    }

    private static Variable? ChildVariable(ClassFolder cls, string name)
    {
        // A loop rather than LINQ: this runs for every variable a trigger reads or assigns.
        var children = cls.Children;
        for (var i = 0; i < children.Count; i++)
            if (children[i] is Variable v && SameBaseName(v.Name, name)) return v;
        return null;
    }

    /// <summary><c>BaseName(settingName) == name</c> (case-insensitive) without allocating.</summary>
    private static bool SameBaseName(string settingName, string name)
    {
        var p = settingName.IndexOf('(');
        var span = p > 0 ? settingName.AsSpan(0, p).TrimEnd() : settingName.AsSpan();
        return span.Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ reading

    /// <summary>The typed value of a variable (lists and records parsed and cached).</summary>
    public ZValue Read(Variable v)
    {
        var raw = v.Value ?? "";
        switch (v.Type)
        {
            case VariableType.Integer:
                return ZNumber.TryParse(raw.Trim(), out var n) ? ZValue.FromInteger(n.IsFloat ? ZNumber.Truncate(n.Float) : n.Integer) : ZValue.FromString(raw);
            case VariableType.Float:
                return ZNumber.TryParse(raw.Trim(), out var f) ? ZValue.FromFloat(f.AsDouble) : ZValue.FromString(raw);
            case VariableType.StringList:
            case VariableType.Array:
            case VariableType.Record:
            case VariableType.Json:
                var cache = _parsed.GetOrCreateValue(v);
                if (!ReferenceEquals(cache.Raw, raw) || cache.Type != v.Type)
                {
                    cache.Raw = raw;
                    cache.Type = v.Type;
                    cache.Value = v.Type switch
                    {
                        VariableType.StringList => ZValue.FromList(ZFormat.ParseList(raw)),
                        VariableType.Array => ZValue.FromList(new ZList(ZFormat.ParseList(raw)) { IsArray = true }),
                        VariableType.Record => ZValue.FromRecord(ZFormat.ParseRecord(raw)),
                        _ => ZFormat.TryParseJson(raw, out var j) ? j : ZValue.FromString(raw),
                    };
                }
                return cache.Value;
            case VariableType.ComObject:
                // A script object (%sql, %url...) lives only in memory; after a reload the variable holds its text.
                if (!_objects.TryGetValue(v, out var held) || !ReferenceEquals(held.Raw, raw)) return ZValue.FromString(raw);
                // %ref: the variable is another name for the referenced variable.
                return held.Value.AsObject() is VariableReference reference && ReferenceTarget(v) is { } target ? Read(target) : held.Value;
            default:
                return ZValue.FromString(raw);
        }
    }

    /// <summary>How cMUD reads an Auto variable's text (VarRec.UpdateValueKind).</summary>
    internal enum AutoKind
    {
        /// <summary>Used as is.</summary>
        Plain,
        /// <summary>Expanded as a string (<c>@var</c>, <c>%func()</c>).</summary>
        Expand,
        /// <summary>Evaluated as an expression.</summary>
        Expression,
    }

    /// <summary>
    /// cMUD's rule for reading an Auto variable: numbers and empty text are plain; text that starts with
    /// <c>@ % ( - { &amp;</c> is an expression (unless it is a record); a number followed by an operator
    /// (<c>+ - * / &amp; &lt; &gt; ! ~</c>) is an expression (<c>100/@temp</c>, <c>5-3</c>); anything else holding
    /// <c>@</c> or <c>%</c> is expanded; the rest is plain.
    /// </summary>
    internal static AutoKind ClassifyAuto(string s, char varChar, char paramChar, char dbChar)
    {
        if (s.Length == 0 || ZNumber.TryParse(s, out _)) return AutoKind.Plain;
        var first = s[0];
        bool HasRefs() => s.IndexOf(varChar) >= 0 || s.IndexOf(paramChar) >= 0;
        if (char.IsAsciiDigit(first) || first == '-')
        {
            var i = first == '-' ? 1 : 0;
            while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
            if (i < s.Length && s[i] == '.')
            {
                i++;
                while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
            }
            if (i < s.Length && char.ToUpperInvariant(s[i]) == 'E')
            {
                i++;
                if (i < s.Length && s[i] == '-') i++;
                while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
            }
            while (i < s.Length && s[i] == ' ') i++;
            if (i < s.Length && "+-*/&<>!~".Contains(s[i])) return AutoKind.Expression;
            return HasRefs() ? AutoKind.Expand : AutoKind.Plain;
        }
        if (first == varChar || first == paramChar || first == '(' || first == '{' || first == dbChar)
            return ZFormat.LooksLikeRecord(s) ? AutoKind.Plain : AutoKind.Expression;
        return HasRefs() ? AutoKind.Expand : AutoKind.Plain;
    }

    // ------------------------------------------------------------------ writing

    /// <summary>
    /// Assigns a value. An existing variable found by <see cref="Find"/> is updated; otherwise a new one is created
    /// in the named class, the class given by the path, or the current class.
    /// </summary>
    public Variable Set(string path, ZValue value, ExecutionFrame? frame, VariableType? type = null, string? className = null, bool forceCurrentClass = false)
    {
        // cMUD 3.34 keeps a table in a hash tree, so a stored table lists its keys in hash order (level=20|name=Zugg).
        if (value.Kind == ZValueKind.Record && _engine.CmudBug(ZScriptEngine.CmudBugs.TableOrder, frame))
            value = ZValue.FromRecord(value.AsRecord().InHashOrder());
        Variable? v;
        ClassFolder? target = null;
        string name;
        if (!string.IsNullOrEmpty(className))
        {
            target = ResolveClassForCreate(className, frame);
            name = SplitPath(path, frame).Name;
            v = ChildVariable(target, name);
        }
        else
        {
            var (cls, n, isExplicit) = SplitPath(path, frame);
            name = n;
            if (isExplicit)
            {
                target = cls ?? CreateClassFor(path, frame);
                v = ChildVariable(target, name);
            }
            else if (forceCurrentClass)
            {
                target = CurrentClass(frame);
                v = ChildVariable(target, name);
            }
            else v = FindByName(name, frame);
        }

        if (v is null)
        {
            v = (target ?? _engine.ClassForNewSetting(frame)).Add(new Variable { Name = name });
            _index = null;
            Write(v, value, type);
            _engine.OnVariableCreated(v);
            return v;
        }
        // Assigning to a %ref variable changes the variable it refers to (unless a new reference is assigned).
        if (value.AsObject() is not VariableReference && ReferenceTarget(v) is { } referenced) v = referenced;
        Write(v, value, type);
        _engine.OnVariableChanged(v);
        return v;
    }

    /// <summary>
    /// The variable a <c>%ref</c> variable refers to (following chains of references), or null when
    /// <paramref name="v"/> is not a reference (or the chain is a loop or leads to a removed variable).
    /// </summary>
    public Variable? ReferenceTarget(Variable v)
    {
        Variable? target = null;
        for (var depth = 0; depth < 32; depth++)
        {
            if (v.Type != VariableType.ComObject || !_objects.TryGetValue(v, out var held) || !ReferenceEquals(held.Raw, v.Value) ||
                held.Value.AsObject() is not VariableReference reference)
                return target;
            if (reference.Target.Parent is null) return null;
            v = target = reference.Target;
        }
        return null;
    }

    /// <summary>Writes a value into an existing variable, setting its type from the value (or <paramref name="type"/>).</summary>
    public void Write(Variable v, ZValue value, VariableType? type = null)
    {
        switch (value.Kind)
        {
            case ZValueKind.List:
                v.Type = type ?? (value.ArrayItems is not null ? VariableType.Array : VariableType.StringList);
                v.Value = value.ArrayItems is { } items ? ZFormat.FormatList(items) : value.AsString();
                _parsed.AddOrUpdate(v, new ParsedCache { Raw = v.Value, Type = v.Type, Value = value });
                return;
            case ZValueKind.Record:
                v.Type = type ?? VariableType.Record;
                v.Value = value.AsString();
                _parsed.AddOrUpdate(v, new ParsedCache { Raw = v.Value, Type = v.Type, Value = value });
                return;
            case ZValueKind.Object:
                v.Type = VariableType.ComObject;
                v.Value = value.AsString();
                _objects.AddOrUpdate(v, new ParsedCache { Raw = v.Value, Type = v.Type, Value = value });
                return;
        }
        if (type is { } t) v.Type = t;
        else if (v.Type is VariableType.StringList or VariableType.Array or VariableType.Record or VariableType.Json or VariableType.Expression or VariableType.ExpandedString or VariableType.ComObject)
            v.Type = VariableType.Auto;
        if (v.Type == VariableType.Integer && value.IsNumeric) v.Value = value.AsInteger().ToString(System.Globalization.CultureInfo.InvariantCulture);
        else v.Value = value.AsString();
    }

    private ClassFolder ResolveClassForCreate(string className, ExecutionFrame? frame)
    {
        className = className.Replace('|', '/');
        if (className is "." or "./") return CurrentClass(frame);
        if (className.StartsWith("//", StringComparison.Ordinal)) return Profile.Root.ResolveClass(className[2..], create: true)!;
        if (className.StartsWith('/')) return Profile.Root.ResolveClass(className[1..], create: true)!;
        if (className.StartsWith("./", StringComparison.Ordinal)) return CurrentClass(frame).ResolveClass(className[2..], create: true)!;
        if (!className.Contains('/') && Profile.FindClassByName(className) is { } existing) return existing;
        return Profile.Root.ResolveClass(className, create: true)!;
    }

    internal ClassFolder ResolveClassForCreatePublic(string className, ExecutionFrame? frame) => ResolveClassForCreate(className, frame);

    private ClassFolder CreateClassFor(string path, ExecutionFrame? frame)
    {
        var slash = path.LastIndexOf('/');
        var classPath = slash > 0 ? path[..slash] : "/";
        return ResolveClassForCreate(classPath.Length == 0 ? "/" : classPath, frame);
    }

    /// <summary>Deletes a variable; returns false if not found.</summary>
    public bool Remove(string path, ExecutionFrame? frame, string? className = null)
    {
        Variable? v;
        if (!string.IsNullOrEmpty(className))
        {
            var cls = Profile.FindClassByName(className.Replace('|', '/'));
            v = cls is null ? null : ChildVariable(cls, SplitPath(path, frame).Name);
        }
        else v = Find(path, frame);
        if (v?.Parent is null) return false;
        v.Parent.Remove(v);
        _index = null;
        _engine.OnSettingsChanged(v);
        return true;
    }

    private sealed class ParsedCache
    {
        public string? Raw;
        public VariableType Type;
        public ZValue Value;
    }
}
