using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AzMud.Core.Model;
using AzMud.Core.Text;
using AzMud.Import.Cmud;
using AzMud.Import.Package;

namespace AzMud.Import.Native;

/// <summary>
/// azMUD's native profile format: human-readable, git-diffable JSON (System.Text.Json source generation, AOT-safe).
/// Holds the whole <see cref="Profile"/> (connection info, syntax options, options dictionary, settings tree) plus the
/// attached <see cref="CmudProfileData"/>, so a profile imported from cMUD can still be exported back losslessly.
/// </summary>
/// <remarks>
/// Layout: <c>{"format":"azmud-profile","formatVersion":1,"name":...,"root":{"type":"class","children":[...]},"cmud":{...}}</c>.
/// Settings use a <c>type</c> discriminator; defaults are omitted; multi-line scripts are arrays of lines. Raw cMUD package
/// rows are stored only as the columns that differ from what the package writer would synthesize from the model.
/// </remarks>
public static class NativeProfileSerializer
{
    /// <summary>The <c>format</c> marker value.</summary>
    public const string FormatName = "azmud-profile";

    /// <summary>The format version written by this build. Older versions are migrated on load.</summary>
    public const int CurrentVersion = 2;

    // Relaxed escaping keeps '<', '>', '&' and quotes readable in scripts and XML fragments (files are never embedded in HTML).
    private static readonly NativeJsonContext Context = new(new JsonSerializerOptions(NativeJsonContext.Default.Options)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    /// <summary>Serializes a profile (and its attached cMUD data) to JSON text.</summary>
    public static string Serialize(Profile profile)
    {
        var doc = ToDocument(profile);
        return JsonSerializer.Serialize(doc, Context.ProfileDocument) + "\n";
    }

    /// <summary>Writes a profile as UTF-8 JSON to a stream.</summary>
    public static void Serialize(Profile profile, Stream stream)
    {
        var bytes = Encoding.UTF8.GetBytes(Serialize(profile));
        stream.Write(bytes);
    }

    /// <summary>Parses JSON text into a profile; the cMUD data is attached to it.</summary>
    /// <exception cref="SettingsImportException">The text is not a native profile, or is from a newer, unknown version.</exception>
    public static Profile Deserialize(string json)
    {
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new SettingsImportException($"Invalid profile JSON: {ex.Message}", null, ex);
        }
        if (node is not JsonObject obj || (string?)obj["format"] != FormatName)
            throw new SettingsImportException($"Not an azMUD profile (missing \"format\": \"{FormatName}\").");
        var version = obj["formatVersion"]?.GetValue<int>() ?? 0;
        if (version > CurrentVersion)
            throw new SettingsImportException($"Profile format version {version} is newer than this azMUD supports ({CurrentVersion}).");
        ProfileMigrations.Migrate(obj, version);
        ProfileDocument? doc;
        try
        {
            doc = obj.Deserialize(Context.ProfileDocument);
        }
        catch (JsonException ex)
        {
            throw new SettingsImportException($"Invalid profile JSON: {ex.Message}", null, ex);
        }
        return FromDocument(doc ?? throw new SettingsImportException("Empty profile document."));
    }

    /// <summary>Reads a profile from a UTF-8 JSON stream.</summary>
    public static Profile Deserialize(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        return Deserialize(reader.ReadToEnd());
    }

    /// <summary>True when the text looks like a native profile (used for format detection).</summary>
    public static bool LooksLikeNative(string text) =>
        text.TrimStart().StartsWith('{') && text.Contains($"\"{FormatName}\"", StringComparison.Ordinal);

    // ================================================================================ Profile -> DTO

