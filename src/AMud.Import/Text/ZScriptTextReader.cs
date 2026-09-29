using System.Globalization;
using AMud.Core.Mapping;
using AMud.Core.Model;
using AMud.Import.Cmud;

namespace AMud.Import.Text;

/// <summary>
/// Extracts setting definitions from a zMUD/cMUD text script export (<c>#ALIAS</c>, <c>#TRIGGER</c>, <c>#VAR</c>,
/// <c>#CLASS</c> ... lines; docs/formats/cmud-other-files.md §7). This is not an interpreter: only definition commands are
/// recognised, together with their class and option arguments; other statements are skipped and counted.
/// </summary>
/// <remarks>
/// Recognised (with cMUD minimum abbreviations): #ALIAS, #TRIGGER/#ACTION, #TEMP, #REGEX, #ONINPUT, #MXPTRIG, #CONDITION,
/// #VARIABLE/#NEWVAR, #VARFUNC, #CLASS, #MODULE, #KEY and <c>&lt;KEY&gt;=command</c>, #ALARM, #EVENT, #BUTTON, #GAUGE,
/// #STATUS, #PATH, #DIRECTION, #FUNCTION, #MENU, #TAB.
/// </remarks>
public static class ZScriptTextReader
{
    /// <summary>Reads a script file.</summary>
    public static SettingsImportResult ReadFile(string path) =>
        Read(File.ReadAllText(path), path, Path.GetFileNameWithoutExtension(path));

    /// <summary>Reads script text.</summary>
    public static SettingsImportResult Read(string text, string? sourcePath = null, string? profileName = null)
    {
        var profile = new Profile { Name = profileName ?? "Imported" };
        var data = new CmudProfileData();
        var w = new ImportWarningList();
        var tok = new ScriptTokenizer(text);
        var ctx = new Ctx(profile, data, w);
        foreach (var st in tok.Statements()) ctx.Handle(st);
        foreach (var (line, msg) in tok.Problems) w.Warn(ImportWarningCodes.Syntax, msg, $"line {line}");
        ctx.Finish();
        return new SettingsImportResult(SettingsFormat.ZScriptText, sourcePath, profile, data, w);
    }

    /// <summary>True when the text looks like a zScript definitions export (used for format detection).</summary>
    public static bool LooksLikeScript(string text)
    {
        foreach (var raw in text.Split('\n').Take(50))
        {
            var line = raw.Trim().TrimStart('﻿');
            if (line.Length == 0 || line.StartsWith("//", StringComparison.Ordinal)) continue;
            return line.StartsWith('#') || (line.StartsWith('<') && line.Contains(">="));
        }
        return false;
    }

    private enum Cmd
    {
        Unknown, Alias, Trigger, Temp, Regex, OnInput, MxpTrig, Condition, Variable, VarFunc, TempVar, Class, Module, Key,
        Alarm, Event, Button, Gauge, Status, Path, Direction, Function, Menu, Tab,
    }

    // (full name, minimum abbreviation, command)
    private static readonly (string Full, string Min, Cmd Cmd)[] Commands =
    [
        ("ALIAS", "AL", Cmd.Alias), ("ACTION", "AC", Cmd.Trigger), ("TRIGGER", "TR", Cmd.Trigger), ("TEMP", "TEMP", Cmd.Temp),
        ("TEMPVAR", "TEMPV", Cmd.TempVar), ("REGEX", "REG", Cmd.Regex), ("ONINPUT", "ONIN", Cmd.OnInput),
        ("MXPTRIG", "MXPTRIG", Cmd.MxpTrig), ("CONDITION", "COND", Cmd.Condition), ("VARIABLE", "VA", Cmd.Variable),
        ("NEWVAR", "NEWVAR", Cmd.Variable), ("VARFUNC", "VARF", Cmd.VarFunc), ("CLASS", "CLA", Cmd.Class),
        ("MODULE", "MODULE", Cmd.Module), ("KEY", "KE", Cmd.Key), ("ALARM", "ALA", Cmd.Alarm), ("EVENT", "EV", Cmd.Event),
        ("BUTTON", "BU", Cmd.Button), ("GAUGE", "GAU", Cmd.Gauge), ("STATUS", "ST", Cmd.Status), ("PATH", "PA", Cmd.Path),
        ("DIRECTION", "DIR", Cmd.Direction), ("FUNCTION", "FU", Cmd.Function), ("MENU", "MEN", Cmd.Menu), ("TAB", "TA", Cmd.Tab),
    ];

