using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using AMud.Core.Model;
using AMud.Import.Cmud;
using EventHandler = AMud.Core.Model.EventHandler;

namespace AMud.Import.Xml;

/// <summary>
/// Imports the cMUD XML format (Package Editor File/Export, the per-setting XML tab and clipboard copies; see
/// docs/formats/cmud-other-files.md §6). Accepts a full <c>&lt;cmud&gt;</c> document or a bare fragment of setting elements.
/// Attributes and child elements that aMUD does not model are kept in <see cref="SettingExtras.Properties"/>.
/// </summary>
public static partial class CmudXmlReader
{
    /// <summary>Reads an XML file.</summary>
    public static SettingsImportResult ReadFile(string path) =>
        Read(File.ReadAllText(path), path, Path.GetFileNameWithoutExtension(path));

    /// <summary>Reads XML text.</summary>
    /// <exception cref="SettingsImportException">The text is not well-formed XML.</exception>
    public static SettingsImportResult Read(string xml, string? sourcePath = null, string? profileName = null)
    {
        var w = new ImportWarningList();
        var root = Parse(xml, sourcePath, w);
        var profile = new Profile { Name = profileName ?? "Imported" };
        var data = new CmudProfileData();
        var ctx = new Ctx(data, w);
        if (IsContainer(root)) ctx.ReadChildren(root, profile.Root);
        else ctx.ReadElement(root, profile.Root);
        return new SettingsImportResult(SettingsFormat.CmudXml, sourcePath, profile, data, w);
    }

    /// <summary>True when the text looks like cMUD XML (used for format detection).</summary>
    public static bool LooksLikeCmudXml(string text)
    {
        var t = StripDeclaration(text).TrimStart();
        return t.StartsWith('<') && SettingElementRegex().IsMatch(t[..Math.Min(t.Length, 400)]);
    }