    private static ProfileDocument ToDocument(Profile p)
    {
        var data = p.TryGetCmudData();
        var synth = new Synthesizer(p);
        var def = new ScriptSyntaxOptions();
        var s = p.Syntax;
        var cc = p.ColorCodes;
        var doc = new ProfileDocument
        {
            Name = p.Name,
            Host = NullIfEmpty(p.Host),
            Port = p.Port == 23 ? null : p.Port,
            UseTls = p.UseTls ? true : null,
            AllowInvalidCertificates = p.AllowInvalidCertificates ? true : null,
            Encoding = p.Encoding == "utf-8" ? null : p.Encoding,
            MapFile = p.MapFile,
            Character = p.Character,
            // The password is only written when the user opted in. TODO: store it in the macOS Keychain instead.
            Password = p.SavePassword ? p.Password : null,
            SavePassword = p.SavePassword ? true : null,
            SessionIcon = p.SessionIcon,
            ColorCodes = cc.IsDefault ? null : new ColorCodesDto
            {
                Enabled = cc.Enabled ? true : null, Prefix = cc.Prefix == "@" ? null : cc.Prefix,
                Codes = cc.Codes.Count == 0 ? null : cc.Codes.ToList(),
            },
            Syntax = new SyntaxDto
            {
                CommandChar = Ch(s.CommandChar, def.CommandChar), SeparatorChar = Ch(s.SeparatorChar, def.SeparatorChar),
                VariableChar = Ch(s.VariableChar, def.VariableChar), SpeedwalkChar = Ch(s.SpeedwalkChar, def.SpeedwalkChar),
                VerbatimChar = Ch(s.VerbatimChar, def.VerbatimChar), QuoteChar = Ch(s.QuoteChar, def.QuoteChar),
                EscapeChar = Ch(s.EscapeChar, def.EscapeChar), ParamChar = Ch(s.ParamChar, def.ParamChar),
                FunctionChar = Ch(s.FunctionChar, def.FunctionChar), DirectChar = Ch(s.DirectChar, def.DirectChar),
                SpeedwalkEnabled = s.SpeedwalkEnabled == def.SpeedwalkEnabled ? null : s.SpeedwalkEnabled,
                ExpandVariables = s.ExpandVariables == def.ExpandVariables ? null : s.ExpandVariables,
            },
            Options = p.Options.Count == 0 ? null : new SortedDictionary<string, string>(p.Options, StringComparer.Ordinal),
            Root = (FolderDto)ToDto(p.Root, data, synth, data?.Get(p.Root)?.PackageRow?.Id ?? 0),
        };
        if (IsEmpty(doc.Syntax)) doc.Syntax = null;
        if (data is not null)
        {
            var cd = new CmudDocument
            {
                Package = data.Package,
                Config = data.Config.Count == 0 ? null : data.Config,
                Views = data.Views.Count == 0 ? null : data.Views,
                Unsupported = data.Unsupported.Count == 0 ? null : data.Unsupported.Select(u => new PreservedDto
                {
                    Kind = u.Kind, ParentId = u.ParentId, Row = Residual(u.Row, new CmudRow()), SourceXml = u.SourceXml,
                    SourceText = u.SourceText,
                }).ToList(),
            };
            if (cd.Package is not null || cd.Config is not null || cd.Views is not null || cd.Unsupported is not null)
                doc.Cmud = cd;
        }
        return doc;
    }

    private static bool IsEmpty(SyntaxDto s) =>
        s.CommandChar is null && s.SeparatorChar is null && s.VariableChar is null && s.SpeedwalkChar is null &&
        s.VerbatimChar is null && s.QuoteChar is null && s.EscapeChar is null && s.ParamChar is null &&
        s.FunctionChar is null && s.DirectChar is null && s.SpeedwalkEnabled is null && s.ExpandVariables is null;

    private static string? Ch(char v, char d) => v == d ? null : v.ToString();

    private static List<string>? List(IReadOnlyCollection<string> items) => items.Count == 0 ? null : items.ToList();

    private static SortedDictionary<string, string>? Extensions(IReadOnlyDictionary<string, string> e) =>
        e.Count == 0 ? null : new SortedDictionary<string, string>(e.ToDictionary(kv => kv.Key, kv => kv.Value), StringComparer.Ordinal);