    private static Cmd Lookup(string word)
    {
        var u = word.ToUpperInvariant();
        if (u == "KEY") return Cmd.Key;
        foreach (var (full, min, cmd) in Commands)
            if (u.StartsWith(min, StringComparison.Ordinal) && full.StartsWith(u, StringComparison.Ordinal)) return cmd;
        return Cmd.Unknown;
    }

    private sealed class Ctx
    {
        private readonly Profile _p;
        private readonly CmudProfileData _data;
        private readonly ImportWarningList _w;
        private ClassFolder _current;
        private Trigger? _lastTrigger;
        private int _skipped;
        private readonly Dictionary<string, int> _skippedNames = new(StringComparer.OrdinalIgnoreCase);

        public Ctx(Profile p, CmudProfileData data, ImportWarningList w)
        {
            _p = p;
            _data = data;
            _w = w;
            _current = p.Root;
        }

        private static string Loc(ScriptStatement s) => $"line {s.Line}";

        public void Finish()
        {
            if (_skipped > 0)
                _w.Info(ImportWarningCodes.Skipped,
                    $"{_skipped} non-definition statement(s) skipped ({string.Join(", ", _skippedNames.OrderByDescending(k => k.Value).Take(8).Select(k => $"{k.Key}×{k.Value}"))}).");
        }

        private void Skip(ScriptStatement s)
        {
            _skipped++;
            var key = s.Command.Length == 0 ? "(text)" : "#" + s.Command.ToUpperInvariant();
            _skippedNames[key] = _skippedNames.GetValueOrDefault(key) + 1;
        }

        public void Handle(ScriptStatement s)
        {
            var a = s.Args;
            switch (s.Command.Length == 0 ? Cmd.Unknown : Lookup(s.Command))
            {
                case Cmd.Alias when a.Count >= 2: Alias(s); break;
                case Cmd.Trigger or Cmd.Temp or Cmd.Regex or Cmd.OnInput or Cmd.MxpTrig when a.Count >= 2: Trigger(s); break;
                case Cmd.Condition when a.Count >= 1: Condition(s); break;
                case Cmd.Variable when a.Count >= 2: Variable(s, isFunc: false); break;
                case Cmd.VarFunc when a.Count >= 2: Variable(s, isFunc: true); break;
                case Cmd.TempVar when a.Count >= 2: Variable(s, isFunc: false, transient: true); break;
                case Cmd.Class: Class(s); break;
                case Cmd.Module: Module(s); break;
                case Cmd.Key when a.Count >= 2: Key(s); break;
                case Cmd.Alarm when a.Count >= 2: Alarm(s); break;
                case Cmd.Event when a.Count >= 2: Event(s); break;
                case Cmd.Button when a.Count >= 3: Button(s); break;
                case Cmd.Gauge when a.Count >= 2: Gauge(s); break;
                case Cmd.Status when a.Count >= 1: Status(s); break;
                case Cmd.Path when a.Count >= 2: PathDef(s); break;
                case Cmd.Direction when a.Count >= 2: Direction(s); break;
                case Cmd.Function when a.Count >= 2: Function(s); break;
                case Cmd.Menu when a.Count >= 2: Menu(s); break;
                case Cmd.Tab when a.Count >= 1: Tab(s); break;
                default: Skip(s); break;
            }
        }

        // ---------------------------------------------------------------- helpers