    [GeneratedRegex(@"^<\s*(cmud|class|alias|var|trigger|macro|event|func|button|stat|status|module|window|path|dir|menu|tab)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SettingElementRegex();

    [GeneratedRegex(@"^\s*<\?xml[^>]*\?>", RegexOptions.IgnoreCase)]
    private static partial Regex DeclarationRegex();

    private static string StripDeclaration(string text)
    {
        text = text.TrimStart('﻿');
        // Forum copies often mangle the declaration (e.g. a non-breaking space before '?>'); it carries nothing we need.
        return DeclarationRegex().Replace(text, "", 1);
    }

    [GeneratedRegex(@"<(?![A-Za-z_/!?])")]
    private static partial Regex StrayLessThan();

    [GeneratedRegex(@"&(?!(?:amp|lt|gt|quot|apos|#\d+|#x[0-9a-fA-F]+);)")]
    private static partial Regex StrayAmpersand();

    private static XElement Parse(string xml, string? path, ImportWarningList w)
    {
        var body = StripDeclaration(xml).Trim();
        XmlException? first = null;
        foreach (var candidate in new[] { body, "<cmud>" + body + "</cmud>" })
        {
            try { return XElement.Parse(candidate, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo); }
            catch (XmlException ex) { first ??= ex; }
        }
        // Hand-copied exports (forums, wikis) often contain unescaped '<' and '&' inside scripts; repair and retry.
        var repaired = StrayAmpersand().Replace(StrayLessThan().Replace(body, "&lt;"), "&amp;");
        foreach (var candidate in new[] { repaired, "<cmud>" + repaired + "</cmud>" })
        {
            try
            {
                var e = XElement.Parse(candidate, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
                w.Info(ImportWarningCodes.Syntax, "unescaped '<' or '&' characters in the XML were repaired.");
                return e;
            }
            catch (XmlException) { }
        }
        throw new SettingsImportException($"Not well-formed cMUD XML: {first!.Message}", path, first);
    }

    private static bool IsContainer(XElement e) =>
        e.Name.LocalName.ToLowerInvariant() is "cmud" or "zmud" or "settings" or "package";

    private sealed class Ctx
    {
        private readonly CmudProfileData _data;
        private readonly ImportWarningList _w;

        public Ctx(CmudProfileData data, ImportWarningList w)
        {
            _data = data;
            _w = w;
        }

        public void ReadChildren(XElement parent, ClassFolder target)
        {
            var isSetting = !IsContainer(parent);
            foreach (var e in parent.Elements())
            {
                // Non-setting children of a class/module (uid, notes, ...) are properties of the folder, handled by Common.
                if (isSetting && !SettingChildren.Contains(e.Name.LocalName)) continue;
                ReadElement(e, target);
            }
        }

        private static string Where(XElement e)
        {
            var li = (IXmlLineInfo)e;
            var name = Attr(e, "name") ?? Attr(e, "key") ?? Attr(e, "event");
            return $"<{e.Name.LocalName}{(name is null ? "" : $" name=\"{name}\"")}>" + (li.HasLineInfo() ? $" line {li.LineNumber}" : "");
        }

        public void ReadElement(XElement e, ClassFolder target)
        {
            switch (e.Name.LocalName.ToLowerInvariant())
            {
                case "class": ReadClass(e, target); break;
                case "module": ReadObject(e, target, CmudObjectType.Module); break;
                case "window": ReadObject(e, target, CmudObjectType.Window); break;
                case "alias": ReadAlias(e, target); break;
                case "var": case "variable": ReadVar(e, target); break;
                case "trigger": ReadTrigger(e, target); break;
                case "macro": case "key": ReadMacro(e, target); break;
                case "event": ReadEvent(e, target); break;
                case "button": ReadButton(e, target); break;
                case "stat": case "status": ReadStatus(e, target); break;
                case "path": ReadPath(e, target); break;
                case "dir": case "direction": ReadDirection(e, target); break;
                case "func": case "function": Preserve(e, target, CmudKind.Function); break;
                case "menu": Preserve(e, target, CmudKind.Menu); break;
                case "tab": Preserve(e, target, CmudKind.TabWord); break;
                case "cmud": ReadChildren(e, target); break;
                default:
                    Preserve(e, target, (CmudKind)(-1));
                    _w.Warn(ImportWarningCodes.UnknownKind, $"unknown element <{e.Name.LocalName}>; preserved for XML export.", Where(e));
                    break;
            }
        }

        // ---------------------------------------------------------------- helpers

        private static string? Attr(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => string.Equals(a.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))?.Value;

        private static XElement? Child(XElement e, string name) =>
            e.Elements().FirstOrDefault(c => string.Equals(c.Name.LocalName, name, StringComparison.OrdinalIgnoreCase));

        private static string? ChildText(XElement e, string name) => Child(e, name)?.Value;

        internal static bool? Bool(string? v) => v?.Trim().ToLowerInvariant() switch
        {
            null => null,
            "true" or "1" or "yes" or "-1" or "on" => true,
            "false" or "0" or "no" or "off" => false,
            _ => null,
        };

        private static int? Int(string? v) =>
            int.TryParse(v?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : null;

        /// <summary>Applies the common attributes and stores everything not handled as properties.</summary>
        private SettingExtras Common(XElement e, SettingItem item, HashSet<string> handledAttrs, HashSet<string> handledChildren)
        {
            item.Enabled = Bool(Attr(e, "enabled")) ?? true;
            if (Int(Attr(e, "priority")) is { } p) item.Priority = p;
            if ((ChildText(e, "notes") ?? ChildText(e, "comment") ?? Attr(e, "notes")) is { } notes) item.Comment = notes;
            if (item is ScriptedSetting s)
            {
                s.Language = CmudCodec.LanguageFromName(Attr(e, "language"));
                if (Attr(e, "language") is { } lang && s.Language == ScriptLanguage.ZScript && !lang.Equals("zscript", StringComparison.OrdinalIgnoreCase))
                    _w.Warn(ImportWarningCodes.UnknownLanguage, $"script language '{lang}' is not supported; treated as zScript.", Where(e));
            }
            var ex = _data.For(item);
            KeepUnknown(e, ex, handledAttrs, handledChildren);
            return ex;
        }

        private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase) { "id", "copy", "enabled", "priority", "language", "notes", "comment" };

        private static void KeepUnknown(XElement e, SettingExtras ex, HashSet<string> handledAttrs, HashSet<string> handledChildren)
        {
            foreach (var a in e.Attributes())
                if (!Ignored.Contains(a.Name.LocalName) && !handledAttrs.Contains(a.Name.LocalName))
                    ex.SetProperty("@" + a.Name.LocalName, a.Value);
            foreach (var c in e.Elements())
                if (!Ignored.Contains(c.Name.LocalName) && !handledChildren.Contains(c.Name.LocalName))
                    ex.SetProperty(c.Name.LocalName, c.HasElements ? string.Concat(c.Nodes().Select(n => n.ToString())) : c.Value);
        }

        private static HashSet<string> Set(params string[] names) => new(names, StringComparer.OrdinalIgnoreCase);

        private static string Value(XElement e)
        {
            if (Child(e, "value") is { } v) return v.Value;
            // Some exports put the value as direct text content.
            return e.HasElements ? string.Concat(e.Nodes().OfType<XText>().Select(t => t.Value)).Trim() : e.Value;
        }

        // ---------------------------------------------------------------- elements

        private void ReadClass(XElement e, ClassFolder target)
        {
            var f = target.Add(new ClassFolder { Name = Attr(e, "name") ?? "" });
            var ex = Common(e, f, Set("name", "enable", "disable", "remove", "hidden", "menu", "setdef"), SettingChildren);
            var opts = CmudClassOptions.None;
            foreach (var o in new[] { "enable", "disable", "remove", "hidden", "menu", "setdef" })
                if (Bool(Attr(e, o)) == true) opts |= CmudCodec.ParseClassOption(o);
            f.Flags = CmudCodec.ToCoreClassFlags(opts);
            var rest = opts & ~(CmudClassOptions.Enable | CmudClassOptions.Disable);
            if (rest != 0) ex.ClassOptions = rest;
            ReadChildren(e, f);
        }

        private static readonly HashSet<string> SettingChildren = Set(
            "class", "module", "window", "alias", "var", "variable", "trigger", "macro", "key", "event", "button", "stat", "status",
            "path", "dir", "direction", "func", "function", "menu", "tab");

        private void ReadObject(XElement e, ClassFolder target, CmudObjectType type)
        {
            var f = target.Add(new ClassFolder { Name = Attr(e, "name") ?? "", Flags = ClassFlags.Module });
            var ex = Common(e, f, Set("name"), new HashSet<string>(SettingChildren.Append("uid"), StringComparer.OrdinalIgnoreCase));
            ex.ObjectType = type;
            ex.Guid = ChildText(e, "uid")?.Trim();
            if (!target.IsRoot) _w.Info(ImportWarningCodes.OrphanRow, "module/window nested inside another setting.", Where(e));
            ReadChildren(e, f);
        }

        private void ReadAlias(XElement e, ClassFolder target)
        {
            var a = target.Add(new Alias { Name = Attr(e, "name") ?? "", Script = Value(e) });
            var ex = Common(e, a, Set("name", "autoappend", "regex"), Set("value", "arglist"));
            ex.AutoAppend = Bool(Attr(e, "autoappend"));
            a.IsRegex = Bool(Attr(e, "regex")) ?? false;
            ex.ArgList = ChildText(e, "arglist") ?? Attr(e, "arglist");
        }

        private void ReadVar(XElement e, ClassFolder target)
        {
            var v = target.Add(new Variable { Name = Attr(e, "name") ?? "", Value = Value(e) });
            var ex = Common(e, v, Set("name", "type", "sorted", "usedef", "default", "arglist"), Set("value", "json", "default", "arglist"));
            var typeName = Attr(e, "type");
            var vt = CmudCodec.ParseVariableType(typeName);
            if (vt is null)
            {
                _w.Warn(ImportWarningCodes.UnknownSubkind, $"variable type '{typeName}' is unknown; imported as Auto.", Where(e));
                ex.SetProperty("@type", typeName!);
                vt = CmudVariableType.Auto;
            }
            v.Type = CmudCodec.ToCoreVariableType(vt.Value);
            if (CmudCodec.FromCoreVariableType(v.Type) != vt) ex.VariableType = vt;
            if (Attr(e, "sorted") is { } sorted) ex.Sorted = Bool(sorted) ?? sorted != "0";
            ex.Json = ChildText(e, "json");
            ex.ArgList = ChildText(e, "arglist") ?? Attr(e, "arglist");
            v.UseDefault = Bool(Attr(e, "usedef")) ?? false;
            v.DefaultValue = ChildText(e, "default") ?? Attr(e, "default");
            if (v.UseDefault && v.DefaultValue is null) v.DefaultValue = v.Value;
        }

        private static readonly HashSet<string> TriggerAttrs = Set(
            "name", "type", "param", "case", "repeat", "regex", "newline", "prompt", "temp", "saved", "stop", "color", "ansi",
            "verbatim", "trigontrig", "notrig", "linecolor", "trigcolor", "pattern");

        private void ReadTrigger(XElement e, ClassFolder target)
        {
            var typeName = Attr(e, "type");
            var st = CmudCodec.ParseStateType(typeName);
            if (st == CmudTriggerStateType.Alarm)
            {
                var spec = ChildText(e, "pattern") ?? Attr(e, "pattern") ?? "";
                var al = target.Add(new Alarm { Name = Attr(e, "name") ?? "", TimeSpec = spec, Script = ChildText(e, "value") ?? "" });
                var aex = Common(e, al, TriggerAttrs, Set("pattern", "value", "trigger"));
                al.Temporary = Bool(Attr(e, "temp")) == true || spec.TrimStart().StartsWith('+');
                if (Bool(Attr(e, "saved")) == false) aex.NotSaved = true;
                if (e.Elements().Any(c => c.Name.LocalName.Equals("trigger", StringComparison.OrdinalIgnoreCase)))
                    _w.Warn(ImportWarningCodes.NotRepresentable, "additional states of an alarm are not supported; dropped.", Where(e));
                return;
            }

            var t = target.Add(new Trigger
            {
                Name = Attr(e, "name") ?? "", Pattern = ChildText(e, "pattern") ?? Attr(e, "pattern") ?? "",
                Script = ChildText(e, "value") ?? "",
            });
            var ex = Common(e, t, TriggerAttrs, Set("pattern", "value", "trigger"));
            var (flags, pt) = TriggerOptions(e, st, ex);
            t.Flags = flags;
            t.PatternType = pt;
            ApplyType(e, typeName, st, ex, isFirst: true);
            if (Int(Attr(e, "param")) is { } param && param != 0) ex.Param = param;

            var i = 0;
            foreach (var s in e.Elements().Where(c => c.Name.LocalName.Equals("trigger", StringComparison.OrdinalIgnoreCase)))
            {
                var sTypeName = Attr(s, "type");
                var sst = CmudCodec.ParseStateType(sTypeName) ?? CmudTriggerStateType.Pattern;
                var cex = ex.ForCondition(i);
                var cond = new TriggerCondition
                {
                    Pattern = ChildText(s, "pattern") ?? Attr(s, "pattern") ?? "",
                    Script = ChildText(s, "value") ?? "",
                    Param = Int(Attr(s, "param")) ?? 0,
                    Language = CmudCodec.LanguageFromName(Attr(s, "language") ?? Attr(e, "language")),
                    ConditionType = CmudCodec.ToCoreConditionType(sst, out var exact),
                };
                (cond.Flags, cond.PatternType) = TriggerOptions(s, sst, cex);
                if (!exact || sst == CmudTriggerStateType.Regex) cex.StateType = sst;
                ApplyType(s, sTypeName, CmudCodec.ParseStateType(sTypeName), cex, isFirst: false);
                KeepUnknown(s, cex, new HashSet<string>(TriggerAttrs.Append("enabled"), StringComparer.OrdinalIgnoreCase), Set("pattern", "value", "trigger"));
                if (s.Elements().Any(c => c.Name.LocalName.Equals("trigger", StringComparison.OrdinalIgnoreCase)))
                    _w.Warn(ImportWarningCodes.Syntax, "trigger states nested inside a state are flattened.", Where(s));
                t.Conditions.Add(cond);
                i++;
            }
            // Grand-children states (malformed nesting) are appended in document order.
            foreach (var deep in e.Elements().Where(c => c.Name.LocalName.Equals("trigger", StringComparison.OrdinalIgnoreCase))
                         .SelectMany(c => c.Descendants().Where(d => d.Name.LocalName.Equals("trigger", StringComparison.OrdinalIgnoreCase))))
            {
                var dst = CmudCodec.ParseStateType(Attr(deep, "type")) ?? CmudTriggerStateType.Pattern;
                var cond = new TriggerCondition
                {
                    Pattern = ChildText(deep, "pattern") ?? "", Script = ChildText(deep, "value") ?? "", Param = Int(Attr(deep, "param")) ?? 0,
                    ConditionType = CmudCodec.ToCoreConditionType(dst, out _),
                };
                (cond.Flags, cond.PatternType) = TriggerOptions(deep, dst, ex.ForCondition(i));
                t.Conditions.Add(cond);
                i++;
            }
        }

        private void ApplyType(XElement e, string? typeName, CmudTriggerStateType? st, SettingExtras ex, bool isFirst)
        {
            if (string.IsNullOrWhiteSpace(typeName)) return;
            if (st is null)
            {
                ex.StateTypeName = typeName;
                if (CmudCodec.IsKnownUncodedStateType(typeName))
                    _w.Info(ImportWarningCodes.UnknownSubkind, $"trigger type '{typeName}' is kept by name (its pkg code is unverified).", Where(e));
                else
                    _w.Warn(ImportWarningCodes.UnknownSubkind, $"unknown trigger type '{typeName}'; kept by name.", Where(e));
            }
            else if (isFirst && st is not (CmudTriggerStateType.Pattern or CmudTriggerStateType.Regex or CmudTriggerStateType.CommandInput))
                ex.StateType = st;
        }

        private static (TriggerFlags, TriggerPatternType) TriggerOptions(XElement e, CmudTriggerStateType? st, SettingExtras ex)
        {
            var f = TriggerFlags.OnLine;
            if (Bool(Attr(e, "newline")) == false) f &= ~TriggerFlags.OnLine;
            if (Bool(Attr(e, "prompt")) == true) f |= TriggerFlags.OnPrompt;
            if (Bool(Attr(e, "case")) == true) f |= TriggerFlags.CaseSensitive;
            if (Bool(Attr(e, "repeat")) == true) f |= TriggerFlags.RepeatMatches;
            if (Bool(Attr(e, "stop")) == true) f |= TriggerFlags.StopFurther;
            if (Bool(Attr(e, "temp")) == true) f |= TriggerFlags.Temporary;
            if (Bool(Attr(e, "color") ?? Attr(e, "ansi")) == true) f |= TriggerFlags.MatchColor;
            if (st == CmudTriggerStateType.CommandInput) f |= TriggerFlags.OnInput;
            if (Bool(Attr(e, "verbatim")) is { } vb) ex.Verbatim = vb;
            if (Bool(Attr(e, "trigontrig")) is { } tt) ex.TriggerOnTrigger = tt;
            if (Bool(Attr(e, "notrig")) == true) ex.TriggerOnTrigger = false;
            if (Bool(Attr(e, "saved")) == false) ex.NotSaved = true;
            if ((Attr(e, "linecolor") ?? Attr(e, "trigcolor")) is { Length: > 0 } lc) ex.LineColor = lc;
            var pt = Bool(Attr(e, "regex")) == true || st == CmudTriggerStateType.Regex ? TriggerPatternType.Regex : TriggerPatternType.ZMud;
            return (f, pt);
        }

        private void ReadMacro(XElement e, ClassFolder target)
        {
            var m = target.Add(new Macro { Key = Attr(e, "key") ?? Attr(e, "name") ?? "", Script = Value(e) });
            var ex = Common(e, m, Set("key", "name", "append", "nosend", "chain", "send", "daisy"), Set("value"));
            var o = CmudMacroOptions.Send;
            if (Bool(Attr(e, "nosend")) == true || Bool(Attr(e, "send")) == false) o &= ~CmudMacroOptions.Send;
            if (Bool(Attr(e, "append")) == true) o |= CmudMacroOptions.Append;
            if (Bool(Attr(e, "chain") ?? Attr(e, "daisy")) == true) o |= CmudMacroOptions.DaisyChain;
            ex.MacroOptions = o;
            if (KeyNames.ToShortcut(m.Key) is null)
                _w.Info(ImportWarningCodes.UnknownSubkind, $"key name '{m.Key}' is not recognised.", Where(e));
        }

        private void ReadEvent(XElement e, ClassFolder target)
        {
            var ev = target.Add(new EventHandler { EventName = Attr(e, "event") ?? Attr(e, "name") ?? "", Script = Value(e) });
            var ex = Common(e, ev, Set("event", "name"), Set("value", "arglist"));
            ex.ArgList = ChildText(e, "arglist") ?? Attr(e, "arglist");
            ev.Parameters.AddRange(CmudCodec.ParseArgList(ex.ArgList));
        }

        private void ReadButton(XElement e, ClassFolder target)
        {
            var typeName = Attr(e, "type");
            var bt = CmudCodec.ParseButtonType(typeName);
            if (bt is null)
            {
                _w.Warn(ImportWarningCodes.UnknownSubkind, $"button type '{typeName}' is unknown; imported as a push button.", Where(e));
                bt = CmudButtonType.Push;
            }
            if (bt == CmudButtonType.Gauge)
            {
                var g = target.Add(new Gauge
                {
                    Name = Attr(e, "name") ?? "", Caption = ChildText(e, "caption") ?? "",
                    ValueExpression = ChildText(e, "value") ?? ChildText(e, "gaugevalue") ?? "",
                    MaxExpression = Attr(e, "gaugemax") ?? ChildText(e, "gaugemax") ?? "",
                    Color = Attr(e, "color"),
                });
                var gex = Common(e, g, Set("name", "type", "color", "gaugemax"), Set("caption", "value", "gaugemax"));
                if (g.ValueExpression.Length == 0 && Attr(e, "variable") is { } gv) g.ValueExpression = "@" + gv;
                gex.ButtonType = CmudButtonType.Gauge;
                return;
            }
            var b = target.Add(new Button
            {
                Name = Attr(e, "name") ?? "", Caption = ChildText(e, "caption") ?? "", Script = ChildText(e, "value") ?? "",
                IsToggle = bt == CmudButtonType.Toggle,
                OffCaption = ChildText(e, "offcaption") ?? ChildText(e, "caption2"), OffScript = ChildText(e, "offvalue") ?? ChildText(e, "value2"),
            });
            var ex = Common(e, b, Set("name", "type"), Set("caption", "value", "offcaption", "caption2", "offvalue", "value2"));
            if (bt is not (CmudButtonType.Push or CmudButtonType.Toggle)) ex.ButtonType = bt;
        }

        private void ReadStatus(XElement e, ClassFolder target)
        {
            var s = target.Add(new StatusBarItem { Name = Attr(e, "name") ?? "", Expression = Value(e) });
            Common(e, s, Set("name"), Set("value"));
        }

        private void ReadPath(XElement e, ClassFolder target)
        {
            var p = target.Add(new PathSetting { Name = Attr(e, "name") ?? "", Speedwalk = Value(e) });
            Common(e, p, Set("name"), Set("value"));
        }

        // No forum sample contains a <dir> element; this reads the attribute names aMUD's exporter writes.
        private void ReadDirection(XElement e, ClassFolder target)
        {
            var name = Attr(e, "name") ?? "";
            var rev = Attr(e, "reverse");
            if (rev is null && name.Length == 2) { rev = name[1..]; name = name[..1]; }
            _data.Directions.Add(new DirectionDefinition
            {
                Character = name, ReverseCharacter = string.IsNullOrEmpty(rev) ? null : rev,
                MapDirection = CmudCodec.ParseMapDirection(Attr(e, "mapdir") ?? Attr(e, "dir")) ?? MapDirection.None,
                Commands = StringList.Parse(Value(e)), Enabled = Bool(Attr(e, "enabled")) ?? true,
                Priority = Int(Attr(e, "priority")) ?? 0, ParentId = target.IsRoot ? null : target.Id,
            });
            _w.Info(ImportWarningCodes.UnverifiedBits, "the XML form of directions is unverified (no sample).", Where(e));
        }

        private void Preserve(XElement e, ClassFolder target, CmudKind kind)
        {
            var row = new CmudRow
            {
                Kind = CmudInt.Of((int)kind), Subkind = CmudInt.Of(0), Valkind = CmudInt.Of(CmudCodec.ValkindFromLanguage(CmudCodec.LanguageFromName(Attr(e, "language")))),
                Enabled = CmudInt.Of(Bool(Attr(e, "enabled")) == false ? 0 : -1), Priority = CmudInt.Of(Int(Attr(e, "priority")) ?? 0),
                Flag = CmudInt.Of(0), Opt = CmudInt.Of(0), State = CmudInt.Of(0), UserInt = CmudInt.Of(0),
                Name = Attr(e, "name") ?? "", Val = ChildText(e, "value") ?? "", UserVal = "", Comment = "",
            };
            row.IdName = row.Name;
            var arg = ChildText(e, "arglist");
            row.Options = arg is null ? "" : "<opt>" + new XElement("arglist", arg).ToString(SaveOptions.DisableFormatting) + "</opt>";
            _data.Unsupported.Add(new PreservedSetting
            {
                Kind = kind, Row = row, ParentId = target.IsRoot ? null : target.Id,
                SourceXml = e.ToString(SaveOptions.DisableFormatting),
            });
            if ((int)kind >= 0)
                _w.Warn(ImportWarningCodes.UnsupportedKind, $"{kind} settings have no aMUD equivalent yet; preserved.", Where(e));
        }
    }
}
