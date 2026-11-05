using AzMud.Core.Model;
using AzMud.Import.Cmud;

namespace AzMud.Import.Package;

/// <summary>Structural placement of a row being written.</summary>
internal readonly record struct RowContext(long Id, CmudInt Parent, CmudInt Owner, CmudInt PkgId);

/// <summary>
/// Builds pkg rows from the Core model. When the original row is available it is used as the base, and each model-derived
/// column keeps the original cell (including its NULL / '' / 0 representation) whenever it still decodes to the model value.
/// Columns azMUD does not model are copied unchanged.
/// </summary>
internal sealed class CmudRowBuilder
{
    private readonly CmudExportOptions _opt;
    private readonly ImportWarningList _w;
    private readonly bool _deterministic;

    /// <param name="opt">Export options.</param>
    /// <param name="warnings">Receives encoding warnings.</param>
    /// <param name="deterministic">When true, no random values (new GUIDs) are generated; used to compute row residuals.</param>
    public CmudRowBuilder(CmudExportOptions opt, ImportWarningList warnings, bool deterministic = false)
    {
        _opt = opt;
        _w = warnings;
        _deterministic = deterministic;
    }

    // ------------------------------------------------------------------ cell helpers

    private static CmudInt PickInt(CmudRow? raw, CmudInt rawCell, long value, long emptyMeans, CmudInt? newDefault = null)
    {
        if (raw is not null) return rawCell.Or(emptyMeans) == value ? rawCell : CmudInt.Of(value);
        return newDefault is { } d && d.Or(emptyMeans) == value ? d : CmudInt.Of(value);
    }

    private string? PickText(CmudRow? raw, string? rawCell, string? value, bool script = false)
    {
        value ??= "";
        if (raw is not null)
        {
            if (rawCell == value) return rawCell;
            if (rawCell is null && value.Length == 0) return null;
            if (script && LineEndings.EquivalentIgnoringLineEndings(rawCell, value)) return rawCell;
        }
        return script && _opt.CrLfScripts ? LineEndings.ToCrLf(value) : value;
    }

    private static string Truncate(string s) => s.Length > CmudCodec.IdNameMaxLength ? s[..CmudCodec.IdNameMaxLength] : s;

    /// <summary>idname for kinds where it is a copy of name.</summary>
    private static string IdNameCopy(CmudRow? raw, string name)
    {
        var t = Truncate(name);
        if (raw?.IdName is { } r && raw.Name == name && (r == name || r == t)) return r;
        return t;
    }

    /// <summary>idname for kinds with an optional ID (triggers, alarms, buttons).</summary>
    private static string IdNameWithId(CmudRow? raw, string id, string name) =>
        id.Length > 0 ? id : IdNameCopy(raw, name);

    private static CmudRow NewRow(CmudKind kind) => new()
    {
        Kind = CmudInt.Of((int)kind), Subkind = CmudInt.Of(0), Valkind = CmudInt.Of(0), Enabled = CmudInt.Of(-1),
        Priority = CmudInt.Of(0), Flag = CmudInt.Of(0), Opt = CmudInt.Of(0), State = CmudInt.Of(0), UserInt = CmudInt.Of(0),
        Name = "", IdName = "", Val = "", UserVal = "", Comment = "", Options = "",
    };

    private static CmudRow Start(CmudRow? raw, CmudKind kind, RowContext ctx)
    {
        var row = raw?.Clone() ?? NewRow(kind);
        row.Id = ctx.Id;
        row.Kind = raw is not null && raw.Kind.Value == (int)kind ? raw.Kind : CmudInt.Of((int)kind);
        row.Parent = SameInt(raw?.Parent, ctx.Parent);
        // Unchanged placement: keep the original owner/pkgid cells exactly (real files are not always consistent).
        var samePlace = raw is not null && !ctx.Parent.IsNull && raw.Parent.Value is not null && raw.Parent.Value == ctx.Parent.Value;
        row.Owner = samePlace && (raw!.Owner == raw.Parent) == (ctx.Owner == ctx.Parent) ? raw.Owner : SameInt(raw?.Owner, ctx.Owner);
        row.PkgId = samePlace ? raw!.PkgId : SameInt(raw?.PkgId, ctx.PkgId);
        return row;
    }