        /// <summary>Resolves a class argument: blank = current class; <c>/x</c> = from root; <c>./x</c> = relative to current.</summary>
        private ClassFolder ClassArg(IReadOnlyList<ScriptArg> a, int index)
        {
            if (index >= a.Count) return _current;
            var name = a[index].Text.Trim();
            if (name.Length == 0) return _current;
            if (name.StartsWith("./", StringComparison.Ordinal)) return _current.ResolveClass(name[2..], create: true) ?? _current;
            return _p.Root.ResolveClass(name.TrimStart('/'), create: true) ?? _current;
        }

        /// <summary>Splits <c>name($a,$b)</c> into the name and the argument list text.</summary>
        private static (string Name, string? ArgList) SplitParams(string text)
        {
            var i = text.IndexOf('(');
            if (i <= 0 || !text.EndsWith(')')) return (text, null);
            return (text[..i], text[(i + 1)..^1]);
        }

        /// <summary>An argument used as a value: parenthesised expressions keep their parentheses (they mean "evaluate").</summary>
        private static string Val(ScriptArg a) => a.Kind == ArgKind.Paren ? "(" + a.Text + ")" : a.Text;

        private static int? Int(string s) => int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

        private static List<string> OptionList(string text) =>
            text.Split('|', ',').Select(o => o.Trim()).Where(o => o.Length > 0).ToList();

        // ---------------------------------------------------------------- definitions

        private void Alias(ScriptStatement s)
        {
            var (name, args) = SplitParams(s.Args[0].Text);
            var folder = ClassArg(s.Args, 2);
            var al = folder.Add(new Alias { Name = name, Script = s.Args[1].Text });
            al.Parameters.AddRange(CmudCodec.ParseArgList(args));
            ExtraArgs(s, 3, al);
        }

        private static bool HasId(IReadOnlyList<ScriptArg> a) =>
            a.Count >= 3 && a[0].IsWord && a[1].IsBlock && a[2].Kind == ArgKind.Brace;

        private void Trigger(ScriptStatement s)
        {
            var a = s.Args;
            var cmd = Lookup(s.Command);
            var off = HasId(a) ? 1 : 0;
            if (a.Count < off + 2) { Skip(s); return; }
            var id = off == 1 ? a[0].Text : "";
            var patArg = a[off];
            var folder = ClassArg(a, off + 2);
            var options = off + 3 < a.Count ? OptionList(a[off + 3].Text) : new List<string>();
            var state = new StateOptions();
            ParseOptions(options, state, s);
            if (patArg.Kind == ArgKind.Paren && state.Type is null) state.Type = TriggerConditionType.Expression;
            if (cmd == Cmd.Regex) state.Regex = true;
            if (cmd == Cmd.OnInput) state.Type ??= TriggerConditionType.CommandInput;
            if (cmd == Cmd.MxpTrig) state.Type ??= TriggerConditionType.Mxp;

            if (state.Type == TriggerConditionType.Alarm)
            {
                var al = folder.Add(new Alarm { Name = id, TimeSpec = patArg.Text, Script = a[off + 1].Text, Temporary = cmd == Cmd.Temp });
                al.Enabled = !state.Disabled;
                if (state.Priority is { } ap) al.Priority = ap;
                return;
            }

            var t = folder.Add(new Trigger
            {
                Name = id, Pattern = patArg.Text, Script = a[off + 1].Text, TriggerType = state.Type ?? TriggerConditionType.Pattern,
                Param = state.Param ?? 0, LineColor = state.LineColor,
            });
            t.Enabled = !state.Disabled;
            if (state.Priority is { } pr) t.Priority = pr;
            (t.Flags, t.PatternType) = state.ToFlags(cmd == Cmd.Temp);
            state.ApplyExtensions(t.Extensions);
            ExtraArgs(s, off + 4, t);
            _lastTrigger = t;
        }