    // topObjectId: row id of the enclosing kind-0 object, i.e. the pkgid the writer will compute.
    private static SettingDto ToDto(SettingItem item, CmudProfileData? data, Synthesizer synth, long topObjectId)
    {
        if (item is ClassFolder { Parent.IsRoot: true, IsObject: true } && data?.Get(item) is { PackageRow: { } objRow })
            topObjectId = objRow.Id;
        SettingDto dto = item switch
        {
            ClassFolder f => new FolderDto
            {
                Flags = f.Flags == ClassFlags.None ? null : f.Flags,
                ObjectType = f.ObjectType == ClassObjectType.Class ? null : f.ObjectType,
                Guid = f.Guid,
                OnEnableScript = NullIfEmpty(f.OnEnableScript),
                OnDisableScript = NullIfEmpty(f.OnDisableScript),
                ScriptLanguage = f.ScriptLanguage == ScriptLanguage.ZScript ? null : f.ScriptLanguage,
                Children = f.Children.Where(c => !c.Transient).Select(c => ToDto(c, data, synth, topObjectId)).ToList() is { Count: > 0 } kids ? kids : null,
            },
            Alias a => Scripted(new AliasDto
            {
                IsRegex = a.IsRegex ? true : null, Parameters = List(a.Parameters), AutoAppend = a.AutoAppend ? true : null,
                ParseArguments = a.ParseArguments ? null : false,
            }, a),
            Trigger t => Scripted(new TriggerDto
            {
                Pattern = t.Pattern, PatternType = t.PatternType == TriggerPatternType.ZMud ? null : t.PatternType, Flags = t.Flags,
                TriggerType = t.TriggerType == TriggerConditionType.Pattern ? null : t.TriggerType, Param = t.Param == 0 ? null : t.Param,
                LineColor = t.LineColor,
                Conditions = t.Conditions.Count == 0 ? null : t.Conditions.Select((c, i) => new ConditionDto
                {
                    Name = NullIfEmpty(c.Name), Pattern = c.Pattern, PatternType = c.PatternType == TriggerPatternType.ZMud ? null : c.PatternType,
                    ConditionType = c.ConditionType == TriggerConditionType.Pattern ? null : c.ConditionType,
                    Param = c.Param == 0 ? null : c.Param, Flags = c.Flags, LineColor = c.LineColor,
                    Language = c.Language == ScriptLanguage.ZScript ? null : c.Language, Script = NullIfEmpty(c.Script),
                    Extensions = Extensions(c.Extensions),
                    Cmud = ExtrasToDto(data?.Get(t)?.GetCondition(i), () => synth.Condition(t, c), topObjectId, isState: true),
                }).ToList(),
            }, t),
            Variable v => new VariableDto
            {
                VariableType = v.Type == VariableType.Auto ? null : v.Type, Value = NullIfEmpty(v.Value),
                DefaultValue = v.DefaultValue, UseDefault = v.UseDefault ? true : null, Sorted = v.Sorted ? true : null,
                Parameters = List(v.Parameters),
            },
            Alarm al => Scripted(new AlarmDto { TimeSpec = al.TimeSpec, Temporary = al.Temporary ? true : null }, al),
            Macro m => Scripted(new MacroDto { Options = m.Options == MacroOptions.Default ? null : m.Options }, m),
            Button b => Scripted(new ButtonDto
            {
                ButtonType = b.Type == ButtonType.Push ? null : b.Type, Caption = NullIfEmpty(b.Caption), OffCaption = b.OffCaption,
                OffScript = b.OffScript, Variable = b.Variable, ToolTip = b.ToolTip,
            }, b),
            EventSetting e => Scripted(new EventDto { EventName = e.EventName, Parameters = List(e.Parameters) }, e),
            PathSetting ps => new PathDto { Speedwalk = ps.Speedwalk },
            Gauge g => new GaugeDto
            {
                Caption = NullIfEmpty(g.Caption), ValueExpression = NullIfEmpty(g.ValueExpression),
                MaxExpression = NullIfEmpty(g.MaxExpression), LowExpression = g.LowExpression, Color = g.Color,
            },
            StatusBarItem st => new StatusDto { Expression = NullIfEmpty(st.Expression) },
            FunctionSetting fn => Scripted(new FunctionDto { Parameters = List(fn.Parameters) }, fn),
            MenuItem mi => Scripted(new MenuDto { Caption = NullIfEmpty(mi.Caption), SubMenuClass = mi.SubMenuClass }, mi),
            TabWord tw => new TabWordDto { Value = tw.Value },
            DirectionSetting d => new DirectionDto { Reverse = d.ReverseCharacter, MapDirection = d.MapDirection, Commands = List(d.Commands) },
            LocationSetting l => new LocationDto
            {
                RoomId = l.RoomId, MapGuid = l.MapGuid, Color = l.Color == new LocationSetting().Color ? null : l.Color.ToHex(),
            },
            _ => throw new NotSupportedException($"Setting type {item.GetType().Name} is not supported by the native format."),
        };
        dto.Name = item.Name;
        dto.Id = item.Id;
        dto.Enabled = item.Enabled ? null : false;
        dto.Priority = item.Priority == 0 ? null : item.Priority;
        dto.Comment = item.Comment;
        dto.Extensions = Extensions(item.Extensions);
        dto.Cmud = ExtrasToDto(data?.Get(item), () => synth.Item(item), item is ClassFolder { IsRoot: true } ? null : topObjectId);
        return dto;
    }

    private static T Scripted<T>(T dto, ScriptedSetting s) where T : ScriptedDto
    {
        dto.Script = NullIfEmpty(s.Script);
        dto.Language = s.Language == ScriptLanguage.ZScript ? null : s.Language;
        return dto;
    }

    private static ExtrasDto? ExtrasToDto(SettingExtras? e, Func<CmudRow?> synthesize, long? topObjectId, bool isState = false)
    {
        if (e?.PackageRow is not { } raw) return null;
        var dto = new ExtrasDto { Row = Residual(raw, synthesize() ?? new CmudRow()) };
        // Keep the placement columns only when they are not what the writer would compute (inconsistent source files).
        var quirky = topObjectId is { } top && raw.KindCode != CmudKind.Object &&
                     (raw.PkgId.Value != top || (!isState && raw.Owner != raw.Parent));
        if (quirky)
        {
            dto.Row.Parent = raw.Parent;
            dto.Row.Owner = raw.Owner;
            dto.Row.PkgId = raw.PkgId;
        }
        return dto;
    }

    // ================================================================================ DTO -> Profile

