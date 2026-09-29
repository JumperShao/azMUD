using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AMud.Core.Model;
using AMud.Import.Cmud;
using AMud.Import.Package;
using EventHandler = AMud.Core.Model.EventHandler;

namespace AMud.Import.Native;

/// <summary>
/// aMUD's native profile format: human-readable, git-diffable JSON (System.Text.Json source generation, AOT-safe).
/// Holds the whole <see cref="Profile"/> (connection info, syntax options, options dictionary, settings tree) plus the
/// attached <see cref="CmudProfileData"/>, so a profile imported from cMUD can still be exported back losslessly.
/// </summary>
/// <remarks>
/// Layout: <c>{"format":"amud-profile","formatVersion":1,"name":...,"root":{"type":"class","children":[...]},"cmud":{...}}</c>.
/// Settings use a <c>type</c> discriminator; defaults are omitted; multi-line scripts are arrays of lines. Raw cMUD package
/// rows are stored only as the columns that differ from what the package writer would synthesize from the model.
/// </remarks>
public static class NativeProfileSerializer
{
    /// <summary>The <c>format</c> marker value.</summary>
    public const string FormatName = "amud-profile";

    /// <summary>The format version written by this build. Older versions are migrated on load.</summary>
    public const int CurrentVersion = 1;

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
            throw new SettingsImportException($"Not an aMUD profile (missing \"format\": \"{FormatName}\").");
        var version = obj["formatVersion"]?.GetValue<int>() ?? 0;
        if (version > CurrentVersion)
            throw new SettingsImportException($"Profile format version {version} is newer than this aMUD supports ({CurrentVersion}).");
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
        var doc = new ProfileDocument
        {
            Name = p.Name,
            Host = NullIfEmpty(p.Host),
            Port = p.Port == 23 ? null : p.Port,
            Encoding = p.Encoding == "utf-8" ? null : p.Encoding,
            MapFile = p.MapFile,
            Character = p.Character,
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
                Directions = data.Directions.Count == 0 ? null : data.Directions.Select(d => new DirectionDto
                {
                    Character = d.Character, Reverse = d.ReverseCharacter, MapDirection = d.MapDirection, Commands = d.Commands,
                    Enabled = d.Enabled ? null : false, Priority = d.Priority == 0 ? null : d.Priority, Comment = d.Comment,
                    ParentId = d.ParentId, Row = d.PackageRow is null ? null : Residual(d.PackageRow, synth.Direction(d)),
                }).ToList(),
                Locations = data.Locations.Count == 0 ? null : data.Locations.Select(l => new LocationDto
                {
                    Name = l.Name, Color = l.Color, RoomId = l.RoomId, MapGuid = l.MapGuid, Enabled = l.Enabled ? null : false,
                    Priority = l.Priority == 0 ? null : l.Priority, Comment = l.Comment, ParentId = l.ParentId,
                    Row = l.PackageRow is null ? null : Residual(l.PackageRow, synth.Location(l)),
                }).ToList(),
                Unsupported = data.Unsupported.Count == 0 ? null : data.Unsupported.Select(u => new PreservedDto
                {
                    Kind = u.Kind, ParentId = u.ParentId, Row = Residual(u.Row, new CmudRow()), SourceXml = u.SourceXml,
                    SourceText = u.SourceText,
                }).ToList(),
            };
            if (cd.Package is not null || cd.Config is not null || cd.Views is not null || cd.Directions is not null ||
                cd.Locations is not null || cd.Unsupported is not null)
                doc.Cmud = cd;
        }
        return doc;
    }

    private static bool IsEmpty(SyntaxDto s) =>
        s.CommandChar is null && s.SeparatorChar is null && s.VariableChar is null && s.SpeedwalkChar is null &&
        s.VerbatimChar is null && s.QuoteChar is null && s.EscapeChar is null && s.ParamChar is null &&
        s.FunctionChar is null && s.DirectChar is null && s.SpeedwalkEnabled is null && s.ExpandVariables is null;

    private static string? Ch(char v, char d) => v == d ? null : v.ToString();

    // topObjectId: row id of the enclosing kind-0 object, i.e. the pkgid the writer will compute.
    private static SettingDto ToDto(SettingItem item, CmudProfileData? data, Synthesizer synth, long topObjectId)
    {
        if (item is ClassFolder { Parent.IsRoot: true } && data?.Get(item) is { ObjectType: not null, PackageRow: { } objRow })
            topObjectId = objRow.Id;
        SettingDto dto = item switch
        {
            ClassFolder f => new FolderDto
            {
                Flags = f.Flags == ClassFlags.None ? null : f.Flags,
                Children = f.Children.Count == 0 ? null : f.Children.Select(c => ToDto(c, data, synth, topObjectId)).ToList(),
            },
            Alias a => Scripted(new AliasDto { IsRegex = a.IsRegex ? true : null }, a),
            Trigger t => Scripted(new TriggerDto
            {
                Pattern = t.Pattern, PatternType = t.PatternType == TriggerPatternType.ZMud ? null : t.PatternType, Flags = t.Flags,
                Conditions = t.Conditions.Count == 0 ? null : t.Conditions.Select((c, i) => new ConditionDto
                {
                    Pattern = c.Pattern, PatternType = c.PatternType == TriggerPatternType.ZMud ? null : c.PatternType,
                    ConditionType = c.ConditionType == TriggerConditionType.Pattern ? null : c.ConditionType,
                    Param = c.Param == 0 ? null : c.Param, Flags = c.Flags,
                    Language = c.Language == ScriptLanguage.ZScript ? null : c.Language, Script = NullIfEmpty(c.Script),
                    Cmud = ExtrasToDto(data?.Get(t)?.GetCondition(i), row => synth.Condition(t, i, c, row), topObjectId, isState: true),
                }).ToList(),
            }, t),
            Variable v => new VariableDto
            {
                VariableType = v.Type == VariableType.Auto ? null : v.Type, Value = NullIfEmpty(v.Value),
                DefaultValue = v.DefaultValue, UseDefault = v.UseDefault ? true : null,
            },
            Alarm al => Scripted(new AlarmDto { TimeSpec = al.TimeSpec, Temporary = al.Temporary ? true : null }, al),
            Macro m => Scripted(new MacroDto(), m),
            Button b => Scripted(new ButtonDto
            {
                Caption = NullIfEmpty(b.Caption), IsToggle = b.IsToggle ? true : null, OffCaption = b.OffCaption, OffScript = b.OffScript,
            }, b),
            EventHandler e => Scripted(new EventDto { Parameters = e.Parameters.Count == 0 ? null : e.Parameters.ToList() }, e),
            PathSetting ps => new PathDto { Speedwalk = ps.Speedwalk },
            Gauge g => new GaugeDto
            {
                Caption = NullIfEmpty(g.Caption), ValueExpression = NullIfEmpty(g.ValueExpression),
                MaxExpression = NullIfEmpty(g.MaxExpression), Color = g.Color,
            },
            StatusBarItem st => new StatusDto { Expression = NullIfEmpty(st.Expression) },
            _ => throw new NotSupportedException($"Setting type {item.GetType().Name} is not supported by the native format."),
        };
        dto.Name = item.Name;
        dto.Id = item.Id;
        dto.Enabled = item.Enabled ? null : false;
        dto.Priority = item.Priority == 0 ? null : item.Priority;
        dto.Comment = item.Comment;
        dto.Cmud = ExtrasToDto(data?.Get(item), row => synth.Item(item, row), item is ClassFolder { IsRoot: true } ? null : topObjectId);
        return dto;
    }

    private static T Scripted<T>(T dto, ScriptedSetting s) where T : ScriptedDto
    {
        dto.Script = NullIfEmpty(s.Script);
        dto.Language = s.Language == ScriptLanguage.ZScript ? null : s.Language;
        return dto;
    }

    private static ExtrasDto? ExtrasToDto(SettingExtras? e, Func<SettingExtras, CmudRow?> synthesize, long? topObjectId,
        bool isState = false)
    {
        if (e is null || e.IsEmpty) return null;
        var dto = new ExtrasDto
        {
            ArgList = e.ArgList, StateType = e.StateType, StateTypeName = e.StateTypeName, Param = e.Param, ObjectType = e.ObjectType,
            Guid = e.Guid, AutoAppend = e.AutoAppend, VariableType = e.VariableType, Json = e.Json, Sorted = e.Sorted,
            LineColor = e.LineColor, NotSaved = e.NotSaved, Verbatim = e.Verbatim, TriggerOnTrigger = e.TriggerOnTrigger,
            MacroOptions = e.MacroOptions, ClassOptions = e.ClassOptions, ButtonType = e.ButtonType,
            Properties = e.Properties is { Count: > 0 } ? new SortedDictionary<string, string>(e.Properties, StringComparer.Ordinal) : null,
        };
        if (e.PackageRow is { } raw)
        {
            var bare = e.Clone();
            bare.PackageRow = null;
            bare.Conditions = null;
            dto.Row = Residual(raw, synthesize(bare) ?? new CmudRow());
            // Keep the placement columns only when they are not what the writer would compute (inconsistent source files).
            var quirky = topObjectId is { } top && raw.KindCode != CmudKind.Object &&
                         (raw.PkgId.Value != top || (!isState && raw.Owner != raw.Parent));
            if (quirky)
            {
                dto.Row.Parent = raw.Parent;
                dto.Row.Owner = raw.Owner;
                dto.Row.PkgId = raw.PkgId;
            }
        }
        return dto;
    }

    // ================================================================================ DTO -> Profile

    private static Profile FromDocument(ProfileDocument doc)
    {
        var p = new Profile
        {
            Name = doc.Name, Host = doc.Host ?? "", Port = doc.Port ?? 23, Encoding = doc.Encoding ?? "utf-8",
            MapFile = doc.MapFile, Character = doc.Character,
        };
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
        ApplyCommon(p.Root, doc.Root, data, pendingRows, isRoot: true);
        FillFolder(p.Root, doc.Root, data, pendingRows);

        if (doc.Cmud is { } cd)
        {
            data.Package = cd.Package;
            data.Config = cd.Config ?? new();
            data.Views = cd.Views ?? new();
            foreach (var d in cd.Directions ?? new())
            {
                var def = new DirectionDefinition
                {
                    Character = d.Character, ReverseCharacter = d.Reverse, MapDirection = d.MapDirection, Commands = d.Commands,
                    Enabled = d.Enabled ?? true, Priority = d.Priority ?? 0, Comment = d.Comment, ParentId = d.ParentId,
                };
                data.Directions.Add(def);
                if (d.Row is { } r) pendingRows.Add(sy => def.PackageRow = Apply(sy.Direction(def), r));
            }
            foreach (var l in cd.Locations ?? new())
            {
                var loc = new LocationObject
                {
                    Name = l.Name, Color = l.Color, RoomId = l.RoomId, MapGuid = l.MapGuid, Enabled = l.Enabled ?? true,
                    Priority = l.Priority ?? 0, Comment = l.Comment, ParentId = l.ParentId,
                };
                data.Locations.Add(loc);
                if (l.Row is { } r) pendingRows.Add(sy => loc.PackageRow = Apply(sy.Location(loc), r));
            }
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

    private static void FillFolder(ClassFolder folder, FolderDto dto, CmudProfileData data, List<Action<Synthesizer>> pending)
    {
        foreach (var c in dto.Children ?? new())
        {
            SettingItem item = c switch
            {
                FolderDto f => new ClassFolder { Flags = f.Flags ?? ClassFlags.None },
                AliasDto a => Script(new Alias { IsRegex = a.IsRegex ?? false }, a),
                TriggerDto t => Script(new Trigger
                {
                    Pattern = t.Pattern, PatternType = t.PatternType ?? TriggerPatternType.ZMud, Flags = t.Flags,
                }, t),
                VariableDto v => new Variable
                {
                    Type = v.VariableType ?? VariableType.Auto, Value = v.Value ?? "", DefaultValue = v.DefaultValue,
                    UseDefault = v.UseDefault ?? false,
                },
                AlarmDto al => Script(new Alarm { TimeSpec = al.TimeSpec, Temporary = al.Temporary ?? false }, al),
                MacroDto m => Script(new Macro(), m),
                ButtonDto b => Script(new Button
                {
                    Caption = b.Caption ?? "", IsToggle = b.IsToggle ?? false, OffCaption = b.OffCaption, OffScript = b.OffScript,
                }, b),
                EventDto e => Script(new EventHandler(), e),
                PathDto ps => new PathSetting { Speedwalk = ps.Speedwalk },
                GaugeDto g => new Gauge
                {
                    Caption = g.Caption ?? "", ValueExpression = g.ValueExpression ?? "", MaxExpression = g.MaxExpression ?? "", Color = g.Color,
                },
                StatusDto st => new StatusBarItem { Expression = st.Expression ?? "" },
                _ => throw new SettingsImportException($"Unknown setting type in profile: {c.GetType().Name}"),
            };
            folder.Add(item);
            ApplyCommon(item, c, data, pending, isRoot: false);
            switch (item, c)
            {
                case (EventHandler e, EventDto ed):
                    if (ed.Parameters is not null) e.Parameters.AddRange(ed.Parameters);
                    break;
                case (Trigger t, TriggerDto td) when td.Conditions is not null:
                    for (var i = 0; i < td.Conditions.Count; i++)
                    {
                        var cd = td.Conditions[i];
                        var cond = new TriggerCondition
                        {
                            Pattern = cd.Pattern, PatternType = cd.PatternType ?? TriggerPatternType.ZMud,
                            ConditionType = cd.ConditionType ?? TriggerConditionType.Pattern, Param = cd.Param ?? 0,
                            Flags = cd.Flags, Language = cd.Language ?? ScriptLanguage.ZScript, Script = cd.Script ?? "",
                        };
                        t.Conditions.Add(cond);
                        if (cd.Cmud is { } cex)
                        {
                            var index = i;
                            var ex = data.For(t).ForCondition(index);
                            CopyExtras(cex, ex);
                            if (cex.Row is { } r) pending.Add(sy => ex.PackageRow = Apply(sy.Condition(t, index, cond, WithoutRow(ex)), r));
                        }
                    }
                    break;
                case (ClassFolder f, FolderDto fd):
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
        if (dto.Cmud is { } e)
        {
            var ex = data.For(item);
            CopyExtras(e, ex);
            if (e.Row is { } r) pending.Add(sy => ex.PackageRow = Apply(sy.Item(item, WithoutRow(ex)) ?? new CmudRow(), r));
        }
    }

    private static SettingExtras WithoutRow(SettingExtras ex)
    {
        var bare = ex.Clone();
        bare.PackageRow = null;
        bare.Conditions = null;
        return bare;
    }

    private static void CopyExtras(ExtrasDto d, SettingExtras e)
    {
        e.ArgList = d.ArgList; e.StateType = d.StateType; e.StateTypeName = d.StateTypeName; e.Param = d.Param;
        e.ObjectType = d.ObjectType; e.Guid = d.Guid; e.AutoAppend = d.AutoAppend; e.VariableType = d.VariableType;
        e.Json = d.Json; e.Sorted = d.Sorted; e.LineColor = d.LineColor; e.NotSaved = d.NotSaved; e.Verbatim = d.Verbatim;
        e.TriggerOnTrigger = d.TriggerOnTrigger; e.MacroOptions = d.MacroOptions; e.ClassOptions = d.ClassOptions;
        e.ButtonType = d.ButtonType;
        e.Properties = d.Properties is null ? null : new Dictionary<string, string>(d.Properties, StringComparer.OrdinalIgnoreCase);
    }

    // ================================================================================ row residuals

    /// <summary>Synthesizes the pkg row the writer would produce for a model object without an original row.</summary>
    private sealed class Synthesizer
    {
        private readonly Profile _profile;
        private readonly CmudRowBuilder _b = new(CmudExportOptions.Default, new ImportWarningList(), deterministic: true);

        public Synthesizer(Profile profile) => _profile = profile;

        private static RowContext Ctx => new(0, CmudInt.Null, CmudInt.Null, CmudInt.Null);

        public CmudRow? Item(SettingItem item, SettingExtras bare)
        {
            if (item is ClassFolder f)
            {
                if (f.IsRoot) return _b.BuildObject(f, bare, Ctx, _profile);
                if (bare.ObjectType is not null) return _b.BuildObject(f, bare, Ctx, null);
                return _b.BuildClass(f, bare, Ctx);
            }
            return _b.BuildLeaf(item, bare, Ctx, out _);
        }

        public CmudRow Condition(Trigger t, int index, TriggerCondition c, SettingExtras bare) => _b.BuildCondition(c, bare, Ctx, t.Priority);
        public CmudRow Direction(DirectionDefinition d) => _b.BuildDirection(StripRow(d), Ctx);
        public CmudRow Location(LocationObject l) => _b.BuildLocation(StripRow(l), Ctx);

        private static DirectionDefinition StripRow(DirectionDefinition d) { var c = d.Clone(); c.PackageRow = null; return c; }
        private static LocationObject StripRow(LocationObject l) { var c = l.Clone(); c.PackageRow = null; return c; }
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
    ];

    public static void Migrate(JsonObject doc, int fromVersion)
    {
        for (var v = Math.Max(0, fromVersion); v < NativeProfileSerializer.CurrentVersion; v++) Steps[v](doc);
        doc["formatVersion"] = NativeProfileSerializer.CurrentVersion;
    }
}