        private void Condition(ScriptStatement s)
        {
            var a = s.Args;
            var off = HasId(a) ? 1 : 0;
            Trigger? target = _lastTrigger;
            if (off == 1)
            {
                var id = a[0].Text;
                target = _p.All<Trigger>().LastOrDefault(t => string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase)) ?? target;
            }
            if (target is null)
            {
                _w.Warn(ImportWarningCodes.Syntax, "#CONDITION without a preceding trigger; skipped.", Loc(s));
                return;
            }
            if (a.Count <= off) { Skip(s); return; }
            var state = new StateOptions();
            ParseOptions(off + 2 < a.Count ? OptionList(a[off + 2].Text) : new List<string>(), state, s);
            if (a[off].Kind == ArgKind.Paren && state.Type is null) state.Type = TriggerConditionType.Expression;
            var cond = new TriggerCondition
            {
                Pattern = a[off].Text,
                Script = off + 1 < a.Count ? a[off + 1].Text : "",
                ConditionType = state.Type ?? TriggerConditionType.Pattern,
                Param = state.Param ?? 0,
                LineColor = state.LineColor,
            };
            (cond.Flags, cond.PatternType) = state.ToFlags(false);
            state.ApplyExtensions(cond.Extensions);
            target.Conditions.Add(cond);
        }

        private void Variable(ScriptStatement s, bool isFunc, bool transient = false)
        {
            var a = s.Args;
            var (name, args) = SplitParams(a[0].Text);
            if (name.StartsWith('@') || name.StartsWith('$'))
            {
                _w.Info(ImportWarningCodes.Skipped, $"variable '{name}' uses indirection or is local; skipped.", Loc(s));
                return;
            }
            var folder = _current;
            // Class-qualified names: "class/var"
            var slash = name.LastIndexOf('/');
            if (slash > 0)
            {
                folder = name.StartsWith("./", StringComparison.Ordinal)
                    ? _current.ResolveClass(name[2..slash], create: true) ?? _current
                    : _p.Root.ResolveClass(name[..slash].TrimStart('/'), create: true) ?? _current;
                name = name[(slash + 1)..];
            }
            var defaultArg = !isFunc && a.Count >= 3 ? Val(a[2]) : null;
            if (a.Count >= (isFunc ? 3 : 4)) folder = ClassArg(a, isFunc ? 2 : 3);
            var v = folder.Add(new Variable { Name = name, Value = Val(a[1]), Transient = transient });
            if (defaultArg is not null && !defaultArg.Equals("_nodef", StringComparison.OrdinalIgnoreCase) && defaultArg.Length > 0)
                v.DefaultValue = defaultArg;
            if (isFunc)
            {
                // #VARFUNC: an inline function is an expanded-string variable with parameters.
                v.Type = VariableType.ExpandedString;
                v.Parameters.AddRange(CmudCodec.ParseArgList(args));
            }
            else if (a[1].Kind == ArgKind.Quoted)
            {
                // cMUD: "..." stores a literal string.
                v.Type = VariableType.String;
            }
        }

        private void Function(ScriptStatement s)
        {
            var (name, args) = SplitParams(s.Args[0].Text);
            var folder = ClassArg(s.Args, 2);
            var f = folder.Add(new FunctionSetting { Name = name, Script = s.Args[1].Text });
            f.Parameters.AddRange(CmudCodec.ParseArgList(args));
            ExtraArgs(s, 3, f);
        }

        // #MENU [id|number] caption {commands} [class subclass]
        private void Menu(ScriptStatement s)
        {
            var a = s.Args;
            var off = a.Count >= 3 && a[0].Kind != ArgKind.Brace && a[2].Kind == ArgKind.Brace ? 1 : 0;
            if (a.Count < off + 2) { Skip(s); return; }
            var folder = ClassArg(a, off + 2);
            var id = off == 1 && Int(a[0].Text) is null ? a[0].Text : "";
            var m = folder.Add(new MenuItem
            {
                Name = id, Caption = a[off].Text, Script = a[off + 1].Text,
                SubMenuClass = off + 3 < a.Count && a[off + 3].Text.Length > 0 ? a[off + 3].Text : null,
            });
            if (off == 1 && Int(a[0].Text) is { } number) m.SetExtension("menu.number", number.ToString(CultureInfo.InvariantCulture));
        }

        // #TAB word [value] [class]
        private void Tab(ScriptStatement s)
        {
            var a = s.Args;
            var folder = ClassArg(a, 2);
            folder.Add(new TabWord { Name = a[0].Text, Value = a.Count > 1 && a[1].Text.Length > 0 ? a[1].Text : null });
        }

