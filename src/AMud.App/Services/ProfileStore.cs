using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using AMud.Core.Model;

namespace AMud.App.Services;

/// <summary>Persistence for session profiles. The JSON implementation is a placeholder until the real format is decided.</summary>
public interface IProfileStore
{
    IReadOnlyList<Profile> LoadAll();

    void Save(Profile profile);

    void Delete(Profile profile);
}

/// <summary>Stores each profile as <c>profiles/&lt;id&gt;.json</c> under <see cref="AppPaths.DataDirectory"/>.</summary>
public sealed class JsonProfileStore(string directory) : IProfileStore
{
    private readonly ConditionalWeakTable<Profile, string> _ids = new();

    public JsonProfileStore() : this(AppPaths.ProfilesDirectory) { }

    public IReadOnlyList<Profile> LoadAll()
    {
        var result = new List<Profile>();
        if (!Directory.Exists(directory)) return result;
        foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
        {
            try
            {
                var dto = JsonSerializer.Deserialize<ProfileJson.ProfileDto>(File.ReadAllText(file), ProfileJson.Options);
                if (dto is null) continue;
                var profile = ProfileJson.ToModel(dto);
                _ids.AddOrUpdate(profile, Path.GetFileNameWithoutExtension(file));
                result.Add(profile);
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.WriteLine($"aMUD: skipping unreadable profile {file}: {ex.Message}");
            }
        }
        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }

    public void Save(Profile profile)
    {
        var id = _ids.GetValue(profile, _ => Guid.NewGuid().ToString("N"));
        var json = JsonSerializer.Serialize(ProfileJson.FromModel(profile), ProfileJson.Options);
        AppPaths.WriteAllTextAtomic(Path.Combine(directory, id + ".json"), json);
    }

    public void Delete(Profile profile)
    {
        if (!_ids.TryGetValue(profile, out var id)) return;
        var path = Path.Combine(directory, id + ".json");
        if (File.Exists(path)) File.Delete(path);
        _ids.Remove(profile);
    }
}