    private static Profile FromDocument(ProfileDocument doc)
    {
        var p = new Profile
        {
            Name = doc.Name, Host = doc.Host ?? "", Port = doc.Port ?? 23, UseTls = doc.UseTls ?? false,
            AllowInvalidCertificates = doc.AllowInvalidCertificates ?? false, Encoding = doc.Encoding ?? "utf-8",
            MapFile = doc.MapFile, Character = doc.Character, SavePassword = doc.SavePassword ?? false,
            Password = doc.SavePassword == true ? doc.Password : null, SessionIcon = doc.SessionIcon,
        };
        if (doc.ColorCodes is { } cc)
        {
            p.ColorCodes.Enabled = cc.Enabled ?? false;
            p.ColorCodes.Prefix = cc.Prefix ?? "@";
            p.ColorCodes.Codes = cc.Codes ?? new List<string?>();
        }
        if (doc.Syntax is { } s)
        {
            var y = p.Syntax;
            if (s.CommandChar is { Length: > 0 }) y.CommandChar = s.CommandChar[0];
            if (s.SeparatorChar is { Length: > 0 }) y.SeparatorChar = s.SeparatorChar[0];
            if (s.VariableChar is { Length: > 0 }) y.VariableChar = s.VariableChar[0];
            if (s.SpeedwalkChar is { Length: > 0 }) y.SpeedwalkChar = s.SpeedwalkChar[0];
            if (s.VerbatimChar is { Length: > 0 }) y.VerbatimChar = s.VerbatimChar[0];
            if (s.QuoteChar is { Length: > 0 }) y.QuoteChar = s.QuoteChar[0];
            if (s.EscapeChar is { Length: > 0 }) y.EscapeChar = s.EscapeChar[0];
            if (s.ParamChar is { Length: > 0 }) y.ParamChar = s.ParamChar[0];
            if (s.FunctionChar is { Length: > 0 }) y.FunctionChar = s.FunctionChar[0];
            if (s.DirectChar is { Length: > 0 }) y.DirectChar = s.DirectChar[0];
            if (s.SpeedwalkEnabled is { } se) y.SpeedwalkEnabled = se;
            if (s.ExpandVariables is { } ev) y.ExpandVariables = ev;
        }
        if (doc.Options is not null)
            foreach (var kv in doc.Options) p.Options[kv.Key] = kv.Value;

        var data = new CmudProfileData();
        var pendingRows = new List<Action<Synthesizer>>();
        ApplyFolder(p.Root, doc.Root);
        ApplyCommon(p.Root, doc.Root, data, pendingRows, isRoot: true);
        FillFolder(p.Root, doc.Root, data, pendingRows);

        if (doc.Cmud is { } cd)
        {
            data.Package = cd.Package;
            data.Config = cd.Config ?? new();
            data.Views = cd.Views ?? new();
            foreach (var u in cd.Unsupported ?? new())
                data.Unsupported.Add(new PreservedSetting
                {
                    Kind = u.Kind, ParentId = u.ParentId, Row = Apply(new CmudRow(), u.Row), SourceXml = u.SourceXml, SourceText = u.SourceText,
                });
        }

        p.SetCmudData(data);
        // Rows are rebuilt after the whole model is in place (synthesis may depend on profile-level values).
        var synth = new Synthesizer(p);
        foreach (var a in pendingRows) a(synth);
        return p;
    }

    private static void ApplyFolder(ClassFolder f, FolderDto d)
    {
        f.Flags = d.Flags ?? ClassFlags.None;
        f.ObjectType = d.ObjectType ?? ClassObjectType.Class;
        f.Guid = d.Guid;
        f.OnEnableScript = d.OnEnableScript ?? "";
        f.OnDisableScript = d.OnDisableScript ?? "";
        f.ScriptLanguage = d.ScriptLanguage ?? ScriptLanguage.ZScript;
    }

    private static void FillFolder(ClassFolder folder, FolderDto dto, CmudProfileData data, List<Action<Synthesizer>> pending)
    {
        foreach (var c in dto.Children ?? new())
        {
            SettingItem item = c switch
            {
                FolderDto => new ClassFolder(),
                AliasDto a => Script(new Alias
                {
                    IsRegex = a.IsRegex ?? false, AutoAppend = a.AutoAppend ?? false, ParseArguments = a.ParseArguments ?? true,
                }, a),
                TriggerDto t => Script(new Trigger
                {
                    Pattern = t.Pattern, PatternType = t.PatternType ?? TriggerPatternType.ZMud, Flags = t.Flags,
                    TriggerType = t.TriggerType ?? TriggerConditionType.Pattern, Param = t.Param ?? 0, LineColor = t.LineColor,
                }, t),
                VariableDto v => new Variable
                {
                    Type = v.VariableType ?? VariableType.Auto, Value = v.Value ?? "", DefaultValue = v.DefaultValue,
                    UseDefault = v.UseDefault ?? false, Sorted = v.Sorted ?? false,
                },
                AlarmDto al => Script(new Alarm { TimeSpec = al.TimeSpec, Temporary = al.Temporary ?? false }, al),
                MacroDto m => Script(new Macro { Options = m.Options ?? MacroOptions.Default }, m),
                ButtonDto b => Script(new Button
                {
                    Type = b.ButtonType ?? ButtonType.Push, Caption = b.Caption ?? "", OffCaption = b.OffCaption, OffScript = b.OffScript,
                    Variable = b.Variable, ToolTip = b.ToolTip,
                }, b),
                EventDto e => Script(new EventSetting { EventName = e.EventName ?? "" }, e),
                PathDto ps => new PathSetting { Speedwalk = ps.Speedwalk },
                GaugeDto g => new Gauge
                {
                    Caption = g.Caption ?? "", ValueExpression = g.ValueExpression ?? "", MaxExpression = g.MaxExpression ?? "",
                    LowExpression = g.LowExpression, Color = g.Color,
                },
                StatusDto st => new StatusBarItem { Expression = st.Expression ?? "" },
                FunctionDto fn => Script(new FunctionSetting(), fn),
                MenuDto mi => Script(new MenuItem { Caption = mi.Caption ?? "", SubMenuClass = mi.SubMenuClass }, mi),
                TabWordDto tw => new TabWord { Value = tw.Value },
                DirectionDto d => new DirectionSetting { ReverseCharacter = d.Reverse, MapDirection = d.MapDirection },
                LocationDto l => new LocationSetting
                {
                    RoomId = l.RoomId, MapGuid = l.MapGuid, Color = l.Color is { Length: > 0 } col ? RgbColor.FromHex(col) : new LocationSetting().Color,
                },
                _ => throw new SettingsImportException($"Unknown setting type in profile: {c.GetType().Name}"),
            };
            folder.Add(item);
            ApplyCommon(item, c, data, pending, isRoot: false);
            switch (item, c)
            {
                case (Alias a, AliasDto ad):
                    a.Parameters.AddRange(ad.Parameters ?? []);
                    break;
                case (EventSetting e, EventDto ed):
                    e.Parameters.AddRange(ed.Parameters ?? []);
                    break;
                case (Variable v, VariableDto vd):
                    v.Parameters.AddRange(vd.Parameters ?? []);
                    break;
                case (FunctionSetting f, FunctionDto fd):
                    f.Parameters.AddRange(fd.Parameters ?? []);
                    break;
                case (DirectionSetting d, DirectionDto dd):
                    d.Commands.AddRange(dd.Commands ?? []);
                    break;
                case (Trigger t, TriggerDto td) when td.Conditions is not null:
                    for (var i = 0; i < td.Conditions.Count; i++)
                    {
                        var cd = td.Conditions[i];
                        var cond = new TriggerCondition
                        {
                            Name = cd.Name ?? "", Pattern = cd.Pattern, PatternType = cd.PatternType ?? TriggerPatternType.ZMud,
                            ConditionType = cd.ConditionType ?? TriggerConditionType.Pattern, Param = cd.Param ?? 0,
                            Flags = cd.Flags, LineColor = cd.LineColor, Language = cd.Language ?? ScriptLanguage.ZScript, Script = cd.Script ?? "",
                        };
                        foreach (var (k, v) in cd.Extensions ?? new()) cond.Extensions[k] = v;
                        t.Conditions.Add(cond);
                        if (cd.Cmud?.Row is { } r)
                        {
                            var ex = data.For(t).ForCondition(i);
                            pending.Add(sy => ex.PackageRow = Apply(sy.Condition(t, cond), r));
                        }
                    }
                    break;
                case (ClassFolder f, FolderDto fd):
                    ApplyFolder(f, fd);
                    FillFolder(f, fd, data, pending);
                    break;
            }
        }
    }

