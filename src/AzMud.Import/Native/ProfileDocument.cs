using System.Text.Json;
using System.Text.Json.Serialization;
using AzMud.Core.Mapping;
using AzMud.Core.Model;
using AzMud.Import.Cmud;

namespace AzMud.Import.Native;

// Data-transfer objects for the native profile format. They mirror the Core model but use nullable members so that
// defaults are omitted (keeping files short and diffs small), and multi-line scripts are written as arrays of lines.

internal sealed class ProfileDocument
{
    [JsonPropertyOrder(-100)] public string Format { get; set; } = NativeProfileSerializer.FormatName;
    [JsonPropertyOrder(-99)] public int FormatVersion { get; set; } = NativeProfileSerializer.CurrentVersion;
    [JsonPropertyOrder(-98)] public string Name { get; set; } = "";
    public string? Host { get; set; }
    public int? Port { get; set; }
    public bool? UseTls { get; set; }
    public bool? AllowInvalidCertificates { get; set; }
    public string? Encoding { get; set; }
    public string? MapFile { get; set; }
    public string? Character { get; set; }
    /// <summary>Written only when <see cref="SavePassword"/> is set (TODO: macOS Keychain / platform credential store).</summary>
    public string? Password { get; set; }
    public bool? SavePassword { get; set; }
    public string? SessionIcon { get; set; }
    public ColorCodesDto? ColorCodes { get; set; }
    public SyntaxDto? Syntax { get; set; }
    public SortedDictionary<string, string>? Options { get; set; }
    [JsonPropertyOrder(100)] public FolderDto Root { get; set; } = new();
    [JsonPropertyOrder(101)] public CmudDocument? Cmud { get; set; }
}

internal sealed class ColorCodesDto
{
    public bool? Enabled { get; set; }
    public string? Prefix { get; set; }
    public List<string?>? Codes { get; set; }
}

internal sealed class SyntaxDto
{
    public string? CommandChar { get; set; }
    public string? SeparatorChar { get; set; }
    public string? VariableChar { get; set; }
    public string? SpeedwalkChar { get; set; }
    public string? VerbatimChar { get; set; }
    public string? QuoteChar { get; set; }
    public string? EscapeChar { get; set; }
    public string? ParamChar { get; set; }
    public string? FunctionChar { get; set; }
    public string? DirectChar { get; set; }
    public bool? SpeedwalkEnabled { get; set; }
    public bool? ExpandVariables { get; set; }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(FolderDto), "class")]
[JsonDerivedType(typeof(AliasDto), "alias")]
[JsonDerivedType(typeof(TriggerDto), "trigger")]
[JsonDerivedType(typeof(VariableDto), "variable")]
[JsonDerivedType(typeof(AlarmDto), "alarm")]
[JsonDerivedType(typeof(MacroDto), "macro")]
[JsonDerivedType(typeof(ButtonDto), "button")]
[JsonDerivedType(typeof(EventDto), "event")]
[JsonDerivedType(typeof(PathDto), "path")]
[JsonDerivedType(typeof(GaugeDto), "gauge")]
[JsonDerivedType(typeof(StatusDto), "status")]
[JsonDerivedType(typeof(FunctionDto), "function")]
[JsonDerivedType(typeof(MenuDto), "menu")]
[JsonDerivedType(typeof(TabWordDto), "tab")]
[JsonDerivedType(typeof(DirectionDto), "direction")]
[JsonDerivedType(typeof(LocationDto), "location")]
internal abstract class SettingDto
{
    [JsonPropertyOrder(-10)] public string Name { get; set; } = "";
    [JsonPropertyOrder(-9)] public string? Id { get; set; }
    [JsonPropertyOrder(-8)] public bool? Enabled { get; set; }
    [JsonPropertyOrder(-7)] public int? Priority { get; set; }
    [JsonPropertyOrder(-6)] public string? Comment { get; set; }
    [JsonPropertyOrder(80)] public SortedDictionary<string, string>? Extensions { get; set; }
    [JsonPropertyOrder(90)] public ExtrasDto? Cmud { get; set; }
}

