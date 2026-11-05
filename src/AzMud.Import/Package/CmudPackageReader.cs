using System.Globalization;
using AzMud.Core.Model;
using AzMud.Import.Cmud;
using Microsoft.Data.Sqlite;

namespace AzMud.Import.Package;

/// <summary>
/// Reads a cMUD 3.x package (<c>.pkg</c>, SQLite 3) into a Core <see cref="Profile"/> plus <see cref="CmudProfileData"/>
/// for everything Core cannot hold. Implements the reading algorithm of docs/formats/cmud-package-pkg.md §5.
/// </summary>
public static class CmudPackageReader
{
    /// <summary>Reads a package file.</summary>
    /// <exception cref="UnsupportedLegacyPackageException">The file is an SQLite 2 package from cMUD 1.x/2.x.</exception>
    /// <exception cref="SettingsImportException">The file is not a cMUD package.</exception>
    public static PackageImportResult Read(string path, CmudImportOptions? options = null)
    {
        options ??= CmudImportOptions.Default;
        if (!File.Exists(path)) throw new SettingsImportException($"File not found: {path}", path);
        switch (SqliteFiles.Detect(path, out var header))
        {
            case SqliteFiles.Kind.Sqlite2: throw new UnsupportedLegacyPackageException(path, header);
            case SqliteFiles.Kind.NotSqlite:
                throw new SettingsImportException($"{Path.GetFileName(path)} is not a cMUD package (not an SQLite database).", path);
        }

        try
        {
            using var conn = SqliteFiles.OpenReadOnly(path);
            if (!SqliteFiles.TableExists(conn, "settings"))
                throw new SettingsImportException($"{Path.GetFileName(path)} is an SQLite database but has no 'settings' table; it is not a cMUD package.", path);
            var raw = ReadTables(conn);
            var fallbackName = Path.GetFileNameWithoutExtension(path);
            return new Builder(raw, options, fallbackName).Build(path);
        }
        catch (SqliteException ex)
        {
            throw new SettingsImportException($"{Path.GetFileName(path)}: SQLite error: {ex.Message}", path, ex);
        }
    }

    internal sealed record RawTables(List<CmudRow> Settings, List<CmudConfigEntry> Config, List<CmudViewRow> Views, CmudPackageInfo? Desc);

    internal static RawTables ReadTables(SqliteConnection conn)
    {
        var settings = SqliteFiles.ReadAll(conn, "settings", "id").Select(ToRow).ToList();
        var config = SqliteFiles.TableExists(conn, "config")
            ? SqliteFiles.ReadAll(conn, "config", "pid").Select(d => new CmudConfigEntry
            {
                Pid = Long(d, "pid"), PreferenceId = Int(d, "id"), Parent = Int(d, "parent"), ValInt = Int(d, "valint"),
                ValStr = Str(d, "valstr"),
            }).ToList()
            : new List<CmudConfigEntry>();
        var views = SqliteFiles.TableExists(conn, "views")
            ? SqliteFiles.ReadAll(conn, "views", "id").Select(d => new CmudViewRow
            {
                Id = Long(d, "id"), CurId = Int(d, "curid"), Root = Int(d, "root"), Hint = Str(d, "hint"),
                Caption = Str(d, "caption"), Filter = Str(d, "filter"), KindFilter = Str(d, "kindfilter"),
                FilterField = Int(d, "filterfield"), Flags = Int(d, "flags"), PkgView = Int(d, "pkgview"), Pkg = Int(d, "pkg"),
            }).ToList()
            : new List<CmudViewRow>();
        CmudPackageInfo? desc = null;
        if (SqliteFiles.TableExists(conn, "desc"))
        {
            var d = SqliteFiles.ReadAll(conn, "desc", "id").FirstOrDefault();
            if (d is not null) desc = ParseDesc(d);
        }
        return new RawTables(settings, config, views, desc);
    }