    private static T Script<T>(T s, ScriptedDto d) where T : ScriptedSetting
    {
        s.Script = d.Script ?? "";
        s.Language = d.Language ?? ScriptLanguage.ZScript;
        return s;
    }

    private static void ApplyCommon(SettingItem item, SettingDto dto, CmudProfileData data, List<Action<Synthesizer>> pending, bool isRoot)
    {
        if (!isRoot) item.Name = dto.Name;
        if (!string.IsNullOrEmpty(dto.Id)) item.Id = dto.Id;
        item.Enabled = dto.Enabled ?? true;
        item.Priority = dto.Priority ?? 0;
        item.Comment = dto.Comment;
        foreach (var (k, v) in dto.Extensions ?? new()) item.Extensions[k] = v;
        if (dto.Cmud?.Row is { } r)
        {
            var ex = data.For(item);
            pending.Add(sy => ex.PackageRow = Apply(sy.Item(item) ?? new CmudRow(), r));
        }
    }

    // ================================================================================ row residuals

    /// <summary>Synthesizes the pkg row the writer would produce for a model object without an original row.</summary>
    private sealed class Synthesizer
    {
        private readonly Profile _profile;
        private readonly CmudRowBuilder _b = new(CmudExportOptions.Default, new ImportWarningList(), deterministic: true);

        public Synthesizer(Profile profile) => _profile = profile;

        private static RowContext Ctx => new(0, CmudInt.Null, CmudInt.Null, CmudInt.Null);

        public CmudRow? Item(SettingItem item)
        {
            if (item is ClassFolder f)
            {
                if (f.IsRoot) return _b.BuildObject(f, null, Ctx, _profile);
                if (f.IsObject) return _b.BuildObject(f, null, Ctx, null);
                return _b.BuildClass(f, null, Ctx);
            }
            return _b.BuildLeaf(item, null, Ctx);
        }

        public CmudRow Condition(Trigger t, TriggerCondition c) => _b.BuildCondition(c, null, Ctx, t.Priority);
    }