        private void Class(ScriptStatement s)
        {
            var a = s.Args;
            if (a.Count == 0) { Skip(s); return; }
            var name = a[0].Text.Trim();
            if (name.Length == 0 || name == "0")
            {
                _current = _p.Root;
                return;
            }
            var folder = name.StartsWith("./", StringComparison.Ordinal)
                ? _current.ResolveClass(name[2..], create: true)
                : _p.Root.ResolveClass(name.TrimStart('/'), create: true);
            if (folder is null) { Skip(s); return; }
            if (a.Count >= 2)
            {
                var second = a[1].Text.Trim();
                if (second is "0" or "1" or "-1")
                {
                    folder.Enabled = second != "0";
                    return;
                }
                var flags = ClassFlags.None;
                foreach (var o in OptionList(second))
                {
                    var co = CmudCodec.ParseClassOption(o);
                    if (co == ClassFlags.None) folder.SetExtension(CmudExtensions.TextPrefix + "option:" + o, "1");
                    flags |= co;
                }
                folder.Flags = flags;
            }
            _current = folder;
        }

        private void Module(ScriptStatement s)
        {
            var name = s.Args.Count > 0 ? s.Args[0].Text.Trim() : "";
            if (name.Length == 0 || name == "0")
            {
                _current = _p.Root;
                return;
            }
            var folder = _p.Root.FindClass(name) ?? _p.Root.Add(new ClassFolder { Name = name });
            if (folder.ObjectType == ClassObjectType.Class) folder.ObjectType = ClassObjectType.Module;
            if (s.Args.Count > 1 && Int(s.Args[1].Text) is { } en) folder.Enabled = en != 0;
            _current = folder;
        }

        private void Key(ScriptStatement s)
        {
            var a = s.Args;
            var folder = ClassArg(a, 2);
            var m = folder.Add(new Macro { Key = a[0].Text.Trim(), Script = a[1].Text });
            var o = MacroOptions.Send;
            if (a.Count > 3)
                foreach (var opt in OptionList(a[3].Text))
                    switch (opt.ToLowerInvariant())
                    {
                        case "append": o |= MacroOptions.Append; break;
                        case "nosend": o &= ~MacroOptions.Send; break;
                        case "chain": o |= MacroOptions.DaisyChain; break;
                        default: m.SetExtension(CmudExtensions.TextPrefix + "option:" + opt, "1"); break;
                    }
            m.Options = o;
            if (KeyNames.ToShortcut(m.Key) is null)
                _w.Info(ImportWarningCodes.UnknownSubkind, $"key name '{m.Key}' is not recognised.", Loc(s));
        }

        private void Alarm(ScriptStatement s)
        {
            var a = s.Args;
            var off = HasId(a) ? 1 : 0;
            if (a.Count < off + 2) { Skip(s); return; }
            var folder = ClassArg(a, off + 2);
            var spec = a[off].Text;
            var al = folder.Add(new Alarm
            {
                Name = off == 1 ? a[0].Text : "", TimeSpec = spec, Script = a[off + 1].Text,
                Temporary = spec.TrimStart().StartsWith('+'),
            });
            if (off + 3 < a.Count)
            {
                var state = new StateOptions();
                ParseOptions(OptionList(a[off + 3].Text), state, s);
                al.Enabled = !state.Disabled;
                if (state.Priority is { } p) al.Priority = p;
            }
        }

        private void Event(ScriptStatement s)
        {
            var (name, args) = SplitParams(s.Args[0].Text);
            var folder = ClassArg(s.Args, 2);
            var e = folder.Add(new EventSetting { EventName = name, Script = s.Args[1].Text });
            e.Parameters.AddRange(CmudCodec.ParseArgList(args));
            ExtraArgs(s, 3, e);
        }