    private static CmudRow ToRow(Dictionary<string, object?> d) => new()
    {
        Id = Long(d, "id"), Kind = Int(d, "kind"), Subkind = Int(d, "subkind"), Valkind = Int(d, "valkind"),
        Parent = Int(d, "parent"), Owner = Int(d, "owner"), PkgId = Int(d, "pkgid"), Enabled = Int(d, "enabled"),
        Priority = Int(d, "priority"), Flag = Int(d, "flag"), Opt = Int(d, "opt"), State = Int(d, "state"),
        UserInt = Int(d, "userint"), Name = Str(d, "name"), IdName = Str(d, "idname"), Val = Str(d, "val"),
        UserVal = Str(d, "userval"), Comment = Str(d, "comment"), Options = Str(d, "options"),
    };

    internal static CmudPackageInfo ParseDesc(Dictionary<string, object?> d)
    {
        var rawDesc = Str(d, "desc");
        var info = new CmudPackageInfo
        {
            RowId = Long(d, "id"), PkgId = Int(d, "pkgid"), Flags = Int(d, "flags"), Name = Str(d, "name") ?? "",
            Version = Str(d, "version"), RawDesc = rawDesc,
        };
        var x = OptionsXml.Parse("<opt>" + rawDesc + "</opt>");
        info.Description = x.Get("desc");
        if (int.TryParse(x.Get("minvers"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var min)) info.MinVersion = min;
        if (int.TryParse(x.Get("maxvers"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var max)) info.MaxVersion = max;
        return info;
    }

    private static long Long(Dictionary<string, object?> d, string k) => CmudInt.FromDb(d.GetValueOrDefault(k)).Or(0);
    private static CmudInt Int(Dictionary<string, object?> d, string k) => CmudInt.FromDb(d.GetValueOrDefault(k));

    private static string? Str(Dictionary<string, object?> d, string k) => d.GetValueOrDefault(k) switch
    {
        null => null,
        string s => s,
        byte[] b => System.Text.Encoding.UTF8.GetString(b),
        var o => Convert.ToString(o, CultureInfo.InvariantCulture),
    };

    // ======================================================================================================

    private sealed class Builder
    {
        private readonly RawTables _raw;
        private readonly CmudImportOptions _opt;
        private readonly string _fallbackName;
        private readonly ImportWarningList _w = new();
        private readonly Profile _profile = new();
        private readonly CmudProfileData _data = new();
        private readonly Dictionary<long, CmudRow> _byId = new();
        private readonly Dictionary<long, List<CmudRow>> _children = new();
        private readonly Dictionary<long, List<CmudRow>> _conditions = new();
        private readonly List<CmudRow> _roots = new();

        public Builder(RawTables raw, CmudImportOptions opt, string fallbackName)
        {
            _raw = raw;
            _opt = opt;
            _fallbackName = fallbackName;
        }

        private static string Loc(CmudRow r) => $"settings.id={r.Id}";

        public PackageImportResult Build(string path)
        {
            foreach (var r in _raw.Settings) _byId[r.Id] = r;
            ClassifyRows();

            _data.Package = _raw.Desc;
            _data.Config = _raw.Config;
            _data.Views = _raw.Views;

            CmudRow? primary = null;
            if (_opt.FlattenPrimaryWindow)
                primary = _roots.Where(r => r.KindCode == CmudKind.Object && ObjectTypeOf(r) == ClassObjectType.Window)
                    .OrderBy(r => r.Id).FirstOrDefault();

            _profile.Name = primary?.Name is { Length: > 0 } pn ? pn
                : _raw.Desc?.Name is { Length: > 0 } dn ? dn : _fallbackName;

            foreach (var root in _roots)
            {
                if (root == primary) BuildPrimary(root);
                else BuildRow(root, _profile.Root);
            }

            ApplyProfileSettings(primary);

            var counts = _raw.Settings.GroupBy(r => (int)r.Kind.Or(-1)).ToDictionary(g => g.Key, g => g.Count());
            return new PackageImportResult(path, _profile, _data, _w, counts);
        }

        private void ClassifyRows()
        {
            foreach (var r in _raw.Settings)
            {
                if (TryGetConditionOwner(r, out var ownerId))
                {
                    (_conditions.TryGetValue(ownerId, out var l) ? l : _conditions[ownerId] = new()).Add(r);
                    continue;
                }
                var p = r.Parent.Value;
                if (p is null || p == CmudRow.NoParent || !_byId.ContainsKey(p.Value) || p == r.Id)
                {
                    if (r.KindCode != CmudKind.Object)
                        _w.Warn(ImportWarningCodes.OrphanRow, $"parent {r.Parent} does not exist; placed at the top level.", Loc(r));
                    _roots.Add(r);
                    continue;
                }
                (_children.TryGetValue(p.Value, out var list) ? list : _children[p.Value] = new()).Add(r);
            }
            foreach (var l in _children.Values) l.Sort(SiblingOrder);
            foreach (var l in _conditions.Values) l.Sort((a, b) => a.Id.CompareTo(b.Id));
            _roots.Sort((a, b) => a.Id.CompareTo(b.Id));
        }

        private static int SiblingOrder(CmudRow a, CmudRow b)
        {
            var c = a.Priority.Or(0).CompareTo(b.Priority.Or(0));
            return c != 0 ? c : a.Id.CompareTo(b.Id);
        }

        // Multi-state trigger sub-states. cMUD 3.34 (the user's 2021 package, 13 states) stores a state as a kind-5 row whose
        // parent is the trigger (the first state) and whose owner is the trigger's class. A row whose owner (differing from
        // its parent) is a trigger, the layout azMUD guessed before any sample existed, is still read as a state.
        private bool TryGetConditionOwner(CmudRow r, out long ownerId)
        {
            ownerId = 0;
            if (r.KindCode != CmudKind.Trigger) return false;
            if (r.Owner.Value is { } o && o != r.Parent.Value && o != r.Id && _byId.TryGetValue(o, out var ow) && ow.KindCode == CmudKind.Trigger)
            {
                ownerId = o;
                return true;
            }
            if (r.Parent.Value is { } p && p != r.Id && _byId.TryGetValue(p, out var pr) && pr.KindCode == CmudKind.Trigger)
            {
                ownerId = p;
                return true;
            }
            return false;
        }


        private void BuildPrimary(CmudRow row)
        {
            var root = _profile.Root;
            root.Enabled = row.Enabled.Or(-1) != 0;
            root.Priority = (int)row.Priority.Or(0);
            root.Comment = NullIfEmpty(row.Comment);
            root.ObjectType = ClassObjectType.Window;
            root.Guid = NullIfEmpty(row.UserVal);
            root.OnEnableScript = Script(row.Val);
            root.ScriptLanguage = Language(row);
            _data.For(root).PackageRow = row.Clone();
            CheckOptions(row);
            BuildChildren(row, root);
        }

        private void BuildChildren(CmudRow row, ClassFolder folder)
        {
            if (!_children.TryGetValue(row.Id, out var kids)) return;
            foreach (var k in kids) BuildRow(k, folder);
        }

        private void BuildRow(CmudRow row, ClassFolder target)
        {
            switch (row.KindCode)
            {
                case CmudKind.Object:
                {
                    var f = target.Add(new ClassFolder
                    {
                        Name = row.Name ?? "", ObjectType = ObjectTypeOf(row), Guid = NullIfEmpty(row.UserVal),
                        OnEnableScript = Script(row.Val),
                    });
                    Common(f, row);
                    f.ScriptLanguage = Language(row);
                    _data.For(f).PackageRow = row.Clone();
                    if (target != _profile.Root)
                        _w.Info(ImportWarningCodes.OrphanRow, "module/window object nested below the top level.", Loc(row));
                    CheckOptions(row);
                    BuildChildren(row, f);
                    return;
                }
                case CmudKind.Class:
                {
                    var f = target.Add(new ClassFolder
                    {
                        Name = row.Name ?? "", Flags = (ClassFlags)(row.Opt.Or(0) & CmudCodec.ClassOptMask), OnEnableScript = Script(row.Val),
                    });
                    Common(f, row);
                    f.ScriptLanguage = Language(row);
                    _data.For(f).PackageRow = row.Clone();
                    if ((row.Opt.Or(0) & ~1L) != 0)
                        _w.Info(ImportWarningCodes.UnverifiedBits, $"class opt={row.Opt}: only bit 0 (enable on connect) is inferred.", Loc(row));
                    if (f.OnEnableScript.Length > 0)
                        _w.Info(ImportWarningCodes.UnverifiedBits, "class val read as its OnEnable script (UNVERIFIED).", Loc(row));
                    BuildChildren(row, f);
                    return;
                }
            }

            // Leaf settings: children (other than trigger states) are not expected; re-home them in the same folder.
            BuildLeaf(row, target);
            if (_children.TryGetValue(row.Id, out var kids))
                foreach (var k in kids)
                {
                    _w.Warn(ImportWarningCodes.OrphanRow, $"parent {row.Id} is a {row.KindCode}, not a class; placed in its folder.", Loc(k));
                    BuildRow(k, target);
                }
        }

        private void Common(SettingItem item, CmudRow row)
        {
            item.Enabled = row.Enabled.Or(-1) != 0;
            item.Priority = (int)row.Priority.Or(0);
            item.Comment = NullIfEmpty(row.Comment);
        }

        private void Scripted(ScriptedSetting s, CmudRow row)
        {
            Common(s, row);
            s.Script = Script(row.Val);
            s.Language = Language(row);
        }

        private string Script(string? val) => _opt.NormalizeLineEndings ? LineEndings.ToLf(val) : val ?? "";

        private ScriptLanguage Language(CmudRow row)
        {
            var vk = row.Valkind.Or(0);
            var lang = CmudCodec.LanguageFromValkind(vk);
            if (lang is null)
                _w.Warn(ImportWarningCodes.UnknownLanguage, $"valkind={vk} is not a known script language; treated as zScript.", Loc(row));
            else if (lang == ScriptLanguage.Lua)
                _w.Info(ImportWarningCodes.UnknownLanguage, "valkind=1 interpreted as Lua (UNVERIFIED).", Loc(row));
            return lang ?? ScriptLanguage.ZScript;
        }

        private OptionsXml CheckOptions(CmudRow row)
        {
            var o = OptionsXml.Parse(row.Options);
            if (o.IsInvalid)
                _w.Warn(ImportWarningCodes.InvalidOptionsXml, "options column is not valid XML; kept verbatim.", Loc(row));
            return o;
        }

        private T Leaf<T>(ClassFolder target, T item, CmudRow row) where T : SettingItem
        {
            target.Add(item);
            if (item is ScriptedSetting s) Scripted(s, row);
            else Common(item, row);
            _data.For(item).PackageRow = row.Clone();
            return item;
        }

        private void BuildLeaf(CmudRow row, ClassFolder target)
        {
            var opts = CheckOptions(row);
            switch (row.KindCode)
            {
                case CmudKind.Alias:
                {
                    var a = Leaf(target, new Alias { Name = row.Name ?? "" }, row);
                    a.Parameters.AddRange(CmudCodec.ParseArgList(opts.Get("arglist")));
                    if (row.Opt.Or(0) != 0)
                        _w.Info(ImportWarningCodes.UnverifiedBits, $"alias opt={row.Opt} (auto-append bit unverified); kept raw.", Loc(row));
                    break;
                }
                case CmudKind.Variable:
                {
                    var sub = row.Subkind.Or(0);
                    if (!Enum.IsDefined(typeof(CmudVariableType), (int)sub))
                        _w.Warn(ImportWarningCodes.UnknownSubkind, $"variable type {sub} is unknown; imported as Auto.", Loc(row));
                    // cMUD 3.34 (the user's 2021 package): userval = the JSON form of record/list variables, <defval> = the
                    // default value, opt bit 0 = Use Default. Older guess (no sample had one): userval = the default value.
                    var jsonInUserVal = CmudCodec.LooksLikeJson(row.UserVal);
                    var v = Leaf(target, new Variable
                    {
                        Name = row.Name ?? "", Value = row.Val ?? "", Type = CmudCodec.ToCoreVariableType((CmudVariableType)sub),
                        DefaultValue = opts.Get("defval") ?? (jsonInUserVal ? null : NullIfEmpty(row.UserVal)),
                        UseDefault = (row.Opt.Or(0) & CmudCodec.VariableOptUseDefault) != 0,
                    }, row);
                    v.Parameters.AddRange(CmudCodec.ParseArgList(opts.Get("arglist")));
                    if ((opts.Get("json") ?? (jsonInUserVal ? row.UserVal : null)) is { } json) v.SetExtension(CmudExtensions.Json, json);
                    break;
                }
                case CmudKind.Path:
                    Leaf(target, new PathSetting { Name = row.Name ?? "", Speedwalk = row.Val ?? "" }, row);
                    break;
                case CmudKind.Trigger:
                    BuildTrigger(row, target, opts);
                    break;
                case CmudKind.Macro:
                {
                    var name = row.Name;
                    if (string.IsNullOrEmpty(name)) name = KeyNames.FromShortcut(row.Subkind.Or(0)) ?? "";
                    Leaf(target, new Macro { Key = name, Options = (MacroOptions)(row.Opt.Or(0) & CmudCodec.MacroOptMask) }, row);
                    if (KeyNames.ToShortcut(name) is { } sc && sc != row.Subkind.Or(sc))
                        _w.Info(ImportWarningCodes.UnknownSubkind, $"macro key code {row.Subkind} does not match key name '{name}'; the name is used.", Loc(row));
                    break;
                }
                case CmudKind.Button:
                    BuildButton(row, target, opts);
                    break;
                case CmudKind.Direction:
                {
                    var rev = row.Opt.Or(0) is > 0 and < 0x110000 and var rc ? char.ConvertFromUtf32((int)rc) : null;
                    if (rev is null && row.UserInt.Or(0) is > 0 and < 0x110000 and var uc) rev = char.ConvertFromUtf32((int)uc);
                    var sub = row.Subkind.Or((long)MapDirection.None);
                    if (!Enum.IsDefined(typeof(MapDirection), (int)sub))
                        _w.Warn(ImportWarningCodes.UnknownSubkind, $"map direction code {sub} is unknown.", Loc(row));
                    var d = Leaf(target, new DirectionSetting
                    {
                        Character = row.Name ?? "", ReverseCharacter = rev, MapDirection = CmudCodec.ToCoreDirection((MapDirection)sub),
                    }, row);
                    d.Commands.AddRange(StringList.Parse(row.Val));
                    break;
                }
                case CmudKind.Status:
                    Leaf(target, new StatusBarItem { Name = row.Name ?? "", Expression = row.Val ?? "" }, row);
                    _w.Info(ImportWarningCodes.UnverifiedBits, "status-bar item encoding is unverified (no sample).", Loc(row));
                    break;
                case CmudKind.Event:
                {
                    var e = Leaf(target, new EventSetting { EventName = row.Name ?? "", Name = DeriveId(row.Name, row.IdName) }, row);
                    e.Parameters.AddRange(CmudCodec.ParseArgList(opts.Get("arglist")));
                    break;
                }
                case CmudKind.Location:
                    Leaf(target, new LocationSetting
                    {
                        Name = row.Name ?? "", Color = CmudCodec.FromTColor(row.Subkind.Or(0xFF0000)), MapGuid = NullIfEmpty(row.UserVal),
                        RoomId = int.TryParse(row.Val, NumberStyles.Integer, CultureInfo.InvariantCulture, out var room) ? room : null,
                    }, row);
                    break;
                case CmudKind.Function:
                {
                    var f = Leaf(target, new FunctionSetting { Name = row.Name ?? "" }, row);
                    f.Parameters.AddRange(CmudCodec.ParseArgList(opts.Get("arglist")));
                    _w.Info(ImportWarningCodes.UnverifiedBits, "function encoding (kind 13) is unverified (no sample); raw row kept.", Loc(row));
                    break;
                }
                case CmudKind.Menu:
                    Leaf(target, new MenuItem
                    {
                        Name = DeriveId(row.Name, row.IdName), Caption = row.Name ?? "", SubMenuClass = NullIfEmpty(opts.Get("submenu")),
                    }, row);
                    _w.Info(ImportWarningCodes.UnverifiedBits, "menu item options (kind 9) are unverified (one sample); raw row kept.", Loc(row));
                    break;
                case CmudKind.TabWord:
                    Leaf(target, new TabWord { Name = row.Name ?? "", Value = NullIfEmpty(row.Val) }, row);
                    _w.Info(ImportWarningCodes.UnverifiedBits, "tab word encoding (kind 10) is unverified (no sample); raw row kept.", Loc(row));
                    break;
                default:
                    _data.Unsupported.Add(new PreservedSetting { Kind = row.KindCode, Row = row.Clone(), ParentId = target.IsRoot ? null : target.Id });
                    _w.Warn(ImportWarningCodes.UnknownKind, $"unknown setting kind {row.Kind}; preserved verbatim.", Loc(row));
                    break;
            }
        }

        private void BuildTrigger(CmudRow row, ClassFolder target, OptionsXml opts)
        {
            var st = (CmudTriggerStateType)row.Subkind.Or(0);
            if (!Enum.IsDefined(st))
                _w.Warn(ImportWarningCodes.UnknownSubkind, $"trigger type {row.Subkind} is unknown (Telnet/GSL/MCP/GMCP?); kept raw.", Loc(row));
            var opt = row.Opt.Or(0);
            if ((opt & ~(long)CmudCodec.TriggerOptSeenMask) != 0 || (opt & (4 | 16)) != 0)
                _w.Info(ImportWarningCodes.UnverifiedBits,
                    $"trigger opt={opt} has bits whose meaning is unverified ({opt & ~(long)(1 | 2 | 8 | 32 | 64 | 128)}); kept raw.", Loc(row));
            var id = DeriveId(row.Name, row.IdName);
            _conditions.TryGetValue(row.Id, out var states);

            if (st == CmudTriggerStateType.Alarm)
            {
                var spec = row.Name ?? "";
                Leaf(target, new Alarm { Name = id, TimeSpec = spec, Temporary = spec.TrimStart().StartsWith('+') }, row);
                if (states is not null)
                    foreach (var s in states)
                    {
                        _data.Unsupported.Add(new PreservedSetting { Kind = CmudKind.Trigger, Row = s.Clone(), ParentId = target.IsRoot ? null : target.Id });
                        _w.Warn(ImportWarningCodes.NotRepresentable, "additional state of an alarm cannot be represented; preserved verbatim.", Loc(s));
                    }
                return;
            }

            var t = Leaf(target, new Trigger
            {
                Name = id, Pattern = row.Name ?? "", TriggerType = CmudCodec.ToCoreTriggerType(st, out _), Param = (int)row.UserInt.Or(0),
                LineColor = NullIfEmpty(opts.Get("TrigColor")),
            }, row);
            (t.Flags, t.PatternType) = DecodeTriggerOpt(opt, st);
            var ex = _data.For(t);

            if (states is null) return;
            for (var i = 0; i < states.Count; i++)
            {
                var s = states[i];
                var sst = (CmudTriggerStateType)s.Subkind.Or(0);
                var so = OptionsXml.Parse(s.Options);
                var cond = new TriggerCondition
                {
                    Name = DeriveId(s.Name, s.IdName),
                    Pattern = s.Name ?? "",
                    ConditionType = CmudCodec.ToCoreTriggerType(sst, out _),
                    Param = (int)s.UserInt.Or(0),
                    Script = Script(s.Val),
                    Language = Language(s),
                    LineColor = NullIfEmpty(so.Get("TrigColor")),
                };
                (cond.Flags, cond.PatternType) = DecodeTriggerOpt(s.Opt.Or(0), sst);
                t.Conditions.Add(cond);
                ex.ForCondition(i).PackageRow = s.Clone();
                if (_children.ContainsKey(s.Id))
                    _w.Warn(ImportWarningCodes.OrphanRow, "rows parented to a trigger state are ignored.", Loc(s));
            }
        }

        private void BuildButton(CmudRow row, ClassFolder target, OptionsXml opts)
        {
            var bt = (ButtonType)row.Subkind.Or(0);
            if (!Enum.IsDefined(bt)) bt = ButtonType.Push;
            _w.Info(ImportWarningCodes.UnverifiedBits, "button encoding is unverified (no sample); raw row kept.", Loc(row));
            var id = DeriveId(row.Name, row.IdName);
            if (bt == ButtonType.Gauge)
            {
                var g = Leaf(target, new Gauge
                {
                    Name = id, Caption = row.Name ?? "", ValueExpression = row.Val ?? "",
                    MaxExpression = opts.Get("gaugemax") ?? "", Color = opts.Get("color"), LowExpression = opts.Get("gaugelow"),
                }, row);
                CmudExtensions.ReadButtonOptions(g, opts, CmudExtensions.GaugeOptionTags);
                return;
            }
            var b = Leaf(target, new Button
            {
                Name = id, Caption = row.Name ?? "", Type = bt, OffCaption = opts.Get("offcaption"),
                OffScript = opts.Get("offcommand") is { } oc ? Script(oc) : null,
                Variable = opts.Get("variable"), ToolTip = opts.Get("hint"),
            }, row);
            CmudExtensions.ReadButtonOptions(b, opts, CmudExtensions.ButtonOptionTags);
        }

        private void ApplyProfileSettings(CmudRow? primary)
        {
            if (primary is not null)
            {
                var o = OptionsXml.Parse(primary.Options);
                var host = o.Get("host");
                if (!string.IsNullOrWhiteSpace(host) && host.Trim() != "*") _profile.Host = host.Trim();
                if (int.TryParse(o.Get("port"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) && port > 0)
                    _profile.Port = port;
            }
            if (_data.FindConfig(ConfigIds.Character)?.ValStr is { Length: > 0 } ch) _profile.Character = ch;
            if (_data.FindConfig(ConfigIds.Icon)?.ValStr is { Length: > 0 } icon) _profile.SessionIcon = icon;
            if (_data.FindConfig(ConfigIds.MapFile)?.ValStr is { Length: > 0 } mf) _profile.MapFile = mf;
            else
            {
                var map = _raw.Settings.FirstOrDefault(r => r.KindCode == CmudKind.Object && OptionsXml.Parse(r.Options).Has("mapdb"));
                if (map is not null) _profile.MapFile = OptionsXml.Parse(map.Options).Get("mapdb");
            }
            ConfigIds.ReadColorCodes(_data, _profile.ColorCodes);
        }
    }

    /// <summary>What a kind-0 row is: <c>&lt;mapdb&gt;</c> → map object, <c>opt &amp; 256</c> → module, otherwise a window (INFERRED).</summary>
    internal static ClassObjectType ObjectTypeOf(CmudRow r)
    {
        var o = OptionsXml.Parse(r.Options);
        if (o.Has("mapdb")) return ClassObjectType.Map;
        return (r.Opt.Or(0) & CmudCodec.ObjectOptModule) != 0 ? ClassObjectType.Module : ClassObjectType.Window;
    }

    /// <summary>The trigger ID stored in <c>idname</c>, or "" when <c>idname</c> is just a (possibly truncated) copy of the pattern.</summary>
    internal static string DeriveId(string? name, string? idName)
    {
        if (string.IsNullOrEmpty(idName)) return "";
        name ??= "";
        if (idName == name) return "";
        if (name.Length > CmudCodec.IdNameMaxLength && idName == name[..CmudCodec.IdNameMaxLength]) return "";
        return idName;
    }

    internal static (TriggerFlags, TriggerPatternType) DecodeTriggerOpt(long opt, CmudTriggerStateType st)
    {
        var f = TriggerFlags.None;
        if ((opt & CmudCodec.TriggerOptNewline) != 0) f |= TriggerFlags.OnLine;
        if ((opt & CmudCodec.TriggerOptPrompt) != 0) f |= TriggerFlags.OnPrompt;
        if ((opt & CmudCodec.TriggerOptAnsi) != 0) f |= TriggerFlags.MatchColor;
        if (st == CmudTriggerStateType.CommandInput) f |= TriggerFlags.OnInput;
        var pt = (opt & CmudCodec.TriggerOptRegex) != 0 || st == CmudTriggerStateType.Regex ? TriggerPatternType.Regex : TriggerPatternType.ZMud;
        return (f, pt);
    }

    internal static string? NullIfEmpty(string? s) => string.IsNullOrEmpty(s) ? null : s;
}

/// <summary>Known <c>config</c> preference numbers (docs/formats/cmud-package-pkg.md §2.3; meanings INFERRED).</summary>
public static class ConfigIds
{
    /// <summary>
    /// Row present in every file (<c>pid=1, id=0, parent=NULL, valint=3</c>); probably a format version.
    /// (docs §2.3 describes it as <c>id=1</c>; the samples show <c>pid=1, id=0</c>.)
    /// </summary>
    public const int FormatVersion = 0;
    /// <summary>Session icon name.</summary>
    public const int Icon = 51;
    /// <summary>Map database file name.</summary>
    public const int MapFile = 294;
    /// <summary>Main window font/colour spec (<c>fore:clSilver,back:clBlack,size:17,font:Courier</c>).</summary>
    public const int FontSpec = 350;
    /// <summary>Child window font/colour spec.</summary>
    public const int WindowFontSpec = 376;
    /// <summary>Character name.</summary>
    public const int Character = 397;
    /// <summary>First of the 15 MUD colour-code letters (141..155).</summary>
    public const int ColorCodeFirst = 141;
    /// <summary>Colour-code prefix (e.g. <c>@F</c> for Aardwolf).</summary>
    public const int ColorCodePrefix = 164;
    /// <summary>Enable colour-code translation.</summary>
    public const int ColorCodeEnabled = 168;

    /// <summary>Reads the colour-code preferences (141..155, 164, 168) of the session into <paramref name="options"/>.</summary>
    internal static void ReadColorCodes(CmudProfileData data, ColorCodeOptions options)
    {
        var codes = new List<string?>();
        var any = false;
        for (var i = 0; i < 15; i++)
        {
            var v = data.FindConfig(ColorCodeFirst + i)?.ValStr;
            any |= v is not null;
            codes.Add(string.IsNullOrEmpty(v) ? null : v);
        }
        if (any) options.Codes = codes;
        if (data.FindConfig(ColorCodePrefix)?.ValStr is { Length: > 0 } prefix) options.Prefix = prefix;
        if (data.FindConfig(ColorCodeEnabled) is { } enabled) options.Enabled = enabled.ValInt.Or(0) != 0;
    }
}
