using AMud.Core.Model;
using AMud.Import.Cmud;
using EventHandler = AMud.Core.Model.EventHandler;

namespace AMud.Import.Package;

/// <summary>Structural placement of a row being written.</summary>
internal readonly record struct RowContext(long Id, CmudInt Parent, CmudInt Owner, CmudInt PkgId);

/// <summary>
/// Builds pkg rows from the Core model. When the original row is available it is used as the base, and each model-derived
/// column keeps the original cell (including its NULL / '' / 0 representation) whenever it still decodes to the model value.
/// Columns aMUD does not model are copied unchanged.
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

    /// <summary>A kind-0 object: the primary window (<paramref name="profile"/> given) or a module/window folder.</summary>
    public CmudRow BuildObject(ClassFolder folder, SettingExtras? ex, RowContext ctx, Profile? profile)
    {
        var raw = ex?.PackageRow is { } pr && pr.KindCode == CmudKind.Object ? pr : null;
        var row = Start(raw, CmudKind.Object, ctx);
        var name = profile?.Name ?? folder.Name;
        row.Name = PickText(raw, raw?.Name, name);
        row.IdName = IdNameCopy(raw, name);
        Common(row, raw, folder);
        if (raw is null)
        {
            row.Priority = CmudInt.Of(folder.Priority);
            row.Flag = CmudInt.Of(128);
            row.Opt = CmudInt.Of((ex?.ObjectType ?? (profile is null ? CmudObjectType.Module : CmudObjectType.Window)) switch
            {
                CmudObjectType.Module => 320,
                CmudObjectType.Map => 2305,
                _ => 0,
            });
        }
        row.UserVal = ex?.Guid ?? (raw is not null ? raw.UserVal
            : _deterministic ? "" : "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}");
        if (profile is not null && _opt.WriteHostToWindow && !string.IsNullOrWhiteSpace(profile.Host))
            row.Options = Options(raw, o =>
            {
                o.Set("host", profile.Host);
                o.Set("Port", profile.Port.ToString(System.Globalization.CultureInfo.InvariantCulture));
            });
        return row;
    }

    public CmudRow BuildClass(ClassFolder f, SettingExtras? ex, RowContext ctx)
    {
        var raw = ex?.PackageRow is { } pr && pr.KindCode == CmudKind.Class ? pr : null;
        var row = Start(raw, CmudKind.Class, ctx);
        row.Name = PickText(raw, raw?.Name, f.Name);
        row.IdName = IdNameCopy(raw, f.Name);
        Common(row, raw, f, folder: true);
        var opts = (long)CmudCodec.FromCoreClassFlags(f.Flags, ex?.ClassOptions);
        var rawOpt = raw?.Opt.Or(0) ?? 0;
        if ((rawOpt & 0x3F) != opts)
        {
            row.Opt = CmudInt.Of((rawOpt & ~0x3FL) | opts);
            if ((opts & ~1L) != 0)
                _w.Info(ImportWarningCodes.UnverifiedBits, $"class '{f.Name}': option bits other than 'enable' are UNVERIFIED guesses.");
        }
        return row;
    }

    // ------------------------------------------------------------------ leaves

    /// <summary>Builds the row of a leaf setting; trigger states are returned through <paramref name="states"/>.</summary>
    public CmudRow? BuildLeaf(SettingItem item, SettingExtras? ex, RowContext ctx, out List<(TriggerCondition Cond, SettingExtras? Ex)>? states)
    {
        states = null;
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
                row.Options = Options(raw, o => o.Set("arglist", NullIfEmpty(ex?.ArgList)));
                if (a.IsRegex) _w.Warn(ImportWarningCodes.NotRepresentable, $"alias '{a.Name}': regex aliases cannot be encoded in a cMUD package.");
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
                row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)CmudCodec.FromCoreVariableType(v.Type, ex?.VariableType), 0);
                row.UserVal = PickText(raw, raw?.UserVal, v.DefaultValue);
                row.Options = Options(raw, o =>
                {
                    o.Set("arglist", NullIfEmpty(ex?.ArgList));
                    o.Set("json", ex?.Json);
                });
                if (v.UseDefault) _w.Info(ImportWarningCodes.NotRepresentable, $"variable '{v.Name}': the 'use default' flag's pkg bit is unknown.");
                if (v.Type == VariableType.Json) _w.Info(ImportWarningCodes.NotRepresentable, $"variable '{v.Name}': JSON type written as AutoType.");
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
                EncodeTrigger(row, raw, t.Flags, t.PatternType, ex?.StateType, null, ex?.Param, $"trigger '{Label(t)}'");
                row.Options = Options(raw, o => SetLineColor(o, raw, ex?.LineColor));
                if (t.Conditions.Count > 0)
                {
                    states = t.Conditions.Select((c, i) => (c, ex?.GetCondition(i))).ToList();
                    _w.Info(ImportWarningCodes.UnverifiedMultiState,
                        $"trigger '{Label(t)}': {t.Conditions.Count} extra state(s) written as kind-5 rows owned by the trigger (UNVERIFIED encoding).");
                }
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
                var mo = (long)(ex?.MacroOptions ?? CmudMacroOptions.Send);
                var rawOpt = raw?.Opt.Or(0) ?? 0;
                if ((rawOpt & 7) != mo || raw is null) row.Opt = CmudInt.Of((rawOpt & ~7L) | mo);
                return row;
            }
            case Button b:
            {
                raw = KindOrNull(raw, CmudKind.Button);
                var row = Start(raw, CmudKind.Button, ctx);
                row.Name = PickText(raw, raw?.Name, b.Caption);
                row.IdName = IdNameWithId(raw, b.Name, b.Caption);
                Scripted(row, raw, b);
                var bt = ex?.ButtonType ?? (b.IsToggle ? CmudButtonType.Toggle : CmudButtonType.Push);
                if (b.IsToggle) bt = CmudButtonType.Toggle;
                else if (bt == CmudButtonType.Toggle) bt = CmudButtonType.Push;
                row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)bt, 0);
                row.Options = Options(raw, o =>
                {
                    o.Set("offcaption", b.OffCaption);
                    o.Set("offcommand", b.OffScript is null ? null : _opt.CrLfScripts ? LineEndings.ToCrLf(b.OffScript) : b.OffScript);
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
                row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)CmudButtonType.Gauge, 0);
                row.Options = Options(raw, o =>
                {
                    o.Set("gaugemax", NullIfEmpty(g.MaxExpression));
                    o.Set("color", g.Color);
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
            case EventHandler e:
            {
                raw = KindOrNull(raw, CmudKind.Event);
                var row = Start(raw, CmudKind.Event, ctx);
                row.Name = PickText(raw, raw?.Name, e.EventName);
                row.IdName = IdNameCopy(raw, e.EventName);
                Scripted(row, raw, e);
                row.Options = Options(raw, o => o.Set("arglist", NullIfEmpty(CmudCodec.ResolveArgList(ex?.ArgList, e.Parameters))));
                return row;
            }
            default:
                _w.Warn(ImportWarningCodes.NotRepresentable, $"setting type {item.GetType().Name} ('{item.Name}') cannot be written to a package; skipped.");
                return null;
        }
    }

    /// <summary>An additional trigger state.</summary>
    public CmudRow BuildCondition(TriggerCondition c, SettingExtras? ex, RowContext ctx, int triggerPriority)
    {
        var raw = KindOrNull(ex?.PackageRow, CmudKind.Trigger);
        var row = Start(raw, CmudKind.Trigger, ctx);
        row.Name = PickText(raw, raw?.Name, c.Pattern);
        row.IdName = IdNameCopy(raw, c.Pattern);
        row.Val = PickText(raw, raw?.Val, c.Script, script: true);
        row.Valkind = PickInt(raw, raw?.Valkind ?? default, CmudCodec.ValkindFromLanguage(c.Language), 0);
        row.Priority = PickInt(raw, raw?.Priority ?? default, raw?.Priority.Or(triggerPriority) ?? triggerPriority, 0);
        EncodeTrigger(row, raw, c.Flags, c.PatternType, ex?.StateType, c.ConditionType, c.Param, $"trigger state '{c.Pattern}'");
        row.Options = Options(raw, o => SetLineColor(o, raw, ex?.LineColor));
        return row;
    }

    private void EncodeTrigger(CmudRow row, CmudRow? raw, TriggerFlags flags, TriggerPatternType pt, CmudTriggerStateType? preserved,
        TriggerConditionType? conditionType, int? param, string label)
    {
        CmudTriggerStateType st;
        if (conditionType is { } ct) st = CmudCodec.ResolveStateType(preserved, ct, pt, flags);
        else if ((flags & TriggerFlags.OnInput) != 0) st = CmudTriggerStateType.CommandInput;
        else if (preserved is { } p && p != CmudTriggerStateType.CommandInput) st = p;
        else st = raw is not null && raw.Subkind.Or(0) == (long)CmudTriggerStateType.Regex && pt == TriggerPatternType.Regex
            ? CmudTriggerStateType.Regex
            : CmudTriggerStateType.Pattern;

        // Keep the raw subkind/opt whenever they still decode to the model.
        var rawOpt = raw?.Opt.Or(0) ?? CmudCodec.TriggerOptDefaultBase;
        var rawSt = (CmudTriggerStateType)(raw?.Subkind.Or(0) ?? 0);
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
        var unencodable = flags & (TriggerFlags.CaseSensitive | TriggerFlags.RepeatMatches | TriggerFlags.StopFurther | TriggerFlags.Temporary);
        if (unencodable != 0 && raw is null)
            _w.Warn(ImportWarningCodes.NotRepresentable, $"{label}: options {unencodable} have no known pkg bit and are not written.");
        if (param is { } pv && pv != 0 || raw is not null)
            row.UserInt = PickInt(raw, raw?.UserInt ?? default, param ?? 0, 0);
    }

    private static void SetLineColor(OptionsXml o, CmudRow? raw, string? lineColor)
    {
        if (lineColor is not null) o.Set("TrigColor", lineColor);
        else if (o.Get("TrigColor") is { Length: > 0 }) o.Set("TrigColor", "");
    }

    public CmudRow BuildDirection(DirectionDefinition d, RowContext ctx)
    {
        var raw = KindOrNull(d.PackageRow, CmudKind.Direction);
        var row = Start(raw, CmudKind.Direction, ctx);
        row.Name = PickText(raw, raw?.Name, d.Character);
        row.IdName = IdNameCopy(raw, d.Character);
        row.Enabled = PickInt(raw, raw?.Enabled ?? default, d.Enabled ? -1 : 0, -1);
        row.Priority = PickInt(raw, raw?.Priority ?? default, d.Priority, 0);
        row.Comment = PickText(raw, raw?.Comment, d.Comment);
        row.Subkind = PickInt(raw, raw?.Subkind ?? default, (long)d.MapDirection, (long)MapDirection.None);
        var rev = string.IsNullOrEmpty(d.ReverseCharacter) ? 0 : char.ConvertToUtf32(d.ReverseCharacter, 0);
        row.Opt = PickInt(raw, raw?.Opt ?? default, rev, 0);
        row.UserInt = PickInt(raw, raw?.UserInt ?? default, rev, 0);
        row.Val = raw is not null && StringList.Parse(raw.Val).SequenceEqual(d.Commands) ? raw.Val : StringList.Format(d.Commands);
        return row;
    }

    public CmudRow BuildLocation(LocationObject l, RowContext ctx)
    {
        var raw = KindOrNull(l.PackageRow, CmudKind.Location);
        var row = Start(raw, CmudKind.Location, ctx);
        row.Name = PickText(raw, raw?.Name, l.Name);
        row.IdName = IdNameCopy(raw, l.Name);
        row.Enabled = PickInt(raw, raw?.Enabled ?? default, l.Enabled ? -1 : 0, -1);
        row.Priority = PickInt(raw, raw?.Priority ?? default, l.Priority, 0);
        row.Comment = PickText(raw, raw?.Comment, l.Comment);
        row.Subkind = PickInt(raw, raw?.Subkind ?? default, l.Color, 0xFF0000);
        row.Val = PickText(raw, raw?.Val, l.RoomId);
        row.UserVal = PickText(raw, raw?.UserVal, l.MapGuid);
        return row;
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