internal abstract class ScriptedDto : SettingDto
{
    public ScriptLanguage? Language { get; set; }
    [JsonPropertyOrder(50), JsonConverter(typeof(MultilineStringConverter))] public string? Script { get; set; }
}

internal sealed class FolderDto : SettingDto
{
    public ClassFlags? Flags { get; set; }
    public ClassObjectType? ObjectType { get; set; }
    public string? Guid { get; set; }
    public ScriptLanguage? ScriptLanguage { get; set; }
    [JsonConverter(typeof(MultilineStringConverter))] public string? OnEnableScript { get; set; }
    [JsonConverter(typeof(MultilineStringConverter))] public string? OnDisableScript { get; set; }
    [JsonPropertyOrder(95)] public List<SettingDto>? Children { get; set; }
}

internal sealed class AliasDto : ScriptedDto
{
    public bool? IsRegex { get; set; }
    public List<string>? Parameters { get; set; }
    public bool? AutoAppend { get; set; }
    public bool? ParseArguments { get; set; }
}

internal sealed class TriggerDto : ScriptedDto
{
    public string Pattern { get; set; } = "";
    public TriggerPatternType? PatternType { get; set; }
    public TriggerConditionType? TriggerType { get; set; }
    public int? Param { get; set; }
    public TriggerFlags Flags { get; set; } = TriggerFlags.Default;
    public string? LineColor { get; set; }
    [JsonPropertyOrder(60)] public List<ConditionDto>? Conditions { get; set; }
}

internal sealed class ConditionDto
{
    public string? Name { get; set; }
    public string Pattern { get; set; } = "";
    public TriggerPatternType? PatternType { get; set; }
    public TriggerConditionType? ConditionType { get; set; }
    public int? Param { get; set; }
    public TriggerFlags Flags { get; set; } = TriggerFlags.Default;
    public string? LineColor { get; set; }
    public ScriptLanguage? Language { get; set; }
    [JsonConverter(typeof(MultilineStringConverter))] public string? Script { get; set; }
    public SortedDictionary<string, string>? Extensions { get; set; }
    public ExtrasDto? Cmud { get; set; }
}

internal sealed class VariableDto : SettingDto
{
    public VariableType? VariableType { get; set; }
    [JsonConverter(typeof(MultilineStringConverter))] public string? Value { get; set; }
    [JsonConverter(typeof(MultilineStringConverter))] public string? DefaultValue { get; set; }
    public bool? UseDefault { get; set; }
    public bool? Sorted { get; set; }
    public List<string>? Parameters { get; set; }
}

internal sealed class AlarmDto : ScriptedDto
{
    public string TimeSpec { get; set; } = "";
    public bool? Temporary { get; set; }
}

internal sealed class MacroDto : ScriptedDto
{
    public MacroOptions? Options { get; set; }
}

internal sealed class ButtonDto : ScriptedDto
{
    public ButtonType? ButtonType { get; set; }
    public string? Caption { get; set; }
    public string? OffCaption { get; set; }
    [JsonConverter(typeof(MultilineStringConverter))] public string? OffScript { get; set; }
    public string? Variable { get; set; }
    public string? ToolTip { get; set; }
}

internal sealed class EventDto : ScriptedDto
{
    public string? EventName { get; set; }
    public List<string>? Parameters { get; set; }
}

internal sealed class PathDto : SettingDto
{
    public string Speedwalk { get; set; } = "";
}

internal sealed class GaugeDto : SettingDto
{
    public string? Caption { get; set; }
    public string? ValueExpression { get; set; }
    public string? MaxExpression { get; set; }
    public string? LowExpression { get; set; }
    public string? Color { get; set; }
}

internal sealed class StatusDto : SettingDto
{
    [JsonConverter(typeof(MultilineStringConverter))] public string? Expression { get; set; }
}