    // Structural columns are recomputed by the writer and never stored.
    private static RowDto Residual(CmudRow raw, CmudRow synth)
    {
        var d = new RowDto { Id = raw.Id };
        var nulls = new List<string>();
        void I(string name, CmudInt r, CmudInt s, Action<CmudInt> set)
        {
            if (r == s) return;
            if (r.IsNull) nulls.Add(name); else set(r);
        }
        void T(string name, string? r, string? s, Action<string> set)
        {
            if (r == s) return;
            if (r is null) nulls.Add(name); else set(r);
        }
        I("kind", raw.Kind, synth.Kind, v => d.Kind = v);
        I("subkind", raw.Subkind, synth.Subkind, v => d.Subkind = v);
        I("valkind", raw.Valkind, synth.Valkind, v => d.Valkind = v);
        I("enabled", raw.Enabled, synth.Enabled, v => d.Enabled = v);
        I("priority", raw.Priority, synth.Priority, v => d.Priority = v);
        I("flag", raw.Flag, synth.Flag, v => d.Flag = v);
        I("opt", raw.Opt, synth.Opt, v => d.Opt = v);
        I("state", raw.State, synth.State, v => d.State = v);
        I("userint", raw.UserInt, synth.UserInt, v => d.UserInt = v);
        T("name", raw.Name, synth.Name, v => d.Name = v);
        T("idname", raw.IdName, synth.IdName, v => d.IdName = v);
        T("val", raw.Val, synth.Val, v => d.Val = v);
        T("userval", raw.UserVal, synth.UserVal, v => d.UserVal = v);
        T("comment", raw.Comment, synth.Comment, v => d.Comment = v);
        T("options", raw.Options, synth.Options, v => d.Options = v);
        // Structural columns are kept only when they are not the plain parent/owner/pkgid (e.g. preserved rows).
        if (synth.Kind.IsNull)
        {
            I("parent", raw.Parent, synth.Parent, v => d.Parent = v);
            I("owner", raw.Owner, synth.Owner, v => d.Owner = v);
            I("pkgid", raw.PkgId, synth.PkgId, v => d.PkgId = v);
        }
        d.Nulls = nulls.Count == 0 ? null : nulls;
        return d;
    }

    private static CmudRow Apply(CmudRow synth, RowDto d)
    {
        var r = synth.Clone();
        if (d.Id is { } id) r.Id = id;
        if (d.Kind is { } k) r.Kind = k;
        if (d.Subkind is { } sk) r.Subkind = sk;
        if (d.Valkind is { } vk) r.Valkind = vk;
        if (d.Parent is { } pa) r.Parent = pa;
        if (d.Owner is { } ow) r.Owner = ow;
        if (d.PkgId is { } pk) r.PkgId = pk;
        if (d.Enabled is { } en) r.Enabled = en;
        if (d.Priority is { } pr) r.Priority = pr;
        if (d.Flag is { } fl) r.Flag = fl;
        if (d.Opt is { } op) r.Opt = op;
        if (d.State is { } st) r.State = st;
        if (d.UserInt is { } ui) r.UserInt = ui;
        if (d.Name is not null) r.Name = d.Name;
        if (d.IdName is not null) r.IdName = d.IdName;
        if (d.Val is not null) r.Val = d.Val;
        if (d.UserVal is not null) r.UserVal = d.UserVal;
        if (d.Comment is not null) r.Comment = d.Comment;
        if (d.Options is not null) r.Options = d.Options;
        foreach (var n in d.Nulls ?? new())
            switch (n)
            {
                case "kind": r.Kind = CmudInt.Null; break;
                case "subkind": r.Subkind = CmudInt.Null; break;
                case "valkind": r.Valkind = CmudInt.Null; break;
                case "parent": r.Parent = CmudInt.Null; break;
                case "owner": r.Owner = CmudInt.Null; break;
                case "pkgid": r.PkgId = CmudInt.Null; break;
                case "enabled": r.Enabled = CmudInt.Null; break;
                case "priority": r.Priority = CmudInt.Null; break;
                case "flag": r.Flag = CmudInt.Null; break;
                case "opt": r.Opt = CmudInt.Null; break;
                case "state": r.State = CmudInt.Null; break;
                case "userint": r.UserInt = CmudInt.Null; break;
                case "name": r.Name = null; break;
                case "idname": r.IdName = null; break;
                case "val": r.Val = null; break;
                case "userval": r.UserVal = null; break;
                case "comment": r.Comment = null; break;
                case "options": r.Options = null; break;
            }
        return r;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;
}

/// <summary>Upgrades older native documents to <see cref="NativeProfileSerializer.CurrentVersion"/> before deserialization.</summary>
internal static class ProfileMigrations
{
    /// <summary>Migration steps: index <c>n</c> upgrades a version-<c>n</c> document to version <c>n+1</c>.</summary>
    private static readonly Action<JsonObject>[] Steps =
    [
        // 0 -> 1: documents without a version are treated as version 1 drafts.
        _ => { },
        // 1 -> 2: cMUD properties kept in "cmud" extras, directions and locations move into the settings tree.
        V1ToV2.Migrate,
    ];

    public static void Migrate(JsonObject doc, int fromVersion)
    {
        for (var v = Math.Max(0, fromVersion); v < NativeProfileSerializer.CurrentVersion; v++) Steps[v](doc);
        doc["formatVersion"] = NativeProfileSerializer.CurrentVersion;
    }

    /// <summary>
    /// Version 1 kept cMUD properties that the Core model could not hold in each setting's <c>cmud</c> object (argList,
    /// stateType, param, objectType, guid, lineColor, verbatim, macroOptions...), class modules as a <c>Module</c> flag,
    /// parameters in setting names (<c>kk($t)</c>) and directions/locations in <c>cmud.directions</c>/<c>cmud.locations</c>.
    /// Version 2 models all of them natively.
    /// </summary>
    private static class V1ToV2
    {
        private static readonly Dictionary<string, string> StateTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["SkipLines"] = "Skip", ["Regex"] = "Pattern",
        };