/// <summary>JSON DTOs for <see cref="Profile"/>; the Core model has get-only collections and internal parent links.</summary>
internal static class ProfileJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public sealed class ProfileDto
    {
        public int Version { get; set; } = 1;
        public string Name { get; set; } = "";
        public string Host { get; set; } = "";
        public int Port { get; set; }
        public string Encoding { get; set; } = "utf-8";
        public string? MapFile { get; set; }
        public string? Character { get; set; }
        public ScriptSyntaxOptions? Syntax { get; set; }
        public Dictionary<string, string>? Options { get; set; }
        public List<SettingDto> Settings { get; set; } = [];
    }

    public sealed class SettingDto
    {
        public SettingKind Kind { get; set; }
        public string? Id { get; set; }
        public string Name { get; set; } = "";
        public bool Enabled { get; set; } = true;
        public int Priority { get; set; }
        public string? Comment { get; set; }
        public string? Script { get; set; }
        public ScriptLanguage? Language { get; set; }
        public ClassFlags? ClassFlags { get; set; }
        public List<SettingDto>? Children { get; set; }
        public bool? IsRegex { get; set; }
        public string? Pattern { get; set; }
        public TriggerPatternType? PatternType { get; set; }
        public TriggerFlags? TriggerFlags { get; set; }
        public List<TriggerCondition>? Conditions { get; set; }
        public string? Value { get; set; }
        public VariableType? VariableType { get; set; }
        public string? DefaultValue { get; set; }
        public bool? UseDefault { get; set; }
        public string? TimeSpec { get; set; }
        public bool? Temporary { get; set; }
        public string? Caption { get; set; }
        public string? OffCaption { get; set; }
        public string? OffScript { get; set; }
        public bool? IsToggle { get; set; }
        public List<string>? Parameters { get; set; }
        public string? Speedwalk { get; set; }
        public string? ValueExpression { get; set; }
        public string? MaxExpression { get; set; }
        public string? Color { get; set; }
        public string? Expression { get; set; }
    }

    public static ProfileDto FromModel(Profile p) => new()
    {
        Name = p.Name,
        Host = p.Host,
        Port = p.Port,
        Encoding = p.Encoding,
        MapFile = p.MapFile,
        Character = p.Character,
        Syntax = p.Syntax,
        Options = p.Options.Count > 0 ? new Dictionary<string, string>(p.Options) : null,
        Settings = p.Root.Children.Select(FromModel).ToList(),
    };

    public static Profile ToModel(ProfileDto d)
    {
        var p = new Profile
        {
            Name = d.Name,
            Host = d.Host,
            Port = d.Port,
            Encoding = d.Encoding,
            MapFile = d.MapFile,
            Character = d.Character,
            Syntax = d.Syntax ?? new ScriptSyntaxOptions(),
        };
        if (d.Options is not null)
            foreach (var (k, v) in d.Options) p.Options[k] = v;
        foreach (var s in d.Settings)
            if (ToModel(s) is { } item) p.Root.Add(item);
        return p;
    }

    private static SettingDto FromModel(SettingItem item)
    {
        var d = new SettingDto
        {
            Kind = item.Kind,
            Id = item.Id,
            Name = item.Name,
            Enabled = item.Enabled,
            Priority = item.Priority,
            Comment = item.Comment,
        };
        if (item is ScriptedSetting s)
        {
            d.Script = s.Script;
            d.Language = s.Language;
        }
        switch (item)
        {
            case ClassFolder c:
                d.ClassFlags = c.Flags;
                d.Children = c.Children.Select(FromModel).ToList();
                break;
            case Alias a:
                d.IsRegex = a.IsRegex;
                break;
            case Trigger t:
                d.Pattern = t.Pattern;
                d.PatternType = t.PatternType;
                d.TriggerFlags = t.Flags;
                d.Conditions = t.Conditions.Count > 0 ? t.Conditions.ToList() : null;
                break;
            case Variable v:
                d.Value = v.Value;
                d.VariableType = v.Type;
                d.DefaultValue = v.DefaultValue;
                d.UseDefault = v.UseDefault;
                break;
            case Alarm al:
                d.TimeSpec = al.TimeSpec;
                d.Temporary = al.Temporary;
                break;
            case Button b:
                d.Caption = b.Caption;
                d.OffCaption = b.OffCaption;
                d.OffScript = b.OffScript;
                d.IsToggle = b.IsToggle;
                break;
            case EventSetting e:
                d.Parameters = e.Parameters.Count > 0 ? e.Parameters.ToList() : null;
                break;
            case PathSetting ps:
                d.Speedwalk = ps.Speedwalk;
                break;
            case Gauge g:
                d.Caption = g.Caption;
                d.ValueExpression = g.ValueExpression;
                d.MaxExpression = g.MaxExpression;
                d.Color = g.Color;
                break;
            case StatusBarItem sb:
                d.Expression = sb.Expression;
                break;
        }
        return d;
    }

    private static SettingItem? ToModel(SettingDto d)
    {
        SettingItem? item = d.Kind switch
        {
            SettingKind.Class => new ClassFolder { Flags = d.ClassFlags ?? ClassFlags.None },
            SettingKind.Alias => new Alias { IsRegex = d.IsRegex ?? false },
            SettingKind.Trigger => new Trigger
            {
                Pattern = d.Pattern ?? "",
                PatternType = d.PatternType ?? TriggerPatternType.ZMud,
                Flags = d.TriggerFlags ?? TriggerFlags.Default,
            },
            SettingKind.Variable => new Variable
            {
                Value = d.Value ?? "",
                Type = d.VariableType ?? VariableType.Auto,
                DefaultValue = d.DefaultValue,
                UseDefault = d.UseDefault ?? false,
            },
            SettingKind.Alarm => new Alarm { TimeSpec = d.TimeSpec ?? "", Temporary = d.Temporary ?? false },
            SettingKind.Macro => new Macro(),
            SettingKind.Button => new Button
            {
                Caption = d.Caption ?? "",
                OffCaption = d.OffCaption,
                OffScript = d.OffScript,
                IsToggle = d.IsToggle ?? false,
            },
            SettingKind.Event => new EventSetting(),
            SettingKind.Path => new PathSetting { Speedwalk = d.Speedwalk ?? "" },
            SettingKind.Gauge => new Gauge
            {
                Caption = d.Caption ?? "",
                ValueExpression = d.ValueExpression ?? "",
                MaxExpression = d.MaxExpression ?? "",
                Color = d.Color,
            },
            SettingKind.StatusBar => new StatusBarItem { Expression = d.Expression ?? "" },
            _ => null,
        };
        if (item is null) return null;

        if (d.Id is not null) item.Id = d.Id;
        item.Name = d.Name;
        item.Enabled = d.Enabled;
        item.Priority = d.Priority;
        item.Comment = d.Comment;
        if (item is ScriptedSetting s)
        {
            s.Script = d.Script ?? "";
            s.Language = d.Language ?? ScriptLanguage.ZScript;
        }
        switch (item)
        {
            case ClassFolder c when d.Children is not null:
                foreach (var child in d.Children)
                    if (ToModel(child) is { } ci) c.Add(ci);
                break;
            case Trigger t when d.Conditions is not null:
                t.Conditions.AddRange(d.Conditions);
                break;
            case EventSetting e when d.Parameters is not null:
                e.Parameters.AddRange(d.Parameters);
                break;
        }
        return item;
    }
}