        /// <summary>#BUTTON positional arguments kept as extensions (index → key); 6, 20 and 21 are first-class.</summary>
        private static readonly Dictionary<int, string> ButtonArgs = new()
        {
            [5] = "button.value", [7] = "button.image", [8] = "button.autoSize", [9] = "button.width", [10] = "button.height",
            [11] = "button.autoPos", [12] = "button.top", [13] = "button.left", [14] = "button.offColor", [15] = "button.color",
            [17] = "button.margin", [19] = "button.options", [22] = "button.panel",
        };

        // #BUTTON id|number Off-caption On-command On-caption Off-command Value Variable Bitmap AutoSize Width Height AutoPos
        //         Top Left Off-color On-color Button-Kind Bitmap-margin Classname Options ToolTip ID PanelNum
        private void Button(ScriptStatement s)
        {
            var a = s.Args;
            string Arg(int i) => i < a.Count ? Val(a[i]) : "";
            var folder = ClassArg(a, 18);
            var kind = Arg(16);
            var bt = CmudCodec.ParseButtonType(kind.Split('|')[0]) ?? ButtonType.Push;
            var first = Arg(0).Trim();
            var id = Arg(21).Length > 0 ? Arg(21) : Int(first) is null ? first : "";
            SettingItem item;
            if (bt == ButtonType.Gauge)
            {
                var parts = kind.Split('|');
                item = folder.Add(new Gauge
                {
                    Name = id, Caption = Arg(1), ValueExpression = Arg(5),
                    MaxExpression = parts.Length > 3 ? parts[3] : "", Color = parts.Length > 1 ? parts[1] : null,
                });
            }
            else
            {
                var toggle = Arg(3).Length > 0 || Arg(4).Length > 0;
                item = folder.Add(new Button
                {
                    Name = id, Caption = toggle && Arg(3).Length > 0 ? Arg(3) : Arg(1), Script = Arg(2),
                    Type = toggle && bt == ButtonType.Push ? ButtonType.Toggle : bt,
                    OffCaption = toggle ? Arg(1) : null, OffScript = toggle ? Arg(4) : null,
                    Variable = Arg(6).Length > 0 ? Arg(6) : null, ToolTip = Arg(20).Length > 0 ? Arg(20) : null,
                });
            }
            if (Int(first) is { } num) item.SetExtension("button.number", num.ToString(CultureInfo.InvariantCulture));
            foreach (var (index, key) in ButtonArgs)
                if (index < a.Count && Val(a[index]).Length > 0 && !(item is Gauge && index == 5)) item.SetExtension(key, Val(a[index]));
            if (item is Gauge && Arg(6).Length > 0) item.SetExtension("button.variable", Arg(6));
            if (item is Gauge && Arg(20).Length > 0) item.SetExtension("button.hint", Arg(20));
        }

        // #GAUGE id caption [value maxvalue lowvalue class normcolor lowcolor backcolor]
        private void Gauge(ScriptStatement s)
        {
            var a = s.Args;
            string Arg(int i) => i < a.Count ? Val(a[i]) : "";
            var folder = ClassArg(a, 5);
            var g = folder.Add(new Gauge
            {
                Name = Arg(0), Caption = Arg(1), ValueExpression = Arg(2), MaxExpression = Arg(3),
                LowExpression = Arg(4).Length > 0 ? Arg(4) : null, Color = Arg(6).Length > 0 ? Arg(6) : null,
            });
            if (Arg(7).Length > 0) g.SetExtension("gauge.lowColor", Arg(7));
            if (Arg(8).Length > 0) g.SetExtension("gauge.backColor", Arg(8));
        }

        // #STATUS {string} [class id]
        private void Status(ScriptStatement s)
        {
            var a = s.Args;
            var folder = ClassArg(a, 1);
            folder.Add(new StatusBarItem { Name = a.Count > 2 ? a[2].Text : "", Expression = a[0].Text });
        }

        private void PathDef(ScriptStatement s)
        {
            var folder = ClassArg(s.Args, 2);
            folder.Add(new PathSetting { Name = s.Args[0].Text, Speedwalk = s.Args[1].Text });
        }