    private static CmudInt SameInt(CmudInt? raw, CmudInt value) =>
        raw is { } r && !value.IsNull && r.Value == value.Value ? r : value;

    private void Common(CmudRow row, CmudRow? raw, SettingItem item, bool folder = false)
    {
        row.Enabled = PickInt(raw, raw?.Enabled ?? default, item.Enabled ? -1 : 0, -1);
        row.Priority = PickInt(raw, raw?.Priority ?? default, item.Priority, 0, folder ? CmudInt.Empty : null);
        row.Comment = PickText(raw, raw?.Comment, item.Comment);
    }

    private void Scripted(CmudRow row, CmudRow? raw, ScriptedSetting s)
    {
        Common(row, raw, s);
        row.Val = PickText(raw, raw?.Val, s.Script, script: true);
        row.Valkind = PickInt(raw, raw?.Valkind ?? default, CmudCodec.ValkindFromLanguage(s.Language), 0);
    }

    private static string? Options(CmudRow? raw, Action<OptionsXml> edit)
    {
        var o = OptionsXml.Parse(raw?.Options);
        edit(o);
        return raw is null ? o.ToString() : o.ToColumnValue();
    }

    // ------------------------------------------------------------------ objects and folders

    /// <summary>A kind-0 object: the primary window (<paramref name="profile"/> given) or a module/window/map folder.</summary>
    public CmudRow BuildObject(ClassFolder folder, SettingExtras? ex, RowContext ctx, Profile? profile)
    {
        var raw = ex?.PackageRow is { } pr && pr.KindCode == CmudKind.Object ? pr : null;
        var row = Start(raw, CmudKind.Object, ctx);
        var name = profile?.Name ?? folder.Name;
        row.Name = PickText(raw, raw?.Name, name);
        row.IdName = IdNameCopy(raw, name);
        Common(row, raw, folder);
        var type = folder.ObjectType != ClassObjectType.Class ? folder.ObjectType
            : profile is null ? ClassObjectType.Module : ClassObjectType.Window;
        if (raw is null)
        {
            row.Priority = CmudInt.Of(folder.Priority);
            row.Flag = CmudInt.Of(128);
            row.Opt = CmudInt.Of(type switch
            {
                ClassObjectType.Module => 320,
                ClassObjectType.Map => 2305,
                _ => 0,
            });
        }
        else if (CmudPackageReader.ObjectTypeOf(raw) != type)
        {
            var opt = raw.Opt.Or(0) & ~(long)CmudCodec.ObjectOptModule;
            if (type is ClassObjectType.Module or ClassObjectType.Map) opt |= CmudCodec.ObjectOptModule;
            row.Opt = CmudInt.Of(opt);
            if (type == ClassObjectType.Map && !OptionsXml.Parse(raw.Options).Has("mapdb"))
                _w.Info(ImportWarningCodes.NotRepresentable, $"'{folder.Name}': a map object needs a <mapdb> option to be recognised by cMUD.");
        }
        row.Val = PickText(raw, raw?.Val, folder.OnEnableScript, script: true);
        row.Valkind = PickInt(raw, raw?.Valkind ?? default, CmudCodec.ValkindFromLanguage(folder.ScriptLanguage), 0);
        row.UserVal = folder.Guid ?? (raw is not null ? raw.UserVal
            : _deterministic ? "" : "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}");
        if (profile is not null && _opt.WriteHostToWindow && !string.IsNullOrWhiteSpace(profile.Host))
            row.Options = Options(raw, o =>
            {
                o.Set("host", profile.Host);
                o.Set("Port", profile.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            });
        WarnOnDisable(folder);
        return row;
    }

    public CmudRow BuildClass(ClassFolder f, SettingExtras? ex, RowContext ctx)
    {
        var raw = ex?.PackageRow is { } pr && pr.KindCode == CmudKind.Class ? pr : null;
        var row = Start(raw, CmudKind.Class, ctx);
        row.Name = PickText(raw, raw?.Name, f.Name);
        row.IdName = IdNameCopy(raw, f.Name);
        Common(row, raw, f, folder: true);
        var opts = (long)f.Flags & CmudCodec.ClassOptMask;
        var rawOpt = raw?.Opt.Or(0) ?? 0;
        if ((rawOpt & CmudCodec.ClassOptMask) != opts)
        {
            row.Opt = CmudInt.Of((rawOpt & ~(long)CmudCodec.ClassOptMask) | opts);
            if ((opts & ~1L) != 0)
                _w.Info(ImportWarningCodes.UnverifiedBits, $"class '{f.Name}': option bits other than 'enable' are UNVERIFIED guesses.");
        }
        row.Val = PickText(raw, raw?.Val, f.OnEnableScript, script: true);
        row.Valkind = PickInt(raw, raw?.Valkind ?? default, CmudCodec.ValkindFromLanguage(f.ScriptLanguage), 0);
        if (f.OnEnableScript.Length > 0 && raw is null)
            _w.Info(ImportWarningCodes.NotRepresentable, $"class '{f.Name}': the OnEnable script is written to 'val' (UNVERIFIED encoding).");
        WarnOnDisable(f);
        return row;
    }

    private void WarnOnDisable(ClassFolder f)
    {
        if (f.OnDisableScript.Length > 0)
            _w.Warn(ImportWarningCodes.NotRepresentable, $"class '{f.Name}': the OnDisable script has no known package encoding and is not written.");
    }

    // ------------------------------------------------------------------ leaves

    /// <summary>Builds the row of a leaf setting.</summary>
    public CmudRow? BuildLeaf(SettingItem item, SettingExtras? ex)
    {
        return BuildLeaf(item, ex, new RowContext(0, CmudInt.Null, CmudInt.Null, CmudInt.Null));
    }

    /// <summary>Builds the row of a leaf setting (trigger states are built with <see cref="BuildCondition"/>).</summary>
    public CmudRow? BuildLeaf(SettingItem item, SettingExtras? ex, RowContext ctx)
    {
        var raw = ex?.PackageRow;
        switch (item)
        {
            case Alias a:
            {
                raw = KindOrNull(raw, CmudKind.Alias);
                var row = Start(raw, CmudKind.Alias, ctx);
                row.Name = PickText(raw, raw?.Name, a.Name);
                row.IdName = IdNameCopy(raw, a.Name);
                Scripted(row, raw, a);
                row.Options = Options(raw, o => o.Set("arglist", ArgList(raw, a.Parameters)));
                if (a.IsRegex) _w.Warn(ImportWarningCodes.NotRepresentable, $"alias '{a.Name}': regex aliases cannot be encoded in a cMUD package.");
                if ((a.AutoAppend || !a.ParseArguments) && raw is null)
                    _w.Info(ImportWarningCodes.NotRepresentable, $"alias '{a.Name}': the auto-append / parse-arguments options have no known pkg bit.");
                return row;
            }
            case Variable v:
            {
                raw = KindOrNull(raw, CmudKind.Variable);
                var row = Start(raw, CmudKind.Variable, ctx);
                row.Name = PickText(raw, raw?.Name, v.Name);
                row.IdName = IdNameCopy(raw, v.Name);
                Common(row, raw, v);
                row.Val = PickText(raw, raw?.Val, v.Value);
                var vt = CmudCodec.FromCoreVariableType(v.Type, out var exactType);
                row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)vt, 0);
                // cMUD 3.34 layout (new rows, and rows read in it): userval = the JSON form, <defval> = the default value.
                // A row in the older guessed layout (userval = the default, <json> option) keeps it.
                var rawOptions = raw is null ? null : OptionsXml.Parse(raw.Options);
                var modern = raw is null || CmudCodec.LooksLikeJson(raw.UserVal) || rawOptions!.Has("defval");
                var json = v.GetExtension(CmudExtensions.Json);
                // The JSON form of a value edited since the import is stale: cMUD would load it instead of the new value.
                if (raw is not null && !LineEndings.EquivalentIgnoringLineEndings(raw.Val, v.Value)) json = null;
                row.UserVal = modern ? PickText(raw, raw?.UserVal, json) : PickText(raw, raw?.UserVal, v.DefaultValue);
                row.Options = Options(raw, o =>
                {
                    o.Set("arglist", ArgList(raw, v.Parameters));
                    if (modern)
                    {
                        o.Set("defval", v.DefaultValue);
                        if (rawOptions?.Has("json") == true) o.Set("json", json);
                    }
                    else o.Set("json", json);
                });
                var useDefault = v.UseDefault ? CmudCodec.VariableOptUseDefault : 0L;
                if (((raw?.Opt.Or(0) ?? 0) & CmudCodec.VariableOptUseDefault) != useDefault || raw is null && useDefault != 0)
                    row.Opt = CmudInt.Of(((raw?.Opt.Or(0) ?? 0) & ~CmudCodec.VariableOptUseDefault) | useDefault);
                if (v.Sorted && raw is null) _w.Info(ImportWarningCodes.NotRepresentable, $"variable '{v.Name}': the 'sorted' flag's pkg bit is unknown.");
                if (!exactType) _w.Info(ImportWarningCodes.NotRepresentable, $"variable '{v.Name}': type {v.Type} written as {vt}.");
                return row;
            }
            case PathSetting p:
            {
                raw = KindOrNull(raw, CmudKind.Path);
                var row = Start(raw, CmudKind.Path, ctx);
                row.Name = PickText(raw, raw?.Name, p.Name);
                row.IdName = IdNameCopy(raw, p.Name);
                Common(row, raw, p);
                row.Val = PickText(raw, raw?.Val, p.Speedwalk);
                return row;
            }
            case Trigger t:
            {
                raw = KindOrNull(raw, CmudKind.Trigger);
                var row = Start(raw, CmudKind.Trigger, ctx);
                row.Name = PickText(raw, raw?.Name, t.Pattern);
                row.IdName = IdNameWithId(raw, t.Name, t.Pattern);
                Scripted(row, raw, t);
                EncodeTrigger(row, raw, t.Flags, t.PatternType, t.TriggerType, t.Param, $"trigger '{Label(t)}'");
                row.Options = Options(raw, o => SetLineColor(o, t.LineColor));
                return row;
            }
            case Alarm al:
            {
                raw = KindOrNull(raw, CmudKind.Trigger);
                var row = Start(raw, CmudKind.Trigger, ctx);
                row.Name = PickText(raw, raw?.Name, al.TimeSpec);
                row.IdName = IdNameWithId(raw, al.Name, al.TimeSpec);
                Scripted(row, raw, al);
                row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)CmudTriggerStateType.Alarm, 0);
                if (raw is null) row.Opt = CmudInt.Of(CmudCodec.TriggerOptDefaultBase | CmudCodec.TriggerOptNewline);
                if (al.Temporary && !al.TimeSpec.TrimStart().StartsWith('+'))
                    _w.Info(ImportWarningCodes.NotRepresentable, $"alarm '{al.TimeSpec}': 'temporary' is only expressible as a '+' time spec.");
                return row;
            }
            case Macro m:
            {
                raw = KindOrNull(raw, CmudKind.Macro);
                var row = Start(raw, CmudKind.Macro, ctx);
                row.Name = PickText(raw, raw?.Name, m.Key);
                row.IdName = IdNameCopy(raw, m.Key);
                Scripted(row, raw, m);
                var code = raw is not null && raw.Name == m.Key ? raw.Subkind.Or(0) : KeyNames.ToShortcut(m.Key) ?? raw?.Subkind.Or(0) ?? 0;
                if (KeyNames.ToShortcut(m.Key) is null)
                    _w.Info(ImportWarningCodes.NotRepresentable, $"macro '{m.Key}': key name not recognised; key code {code} written.");
                row.Subkind = PickInt(raw, raw?.Subkind ?? default, code, 0);
                var mo = (long)m.Options & CmudCodec.MacroOptMask;
                var rawOpt = raw?.Opt.Or(0) ?? 0;
                if ((rawOpt & CmudCodec.MacroOptMask) != mo || raw is null) row.Opt = CmudInt.Of((rawOpt & ~(long)CmudCodec.MacroOptMask) | mo);
                return row;
            }
            case Button b:
            {
                raw = KindOrNull(raw, CmudKind.Button);
                var row = Start(raw, CmudKind.Button, ctx);
                row.Name = PickText(raw, raw?.Name, b.Caption);
                row.IdName = IdNameWithId(raw, b.Name, b.Caption);
                Scripted(row, raw, b);
                row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)b.Type, 0);
                var original = raw is null ? null : OptionsXml.Parse(raw.Options);
                row.Options = Options(raw, o =>
                {
                    o.Set("offcaption", b.OffCaption);
                    o.Set("offcommand", b.OffScript is null ? null : _opt.CrLfScripts ? LineEndings.ToCrLf(b.OffScript) : b.OffScript);
                    o.Set("variable", b.Variable);
                    o.Set("hint", b.ToolTip);
                    CmudExtensions.WriteButtonOptions(b, o, original, CmudExtensions.ButtonOptionTags);
                });
                _w.Info(ImportWarningCodes.NotRepresentable, $"button '{Label(b)}': button encoding in packages is UNVERIFIED.");
                return row;
            }
            case Gauge g:
            {
                raw = KindOrNull(raw, CmudKind.Button);
                var row = Start(raw, CmudKind.Button, ctx);
                row.Name = PickText(raw, raw?.Name, g.Caption);
                row.IdName = IdNameWithId(raw, g.Name, g.Caption);
                Common(row, raw, g);
                row.Val = PickText(raw, raw?.Val, g.ValueExpression);
                row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)ButtonType.Gauge, 0);
                var original = raw is null ? null : OptionsXml.Parse(raw.Options);
                row.Options = Options(raw, o =>
                {
                    o.Set("gaugemax", NullIfEmpty(g.MaxExpression));
                    o.Set("color", g.Color);
                    o.Set("gaugelow", g.LowExpression);
                    CmudExtensions.WriteButtonOptions(g, o, original, CmudExtensions.GaugeOptionTags);
                });
                _w.Info(ImportWarningCodes.NotRepresentable, $"gauge '{Label(g)}': button encoding in packages is UNVERIFIED.");
                return row;
            }
            case StatusBarItem s:
            {
                raw = KindOrNull(raw, CmudKind.Status);
                var row = Start(raw, CmudKind.Status, ctx);
                row.Name = PickText(raw, raw?.Name, s.Name);
                row.IdName = IdNameCopy(raw, s.Name);
                Common(row, raw, s);
                row.Val = PickText(raw, raw?.Val, s.Expression);
                return row;
            }
            case EventSetting e:
            {
                raw = KindOrNull(raw, CmudKind.Event);
                var row = Start(raw, CmudKind.Event, ctx);
                row.Name = PickText(raw, raw?.Name, e.EventName);
                row.IdName = IdNameWithId(raw, e.Name, e.EventName);
                Scripted(row, raw, e);
                row.Options = Options(raw, o => o.Set("arglist", ArgList(raw, e.Parameters)));
                return row;
            }
            case FunctionSetting f:
            {
                raw = KindOrNull(raw, CmudKind.Function);
                var row = Start(raw, CmudKind.Function, ctx);
                row.Name = PickText(raw, raw?.Name, f.Name);
                row.IdName = IdNameCopy(raw, f.Name);
                Scripted(row, raw, f);
                row.Options = Options(raw, o => o.Set("arglist", ArgList(raw, f.Parameters)));
                return row;
            }
            case MenuItem mi:
            {
                raw = KindOrNull(raw, CmudKind.Menu);
                var row = Start(raw, CmudKind.Menu, ctx);
                row.Name = PickText(raw, raw?.Name, mi.Caption);
                row.IdName = IdNameWithId(raw, mi.Name, mi.Caption);
                Scripted(row, raw, mi);
                row.Options = Options(raw, o => o.Set("submenu", mi.SubMenuClass));
                if (raw is null) _w.Info(ImportWarningCodes.NotRepresentable, $"menu item '{mi.Caption}': the package encoding of menu items (kind 9) is UNVERIFIED.");
                return row;
            }
            case TabWord tw:
            {
                raw = KindOrNull(raw, CmudKind.TabWord);
                var row = Start(raw, CmudKind.TabWord, ctx);
                row.Name = PickText(raw, raw?.Name, tw.Name);
                row.IdName = IdNameCopy(raw, tw.Name);
                Common(row, raw, tw);
                row.Val = PickText(raw, raw?.Val, tw.Value);
                if (raw is null) _w.Info(ImportWarningCodes.NotRepresentable, $"tab word '{tw.Name}': the package encoding of tab words (kind 10) is UNVERIFIED.");
                return row;
            }
            case DirectionSetting d:
            {
                raw = KindOrNull(raw, CmudKind.Direction);
                var row = Start(raw, CmudKind.Direction, ctx);
                row.Name = PickText(raw, raw?.Name, d.Character);
                row.IdName = IdNameCopy(raw, d.Character);
                Common(row, raw, d);
                var dir = CmudCodec.FromCoreDirection(d.MapDirection);
                row.Subkind = raw is not null && CmudCodec.ToCoreDirection((MapDirection)raw.Subkind.Or((long)MapDirection.None)) == d.MapDirection
                    ? raw.Subkind
                    : PickInt(raw, raw?.Subkind ?? default, (long)dir, (long)MapDirection.None);
                var rev = string.IsNullOrEmpty(d.ReverseCharacter) ? 0 : char.ConvertToUtf32(d.ReverseCharacter, 0);
                // The stock English Directions package has the reverse character in both opt and userint; cMUD 3.34
                // session packages have it in userint only (opt 0). Keep whichever form the row had.
                var optOnlyInUserInt = raw is not null && raw.Opt.Or(0) == 0 && raw.UserInt.Or(0) == rev && rev != 0;
                row.Opt = optOnlyInUserInt ? raw!.Opt : PickInt(raw, raw?.Opt ?? default, rev, 0);
                row.UserInt = PickInt(raw, raw?.UserInt ?? default, rev, 0);
                row.Val = raw is not null && StringList.Parse(raw.Val).SequenceEqual(d.Commands) ? raw.Val : StringList.Format(d.Commands);
                return row;
            }
            case LocationSetting l:
            {
                raw = KindOrNull(raw, CmudKind.Location);
                var row = Start(raw, CmudKind.Location, ctx);
                row.Name = PickText(raw, raw?.Name, l.Name);
                row.IdName = IdNameCopy(raw, l.Name);
                Common(row, raw, l);
                row.Subkind = raw is not null && CmudCodec.FromTColor(raw.Subkind.Or(0xFF0000)) == l.Color
                    ? raw.Subkind
                    : CmudInt.Of(CmudCodec.ToTColor(l.Color));
                var rawRoom = raw is not null && int.TryParse(raw.Val, System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : (int?)null;
                row.Val = raw is not null && rawRoom == l.RoomId
                    ? raw.Val
                    : PickText(raw, raw?.Val, l.RoomId?.ToString(System.Globalization.CultureInfo.InvariantCulture));
                row.UserVal = PickText(raw, raw?.UserVal, l.MapGuid);
                return row;
            }
            default:
                _w.Warn(ImportWarningCodes.NotRepresentable, $"setting type {item.GetType().Name} ('{item.Name}') cannot be written to a package; skipped.");
                return null;
        }
    }

    /// <summary>The <c>&lt;arglist&gt;</c> to write: the original text if it still names <paramref name="parameters"/>.</summary>
    private static string? ArgList(CmudRow? raw, IReadOnlyList<string> parameters) =>
        NullIfEmpty(CmudCodec.ResolveArgList(raw is null ? null : OptionsXml.Parse(raw.Options).Get("arglist"), parameters));

    /// <summary>
    /// An additional trigger state (<paramref name="index"/> 0 = the trigger's second state). As cMUD 3.34 writes them:
    /// parent = the trigger, owner = the trigger's class (<paramref name="ctx"/>), <c>idname</c> = the state's ID or its
    /// pattern, and a new state's <c>priority</c> and <c>state</c> = the trigger's priority + the state number.
    /// </summary>
    public CmudRow BuildCondition(TriggerCondition c, SettingExtras? ex, RowContext ctx, int triggerPriority, int index = 0)
    {
        var raw = KindOrNull(ex?.PackageRow, CmudKind.Trigger);
        var row = Start(raw, CmudKind.Trigger, ctx);
        row.Name = PickText(raw, raw?.Name, c.Pattern);
        row.IdName = IdNameWithId(raw, c.Name, c.Pattern);
        row.Val = PickText(raw, raw?.Val, c.Script, script: true);
        row.Valkind = PickInt(raw, raw?.Valkind ?? default, CmudCodec.ValkindFromLanguage(c.Language), 0);
        var priority = triggerPriority + index + 1;
        row.Priority = PickInt(raw, raw?.Priority ?? default, raw?.Priority.Or(priority) ?? priority, 0);
        if (raw is null) row.State = row.Priority;
        EncodeTrigger(row, raw, c.Flags, c.PatternType, c.ConditionType, c.Param, $"trigger state '{c.Pattern}'");
        row.Options = Options(raw, o => SetLineColor(o, c.LineColor));
        return row;
    }

    private void EncodeTrigger(CmudRow row, CmudRow? raw, TriggerFlags flags, TriggerPatternType pt, TriggerConditionType type, int param,
        string label)
    {
        var rawSt = raw is null ? (CmudTriggerStateType?)null : (CmudTriggerStateType)raw.Subkind.Or(0);
        var st = CmudCodec.ResolveStateType(type, pt, flags, rawSt, out var exact);
        // A state type without a known code keeps the original code when it still decodes to the model.
        if (!exact && rawSt is { } unknown && CmudCodec.ToCoreTriggerType(unknown, out _) == TriggerConditionType.Pattern) st = unknown;
        if (!exact && raw is null)
            _w.Warn(ImportWarningCodes.NotRepresentable, $"{label}: trigger type {type} has no known pkg code; written as a pattern trigger.");

        // Keep the raw subkind/opt whenever they still decode to the model.
        var rawOpt = raw?.Opt.Or(0) ?? CmudCodec.TriggerOptDefaultBase;
        var modelBits = flags & (TriggerFlags.OnLine | TriggerFlags.OnPrompt | TriggerFlags.MatchColor | TriggerFlags.OnInput);
        row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)st, 0);
        var decoded = CmudPackageReader.DecodeTriggerOpt(rawOpt, st);
        if (raw is null || decoded != (modelBits, pt) || rawSt != st)
        {
            var opt = rawOpt & ~(long)CmudCodec.TriggerOptKnownMask;
            if ((flags & TriggerFlags.OnLine) != 0) opt |= CmudCodec.TriggerOptNewline;
            if ((flags & TriggerFlags.OnPrompt) != 0) opt |= CmudCodec.TriggerOptPrompt;
            if ((flags & TriggerFlags.MatchColor) != 0) opt |= CmudCodec.TriggerOptAnsi;
            if (pt == TriggerPatternType.Regex && st != CmudTriggerStateType.Regex) opt |= CmudCodec.TriggerOptRegex;
            if (pt == TriggerPatternType.Regex && st == CmudTriggerStateType.Regex) opt |= rawOpt & CmudCodec.TriggerOptRegex;
            row.Opt = raw is not null && raw.Opt.Or(0) == opt ? raw.Opt : CmudInt.Of(opt);
        }
        var unencodable = flags & (TriggerFlags.CaseSensitive | TriggerFlags.RepeatMatches | TriggerFlags.StopFurther | TriggerFlags.Temporary |
                                   TriggerFlags.Verbatim | TriggerFlags.NoTriggerOnTrigger);
        if (unencodable != 0 && raw is null)
            _w.Warn(ImportWarningCodes.NotRepresentable, $"{label}: options {unencodable} have no known pkg bit and are not written.");
        if (param != 0 || raw is not null)
            row.UserInt = PickInt(raw, raw?.UserInt ?? default, param, 0);
    }

    private static void SetLineColor(OptionsXml o, string? lineColor)
    {
        if (lineColor is not null) o.Set("TrigColor", lineColor);
        else if (o.Get("TrigColor") is { Length: > 0 }) o.Set("TrigColor", "");
    }

    public static CmudRow BuildPreserved(PreservedSetting p, RowContext ctx)
    {
        var row = p.Row.Clone();
        row.Id = ctx.Id;
        row.Parent = SameInt(p.Row.Parent, ctx.Parent);
        row.Owner = SameInt(p.Row.Owner, ctx.Owner);
        row.PkgId = SameInt(p.Row.PkgId, ctx.PkgId);
        if (row.Kind.IsNull) row.Kind = CmudInt.Of((int)p.Kind);
        return row;
    }

    private static CmudRow? KindOrNull(CmudRow? raw, CmudKind kind) => raw is not null && raw.KindCode == kind ? raw : null;
    private static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;
    private static string Label(SettingItem s) => s.Name.Length > 0 ? s.Name : s is Trigger t ? t.Pattern : s.GetType().Name;
}