internal sealed class FunctionDto : ScriptedDto
{
    public List<string>? Parameters { get; set; }
}

internal sealed class MenuDto : ScriptedDto
{
    public string? Caption { get; set; }
    public string? SubMenuClass { get; set; }
}

internal sealed class TabWordDto : SettingDto
{
    public string? Value { get; set; }
}

/// <summary>A direction setting; <see cref="SettingDto.Name"/> is the speedwalk character.</summary>
internal sealed class DirectionDto : SettingDto
{
    public string? Reverse { get; set; }
    /// <summary>The map direction; absent means "none" (not a map direction).</summary>
    public Direction? MapDirection { get; set; }
    public List<string>? Commands { get; set; }
}

internal sealed class LocationDto : SettingDto
{
    public int? RoomId { get; set; }
    /// <summary><c>#rrggbb</c>; absent means cMUD's default blue.</summary>
    public string? Color { get; set; }
    public string? MapGuid { get; set; }
}

/// <summary>The original package row of a setting. <see cref="Row"/> holds only the pkg columns that differ from what the writer would synthesize.</summary>
internal sealed class ExtrasDto
{
    public RowDto? Row { get; set; }
}

/// <summary>A (partial) pkg row. Absent members mean "as synthesized"; <see cref="Nulls"/> lists columns that are SQL NULL.</summary>
internal sealed class RowDto
{
    public long? Id { get; set; }
    public CmudInt? Kind { get; set; }
    public CmudInt? Subkind { get; set; }
    public CmudInt? Valkind { get; set; }
    public CmudInt? Parent { get; set; }
    public CmudInt? Owner { get; set; }
    public CmudInt? PkgId { get; set; }
    public CmudInt? Enabled { get; set; }
    public CmudInt? Priority { get; set; }
    public CmudInt? Flag { get; set; }
    public CmudInt? Opt { get; set; }
    public CmudInt? State { get; set; }
    public CmudInt? UserInt { get; set; }
    public string? Name { get; set; }
    public string? IdName { get; set; }
    [JsonConverter(typeof(MultilineStringConverter))] public string? Val { get; set; }
    public string? UserVal { get; set; }
    public string? Comment { get; set; }
    public string? Options { get; set; }
    public List<string>? Nulls { get; set; }
}

internal sealed class CmudDocument
{
    public CmudPackageInfo? Package { get; set; }
    public List<CmudConfigEntry>? Config { get; set; }
    public List<CmudViewRow>? Views { get; set; }
    public List<PreservedDto>? Unsupported { get; set; }
}

internal sealed class PreservedDto
{
    public CmudKind Kind { get; set; }
    public string? ParentId { get; set; }
    public RowDto Row { get; set; } = new();
    public string? SourceXml { get; set; }
    public string? SourceText { get; set; }
}

/// <summary>Writes strings containing LF (and no CR) as arrays of lines, so multi-line scripts diff line by line.</summary>
internal sealed class MultilineStringConverter : JsonConverter<string?>
{
    public override bool HandleNull => false;

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Null: return null;
            case JsonTokenType.String: return reader.GetString();
            case JsonTokenType.StartArray:
                var lines = new List<string>();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    if (reader.TokenType != JsonTokenType.String) throw new JsonException("Expected an array of strings.");
                    lines.Add(reader.GetString() ?? "");
                }
                return string.Join('\n', lines);
            default: throw new JsonException("Expected a string or an array of lines.");
        }
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is null) { writer.WriteNullValue(); return; }
        if (!value.Contains('\n') || value.Contains('\r')) { writer.WriteStringValue(value); return; }
        writer.WriteStartArray();
        foreach (var line in value.Split('\n')) writer.WriteStringValue(line);
        writer.WriteEndArray();
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    AllowOutOfOrderMetadataProperties = true)]
[JsonSerializable(typeof(ProfileDocument))]
internal sealed partial class NativeJsonContext : JsonSerializerContext;
