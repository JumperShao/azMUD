using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AMud.Core.Model;
using AMud.Import.Cmud;
using EventHandler = AMud.Core.Model.EventHandler;

namespace AMud.Import.Xml;

/// <summary>
/// Exports settings in the cMUD XML format (<c>&lt;cmud&gt;...&lt;/cmud&gt;</c>), which cMUD's Package Editor can import
/// (File/Import) or paste. Attributes follow the order and conventions of real cMUD exports: booleans only when they differ
/// from the default, <c>language</c> only for Lua. Properties preserved from an XML import are written back.
/// </summary>
public static class CmudXmlWriter
{
    /// <summary>Exports a whole profile.</summary>
    public static string Write(Profile profile, ImportWarningList? warnings = null) =>
        Write(profile, profile.Root.Children, warnings);

    /// <summary>Exports selected settings (e.g. a class folder) of <paramref name="profile"/>.</summary>
    public static string Write(Profile profile, IEnumerable<SettingItem> items, ImportWarningList? warnings = null)
    {
        var w = warnings ?? new ImportWarningList();
        var data = profile.TryGetCmudData() ?? new CmudProfileData();
        var ctx = new Ctx(data, w);
        var list = items.ToList();
        var root = new XElement("cmud");
        foreach (var item in list) ctx.WriteItem(root, item);
        if (list.Count > 0 && list.All(i => i.Parent == profile.Root)) ctx.WriteExtras(root, null, profile.Root.Id);
        return Serialize(root);
    }

    /// <summary>Writes a whole profile to a file.</summary>
    public static void WriteFile(Profile profile, string path, ImportWarningList? warnings = null) =>
        Native.ProfileStore.WriteAtomic(path, Write(profile, warnings));