        // #DIR dirchar[revchar] dircommand [mapdir] [class]
        private void Direction(ScriptStatement s)
        {
            var a = s.Args;
            var chars = a[0].Text.Trim();
            if (chars.Length == 0) { Skip(s); return; }
            var folder = ClassArg(a, 3);
            var mapDir = a.Count > 2 ? CmudCodec.ParseMapDirection(a[2].Text) : MapDirection.None;
            if (mapDir is null)
            {
                _w.Warn(ImportWarningCodes.UnknownSubkind, $"unknown map direction '{a[2].Text}'.", Loc(s));
                mapDir = MapDirection.None;
            }
            var d = folder.Add(new DirectionSetting
            {
                Character = chars[..1], ReverseCharacter = chars.Length > 1 ? chars[1..2] : null, MapDirection = CmudCodec.ToCoreDirection(mapDir.Value),
            });
            d.Commands.AddRange(StringList.Parse(a[1].Text));
        }

        private static void ExtraArgs(ScriptStatement s, int from, SettingItem item)
        {
            for (var i = from; i < s.Args.Count; i++) item.SetExtension($"{CmudExtensions.TextPrefix}arg{i}", s.Args[i].ToString());
        }

        // ---------------------------------------------------------------- trigger options

        private sealed class StateOptions
        {
            public bool NoCr, Prompt, Case, Verbatim, NoTrig, Color, Disabled, Stop, Regex;
            public int? Priority, Param;
            public string? LineColor;
            public TriggerConditionType? Type;
            public string? TypeName;
            public List<string> Unknown = new();

            public (TriggerFlags, TriggerPatternType) ToFlags(bool temp)
            {
                var f = NoCr ? TriggerFlags.None : TriggerFlags.OnLine;
                if (Prompt) f |= TriggerFlags.OnPrompt;
                if (Case) f |= TriggerFlags.CaseSensitive;
                if (Color) f |= TriggerFlags.MatchColor;
                if (Stop) f |= TriggerFlags.StopFurther;
                if (Verbatim) f |= TriggerFlags.Verbatim;
                if (NoTrig) f |= TriggerFlags.NoTriggerOnTrigger;
                if (temp) f |= TriggerFlags.Temporary;
                if (Type == TriggerConditionType.CommandInput) f |= TriggerFlags.OnInput;
                var pt = Regex ? TriggerPatternType.Regex : TriggerPatternType.ZMud;
                return (f, pt);
            }

            public void ApplyExtensions(Dictionary<string, string> extensions)
            {
                if (TypeName is not null) extensions[CmudExtensions.StateType] = TypeName;
                if (Unknown.Count > 0) extensions[CmudExtensions.TextPrefix + "options"] = string.Join('|', Unknown);
            }
        }

        private void ParseOptions(List<string> options, StateOptions st, ScriptStatement s)
        {
            foreach (var raw in options)
            {
                var o = raw.Trim();
                var eq = o.IndexOf('=');
                var key = (eq >= 0 ? o[..eq] : o).Trim().ToLowerInvariant();
                var val = eq >= 0 ? o[(eq + 1)..].Trim() : "";
                switch (key)
                {
                    case "nocr": st.NoCr = true; break;
                    case "prompt": st.Prompt = true; break;
                    case "case": st.Case = true; break;
                    case "verbatim": st.Verbatim = true; break;
                    case "notrig": st.NoTrig = true; break;
                    case "color": st.Color = true; break;
                    case "disable" or "disabled": st.Disabled = true; break;
                    case "stop": st.Stop = true; break;
                    case "regex": st.Regex = true; break;
                    case "pri" or "priority": st.Priority = Int(val); break;
                    case "param": st.Param = Int(val); break;
                    case "line": st.LineColor = val; break;
                    default:
                        if (CmudCodec.ParseTriggerType(o, out var regex) is { } t)
                        {
                            st.Type = t;
                            st.Regex |= regex;
                        }
                        else if (CmudCodec.IsKnownUncodedStateType(o)) st.TypeName = o;
                        else
                        {
                            st.Unknown.Add(o);
                            _w.Info(ImportWarningCodes.Syntax, $"unknown trigger option '{o}'; kept.", Loc(s));
                        }
                        break;
                }
            }
        }
    }
}