        private static readonly Dictionary<string, string> VariableTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            ["LiteralString"] = "String", ["ExpandedString"] = "ExpandedString",
        };

        private static readonly Dictionary<string, string> ClassOptions = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Enable"] = "EnableOnConnect", ["Disable"] = "DisableOnConnect", ["Menu"] = "SubMenu",
        };

        public static void Migrate(JsonObject doc)
        {
            if (doc["root"] is not JsonObject root) return;
            var folders = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
            Walk(root, folders, isRoot: true);
            if (doc["cmud"] is not JsonObject cmud) return;
            if (cmud["directions"] is JsonArray dirs)
            {
                foreach (var d in dirs.OfType<JsonObject>().ToList())
                {
                    var node = new JsonObject { ["type"] = "direction", ["name"] = Str(d, "character") ?? "" };
                    Copy(d, "reverse", node);
                    var map = Str(d, "mapDirection");
                    if (map is not null && !map.Equals("None", StringComparison.OrdinalIgnoreCase)) node["mapDirection"] = map;
                    Copy(d, "commands", node);
                    Copy(d, "enabled", node);
                    Copy(d, "priority", node);
                    Copy(d, "comment", node);
                    if (d["row"] is { } row) node["cmud"] = new JsonObject { ["row"] = row.DeepClone() };
                    Children(Target(folders, root, Str(d, "parentId"))).Add((JsonNode)node); // the JsonNode overload: Add<T> is not trim-safe
                }
                cmud.Remove("directions");
            }
            if (cmud["locations"] is JsonArray locs)
            {
                foreach (var l in locs.OfType<JsonObject>().ToList())
                {
                    var node = new JsonObject { ["type"] = "location", ["name"] = Str(l, "name") ?? "" };
                    if (int.TryParse(Str(l, "roomId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var room)) node["roomId"] = room;
                    if (l["color"] is JsonValue cv && cv.TryGetValue<long>(out var tcolor) && tcolor != 0xFF0000)
                        node["color"] = CmudCodec.FromTColor(tcolor).ToHex();
                    Copy(l, "mapGuid", node);
                    Copy(l, "enabled", node);
                    Copy(l, "priority", node);
                    Copy(l, "comment", node);
                    if (l["row"] is { } row) node["cmud"] = new JsonObject { ["row"] = row.DeepClone() };
                    Children(Target(folders, root, Str(l, "parentId"))).Add((JsonNode)node); // the JsonNode overload: Add<T> is not trim-safe
                }
                cmud.Remove("locations");
            }
        }

        private static JsonObject Target(Dictionary<string, JsonObject> folders, JsonObject root, string? id) =>
            id is not null && folders.TryGetValue(id, out var f) ? f : root;

        private static JsonArray Children(JsonObject folder)
        {
            if (folder["children"] is JsonArray a) return a;
            var created = new JsonArray();
            folder["children"] = created;
            return created;
        }

        private static void Walk(JsonObject folder, Dictionary<string, JsonObject> folders, bool isRoot)
        {
            if (Str(folder, "id") is { } id) folders[id] = folder;
            MigrateSetting(folder, "class", isRoot);
            if (folder["children"] is not JsonArray children) return;
            foreach (var child in children.OfType<JsonObject>())
            {
                var type = Str(child, "type") ?? "";
                if (type == "class") Walk(child, folders, isRoot: false);
                else MigrateSetting(child, type, isRoot: false);
            }
        }

        private static void MigrateSetting(JsonObject node, string type, bool isRoot)
        {
            var cmud = node["cmud"] as JsonObject;
            string? Take(string key)
            {
                if (cmud?[key] is not { } v) return null;
                cmud.Remove(key);
                return v is JsonValue jv && jv.TryGetValue<string>(out var sv) ? sv : v.ToJsonString();
            }

            // Named parameters: <arglist> text, or a "(...)" suffix in the name.
            var argList = Take("argList");
            if (type is "alias" or "event" or "variable" && Str(node, "name") is { } name)
            {
                var paren = name.IndexOf('(');
                if (paren > 0 && name.EndsWith(')'))
                {
                    argList ??= name[(paren + 1)..^1];
                    node["name"] = name[..paren].TrimEnd();
                }
            }
            if (argList is not null && type is "alias" or "event" or "variable" && node["parameters"] is null)
            {
                var ps = CmudCodec.ParseArgList(argList);
                if (ps.Count > 0) node["parameters"] = new JsonArray(ps.Select(p => (JsonNode?)p).ToArray());
            }

            switch (type)
            {
                case "class":
                {
                    var flags = Flags(node);
                    var objectType = Take("objectType");
                    if (flags.Remove("Module")) objectType ??= "Module";
                    if (objectType is not null) node["objectType"] = objectType;
                    if (Take("guid") is { } guid) node["guid"] = guid;
                    foreach (var o in (Take("classOptions") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                        flags.Add(ClassOptions.GetValueOrDefault(o, o));
                    SetFlags(node, flags, "flags");
                    break;
                }
                case "alias":
                    if (Take("autoAppend") == "true") node["autoAppend"] = true;
                    break;
                case "event":
                    if (node["eventName"] is null) node["eventName"] = Str(node, "name") ?? "";
                    node["name"] = "";
                    break;
                case "variable":
                {
                    var vt = Take("variableType");
                    var current = Str(node, "variableType");
                    if (vt is not null) node["variableType"] = VariableTypes.GetValueOrDefault(vt, vt);
                    else if (current is "Expression") node["variableType"] = "ExpandedString"; // v1 stored cMUD expanded strings as Expression
                    if (Str(node, "variableType") is "Auto") node.Remove("variableType");
                    if (Take("sorted") == "true") node["sorted"] = true;
                    if (Take("json") is { } json) Extension(node, CmudExtensions.Json, json);
                    break;
                }
                case "macro":
                    if (Take("macroOptions") is { } mo) node["options"] = mo;
                    break;
                case "button":
                {
                    var bt = Take("buttonType");
                    if (node["isToggle"] is JsonValue t && t.TryGetValue<bool>(out var toggle) && toggle) bt = "Toggle";
                    node.Remove("isToggle");
                    if (bt is not null && bt != "Push") node["buttonType"] = bt;
                    break;
                }
                case "gauge":
                    Take("buttonType");
                    break;
                case "trigger":
                    MigrateTriggerState(node, cmud, isState: false);
                    if (node["conditions"] is JsonArray conds)
                        foreach (var c in conds.OfType<JsonObject>()) MigrateTriggerState(c, c["cmud"] as JsonObject, isState: true);
                    break;
            }
            if (Take("notSaved") is not null) { } // "not saved" settings were saved by v1; they are kept as ordinary settings
            MoveProperties(node, cmud);
            if (cmud is not null && cmud.Count == 0) node.Remove("cmud");
        }

        private static void MigrateTriggerState(JsonObject node, JsonObject? cmud, bool isState)
        {
            string? Take(string key)
            {
                if (cmud?[key] is not { } v) return null;
                cmud.Remove(key);
                return v is JsonValue jv && jv.TryGetValue<string>(out var sv) ? sv : v.ToJsonString();
            }
            var flags = Flags(node);
            var typeKey = isState ? "conditionType" : "triggerType";
            var stateType = Take("stateType");
            var stateTypeName = Take("stateTypeName");
            if (stateType is not null) node[typeKey] = StateTypes.GetValueOrDefault(stateType, stateType);
            else if (stateTypeName is { } n)
            {
                if (n.Equals("telnet", StringComparison.OrdinalIgnoreCase)) node[typeKey] = "Telnet";
                else if (n.Equals("gmcp", StringComparison.OrdinalIgnoreCase)) node[typeKey] = "Gmcp";
                else Extension(node, CmudExtensions.StateType, n);
            }
            else if (!isState && flags.Contains("OnInput")) node[typeKey] = "CommandInput";
            if (Str(node, typeKey) is "Pattern") node.Remove(typeKey);
            if (Take("param") is { } param && int.TryParse(param, out var pv) && pv != 0) node["param"] = pv;
            if (Take("lineColor") is { } lc) node["lineColor"] = lc;
            if (Take("verbatim") == "true") flags.Add("Verbatim");
            if (Take("triggerOnTrigger") == "false") flags.Add("NoTriggerOnTrigger");
            Take("notSaved");
            SetFlags(node, flags, "flags", keepEmpty: true);
            if (isState)
            {
                MoveProperties(node, cmud);
                if (cmud is not null && cmud.Count == 0) node.Remove("cmud");
            }
        }

        /// <summary>v1 <c>cmud.properties</c> (unknown XML attributes/children, extra arguments) → extensions.</summary>
        private static void MoveProperties(JsonObject node, JsonObject? cmud)
        {
            if (cmud?["properties"] is not JsonObject props) return;
            foreach (var (k, v) in props)
            {
                var value = v is JsonValue jv && jv.TryGetValue<string>(out var sv) ? sv : v?.ToJsonString() ?? "";
                var key = k.StartsWith('@') ? CmudExtensions.XmlPrefix + k
                    : k.StartsWith("arg", StringComparison.Ordinal) && k[3..].All(char.IsAsciiDigit) ? CmudExtensions.TextPrefix + k
                    : k == "number" ? "button.number"
                    : CmudExtensions.XmlPrefix + k;
                Extension(node, key, value);
            }
            cmud.Remove("properties");
        }

        private static void Extension(JsonObject node, string key, string value)
        {
            if (node["extensions"] is not JsonObject ext) node["extensions"] = ext = new JsonObject();
            ext[key] = value;
        }

        private static HashSet<string> Flags(JsonObject node) =>
            (Str(node, "flags") ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);

        private static void SetFlags(JsonObject node, HashSet<string> flags, string key, bool keepEmpty = false)
        {
            var had = node[key] is not null;
            if (flags.Count > 0) node[key] = string.Join(", ", flags);
            else if (had && keepEmpty) node[key] = "None";
            else node.Remove(key);
        }

        private static void Copy(JsonObject from, string key, JsonObject to)
        {
            if (from[key] is { } v) to[key] = v.DeepClone();
        }

        private static string? Str(JsonObject o, string key) =>
            o[key] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
    }
}