    private static string Serialize(XElement root)
    {
        var sb = new StringBuilder();
        var settings = new XmlWriterSettings
        {
            Indent = true, IndentChars = "  ", OmitXmlDeclaration = false, Encoding = new UTF8Encoding(false),
            NewLineHandling = NewLineHandling.None,
        };
        using (var xw = XmlWriter.Create(new StringWriter(sb, CultureInfo.InvariantCulture), settings))
            new XDocument(root).Save(xw);
        return sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"UTF-8\"") + "\n";
    }

    private sealed class Ctx
    {
        private readonly CmudProfileData _data;
        private readonly ImportWarningList _w;

        public Ctx(CmudProfileData data, ImportWarningList w)
        {
            _data = data;
            _w = w;
        }

        private static string B(bool v) => v ? "true" : "false";

        private static void Put(XElement e, string name, string? value)
        {
            if (value is not null) e.SetAttributeValue(name, value);
        }

        private static void Text(XElement e, string name, string? value)
        {
            if (value is null) return;
            e.Add(new XElement(name, value));
        }

        private static void CommonAttrs(XElement e, SettingItem item, bool writePriority = true)
        {
            if (writePriority && item.Priority != 0) Put(e, "priority", item.Priority.ToString(CultureInfo.InvariantCulture));
            if (!item.Enabled) Put(e, "enabled", "false");
            if (item is ScriptedSetting { Language: ScriptLanguage.Lua }) Put(e, "language", "Lua");
        }

        private static void Restore(XElement e, SettingExtras? ex)
        {
            if (ex?.Properties is null) return;
            foreach (var (k, v) in ex.Properties.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (k.StartsWith('@'))
                {
                    if (e.Attribute(k[1..]) is null && XmlName(k[1..])) e.SetAttributeValue(k[1..], v);
                }
                else if (XmlName(k) && e.Element(k) is null) e.Add(new XElement(k, v));
            }
        }

        private static bool XmlName(string n)
        {
            try { XmlConvert.VerifyName(n); return true; }
            catch (XmlException) { return false; }
        }

        private static void Notes(XElement e, SettingItem item)
        {
            if (!string.IsNullOrEmpty(item.Comment)) e.Add(new XElement("notes", item.Comment));
        }

        public void WriteItem(XElement parent, SettingItem item)
        {
            var ex = _data.Get(item);
            switch (item)
            {
                case ClassFolder f:
                {
                    var isObject = f.Parent?.IsRoot == true && ((f.Flags & ClassFlags.Module) != 0 || ex?.ObjectType is not null);
                    var e = new XElement(isObject ? ex?.ObjectType == CmudObjectType.Window ? "window" : "module" : "class");
                    Put(e, "name", f.Name);
                    if (!f.Enabled) Put(e, "enabled", "false");
                    if (!isObject)
                    {
                        var o = CmudCodec.FromCoreClassFlags(f.Flags, ex?.ClassOptions);
                        foreach (var (flag, name) in new[]
                                 {
                                     (CmudClassOptions.Enable, "enable"), (CmudClassOptions.Disable, "disable"),
                                     (CmudClassOptions.Remove, "remove"), (CmudClassOptions.Hidden, "hidden"),
                                     (CmudClassOptions.Menu, "menu"), (CmudClassOptions.SetDefault, "setdef"),
                                 })
                            if (o.HasFlag(flag)) Put(e, name, "true");
                        if (ex?.ObjectType == CmudObjectType.Map)
                            _w.Info(ImportWarningCodes.NotRepresentable, $"map object '{f.Name}' exported as a module.");
                    }
                    else if (ex?.Guid is { } g) e.Add(new XElement("uid", g));
                    Notes(e, f);
                    Restore(e, ex);
                    foreach (var c in f.Children) WriteItem(e, c);
                    WriteExtras(e, f, f.Id);
                    parent.Add(e);
                    return;
                }
                case Alias a:
                {
                    var e = new XElement("alias");
                    Put(e, "name", a.Name);
                    if (ex?.AutoAppend == true) Put(e, "autoappend", "true");
                    if (a.IsRegex) Put(e, "regex", "true");
                    CommonAttrs(e, a);
                    Text(e, "value", a.Script);
                    Text(e, "arglist", NullIfEmpty(ex?.ArgList));
                    Notes(e, a);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case Variable v:
                {
                    var e = new XElement("var");
                    Put(e, "name", v.Name);
                    Put(e, "type", CmudCodec.VariableTypeName(CmudCodec.FromCoreVariableType(v.Type, ex?.VariableType)));
                    if (ex?.Sorted == true) Put(e, "sorted", "1");
                    if (v.UseDefault) Put(e, "usedef", "true");
                    CommonAttrs(e, v);
                    Text(e, "value", v.Value);
                    Text(e, "json", ex?.Json);
                    if (v.DefaultValue is not null && !(v.UseDefault && v.DefaultValue == v.Value)) Text(e, "default", v.DefaultValue);
                    Text(e, "arglist", NullIfEmpty(ex?.ArgList));
                    Notes(e, v);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case Trigger t:
                {
                    var e = new XElement("trigger");
                    Put(e, "name", NullIfEmpty(t.Name));
                    var st = ex?.StateType ?? ((t.Flags & TriggerFlags.OnInput) != 0 ? CmudTriggerStateType.CommandInput : CmudTriggerStateType.Pattern);
                    if (ex?.StateTypeName is { } stn) Put(e, "type", stn);
                    else if (st is not (CmudTriggerStateType.Pattern or CmudTriggerStateType.Regex)) Put(e, "type", CmudCodec.StateTypeName(st));
                    if (ex?.Param is { } p and not 0) Put(e, "param", p.ToString(CultureInfo.InvariantCulture));
                    if (t.Priority != 0) Put(e, "priority", t.Priority.ToString(CultureInfo.InvariantCulture));
                    TriggerAttrs(e, t.Flags, t.PatternType, ex);
                    if (!t.Enabled) Put(e, "enabled", "false");
                    if ((t.Flags & TriggerFlags.Temporary) != 0) Put(e, "temp", "true");
                    if (ex?.NotSaved == true) Put(e, "saved", "false");
                    if (t.Language == ScriptLanguage.Lua) Put(e, "language", "Lua");
                    Text(e, "pattern", t.Pattern);
                    Text(e, "value", t.Script);
                    Notes(e, t);
                    for (var i = 0; i < t.Conditions.Count; i++)
                    {
                        var c = t.Conditions[i];
                        var cex = ex?.GetCondition(i);
                        var s = new XElement("trigger");
                        var cst = CmudCodec.ResolveStateType(cex?.StateType, c.ConditionType, c.PatternType, c.Flags);
                        if (cex?.StateTypeName is { } cstn) Put(s, "type", cstn);
                        else if (cst is not (CmudTriggerStateType.Pattern or CmudTriggerStateType.Regex)) Put(s, "type", CmudCodec.StateTypeName(cst));
                        if (c.Param != 0) Put(s, "param", c.Param.ToString(CultureInfo.InvariantCulture));
                        TriggerAttrs(s, c.Flags, c.PatternType, cex);
                        if ((c.Flags & TriggerFlags.Temporary) != 0) Put(s, "temp", "true");
                        if (c.Language == ScriptLanguage.Lua) Put(s, "language", "Lua");
                        Text(s, "pattern", c.Pattern);
                        Text(s, "value", c.Script);
                        Restore(s, cex);
                        e.Add(s);
                    }
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case Alarm al:
                {
                    var e = new XElement("trigger");
                    Put(e, "name", NullIfEmpty(al.Name));
                    Put(e, "type", "Alarm");
                    CommonAttrs(e, al);
                    if (al.Temporary && !al.TimeSpec.TrimStart().StartsWith('+')) Put(e, "temp", "true");
                    if (ex?.NotSaved == true) Put(e, "saved", "false");
                    Text(e, "pattern", al.TimeSpec);
                    Text(e, "value", al.Script);
                    Notes(e, al);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case Macro m:
                {
                    var e = new XElement("macro");
                    Put(e, "key", m.Key);
                    var o = ex?.MacroOptions ?? CmudMacroOptions.Send;
                    if ((o & CmudMacroOptions.Send) == 0) Put(e, "nosend", "true");
                    if ((o & CmudMacroOptions.Append) != 0) Put(e, "append", "true");
                    if ((o & CmudMacroOptions.DaisyChain) != 0) Put(e, "chain", "true");
                    CommonAttrs(e, m);
                    Text(e, "value", m.Script);
                    Notes(e, m);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case EventHandler ev:
                {
                    var e = new XElement("event");
                    Put(e, "event", ev.EventName);
                    CommonAttrs(e, ev);
                    Text(e, "value", ev.Script);
                    Text(e, "arglist", NullIfEmpty(CmudCodec.ResolveArgList(ex?.ArgList, ev.Parameters)));
                    Notes(e, ev);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case Button b:
                {
                    var e = new XElement("button");
                    Put(e, "name", NullIfEmpty(b.Name));
                    var bt = b.IsToggle ? CmudButtonType.Toggle : ex?.ButtonType ?? CmudButtonType.Push;
                    Put(e, "type", CmudCodec.ButtonTypeName(bt));
                    CommonAttrs(e, b);
                    Text(e, "caption", b.Caption);
                    Text(e, "value", b.Script);
                    Text(e, "offcaption", b.OffCaption);
                    Text(e, "offvalue", b.OffScript);
                    Notes(e, b);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case Gauge g:
                {
                    var e = new XElement("button");
                    Put(e, "name", NullIfEmpty(g.Name));
                    Put(e, "type", "Gauge");
                    Put(e, "color", g.Color);
                    Put(e, "gaugemax", NullIfEmpty(g.MaxExpression));
                    CommonAttrs(e, g);
                    Text(e, "caption", g.Caption);
                    Text(e, "value", g.ValueExpression);
                    Notes(e, g);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case StatusBarItem s:
                {
                    var e = new XElement("stat");
                    Put(e, "name", s.Name);
                    CommonAttrs(e, s);
                    Text(e, "value", s.Expression);
                    Notes(e, s);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                case PathSetting ps:
                {
                    var e = new XElement("path");
                    Put(e, "name", ps.Name);
                    CommonAttrs(e, ps);
                    Text(e, "value", ps.Speedwalk);
                    Notes(e, ps);
                    Restore(e, ex);
                    parent.Add(e);
                    return;
                }
                default:
                    _w.Warn(ImportWarningCodes.NotRepresentable, $"{item.GetType().Name} '{item.Name}' has no XML form; skipped.");
                    return;
            }
        }

        private static void TriggerAttrs(XElement e, TriggerFlags f, TriggerPatternType pt, SettingExtras? ex)
        {
            if ((f & TriggerFlags.CaseSensitive) != 0) Put(e, "case", "true");
            if ((f & TriggerFlags.RepeatMatches) != 0) Put(e, "repeat", "true");
            if (pt == TriggerPatternType.Regex) Put(e, "regex", "true");
            if ((f & TriggerFlags.OnLine) == 0) Put(e, "newline", "false");
            if ((f & TriggerFlags.OnPrompt) != 0) Put(e, "prompt", "true");
            if ((f & TriggerFlags.StopFurther) != 0) Put(e, "stop", "true");
            if ((f & TriggerFlags.MatchColor) != 0) Put(e, "color", "true");
            if (ex?.Verbatim == true) Put(e, "verbatim", "true");
            if (ex?.TriggerOnTrigger == false) Put(e, "trigontrig", "false");
            if (ex?.LineColor is { Length: > 0 } lc) Put(e, "linecolor", lc);
        }

        /// <summary>Directions, locations and preserved settings whose parent is <paramref name="folderId"/>.</summary>
        public void WriteExtras(XElement parent, ClassFolder? folder, string folderId)
        {
            bool Mine(string? pid) => folder is null ? pid is null || pid == folderId : pid == folderId;
            foreach (var d in _data.Directions.Where(d => Mine(d.ParentId)))
            {
                var e = new XElement("dir");
                Put(e, "name", d.Character);
                Put(e, "reverse", d.ReverseCharacter);
                Put(e, "mapdir", CmudCodec.MapDirectionKeyword(d.MapDirection));
                if (d.Priority != 0) Put(e, "priority", d.Priority.ToString(CultureInfo.InvariantCulture));
                if (!d.Enabled) Put(e, "enabled", "false");
                Text(e, "value", StringList.Format(d.Commands));
                parent.Add(e);
            }
            if (_data.Directions.Any(d => Mine(d.ParentId)))
                _w.Info(ImportWarningCodes.NotRepresentable, "directions are exported with an unverified <dir> element layout.");
            foreach (var l in _data.Locations.Where(l => Mine(l.ParentId)))
                _w.Info(ImportWarningCodes.NotRepresentable, $"map location '{l.Name}' has no known XML form; skipped.");
            foreach (var u in _data.Unsupported.Where(u => Mine(u.ParentId)))
            {
                if (u.SourceXml is not null)
                {
                    try { parent.Add(XElement.Parse(u.SourceXml)); continue; }
                    catch (XmlException) { /* fall through */ }
                }
                if (u.Kind == CmudKind.Function)
                {
                    var e = new XElement("func");
                    Put(e, "name", u.Row.Name);
                    if (u.Row.Valkind.Or(0) == 1) Put(e, "language", "Lua");
                    Text(e, "value", LineEndingsToLf(u.Row.Val));
                    if (OptionsXml.Parse(u.Row.Options).Get("arglist") is { Length: > 0 } al) Text(e, "arglist", al);
                    parent.Add(e);
                    continue;
                }
                _w.Info(ImportWarningCodes.NotRepresentable, $"{u.Kind} '{u.Row.Name}' has no known XML form; skipped.");
            }
        }

        private static string? LineEndingsToLf(string? s) => s?.Replace("\r\n", "\n");
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;
}
